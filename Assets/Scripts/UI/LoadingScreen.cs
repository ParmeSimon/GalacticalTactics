using GalacticTactics.Core;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Écran de chargement d'une partie : flotte au-dessus d'une planète (Tools/art/loading_background.py),
    /// titre, barre dorée, étape en cours et pourcentage. Couvre tout l'écran, encoche comprise, et bloque les touchers.
    /// GameApp annonce l'avancement réel avec Report ; la barre le rejoint en douceur.
    /// </summary>
    public class LoadingScreen : MonoBehaviour
    {
        const float BarWidth = 860f, BarHeight = 64f;
        // L'intérieur du remplissage commence à 14 px du bord de son image (lueur autour) ; il ne descend pas sous ses bordures.
        const float FillMin = 60f;
        const float FadeTime = 0.6f;

        CanvasGroup group;
        RectTransform picture, fill;
        Text step, percent;
        Image shine;
        float target, shown, age;
        int shownPercent = -1;
        bool closing;
        static Sprite shade;
        static readonly System.Collections.Generic.Dictionary<string, Sprite> bordered = new();

        /// <summary>La barre est arrivée au bout.</summary>
        public bool Full => shown >= 0.999f;

        public static LoadingScreen Create(RectTransform uiRoot, string title)
        {
            // Sur le canevas entier (pas la zone sûre), au-dessus de tout le reste.
            var rt = UIKit.Stretch(UIKit.NewRect(uiRoot.root, "LoadingScreen"));
            rt.SetAsLastSibling();
            var screen = rt.gameObject.AddComponent<LoadingScreen>();
            screen.Build(rt, title);
            return screen;
        }

        void Build(RectTransform root, string title)
        {
            group = root.gameObject.AddComponent<CanvasGroup>();
            UIKit.Overlay(root, Color.black);

            var img = UIKit.NewRect(root, "Fond").gameObject.AddComponent<Image>();
            img.sprite = UISkin.Sprite("chargement_fond");
            img.color = img.sprite != null ? Color.white : Color.clear;
            img.raycastTarget = false;
            picture = img.rectTransform;
            var fit = img.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; // remplit l'écran, quitte à déborder
            fit.aspectRatio = img.sprite != null ? img.sprite.rect.width / img.sprite.rect.height : 2f;

            // Bas assombri : texte et barre lisibles sur la planète.
            var dark = UIKit.NewRect(root, "Ombre").gameObject.AddComponent<Image>();
            dark.sprite = Shade();
            dark.color = new Color(0.01f, 0.015f, 0.035f, 0.94f);
            dark.raycastTarget = false;
            dark.rectTransform.anchorMin = Vector2.zero;
            dark.rectTransform.anchorMax = new Vector2(1f, 0.52f);
            dark.rectTransform.offsetMin = dark.rectTransform.offsetMax = Vector2.zero;

            var bottom = new Vector2(0.5f, 0f);
            UIKit.Place(UISkin.Text(root, title, 46, UISkin.TextWarm, UISkin.FontTitle, TextAnchor.MiddleCenter).rectTransform,
                bottom, new Vector2(0, 188), new Vector2(1200, 60));

            var frame = Sliced(root, "chargement_barre");
            UIKit.Place(frame.rectTransform, bottom, new Vector2(0, 112), new Vector2(BarWidth, BarHeight));
            var full = Sliced(frame.transform, "chargement_barre_plein");
            fill = full.rectTransform;
            UIKit.Place(fill, new Vector2(0, 0.5f), Vector2.zero, new Vector2(FillMin, BarHeight));

            // Reflet qui court sur la partie remplie : le jeu travaille, même entre deux étapes.
            var window = UIKit.Stretch(UIKit.NewRect(fill, "Fenetre"), 15, 15, 15, 15);
            window.gameObject.AddComponent<RectMask2D>();
            shine = UIKit.NewRect(window, "Reflet").gameObject.AddComponent<Image>();
            shine.sprite = View.ProceduralArt.Glow;
            shine.color = new Color(1f, 1f, 0.9f, 0.75f);
            shine.raycastTarget = false;
            UIKit.Place(shine.rectTransform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(170, 90));

            step = UISkin.Text(root, "", 28, UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleLeft);
            UIKit.Place(step.rectTransform, bottom, new Vector2(0, 66), new Vector2(BarWidth - 24, 40));
            percent = UISkin.Text(root, "", 30, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleRight);
            UIKit.Place(percent.rectTransform, bottom, new Vector2(0, 66), new Vector2(BarWidth - 24, 40));
            Draw();
        }

        static Image Sliced(Transform parent, string sprite)
        {
            var img = UIKit.NewRect(parent, sprite).gameObject.AddComponent<Image>();
            img.sprite = Bordered(sprite);
            img.type = Image.Type.Sliced;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>
        /// Image de la barre avec ses bordures de découpe (28 x 24 px, voir Tools/art/generate_loading.py) fixées ici :
        /// sans elles, les pointes s'étirent avec la barre. Ne dépend donc pas des réglages d'import.
        /// </summary>
        static Sprite Bordered(string name)
        {
            if (bordered.TryGetValue(name, out var done) && done != null) return done;
            var src = UISkin.Sprite(name);
            if (src == null) return null;
            return bordered[name] = Sprite.Create(src.texture, src.rect, new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(28, 24, 28, 24));
        }

        /// <summary>Dégradé vertical : opaque en bas, transparent en haut.</summary>
        static Sprite Shade()
        {
            if (shade != null) return shade;
            const int n = 64;
            var tex = new Texture2D(1, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++) tex.SetPixel(0, y, new Color(1, 1, 1, Mathf.SmoothStep(1f, 0f, y / (n - 1f))));
            tex.Apply();
            return shade = Sprite.Create(tex, new Rect(0, 0, 1, n), new Vector2(0.5f, 0.5f));
        }

        /// <summary>Avancement réel (0 à 1) et étape en cours. La barre ne recule jamais.</summary>
        public void Report(float progress, string label)
        {
            target = Mathf.Max(target, Mathf.Clamp01(progress));
            if (step.text != label) step.text = label;
        }

        /// <summary>S'efface en fondu puis se détruit ; les touchers passent tout de suite à la partie.</summary>
        public void Close()
        {
            closing = true;
            group.blocksRaycasts = false;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); // pas de saut après une image longue
            age += dt;
            // Vite s'il y a du retard à rattraper, lentement en approchant de l'étape.
            shown = Mathf.MoveTowards(shown, target, dt * Mathf.Max(target >= 1f ? 0.5f : 0.03f, (target - shown) * 1.6f));
            Draw();
            if (!closing) return;
            group.alpha -= dt / FadeTime;
            if (group.alpha <= 0f) Destroy(gameObject);
        }

        void Draw()
        {
            float width = Mathf.Lerp(FillMin, BarWidth, shown);
            fill.sizeDelta = new Vector2(width, BarHeight);
            shine.rectTransform.anchoredPosition = new Vector2(Mathf.Repeat(age * 420f, BarWidth + 500f) - 200f, 0);
            picture.localScale = Vector3.one * (1.02f + 0.05f * (1f - Mathf.Exp(-age * 0.08f))); // lente avancée de la caméra
            int p = Mathf.RoundToInt(shown * 100f);
            if (p == shownPercent) return;
            shownPercent = p;
            percent.text = Loc.F("{0} %", p);
        }
    }
}
