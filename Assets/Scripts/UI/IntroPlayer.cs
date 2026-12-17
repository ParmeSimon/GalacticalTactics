using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Cinématique d'ouverture (StreamingAssets/intro.mp4, rendue dans Blender) jouée en plein écran au lancement,
    /// par-dessus le hub qui se prépare derrière. Dès la première image du jeu, rien d'autre n'est visible :
    /// pendant que la vidéo se charge, on montre sa première image (StreamingAssets/intro.jpg, à refaire si la vidéo change),
    /// donc ni hub ni écran noir. Aucun texte par-dessus. Un toucher la passe.
    /// </summary>
    public class IntroPlayer : MonoBehaviour
    {
        VideoPlayer player;
        RenderTexture texture;
        GameObject overlay;
        RawImage screen;
        Texture2D poster;
        bool done, started;
        float waited;
        const float LoadTimeout = 8f; // vidéo jamais prête : on laisse entrer le joueur

        public static void PlayIfAvailable()
        {
            foreach (var a in System.Environment.GetCommandLineArgs())
                if (a == "-autoshot" || a == "-nointro") return;
            // iPhone : H.264 décodé par le matériel (AVFoundation). Ailleurs (éditeur Windows compris) : VP8,
            // décodé par Unity lui-même — le décodeur H.264 de Windows cale après quelques images.
#if UNITY_IOS && !UNITY_EDITOR
            string path = Path.Combine(Application.streamingAssetsPath, "intro.mp4");
#else
            string path = Path.Combine(Application.streamingAssetsPath, "intro.webm");
#endif
#if !UNITY_ANDROID
            if (!File.Exists(path)) return;
#endif
            new GameObject("Intro").AddComponent<IntroPlayer>().Play(path);
        }

        void Play(string path)
        {
            DontDestroyOnLoad(gameObject);
            ShowPoster(Path.ChangeExtension(path, ".jpg"));
            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.Url;
            player.url = path;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.isLooping = false;
            player.skipOnDrop = true;
            player.waitForFirstFrame = true;
            // Horloge indépendante de Time.timeScale et de l'audio : sans piste son, l'horloge DSP peut ne jamais avancer.
            player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            // La texture cible doit exister avant la préparation (la changer après peut figer le décodeur).
            texture = new RenderTexture(1920, 1080, 0);
            texture.Create();
            player.targetTexture = texture;
            player.prepareCompleted += _ => { if (!done) { started = true; player.Play(); } };
            // La vidéo ne remplace l'image fixe qu'une fois sa première image réellement décodée (sinon : éclair noir).
            player.sendFrameReadyEvents = true;
            player.frameReady += OnFirstFrame;
            player.loopPointReached += _ => Finish();
            player.errorReceived += (_, message) =>
            {
                Debug.LogWarning($"Cinématique d'ouverture illisible : {message}");
                Finish();
            };
            player.Prepare();
        }

        void OnFirstFrame(VideoPlayer p, long frame)
        {
            p.sendFrameReadyEvents = false;
            p.frameReady -= OnFirstFrame;
            if (!done) SetPicture(texture);
        }

        void SetPicture(Texture t)
        {
            screen.texture = t;
            screen.enabled = true;
            screen.GetComponent<AspectRatioFitter>().aspectRatio = (float)t.width / t.height;
        }

        /// <summary>Plein écran au-dessus de toute l'interface, sans bandes noires, avec la première image de la vidéo.</summary>
        void ShowPoster(string posterPath)
        {
            overlay = new GameObject("IntroVideo", typeof(Canvas), typeof(GraphicRaycaster));
            DontDestroyOnLoad(overlay);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;

            var back = Stretch(new GameObject("Fond", typeof(RectTransform), typeof(Image)));
            back.GetComponent<Image>().color = Color.black;
            back.gameObject.AddComponent<Button>().onClick.AddListener(Finish);

            var video = new GameObject("Video", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            video.transform.SetParent(overlay.transform, false);
            screen = video.GetComponent<RawImage>();
            screen.raycastTarget = false;
            screen.enabled = false; // noir si l'image manque
            video.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            if (!File.Exists(posterPath)) return;
            poster = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (poster.LoadImage(File.ReadAllBytes(posterPath), true)) SetPicture(poster);
        }

        // Garde-fou : si le décodeur cale (image figée), on ferme la cinématique au lieu de bloquer le joueur.
        // Les longues images du démarrage (chargement du hub, shaders) ne comptent pas : delta plafonné.
        long lastFrame = -1;
        float stalledFor;
        bool restarted;

        void Update()
        {
            if (done) return;
            if (!started)
            {
                waited += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                if (waited > LoadTimeout)
                {
                    Debug.LogWarning("Cinématique : jamais prête, on passe.");
                    Finish();
                }
                return;
            }
            if (player.frame != lastFrame) { lastFrame = player.frame; stalledFor = 0; return; }
            stalledFor += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (stalledFor > 1.5f && !restarted)
            {
                restarted = true;
                Debug.LogWarning($"Cinématique : bloquée à l'image {lastFrame} (time={player.time:0.00}, isPlaying={player.isPlaying}, " +
                                 $"isPrepared={player.isPrepared}, frames={player.frameCount}, timeScale={Time.timeScale}) : relance.");
                player.Pause();
                player.Play();
            }
            else if (stalledFor > 4f)
            {
                Debug.LogWarning($"Cinématique : toujours figée à l'image {lastFrame} (time={player.time:0.00}) : fermeture.");
                Finish();
            }
        }

        RectTransform Stretch(GameObject go)
        {
            go.transform.SetParent(overlay.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        void Finish()
        {
            if (done) return;
            done = true;
            if (overlay != null) Destroy(overlay);
            if (player != null) player.Stop();
            if (texture != null) texture.Release();
            if (poster != null) Destroy(poster);
            Destroy(gameObject);
        }
    }
}
