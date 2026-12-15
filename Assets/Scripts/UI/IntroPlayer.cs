using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Cinématique d'ouverture (StreamingAssets/intro.mp4, rendue dans Blender) jouée en plein écran au lancement,
    /// par-dessus le jeu qui se prépare derrière. Un toucher la passe.
    /// </summary>
    public class IntroPlayer : MonoBehaviour
    {
        VideoPlayer player;
        Camera cam;
        GameObject overlay;
        bool done;

        public static void PlayIfAvailable()
        {
            foreach (var a in System.Environment.GetCommandLineArgs())
                if (a == "-autoshot" || a == "-nointro") return;
            string path = Path.Combine(Application.streamingAssetsPath, "intro.mp4");
#if !UNITY_ANDROID
            if (!File.Exists(path)) return;
#endif
            new GameObject("Intro").AddComponent<IntroPlayer>().Play(path);
        }

        void Play(string path)
        {
            DontDestroyOnLoad(gameObject);
            cam = gameObject.AddComponent<Camera>();
            cam.depth = 100;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 0;

            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.Url;
            player.url = path;
            player.renderMode = VideoRenderMode.CameraNearPlane;
            player.targetCamera = cam;
            player.aspectRatio = VideoAspectRatio.FitOutside;   // plein écran, sans bandes noires
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.isLooping = false;
            player.loopPointReached += _ => Finish();
            player.errorReceived += (_, _) => Finish();
            player.Play();

            // Couche d'interface au-dessus de tout : un toucher passe la cinématique.
            overlay = new GameObject("IntroSkip", typeof(Canvas), typeof(GraphicRaycaster));
            DontDestroyOnLoad(overlay);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var catcher = new GameObject("Toucher", typeof(RectTransform), typeof(Image), typeof(Button));
            catcher.transform.SetParent(overlay.transform, false);
            var rt = (RectTransform)catcher.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            catcher.GetComponent<Image>().color = new Color(0, 0, 0, 0.001f);
            catcher.GetComponent<Button>().onClick.AddListener(Finish);

            var hint = new GameObject("Passer", typeof(RectTransform), typeof(Text));
            hint.transform.SetParent(overlay.transform, false);
            var ht = (RectTransform)hint.transform;
            ht.anchorMin = ht.anchorMax = ht.pivot = new Vector2(1, 0);
            ht.anchoredPosition = new Vector2(-30, 24);
            ht.sizeDelta = new Vector2(500, 50);
            var text = hint.GetComponent<Text>();
            text.text = "Touchez pour passer";
            text.font = UISkin.FontBody;
            text.fontSize = 26;
            text.alignment = TextAnchor.LowerRight;
            text.color = new Color(1, 1, 1, 0.55f);
            text.raycastTarget = false;
        }

        void Finish()
        {
            if (done) return;
            done = true;
            if (overlay != null) Destroy(overlay);
            Destroy(gameObject);
        }
    }
}
