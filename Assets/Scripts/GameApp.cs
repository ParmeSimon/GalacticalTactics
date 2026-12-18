using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using GalacticTactics.Auth;
using GalacticTactics.Core;
using GalacticTactics.Net;
using GalacticTactics.UI;
using GalacticTactics.View;
using UnityEngine;

namespace GalacticTactics
{
    /// <summary>
    /// Point d'entrée du jeu. Se crée tout seul au lancement (aucune configuration de scène nécessaire)
    /// et gère le passage entre le hub et la partie.
    /// </summary>
    public class GameApp : MonoBehaviour
    {
        public static GameApp Instance { get; private set; }
        public GameHUD Hud => hud;
        public GameState State => state;

        Camera cam;
        CameraController camCtrl;
        BackgroundView background;
        HubDecor hubDecor;
        RectTransform uiRoot;
        GameObject currentScreen;

        GalaxyView galaxy;
        GameHUD hud;
        // NonSerialized : sinon, quand Unity recompile en cours de jeu dans l'éditeur, il recrée ces champs
        // en objets vides ; le hub croyait alors une partie en cours, la simulait (erreur du radar à chaque image)
        // et l'enregistrait dans une sauvegarde vide « game_.json ».
        [System.NonSerialized] GameState state;
        [System.NonSerialized] Visibility visibility;

        /// <summary>Vitesse de la simulation choisie par le joueur : 0 = pause, 1, 2 ou 4.</summary>
        public float Speed { get; set; } = 1f;

        /// <summary>Secondes de jeu par seconde réelle en vitesse x1 (x1 vaut l'ancienne vitesse x2).</summary>
        public const float TimeScale = GameConfig.TimeScale;
        /// <summary>Plus grand pas de simulation : au-delà, une image est découpée en plusieurs pas.</summary>
        const float MaxStep = 0.4f;

        readonly System.Collections.Generic.List<string> pendingEvents = new();
        float radarTimer;
        float autosaveTimer;

