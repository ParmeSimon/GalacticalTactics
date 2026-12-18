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

    readonly WebSocket socket;
    readonly Hub hub;
    readonly Auth auth;
    readonly Database db;
    readonly Channel<(bool binary, byte[] data)> outbox = Channel.CreateUnbounded<(bool, byte[])>(new UnboundedChannelOptions { SingleReader = true });
    readonly CancellationTokenSource closing = new();
    int pendingSnapshots;

    public string PlayerId { get; private set; }
    public string Name { get; private set; }
    public IReadOnlyCollection<string> Races { get; private set; } = Array.Empty<string>();

    public Connection(WebSocket socket, Hub hub, Auth auth, Database db)
    {
        this.socket = socket;
        this.hub = hub;
        this.auth = auth;
        this.db = db;
    }

    public void Send(NetMessage m) => outbox.Writer.TryWrite((false, Encoding.UTF8.GetBytes(Json.Write(m))));

    public void SendBinary(byte[] data)
    {
        if (Interlocked.Increment(ref pendingSnapshots) > MaxPendingSnapshots)
        {
            Interlocked.Decrement(ref pendingSnapshots);
            return;
        }
        outbox.Writer.TryWrite((true, data));
    }

    public void Close() => closing.Cancel();

    public async Task Run(CancellationToken stop)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop, closing.Token);
        var writer = Task.Run(() => Write(linked.Token));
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
        var id = await auth.PlayerId(hello.token);
        if (id == null) return Refuse("Identification impossible : reconnectez-vous.");
        PlayerId = id;
        Name = CleanName(hello.name);
        Races = (hello.races ?? new List<string>()).Where(r => r != null).Distinct().Take(16).ToArray();
        db.Touch(PlayerId, Name);
        Console.WriteLine($"Connexion : {Name} ({PlayerId}).");
        return true;
    }

    bool Refuse(string text)
    {
        Send(new NetMessage { t = Protocol.Error, text = text });
        return false;
    }

    static string CleanName(string name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray()).Trim();
        if (clean.Length > Protocol.NameLength) clean = clean[..Protocol.NameLength].Trim();
        return clean.Length == 0 ? "Commandant" : clean;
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
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
    }

    /// <summary>Laisse partir les derniers messages (refus) avant de fermer.</summary>
    async Task Flush()
    {
        outbox.Writer.TryComplete();
        await Task.WhenAny(outbox.Reader.Completion, Task.Delay(2000));
    }
}
