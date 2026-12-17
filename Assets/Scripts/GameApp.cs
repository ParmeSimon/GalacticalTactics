using GalacticTactics.Auth;
using GalacticTactics.Core;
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

        /// <summary>Vitesse de la simulation : 0 = pause, 1, 2 ou 4.</summary>
        public float Speed { get; set; } = 1f;

        readonly System.Collections.Generic.List<string> pendingEvents = new();
        float radarTimer;
        float autosaveTimer;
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

        public void ShowNewGame() => SwitchScreen(NewGameScreen.Create(uiRoot, this));
        public void ShowLoad() => SwitchScreen(MenuScreens.Load(uiRoot, this));
        public void ShowTutorial() => SwitchScreen(MenuScreens.Tutorial(uiRoot, this));
        public void ShowShop(ShopScreen.Tab tab) => SwitchScreen(ShopScreen.Create(uiRoot, this, tab));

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

            // Simulation en temps réel (pas plus de 0,1 s par image pour éviter les sauts).
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f) * Speed;
            GameRules.Tick(state, dt, pendingEvents);

            // Radar : recalculé 5 fois par seconde.
            radarTimer -= Time.unscaledDeltaTime;
            if (radarTimer <= 0)
            {
                radarTimer = 0.2f;
                visibility.Update(pendingEvents);
            }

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

        // ---------------- Partie ----------------

        public void StartNewGame(GameSetup setup)
        {
            var s = GalaxyGenerator.Create(setup);
            var capital = s.Star(s.Player.capitalStarId);
            SaveSystem.Save(s);
            EnterGame(s);
            hud.ShowEvents(new System.Collections.Generic.List<string>
            {
                $"Bienvenue, Commandant. Votre capitale est {capital.name}.",
                "Un vaisseau colon attend vos ordres en orbite.",
            });
        }

        public void LoadGame(string path)
        {
            GameState s;
            try { s = SaveSystem.Load(path); }
            catch (System.Exception ex)
            {
                Debug.LogError($"Impossible de charger {path} : {ex.Message}");
                ShowLoad();
                return;
            }
            EnterGame(s);
        }

        void EnterGame(GameState s)
        {
            SwitchScreen(null);

            state = s;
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

        void ExitGame()
        {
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