        LoadingScreen loadingScreen;
        Coroutine loading;
        /// <summary>Écran de chargement affiché : la partie n'a pas encore commencé.</summary>
        public bool Loading => loading != null;
        const float AutosaveInterval = 60f; // secondes réelles

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance == null) new GameObject("GameApp").AddComponent<GameApp>();
        }

        void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);

            Application.targetFrameRate = 60;
            Input.simulateMouseWithTouches = false;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.orientation = ScreenOrientation.AutoRotation;
            GameSettings.ApplyVolume();
            Localization.Load();
            Loc.SetLanguage(GameSettings.Language);
            Loc.Changed += OnLanguageChanged;

            SetupCamera();
            background = new GameObject("Background").AddComponent<BackgroundView>();
            DontDestroyOnLoad(background.gameObject);
            background.Init(cam);
            hubDecor = HubDecor.Create(cam);

            uiRoot = UIKit.CreateCanvas();
            DontDestroyOnLoad(uiRoot.root.gameObject);

            CrystalStore.Create();
            Profile.Changed += () => { if (state == null) ApplyHubNebula(); };

            // Connexion : le joueur doit être connecté avec son compte Apple avant d'arriver au hub.
            var auth = AuthService.Create();
            auth.SignedOut += ShowLogin;
            if (auth.IsSignedIn)
            {
                ShowHub();
                // Vérifie en arrière-plan que l'accès n'a pas été retiré entre-temps.
                auth.VerifyStoredCredential(ok => { if (!ok) ShowLogin(); });
            }
            else ShowLogin();

            IntroPlayer.PlayIfAvailable();
        }

        public void ShowLogin()
        {
            if (state != null) SaveSystem.Save(state);
            ExitGame();
            SetupHubBackground();
            SwitchScreen(LoginScreen.Create(uiRoot, this));
            hubDecor.gameObject.SetActive(true);
        }

        void SetupCamera()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            DontDestroyOnLoad(cam.gameObject);
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            cam.transform.position = new Vector3(0, 0, -10);
            camCtrl = cam.GetComponent<CameraController>();
            if (camCtrl == null) camCtrl = cam.gameObject.AddComponent<CameraController>();
        }

        // ---------------- Écrans du hub ----------------

        /// <summary>
        /// Langue changée (seulement possible dans les paramètres, ouverts depuis l'accueil ou le menu de la partie) :
        /// l'écran est reconstruit dans la nouvelle langue et les paramètres restent ouverts.
        /// </summary>
        void OnLanguageChanged()
        {
            if (hud != null) { hud = hud.Rebuild(); return; }
            if (state != null || Loading) return;
            ShowHub();
            SettingsScreen.Open((RectTransform)currentScreen.transform);
        }

        void SwitchScreen(GameObject screen)
        {
            if (currentScreen != null) Destroy(currentScreen);
            currentScreen = screen;
            hubDecor.gameObject.SetActive(false); // planète et vaisseaux : seulement sur l'accueil et la connexion
        }

        public void ShowHub()
        {
            ExitGame();
            SetupHubBackground();
            SwitchScreen(MenuScreens.Hub(uiRoot, this));
            hubDecor.gameObject.SetActive(true);
        }

        public void ShowModes() => SwitchScreen(MenuScreens.Modes(uiRoot, this));
        public void ShowNewGame() => SwitchScreen(NewGameScreen.Create(uiRoot, this));

        /// <summary>Rouvre l'écran de nouvelle partie sur un peuple (après l'achat de ce peuple, par exemple).</summary>
        public void ShowNewGame(bool tutorial, string raceId)
        {
            var screen = NewGameScreen.Create(uiRoot, this, tutorial);
            SwitchScreen(screen);
            screen.GetComponent<NewGameScreen>().Show(raceId);
        }
        public void ShowLoad() => SwitchScreen(MenuScreens.Load(uiRoot, this));
        public void ShowTutorial() => SwitchScreen(NewGameScreen.Create(uiRoot, this, tutorial: true));
        public void ShowMultiplayer() => SwitchScreen(MultiplayerScreen.Create(uiRoot, this));
        /// <summary>back : où mène RETOUR (et l'achat d'un peuple), par exemple le salon en ligne ; l'accueil sinon.</summary>
        public void ShowShop(ShopScreen.Tab tab, System.Action back = null) => SwitchScreen(ShopScreen.Create(uiRoot, this, tab, back));

        static readonly Rect HubArea = new(-40, -22, 80, 44);

        void SetupHubBackground()
        {
            // Hub : uniquement la nébuleuse et les étoiles lointaines, caméra en lente dérive.
            background.FitTo(HubArea);
            ApplyHubNebula();
            camCtrl.enabled = false;
            cam.orthographicSize = 15f;
        }

        void ApplyHubNebula() => background.SetNebulaTint(Profile.Equipped(CosmeticCategory.Nebula)?.Primary);

        void Update()
        {
            if (state == null)
            {
                // Hub : lente dérive de la caméra.
                float t = Time.time * 0.02f;
                cam.transform.position = new Vector3(Mathf.Sin(t) * 9f, Mathf.Sin(t * 1.6f) * 4f, -10);
                return;
            }

            if (Loading) return; // le temps de la partie ne démarre qu'une fois l'écran de chargement terminé

            // Simulation en temps réel (pas plus de 0,1 s réelle par image pour éviter les sauts), par pas de MaxStep au plus.
            float speed = state.multiplayer ? GameConfig.OnlineSpeed : Speed; // en ligne : vitesse fixe, la même que le serveur
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f) * speed * TimeScale;
            for (; dt > 0f; dt -= MaxStep) GameRules.Tick(state, Mathf.Min(dt, MaxStep), pendingEvents);

            // Radar : recalculé 5 fois par seconde.
            radarTimer -= Time.unscaledDeltaTime;
            if (radarTimer <= 0)
            {
                radarTimer = 0.2f;
                visibility.Update(pendingEvents);
            }

            // Pass de saison : l'expérience gagnée en jouant (en ligne, le temps ne s'arrête jamais).
            SeasonTracker.Update(state, paused: !state.multiplayer && Speed <= 0f, pendingEvents);

            if (state.replica) DropRepeatedEvents();
            if (pendingEvents.Count > 0)
            {
                hud.ShowEvents(new System.Collections.Generic.List<string>(pendingEvents));
                pendingEvents.Clear();
            }

            autosaveTimer -= Time.unscaledDeltaTime;
            if (autosaveTimer <= 0)
            {
                autosaveTimer = AutosaveInterval;
                SaveSystem.Save(state);
            }
        }

        /// <summary>
        /// Invité d'une partie en ligne : un instantané de l'hôte peut ramener la copie un peu en arrière, et la même
        /// production se terminer deux fois de suite. La même notification n'est pas répétée dans les secondes qui suivent.
        /// </summary>
        void DropRepeatedEvents()
        {
            float now = Time.unscaledTime;
            pendingEvents.RemoveAll(e => recentlyShown.TryGetValue(e, out float at) && now - at < 6f);
            foreach (var e in pendingEvents) recentlyShown[e] = now;
            if (recentlyShown.Count > 200) recentlyShown.Clear();
        }

        readonly System.Collections.Generic.Dictionary<string, float> recentlyShown = new();

        // ---------------- Partie ----------------

        /// <summary>created : appelé dès que la galaxie existe, avant son ouverture (l'hôte d'une partie en ligne l'envoie).</summary>
        public void StartNewGame(GameSetup setup, System.Action<GameState> created = null)
        {
            if (Loading) return;
            loading = StartCoroutine(CreateGame(setup, created));
        }

        /// <summary>En ligne : la partie reçue du serveur s'ouvre derrière l'écran de chargement.</summary>
        public void JoinOnlineGame(GameState s)
        {
            if (Loading) CancelLoading();
            loading = StartCoroutine(OpenReceived(s));
        }

        IEnumerator OpenReceived(GameState s)
        {
            loadingScreen = LoadingScreen.Create(uiRoot, Loc.T("CONNEXION À LA PARTIE"));
            loadingScreen.Report(0.5f, Loc.T("Réception de la galaxie"));
            yield return null;
            yield return OpenGame(s);
            if (s.gameTime < 30) Welcome(s); // une partie reprise n'a plus son vaisseau colon de départ
        }

        /// <summary>Partie en ligne perdue (réseau) : retour au hub avec l'explication.</summary>
        public void OnlineGameLost(string reason)
        {
            ShowHub();
            if (!string.IsNullOrEmpty(reason)) MultiplayerScreen.Notice((RectTransform)currentScreen.transform, reason);
        }

        void Welcome(GameState s) => hud.ShowEvents(new System.Collections.Generic.List<string>
        {
            Loc.F("Bienvenue, Commandant. Votre capitale est {0}.", s.Star(s.Player.capitalStarId).name),
            Loc.T("Un vaisseau colon attend vos ordres en orbite."),
        });

        /// <summary>Nouvelle partie : la galaxie se calcule sur un autre fil, l'écran de chargement reste fluide.</summary>
        IEnumerator CreateGame(GameSetup setup, System.Action<GameState> created)
        {
            loadingScreen = LoadingScreen.Create(uiRoot, Loc.T("CRÉATION DE LA GALAXIE"));
            loadingScreen.Report(0.06f, Loc.T("Formation des étoiles"));
            yield return null;
            yield return null; // l'écran est affiché avant tout travail

            int ready = 0, total = 1;
            var task = Task.Run(() => GalaxyGenerator.Create(setup, (n, count) => { Volatile.Write(ref total, count); Volatile.Write(ref ready, n); }));
            while (!task.IsCompleted)
            {
                int n = Volatile.Read(ref ready);
                // On vise la fin de l'empire en cours : la barre avance sans à-coups entre deux étapes.
                if (n > 0) loadingScreen.Report(0.06f + 0.74f * Mathf.Min(1f, (n + 0.8f) / total), Loc.F("Installation des empires  {0} / {1}", Mathf.Min(n + 1, total), total));
                yield return null;
            }
            if (task.IsFaulted)
            {
                Debug.LogException(task.Exception);
                ShowHub();
                yield break;
            }
            var s = task.Result;
            SaveSystem.Save(s);
            created?.Invoke(s);
            yield return OpenGame(s);
            Welcome(s);
        }

        /// <summary>Fin du chargement : la carte se construit derrière l'écran, puis il s'efface et la partie démarre.</summary>
        IEnumerator OpenGame(GameState s)
        {
            loadingScreen.Report(0.88f, Loc.T("Préparation de la flotte"));
            yield return ShipModels.Preload(ShipModels.MarkerShip);
            yield return ShipModels.Preload(ShipModels.MarkerFighter);
            loadingScreen.Report(0.95f, Loc.T("Ouverture de la carte"));
            yield return null;
            EnterGame(s);
            for (int i = 0; i < 3; i++) yield return null; // premières images de la carte, plus lentes : cachées
            loadingScreen.Report(1f, Loc.T("Prêt"));
            while (!loadingScreen.Full) yield return null;
            loadingScreen.Close();
            loadingScreen = null;
            loading = null;
        }

        public void LoadGame(string path)
        {
            if (Loading) return;
            loading = StartCoroutine(ReadGame(path));
        }

        IEnumerator ReadGame(string path)
        {
            loadingScreen = LoadingScreen.Create(uiRoot, Loc.T("CHARGEMENT DE LA PARTIE"));
            loadingScreen.Report(0.4f, Loc.T("Lecture de la sauvegarde"));
            yield return null;
            yield return null;
            GameState s;
            try { s = SaveSystem.Load(path); }
            catch (System.Exception ex)
            {
                Debug.LogError($"Impossible de charger {path} : {ex.Message}");
                CancelLoading();
                ShowLoad();
                yield break;
            }
            yield return OpenGame(s);
        }

        void EnterGame(GameState s)
        {
            SwitchScreen(null);

            state = s;
            Research.SyncBonuses(s); // technologies et races de cette partie, avant le premier affichage
            Speed = 1f;
            autosaveTimer = AutosaveInterval;
            visibility = new Visibility(s);
            galaxy = new GameObject("Galaxy").AddComponent<GalaxyView>();
            galaxy.Init(s, visibility, cam);
            background.FitTo(galaxy.Bounds);
            background.SetNebulaTint(null);

            camCtrl.Setup(galaxy.Bounds);
            camCtrl.enabled = true;

            hud = GameHUD.Create(uiRoot, this, s, visibility, galaxy, camCtrl);
            hud.FocusCapital();
        }

        /// <summary>Abandonne un chargement en cours (retour au hub, déconnexion, erreur).</summary>
        void CancelLoading()
        {
            if (loading != null) StopCoroutine(loading);
            if (loadingScreen != null) Destroy(loadingScreen.gameObject);
            loading = null;
            loadingScreen = null;
        }

        void ExitGame()
        {
            OnlineGame.End(); // quitter une partie en ligne (ou son salon) : la session aussi
            CancelLoading();
            if (hud != null) Destroy(hud.gameObject);
            if (galaxy != null) Destroy(galaxy.gameObject);
            hud = null;
            galaxy = null;
            state = null;
            visibility = null;
            pendingEvents.Clear();
            camCtrl.enabled = false;
        }

        void OnApplicationPause(bool paused)
        {
            // iOS peut tuer l'app en arrière-plan : on sauvegarde par sécurité.
            if (paused && state != null) SaveSystem.Save(state);
        }
    }
}
