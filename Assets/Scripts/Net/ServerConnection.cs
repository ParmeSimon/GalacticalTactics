using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GalacticTactics.Auth;
using GalacticTactics.Core;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;
using PlayerInfo = GalacticTactics.Core.PlayerInfo;

namespace GalacticTactics.Net
{
    /// <summary>
    /// Connexion au serveur des parties en ligne (dossier Server/ du dépôt) : une WebSocket, des messages JSON
    /// (NetMessage) et, une fois la partie lancée, son état compressé chaque seconde (trames binaires).
    /// Le joueur est identifié par Unity Authentication (compte anonyme, un profil par compte Apple sur l'appareil) :
    /// le serveur vérifie son jeton. Sans services Unity (éditeur non lié à Unity Cloud), un identifiant de
    /// développement est envoyé à la place : seul un serveur lancé avec GT_DEV=1 l'accepte.
    /// L'adresse du serveur est dans Resources/server_url.txt.
    /// Tout se passe sur le fil principal (les « await » y reviennent) : les écrans peuvent réagir directement.
    /// </summary>
    public class ServerConnection : MonoBehaviour
    {
        const float PingSeconds = 5f, ConnectSeconds = 12f;

        public static ServerConnection Instance { get; private set; }

        ClientWebSocket socket;
        CancellationTokenSource stop;
        TaskCompletionSource<NetMessage> welcome;
        readonly Queue<byte[]> outbox = new();
        bool sending, closing;
        float pingTimer;
        int pingNumber;
        float pingSentAt;

        public bool IsConnected => socket != null && socket.State == WebSocketState.Open && Me != null;
        /// <summary>Ce commandant et son classement (mis à jour à chaque connexion et par le classement).</summary>
        public PlayerInfo Me { get; private set; }
        /// <summary>Salon où l'on attend le départ de la partie (null ailleurs).</summary>
        public RoomInfo Room { get; private set; }
        /// <summary>Aller-retour mesuré avec le serveur, en secondes.</summary>
        public float RoundTrip { get; private set; } = 0.2f;

        /// <summary>Message de contrôle reçu (salon, parties, classement, fin de partie…).</summary>
        public event Action<NetMessage> Message;
        /// <summary>État de la partie reçu (JSON déjà décompressé).</summary>
        public event Action<string> Snapshot;
        /// <summary>Connexion perdue : le texte à afficher. Pas appelé quand on se déconnecte soi-même.</summary>
        public event Action<string> Lost;

        public static ServerConnection Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("ServerConnection");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<ServerConnection>();
            return Instance;
        }

        public static string Url
        {
            get
            {
                var file = Resources.Load<TextAsset>("server_url");
                var url = file != null ? file.text.Trim() : "";
                return string.IsNullOrEmpty(url) ? "ws://localhost:8080/ws" : url;
            }
        }

        /// <summary>Nom affiché aux autres : celui du compte Apple, sinon « Commandant ».</summary>
        public static string MyName
        {
            get
            {
                string n = AuthService.Instance != null ? AuthService.Instance.DisplayName : null;
                n = string.IsNullOrWhiteSpace(n) ? Loc.T("Commandant") : n.Trim();
                return n.Length > Protocol.NameLength ? n.Substring(0, Protocol.NameLength) : n;
            }
        }

        // ---------------- Connexion ----------------

