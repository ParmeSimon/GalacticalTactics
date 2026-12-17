using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Cinématique d'ouverture (StreamingAssets/intro.mp4, rendue dans Blender) jouée en plein écran au lancement,
    /// par-dessus le hub qui se prépare derrière. Tant qu'elle se charge, le hub (et sa planète) reste visible :
    /// jamais d'écran noir. Un toucher la passe.
    /// </summary>
    public class IntroPlayer : MonoBehaviour
    {
        VideoPlayer player;
        RenderTexture texture;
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
            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.Url;
            player.url = path;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.isLooping = false;
            player.skipOnDrop = true;
            player.prepareCompleted += _ => Show();
            player.loopPointReached += _ => Finish();
            player.errorReceived += (_, message) =>
            {
                Debug.LogWarning($"Cinématique d'ouverture illisible : {message}");
                Finish();
            };
            player.Prepare();
        }

        /// <summary>Vidéo prête : plein écran au-dessus de toute l'interface, sans bandes noires.</summary>
        void Show()
        {
            if (done) return;
            texture = new RenderTexture((int)player.width, (int)player.height, 0);
            player.targetTexture = texture;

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
            var raw = video.GetComponent<RawImage>();
            raw.texture = texture;
            raw.raycastTarget = false;
            var fitter = video.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = (float)player.width / player.height;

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

            player.Play();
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
            Destroy(gameObject);
        }
    }
}
