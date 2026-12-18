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
using UnityEngine;

namespace GalacticTactics.Net
{
    /// <summary>
    /// Connexion au serveur des parties en ligne (dossier Server/ du dépôt) : une WebSocket, des messages JSON
    /// (NetMessage) et, une fois la partie lancée, son état compressé chaque seconde (trames binaires).
    /// Identification : le compte en ligne est le compte Apple. À la première connexion (ou sur un nouvel appareil), le jeu
    /// envoie le jeton d'identité d'Apple, que le serveur vérifie ; le serveur rend une session, gardée sur l'appareil
    /// (une par compte Apple) et envoyée ensuite. Session expirée : on repasse par Apple, une fois.
    /// Hors iPhone (éditeur, Windows), un identifiant de développement : seul un serveur lancé avec GT_DEV=1 l'accepte.
    /// Le nom de commandant est choisi dans le jeu et gardé par le serveur (unique) : voir NeedsName et SetName.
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

        /// <summary>
        /// Adresse du serveur : celle de Resources/server_url.txt (le serveur en ligne). Dans l'éditeur, le serveur local
        /// (Server/, lancé avec GT_DEV=1) : le serveur en ligne n'accepte que les comptes Apple, absents de l'éditeur.
        /// Hors éditeur, seule une adresse chiffrée (wss://) est acceptée : la session et les ordres ne passent jamais en clair.
        /// </summary>
        public static string Url
        {
            get
            {
                if (Application.isEditor) return "ws://localhost:8080/ws";
                var file = Resources.Load<TextAsset>("server_url");
                var url = file != null ? file.text.Trim() : "";
                if (url.StartsWith("wss://", StringComparison.OrdinalIgnoreCase)) return url;
                Debug.LogError($"Adresse du serveur refusée (wss:// obligatoire) : {url}");
                return "wss://invalid.invalid/ws";
            }
        }

        /// <summary>Le compte n'a pas encore de nom de commandant : il faut le choisir avant de jouer (SetName).</summary>
        public bool NeedsName => Me != null && string.IsNullOrEmpty(Me.name);

        /// <summary>Dernier nom de commandant connu (affiché à l'accueil, même hors connexion).</summary>
        public static string KnownName => PlayerPrefs.GetString(NameKey, "");
        const string NameKey = "mp.name";

        // ---------------- Connexion ----------------

        /// <summary>Se connecte (si besoin) et s'identifie. Lève une exception avec un texte à afficher en cas d'échec.</summary>
        public async Task ConnectAsync()
        {
            if (IsConnected) return;
            var answer = await Open(await TokenAsync());
            if (answer.t == Protocol.Error && answer.n == Protocol.SessionExpired)
            {
                Session = null; // session effacée ou trop ancienne : on repasse par Apple
                answer = await Open(await TokenAsync());
            }
            if (answer.t != Protocol.Welcome) { Close(); throw new Exception(Loc.T(answer.text ?? "Connexion refusée.")); }
            if (!string.IsNullOrEmpty(answer.token)) Session = answer.token;
            Me = answer.me;
            RememberName();
        }

        /// <summary>Ouvre la connexion et envoie hello ; la réponse du serveur (welcome ou error).</summary>
        async Task<NetMessage> Open(string token)
        {
            Close();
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
                t = Protocol.Hello, token = token, version = Protocol.Version,
                races = new List<string>(Profile.Data.races),
            });
            var done = await Task.WhenAny(welcome.Task, Task.Delay(TimeSpan.FromSeconds(ConnectSeconds)));
            if (done != welcome.Task) { Close(); throw new Exception(Loc.T("Le serveur ne répond pas.")); }
            return welcome.Task.Result;
        }

        /// <summary>Le jeton à envoyer : la session gardée, sinon le jeton d'identité d'Apple, sinon (hors iPhone) un identifiant de développement.</summary>
        static async Task<string> TokenAsync()
        {
            if (!string.IsNullOrEmpty(Session)) return Protocol.SessionPrefix + Session;
            var auth = AuthService.Instance;
            if (auth != null && auth.IsAppleAvailable)
            {
                if (!auth.IsSignedIn) throw new Exception(Loc.T("Connectez-vous avec Apple pour jouer en ligne."));
                var source = new TaskCompletionSource<string>();
                auth.IdentityToken(token => source.TrySetResult(token));
                var apple = await source.Task;
                if (string.IsNullOrEmpty(apple)) throw new Exception(Loc.T("Identification Apple impossible. Réessayez."));
                return Protocol.ApplePrefix + apple;
            }
            if (Application.isEditor || Debug.isDebugBuild || !Application.isMobilePlatform) return Protocol.DevPrefix + DevId();
            throw new Exception(Loc.T("Identification impossible sur cet appareil."));
        }

        /// <summary>Session du serveur, une par compte Apple sur cet appareil (deux comptes = deux commandants).</summary>
        static string Session
        {
            // Dans le trousseau d'iOS (SecureStore) : la session vaut un mot de passe.
            get => SecureStore.Get(SessionKey);
            set => SecureStore.Set(SessionKey, value);
        }

        static string SessionKey
        {
            get
            {
                string user = AuthService.Instance != null ? AuthService.Instance.UserId : null;
                if (string.IsNullOrEmpty(user)) return "mp.session";
                using var sha = SHA1.Create();
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(user));
                return "mp.session." + BitConverter.ToString(hash, 0, 8).Replace("-", "").ToLowerInvariant();
            }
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

        void RememberName()
        {
            if (Me == null || string.IsNullOrEmpty(Me.name)) return;
            PlayerPrefs.SetString(NameKey, Me.name);
            PlayerPrefs.Save();
        }

        // ---------------- Compte ----------------

        /// <summary>Choisit ou change le nom de commandant (réponse : named, ou error si refusé).</summary>
        public void SetName(string name) => Send(new NetMessage { t = Protocol.SetName, name = Names.Clean(name) });

        /// <summary>Supprime le compte en ligne (nom, score, parties) : la réponse « deleted » arrive puis la connexion se ferme.</summary>
        public void DeleteAccount() => Send(new NetMessage { t = Protocol.DeleteAccount });

        /// <summary>
        /// Déconnexion du compte Apple (appelé avant que l'identifiant soit effacé) : la session de cet appareil est oubliée,
        /// ici et sur le serveur.
        /// </summary>
        public static void ForgetAccount()
        {
            if (Instance != null && Instance.IsConnected)
            {
                Instance.Send(new NetMessage { t = Protocol.SignOut });
                Instance.closing = true; // le serveur ferme la connexion : pas de message « connexion perdue »
            }
            Session = null;
            PlayerPrefs.DeleteKey(NameKey);
            PlayerPrefs.Save();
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
            if (m.t == Protocol.Named && m.me != null)
            {
                Me = m.me;
                RememberName();
            }
            if (m.t == Protocol.Deleted)
            {
                Session = null;
                PlayerPrefs.DeleteKey(NameKey);
                closing = true; // le serveur ferme la connexion : ce n'est pas une perte
            }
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