        /// <summary>Se connecte (si besoin) et s'identifie. Lève une exception avec un texte à afficher en cas d'échec.</summary>
        public async Task ConnectAsync()
        {
            if (IsConnected) return;
            Close();
            string token = await TokenAsync();
            closing = false;
            stop = new CancellationTokenSource();
            socket = new ClientWebSocket();
            socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(ConnectSeconds)))
            {
                try { await socket.ConnectAsync(new Uri(Url), timeout.Token); }
                catch (Exception e)
                {
                    Debug.LogWarning($"Serveur injoignable ({Url}) : {e.Message}");
                    Close();
                    throw new Exception(Loc.T("Serveur injoignable. Vérifiez votre connexion à Internet."));
                }
            }
            welcome = new TaskCompletionSource<NetMessage>();
            _ = ReceiveLoop(socket, stop.Token);
            Send(new NetMessage
            {
                t = Protocol.Hello, token = token, name = MyName, version = Protocol.Version,
                races = new List<string>(Profile.Data.races),
            });
            var done = await Task.WhenAny(welcome.Task, Task.Delay(TimeSpan.FromSeconds(ConnectSeconds)));
            if (done != welcome.Task) { Close(); throw new Exception(Loc.T("Le serveur ne répond pas.")); }
            var answer = welcome.Task.Result;
            if (answer.t != Protocol.Welcome) { Close(); throw new Exception(Loc.T(answer.text ?? "Connexion refusée.")); }
            Me = answer.me;
        }

        /// <summary>Jeton Unity Authentication ; à défaut (éditeur sans services), un identifiant de développement.</summary>
        static async Task<string> TokenAsync()
        {
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                {
                    var options = new InitializationOptions();
                    string profile = AuthProfile();
                    if (profile != null) options.SetProfile(profile);
                    await UnityServices.InitializeAsync(options);
                }
                if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
                return AuthenticationService.Instance.AccessToken;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Unity Authentication indisponible : {e.Message}");
                if (Application.isEditor || Debug.isDebugBuild) return "dev:" + DevId();
                throw new Exception(Loc.T("Identification impossible auprès des services en ligne."));
            }
        }

        /// <summary>Un profil par compte Apple : deux comptes sur le même appareil sont deux commandants différents.</summary>
        static string AuthProfile()
        {
            string user = AuthService.Instance != null ? AuthService.Instance.UserId : null;
            if (string.IsNullOrEmpty(user)) return null;
            using var sha = SHA1.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(user));
            return "p" + BitConverter.ToString(hash, 0, 10).Replace("-", "").ToLowerInvariant(); // 21 caractères, [a-z0-9]
        }

        static string DevId()
        {
            string id = PlayerPrefs.GetString("mp.devId", "");
            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 12);
                PlayerPrefs.SetString("mp.devId", id);
            }
            return id;
        }

        /// <summary>Déconnexion volontaire (pas d'événement Lost).</summary>
        public void Close()
        {
            closing = true;
            stop?.Cancel();
            if (socket != null)
            {
                var s = socket;
                if (s.State == WebSocketState.Open) _ = s.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                socket = null;
            }
            outbox.Clear();
            sending = false;
            Me = null;
            Room = null;
        }

        void OnDestroy()
        {
            Close();
            if (Instance == this) Instance = null;
        }

        // ---------------- Envoi ----------------

        /// <summary>Quitte le salon ou la partie en cours (l'IA reprend l'empire).</summary>
        public void Leave()
        {
            Room = null;
            if (IsConnected) Send(new NetMessage { t = Protocol.Leave });
        }

        public void Send(NetMessage m)
        {
            if (socket == null) return;
            outbox.Enqueue(Encoding.UTF8.GetBytes(JsonUtility.ToJson(m)));
            if (!sending) _ = SendLoop(socket);
        }

        async Task SendLoop(ClientWebSocket s)
        {
            sending = true;
            try
            {
                while (outbox.Count > 0 && s == socket && s.State == WebSocketState.Open)
                    await s.SendAsync(new ArraySegment<byte>(outbox.Dequeue()), WebSocketMessageType.Text, true, stop.Token);
            }
            catch (Exception e) { Fail(s, e); }
            finally { if (s == socket) sending = false; }
        }

        // ---------------- Réception ----------------

        async Task ReceiveLoop(ClientWebSocket s, CancellationToken token)
        {
            var buffer = new byte[64 * 1024];
            var message = new MemoryStream();
            try
            {
                while (s.State == WebSocketState.Open && !token.IsCancellationRequested)
                {
                    var r = await s.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    message.Write(buffer, 0, r.Count);
                    if (!r.EndOfMessage) continue;
                    var data = message.ToArray();
                    message.SetLength(0);
                    if (r.MessageType == WebSocketMessageType.Binary) Snapshot?.Invoke(Unpack(data));
                    else Dispatch(JsonUtility.FromJson<NetMessage>(Encoding.UTF8.GetString(data)));
                }
                Fail(s, null);
            }
            catch (Exception e) { Fail(s, e); }
        }

        void Dispatch(NetMessage m)
        {
            if (m == null) return;
            if (welcome != null && !welcome.Task.IsCompleted && (m.t == Protocol.Welcome || m.t == Protocol.Error))
            {
                welcome.TrySetResult(m);
                return;
            }
            if (m.t == Protocol.Pong)
            {
                if (m.n == pingNumber) RoundTrip = Mathf.Clamp(Time.unscaledTime - pingSentAt, 0.01f, 3f);
                return;
            }
            if (m.t == Protocol.Board && m.me != null && !string.IsNullOrEmpty(m.me.id)) Me = m.me;
            if (m.t == Protocol.Welcome && m.me != null) Me = m.me;
            if (m.t == Protocol.Lobby) Room = m.room;
            if (m.t == Protocol.Start) Room = null;
            try { Message?.Invoke(m); }
            catch (Exception e) { Debug.LogException(e); }
        }

        void Fail(ClientWebSocket s, Exception e)
        {
            if (s != socket || closing) return; // déjà remplacée ou fermée volontairement
            if (e != null && !(e is OperationCanceledException)) Debug.LogWarning($"Connexion au serveur perdue : {e.Message}");
            Close();
            welcome?.TrySetResult(new NetMessage { t = Protocol.Error, text = "Connexion perdue." });
            Lost?.Invoke(Loc.T("La connexion au serveur a été perdue."));
        }

        static string Unpack(byte[] data)
        {
            using var input = new MemoryStream(data);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        void Update()
        {
            if (!IsConnected) return;
            pingTimer -= Time.unscaledDeltaTime;
            if (pingTimer > 0) return;
            pingTimer = PingSeconds;
            pingSentAt = Time.unscaledTime;
            Send(new NetMessage { t = Protocol.Ping, n = ++pingNumber });
        }
    }
}
