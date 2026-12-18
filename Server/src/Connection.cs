using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;
using GalacticTactics.Core;

namespace GalacticTactics.Server;

/// <summary>
/// Un jeu connecté en WebSocket. Le premier message doit être « hello » (jeton, nom, version) ; ensuite chaque message
/// est confié à la boucle de jeu (Hub.Post). Les envois passent par une file : la boucle de jeu n'attend jamais le réseau.
/// </summary>
public sealed class Connection : IClient
{
    const int MaxMessage = 64 * 1024;
    const int MaxPendingSnapshots = 3; // connexion trop lente : on saute des instantanés plutôt que d'accumuler du retard
    const int MaxPendingMessages = 400; // un jeu qui ne lit plus ce qu'on lui envoie : on ferme plutôt que de remplir la mémoire
    // Débit permis : MessagesPerSecond en moyenne, par rafales de MessageBurst au plus. Au-delà, les messages sont ignorés ;
    // un jeu qui insiste (MaxDropped) est déconnecté. Le jeu envoie quelques ordres par seconde dans le pire des cas.
    const double MessagesPerSecond = 15, MessageBurst = 60;
    const int MaxDropped = 200;

    readonly WebSocket socket;
    readonly Hub hub;
    readonly Auth auth;
    readonly Database db;
    readonly Guard guard;
    readonly string address;
    readonly Channel<(bool binary, byte[] data)> outbox = Channel.CreateUnbounded<(bool, byte[])>(new UnboundedChannelOptions { SingleReader = true });
    readonly CancellationTokenSource closing = new();
    int pendingSnapshots, pendingMessages, dropped;
    double tokens = MessageBurst;
    DateTime refilled = DateTime.UtcNow;
    Task writer = Task.CompletedTask;

    public string PlayerId { get; private set; }
    public string Name { get; private set; }
    public string Session { get; private set; }
    /// <summary>Session envoyée par le jeu ou créée pour lui : celle que « signout » efface.</summary>
    public string SessionSecret => Session ?? sentSession;
    string sentSession;

    public void Rename(string name) => Name = name;
    public IReadOnlyCollection<string> Races { get; private set; } = Array.Empty<string>();

    public Connection(WebSocket socket, Hub hub, Auth auth, Database db, Guard guard, string address)
    {
        this.socket = socket;
        this.hub = hub;
        this.auth = auth;
        this.db = db;
        this.guard = guard;
        this.address = address;
    }

    public void Send(NetMessage m)
    {
        if (Interlocked.Increment(ref pendingMessages) > MaxPendingMessages)
        {
            Close();
            return;
        }
        if (!outbox.Writer.TryWrite((false, Encoding.UTF8.GetBytes(Json.Write(m))))) Interlocked.Decrement(ref pendingMessages);
    }

    public void SendBinary(byte[] data)
    {
        if (Interlocked.Increment(ref pendingSnapshots) > MaxPendingSnapshots)
        {
            Interlocked.Decrement(ref pendingSnapshots);
            return;
        }
        outbox.Writer.TryWrite((true, data));
    }

    /// <summary>Ferme après avoir laissé partir les messages déjà en file (refus, « deleted »…).</summary>
    public void Close()
    {
        outbox.Writer.TryComplete();
        _ = Task.Run(async () =>
        {
            await Task.WhenAny(writer, Task.Delay(2000));
            closing.Cancel();
        });
    }

