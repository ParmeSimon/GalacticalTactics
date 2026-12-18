using System;
using System.Collections.Generic;
using GalacticTactics.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Habillage de l'interface : visuels générés par Tools/art/generate_ui.py (Assets/Resources/UI)
    /// et polices (Assets/Resources/Fonts).
    /// </summary>
    public static class UISkin
    {
        static readonly Dictionary<string, UnityEngine.Object> cache = new();

        static T Load<T>(string path) where T : UnityEngine.Object
        {
            if (!cache.TryGetValue(path, out var o))
            {
                o = Resources.Load<T>(path);
                if (o == null) Debug.LogWarning("Ressource introuvable : " + path);
                cache[path] = o;
            }
            return (T)o;
        }

        public static Sprite Sprite(string name) => Load<Sprite>("UI/" + name);

        // Les polices du jeu n'ont pas de caractères coréens : en coréen, Noto Sans KR (qui couvre aussi le latin).
        static bool Korean => Loc.Current == Language.Korean;
        public static Font FontKorean => Load<Font>("Fonts/NotoSansKR-Medium");
        public static Font FontKoreanBold => Load<Font>("Fonts/NotoSansKR-Bold");
        public static Font FontBold => (Korean ? FontKoreanBold : Load<Font>("Fonts/Rajdhani-Bold")) ?? UIKit.Font;
        public static Font FontBody => (Korean ? FontKorean : Load<Font>("Fonts/Rajdhani-SemiBold")) ?? UIKit.Font;
        public static Font FontTitle => (Korean ? FontKoreanBold : Load<Font>("Fonts/Cinzel")) ?? UIKit.Font;

        public static readonly Color TextSteel = new(0.84f, 0.89f, 0.95f);
        public static readonly Color TextWarm = new(1f, 0.9f, 0.72f);
        public static readonly Color TextDim = new(0.56f, 0.62f, 0.72f);

        /// <summary>Cadre décoratif (panneau) découpé en 9.</summary>
        public static Image Panel(Transform parent, string name = "Panel")
        {
            var rt = UIKit.NewRect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Sprite("panel");
            img.type = Image.Type.Sliced;
            return img;
        }

        public static Text Text(Transform parent, string text, int size, Color color, Font font = null,
            TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            var t = UIKit.Label(parent, text, size, color, anchor);
            t.font = font ?? FontBody;
            return t;
        }

        /// <summary>
        /// Bouton orné : cadre métallique, ornements latéraux, états survol / appui / désactivé.
        /// </summary>
        public static Button Button(Transform parent, string label, Action onClick, bool primary = false,
            int fontSize = 40, bool wings = true)
        {
            var rt = UIKit.NewRect(parent, "Button");
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Sprite(primary ? "btn_primary" : "btn_normal");
            img.type = Image.Type.Sliced;

            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.SpriteSwap;
            var hover = Sprite(primary ? "btn_primary_hover" : "btn_hover");
            btn.spriteState = new SpriteState
            {
                highlightedSprite = hover,
                pressedSprite = hover,
                selectedSprite = img.sprite,
                disabledSprite = Sprite("btn_disabled"),
            };
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var text = UIKit.Label(rt, label, fontSize, primary ? TextWarm : TextSteel, TextAnchor.MiddleCenter);
            text.font = FontBold;
            text.lineSpacing = 0.9f;
            UIKit.Stretch(text.rectTransform, 30, 6, 30, 6);
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.8f);
            shadow.effectDistance = new Vector2(2, -2);

            var fx = rt.gameObject.AddComponent<OrnateButtonFx>();
            fx.button = btn;
            fx.label = text;
            fx.labelColor = text.color;

            if (wings)
            {
                var wingSprite = Sprite(primary ? "wing_primary" : "wing");
                fx.leftWing = Wing(rt, wingSprite, false);
                fx.rightWing = Wing(rt, wingSprite, true);
            }
            return btn;
        }

        static Image Wing(RectTransform parent, Sprite sprite, bool right)
        {
            var rt = UIKit.NewRect(parent, right ? "WingR" : "WingL");
            rt.anchorMin = new Vector2(right ? 1 : 0, 0);
            rt.anchorMax = new Vector2(right ? 1 : 0, 1);
            rt.pivot = new Vector2(1, 0.5f);
            rt.sizeDelta = new Vector2(48, 0);
            rt.anchoredPosition = new Vector2(right ? 10 : -10, 0);
            if (right) rt.localScale = new Vector3(-1, 1, 1); // miroir
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }
    }

    /// <summary>Petites animations des boutons ornés : ornements qui s'écartent au survol, enfoncement à l'appui.</summary>
    public class OrnateButtonFx : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public Button button;
        public Text label;
        public Color labelColor;
        public Image leftWing, rightWing;

        bool hover, down;
        float hoverT;

        public void OnPointerEnter(PointerEventData e) => hover = true;
        public void OnPointerExit(PointerEventData e) { hover = false; down = false; }
        public void OnPointerDown(PointerEventData e) => down = true;
        public void OnPointerUp(PointerEventData e) => down = false;

        void OnDisable() { hover = down = false; hoverT = 0; }

        void Update()
        {
            bool on = button.interactable;
            hoverT = Mathf.MoveTowards(hoverT, on && (hover || down) ? 1 : 0, Time.unscaledDeltaTime * 6f);

            transform.localScale = Vector3.one * (down && on ? 0.97f : 1f);
            label.color = on ? Color.Lerp(labelColor, Color.white, hoverT * 0.6f) : new Color(0.45f, 0.48f, 0.52f);

            if (leftWing == null) return;
            float a = on ? 0.7f + 0.3f * hoverT : 0.25f;
            float push = 10 + 8 * hoverT;
            leftWing.color = rightWing.color = new Color(1, 1, 1, a);
            leftWing.rectTransform.anchoredPosition = new Vector2(-push, 0);
            rightWing.rectTransform.anchoredPosition = new Vector2(push, 0);
        }
    }
}
