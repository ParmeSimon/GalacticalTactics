using System;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Normes tactiles mobiles, traduites en unités du canvas.
    /// Le canvas fait toujours 810 unités de haut. En paysage, un iPhone fait 375 à 440 pt de haut :
    /// 1 unité vaut donc au moins 0,46 pt (iPhone SE, le cas le plus petit).
    /// </summary>
    public static class UIMetrics
    {
        public const float RefHeight = 810f;
        public const float RefWidth = 1440f;  // 16:9, l'écran le plus étroit (iPhone SE / 8)

        /// <summary>Zone tactile minimale : 44 × 44 pt (Apple HIG), 48 dp (Material). 96 unités ≈ 44 pt.</summary>
        public const float MinTouch = 96f;
        /// <summary>Espace minimal entre deux zones tactiles (≈ 8 pt).</summary>
        public const float TouchGap = 16f;
        /// <summary>Plus petit texte autorisé : 11 pt (minimum lisible Apple). 24 unités ≈ 11 pt.</summary>
        public const int TextMin = 24;
        /// <summary>Texte courant : ≈ 13-15 pt.</summary>
        public const int TextBody = 30;
        public const int TextButton = 34;
    }

    /// <summary>Petits utilitaires pour construire l'interface (uGUI) par code.</summary>
    public static class UIKit
    {
        public static readonly Color PanelColor = new(0.035f, 0.05f, 0.1f, 0.9f);
        public static readonly Color CardColor = new(0.08f, 0.11f, 0.2f, 0.95f);
        public static readonly Color ButtonColor = new(0.16f, 0.24f, 0.45f, 1f);
        public static readonly Color Accent = new(0.4f, 0.58f, 1f);
        public static readonly Color Gold = new(1f, 0.78f, 0.35f);
        public static readonly Color TextColor = new(0.88f, 0.92f, 1f);
        public static readonly Color Dim = new(0.56f, 0.63f, 0.78f);
        public static readonly Color Good = new(0.45f, 0.95f, 0.55f);
        public static readonly Color Bad = new(1f, 0.45f, 0.4f);

        static Font font;
        /// <summary>Police par défaut (celle d'Unity) ; en coréen, celle qui a les caractères coréens.</summary>
        public static Font Font => Loc.Current == Language.Korean && UISkin.FontKorean != null
            ? UISkin.FontKorean
            : font ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        /// <summary>« VERSION 1.0 (2) » : version et numéro de build des Player Settings (voir BuildNumberStamp).</summary>
        public static string VersionText
        {
            get
            {
                var build = Resources.Load<TextAsset>("build_number");
                return Loc.F("VERSION {0}", Application.version) + (build != null ? $" ({build.text.Trim()})" : "");
            }
        }

        public static RectTransform CreateCanvas()
        {
            var go = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(UIMetrics.RefWidth, UIMetrics.RefHeight);
            scaler.matchWidthOrHeight = 1f; // paysage : on cale sur la hauteur

            var safe = NewRect(go.transform, "SafeArea");
            Stretch(safe);
            safe.gameObject.AddComponent<SafeArea>();

            if (EventSystem.current == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            return safe;
        }

        public static RectTransform NewRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Stretch(RectTransform rt, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        /// <summary>Taille fixe, ancrée sur un point de l'écran (0..1).</summary>
        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static Image Panel(Transform parent, Color color, string name = "Panel")
        {
            var rt = NewRect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = ProceduralArt.Rounded;
            img.type = Image.Type.Sliced;
            img.color = color;
            return img;
        }

        /// <summary>
        /// Voile sur tout l'écran, encoche et barre du bas comprises ; ce qu'on met dedans reste dans la zone sûre.
        /// </summary>
        public static Image Overlay(Transform parent, Color color)
        {
            var rt = Stretch(NewRect(parent, "Overlay"));
            var img = rt.gameObject.AddComponent<FullScreenImage>();
            img.raycastPadding = Vector4.one * -FullScreenImage.Bleed; // bloque aussi les touchers sur les bords
            img.color = color;
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color,
            TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = NewRect(parent, "Label");
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = style;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public static Button Button(Transform parent, string label, Action onClick, Color? color = null,
            int fontSize = 34, Color? textColor = null)
        {
            var img = Panel(parent, color ?? ButtonColor, "Button");
            var btn = img.gameObject.AddComponent<Button>();
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.1f, 1.1f, 1.1f);
            cb.pressedColor = new Color(0.7f, 0.7f, 0.7f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.6f);
            btn.colors = cb;
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var t = Label(img.transform, label, fontSize, textColor ?? TextColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            Stretch(t.rectTransform, 12, 4, 12, 4);
            return btn;
        }

        public static void SetLabel(Button b, string text) => b.GetComponentInChildren<Text>().text = text;

        public static VerticalLayoutGroup VLayout(Component c, float spacing, int padding = 0,
            TextAnchor align = TextAnchor.UpperLeft)
        {
            var g = c.gameObject.AddComponent<VerticalLayoutGroup>();
            g.spacing = spacing;
            g.padding = new RectOffset(padding, padding, padding, padding);
            g.childAlignment = align;
            g.childControlWidth = g.childControlHeight = true;
            g.childForceExpandWidth = true;
            g.childForceExpandHeight = false;
            return g;
        }

        public static HorizontalLayoutGroup HLayout(Component c, float spacing, int padding = 0,
            TextAnchor align = TextAnchor.MiddleLeft)
        {
            var g = c.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.spacing = spacing;
            g.padding = new RectOffset(padding, padding, padding, padding);
            g.childAlignment = align;
            g.childControlWidth = g.childControlHeight = true;
            g.childForceExpandWidth = false;
            g.childForceExpandHeight = true;
            return g;
        }

        public static RectTransform Row(Transform parent, float height, float spacing = 14)
        {
            var rt = NewRect(parent, "Row");
            HLayout(rt, spacing);
            Size(rt, height: height);
            return rt;
        }

        public static LayoutElement Size(Component c, float height = -1, float width = -1, float flexWidth = -1)
        {
            var le = c.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            if (height >= 0) { le.preferredHeight = height; le.minHeight = height; }
            if (width >= 0) { le.preferredWidth = width; le.minWidth = width; }
            if (flexWidth >= 0)
            {
                le.flexibleWidth = flexWidth;
                // Sans ça, un texte long réclamerait toute sa largeur sur une ligne.
                if (width < 0) le.preferredWidth = 0;
            }
            return le;
        }

        public static RectTransform Spacer(Transform parent, float height = -1, float flexWidth = -1)
        {
            var rt = NewRect(parent, "Spacer");
            Size(rt, height, -1, flexWidth);
            return rt;
        }

        /// <summary>Zone défilante verticale. Renvoie le conteneur où ajouter les éléments.</summary>
        public static RectTransform ScrollArea(RectTransform parent, float spacing)
        {
            var viewport = Stretch(NewRect(parent, "Viewport"));
            viewport.gameObject.AddComponent<RectMask2D>();
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = Color.clear; // pour recevoir le glisser

            var content = NewRect(viewport, "Content");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            VLayout(content, spacing);
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = parent.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            return content;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var child = t.GetChild(i).gameObject;
                child.SetActive(false); // ignoré tout de suite par les layouts
                UnityEngine.Object.Destroy(child);
            }
        }
    }

    /// <summary>Garde l'interface hors de l'encoche et de la barre d'accueil de l'iPhone.</summary>
    public class SafeArea : MonoBehaviour
    {
        Rect last;
        Vector2Int lastScreen;

        void Update()
        {
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (Screen.safeArea == last && screen == lastScreen) return;
            last = Screen.safeArea;
            lastScreen = screen;
            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(last.xMin / screen.x, last.yMin / screen.y);
            rt.anchorMax = new Vector2(last.xMax / screen.x, last.yMax / screen.y);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }

    /// <summary>
    /// Image dont les bords se prolongent au-delà de son cadre : couvre l'écran entier même à l'intérieur de la zone sûre.
    /// Le dessin (un dégradé par exemple) garde sa place, seule la couleur de ses bords est étirée.
    /// </summary>
    public class FullScreenImage : Image
    {
        public const float Bleed = 400f; // plus que l'encoche, en unités d'interface

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            var uv = overrideSprite != null ? UnityEngine.Sprites.DataUtility.GetOuterUV(overrideSprite) : new Vector4(0, 0, 1, 1);
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                {
                    var at = new Vector3(x < 2 ? r.xMin : r.xMax, y < 2 ? r.yMin : r.yMax);
                    if (x == 0) at.x -= Bleed; else if (x == 3) at.x += Bleed;
                    if (y == 0) at.y -= Bleed; else if (y == 3) at.y += Bleed;
                    vh.AddVert(at, color, new Vector2(x < 2 ? uv.x : uv.z, y < 2 ? uv.y : uv.w));
                }
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                {
                    int i = y * 4 + x;
                    vh.AddTriangle(i, i + 4, i + 5);
                    vh.AddTriangle(i + 5, i + 1, i);
                }
        }
    }
}