    public async Task Run(CancellationToken stop)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop, closing.Token);
        writer = Task.Run(() => Write(linked.Token));
        try
        {
            var hello = await Receive(linked.Token, TimeSpan.FromSeconds(15));
            if (hello == null || !await Identify(hello))
            {
                await Flush();
                return;
            }
            hub.Post(() => hub.Connected(this));
            while (!linked.IsCancellationRequested)
            {
                var m = await Receive(linked.Token, null);
                if (m == null) break;
                if (!Allow())
                {
                    if (++dropped < MaxDropped) continue;
                    Console.WriteLine($"Trop de messages : {PlayerId} déconnecté.");
                    break;
                }
                hub.Post(() => hub.Handle(this, m));
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
        finally
        {
            if (PlayerId != null) hub.Post(() => hub.Disconnected(this));
            outbox.Writer.TryComplete();
            closing.Cancel();
            try { await writer; } catch { }
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                try
                {
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", limit.Token);
                }
                catch { }
        }
    }

    async Task<bool> Identify(NetMessage hello)
    {
        if (hello.t != Protocol.Hello) return Refuse("Connexion refusée.");
        if (hello.version != Protocol.Version) return Refuse("Mettez le jeu à jour pour jouer en ligne.");
        if (guard.Blocked(address)) return Refuse("Trop de tentatives de connexion : réessayez dans quelques minutes.");
        var who = await auth.Identify(hello.token);
        if (who.Expired)
        {
            guard.Failed(address); // session inconnue : peut-être une session devinée ou volée
            Send(new NetMessage { t = Protocol.Error, n = Protocol.SessionExpired, text = "Session expirée : reconnectez-vous." });
            return false;
        }
        if (who.PlayerId == null)
        {
            guard.Failed(address);
            return Refuse("Identification impossible : reconnectez-vous.");
        }
        guard.Succeeded(address);
        PlayerId = who.PlayerId;
        Session = who.Session;
        if (who.Session == null) sentSession = hello.token[Protocol.SessionPrefix.Length..];
        Name = db.Player(PlayerId)?.name ?? ""; // vide : le jeu fait choisir un nom avant de jouer
        Races = (hello.races ?? new List<string>()).Where(r => r != null).Distinct().Take(16).ToArray();
        Console.WriteLine($"Connexion : {(Name.Length > 0 ? Name : "(sans nom)")} ({PlayerId}).");
        return true;
    }

    /// <summary>Seau de jetons : vrai si ce message entre dans le débit permis.</summary>
    bool Allow()
    {
        var now = DateTime.UtcNow;
        tokens = Math.Min(MessageBurst, tokens + (now - refilled).TotalSeconds * MessagesPerSecond);
        refilled = now;
        if (tokens < 1) return false;
        tokens -= 1;
        return true;
    }

    bool Refuse(string text)
    {
        Send(new NetMessage { t = Protocol.Error, text = text });
        return false;
    }

    /// <summary>Prochain message texte ; null si la connexion se ferme (ou rien avant le délai).</summary>
    async Task<NetMessage> Receive(CancellationToken stop, TimeSpan? timeout)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        if (timeout.HasValue) limit.CancelAfter(timeout.Value);
        var buffer = new byte[8192];
        using var message = new MemoryStream();
        while (true)
        {
            var r = await socket.ReceiveAsync(buffer, limit.Token);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            message.Write(buffer, 0, r.Count);
            if (message.Length > MaxMessage) return null;
            if (!r.EndOfMessage) continue;
            if (r.MessageType != WebSocketMessageType.Text) { message.SetLength(0); continue; }
            try { return Json.Read<NetMessage>(Encoding.UTF8.GetString(message.ToArray())); }
            catch { return null; }
        }
    }

    async Task Write(CancellationToken stop)
    {
        try
        {
            await foreach (var (binary, data) in outbox.Reader.ReadAllAsync(stop))
            {
                await socket.SendAsync(data, binary ? WebSocketMessageType.Binary : WebSocketMessageType.Text, true, stop);
                if (binary) Interlocked.Decrement(ref pendingSnapshots);
                else Interlocked.Decrement(ref pendingMessages);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
    }

    /// <summary>Laisse partir les derniers messages (refus) avant de fermer.</summary>
    async Task Flush()
    {
        outbox.Writer.TryComplete();
        await Task.WhenAny(writer, Task.Delay(2000)); // le dernier message est parti (pas seulement sorti de la file)
    }
}
