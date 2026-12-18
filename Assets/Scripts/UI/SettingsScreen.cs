using System;
using System.Collections;
using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>Fenêtre des paramètres (langue, jeu et son), ouverte depuis le hub ou le menu en partie.</summary>
    public static class SettingsScreen
    {
        static readonly Color TitleColor = new(0.78f, 0.74f, 0.67f);

        public static GameObject Open(Transform parent)
        {
            var overlay = UIKit.Overlay(parent, new Color(0, 0, 0, 0.6f));
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240, 760));
            var v = UIKit.VLayout(panel, UIMetrics.TouchGap);
            v.padding = new RectOffset(60, 60, 30, 30);

            var head = UIKit.Row(panel.transform, 80, 20);
            head.GetComponent<LayoutElement>().flexibleHeight = 0;
            UIKit.Size(UISkin.Text(head, Loc.T("PARAMÈTRES"), 40, TitleColor, UISkin.FontTitle), -1, -1, 1);
            UIKit.Size(UISkin.Text(head, Loc.T("Langue"), UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleRight), -1, 160);
            UIKit.Size(LanguageDropdown(head), -1, 300);

            var cols = UIKit.Row(panel.transform, 4 * UIMetrics.MinTouch + 3 * UIMetrics.TouchGap + 48, 60);
            cols.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.UpperLeft;

            var game = Column(cols, Loc.T("JEU"));
            UIKit.Size(UISkin.Text(game, Loc.T("Simuler les combats"), UIMetrics.TextBody, UISkin.TextWarm, UISkin.FontBold), 36);
            ToggleRow(game, Loc.T("Spatiaux"), GameSettings.SimulateSpaceBattles, x => GameSettings.SimulateSpaceBattles = x);
            ToggleRow(game, Loc.T("Terrestres"), GameSettings.SimulateGroundBattles, x => GameSettings.SimulateGroundBattles = x);
            var help = UISkin.Text(game, Loc.T("Oui : le combat se règle de lui-même, seul le bilan s'affiche.\n"
                + "Non : vous commandez vos vaisseaux, ou vos blindés au sol."), UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.UpperLeft);
            UIKit.Size(help, 70);

            var sound = Column(cols, Loc.T("SON"));
            VolumeRow(sound, Loc.T("Général"), GameSettings.MasterVolume, x => GameSettings.MasterVolume = x);
            VolumeRow(sound, Loc.T("Musique"), GameSettings.MusicVolume, x => GameSettings.MusicVolume = x);
            VolumeRow(sound, Loc.T("Effets"), GameSettings.EffectsVolume, x => GameSettings.EffectsVolume = x);
            ToggleRow(sound, Loc.T("Couper le son"), GameSettings.Muted, x => GameSettings.Muted = x);

            var row = UIKit.Row(panel.transform, UIMetrics.MinTouch);
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            UIKit.Size(UISkin.Button(row, Loc.T("RETOUR"), () =>
            {
                PlayerPrefs.Save();
                UnityEngine.Object.Destroy(overlay.gameObject);
            }, primary: true, fontSize: UIMetrics.TextButton), -1, 320);
            return overlay.gameObject;
        }

        // ---------------- Langue ----------------

        const float OptionHeight = 72f;

        /// <summary>
        /// Liste déroulante des langues, chacune écrite dans sa langue. Police coréenne pour tous les noms : elle a aussi
        /// les lettres latines, et « 한국어 » s'affiche quelle que soit la langue en cours.
        /// </summary>
        static Dropdown LanguageDropdown(Transform parent)
        {
            var go = DefaultControls.CreateDropdown(new DefaultControls.Resources());
            go.transform.SetParent(parent, false);
            var dd = go.GetComponent<Dropdown>();
            dd.alphaFadeSpeed = 0f;
            dd.navigation = new Navigation { mode = Navigation.Mode.None };

            var frame = go.GetComponent<Image>();
            frame.sprite = UISkin.Sprite("btn_normal");
            frame.type = Image.Type.Sliced;
            frame.color = Color.white;
            StyleText(dd.captionText, UISkin.TextSteel);
            dd.captionText.rectTransform.offsetMin = new Vector2(24, 0);
            var arrow = go.transform.Find("Arrow") as RectTransform;
            if (arrow != null)
            {
                // Sans image fournie, la flèche d'Unity est un carré blanc : un ▼ à la place.
                arrow.GetComponent<Image>().enabled = false;
                arrow.sizeDelta = new Vector2(32, 32);
                arrow.anchoredPosition = new Vector2(-26, 0);
                var glyph = UIKit.Label(arrow, "▼", 22, UISkin.TextWarm, TextAnchor.MiddleCenter);
                glyph.font = UISkin.FontKorean;
                UIKit.Stretch(glyph.rectTransform);
            }

            // Liste ouverte : une ligne tactile par langue, sans défilement.
            var template = dd.template;
            var count = Enum.GetValues(typeof(Language)).Length;
            template.sizeDelta = new Vector2(0, count * OptionHeight + 12);
            var bg = template.GetComponent<Image>();
            bg.sprite = ProceduralArt.Rounded;
            bg.type = Image.Type.Sliced;
            bg.color = UIKit.PanelColor;
            var scroll = template.GetComponent<ScrollRect>();
            scroll.content.sizeDelta = new Vector2(0, OptionHeight);
            if (scroll.verticalScrollbar != null) scroll.verticalScrollbar.gameObject.SetActive(false);
            scroll.verticalScrollbar = null;
            var item = (RectTransform)dd.itemText.transform.parent;
            item.sizeDelta = new Vector2(0, OptionHeight);
            var itemBg = item.Find("Item Background")?.GetComponent<Image>();
            if (itemBg != null) itemBg.color = new Color(1, 1, 1, 0.08f);
            // Langue en cours : une fine barre dorée à gauche (la coche d'Unity, sans image, est un carré blanc).
            var check = item.Find("Item Checkmark") as RectTransform;
            if (check != null)
            {
                check.GetComponent<Image>().color = UIKit.Gold;
                check.anchorMin = new Vector2(0, 0.15f);
                check.anchorMax = new Vector2(0, 0.85f);
                check.pivot = new Vector2(0, 0.5f);
                check.sizeDelta = new Vector2(6, 0);
                check.anchoredPosition = new Vector2(8, 0);
            }
            dd.itemText.rectTransform.offsetMin = new Vector2(28, dd.itemText.rectTransform.offsetMin.y);
            StyleText(dd.itemText, UISkin.TextSteel);

            dd.options = Enum.GetValues(typeof(Language)).Cast<Language>()
                .Select(l => new Dropdown.OptionData(Loc.NativeName(l))).ToList();
            dd.SetValueWithoutNotify((int)Loc.Current);
            dd.onValueChanged.AddListener(i => GameApp.Instance.StartCoroutine(ApplyLanguage(dd, (Language)i)));
            return dd;
        }

        static void StyleText(Text t, Color color)
        {
            t.font = UISkin.FontKorean;
            t.fontSize = UIMetrics.TextBody;
            t.color = color;
            t.alignment = TextAnchor.MiddleLeft;
        }

        /// <summary>
        /// La liste se ferme d'abord : changer de langue reconstruit l'écran, et une liste encore ouverte
        /// (rattachée au canvas, pas à la fenêtre) resterait bloquée à l'écran.
        /// </summary>
        static IEnumerator ApplyLanguage(Dropdown dd, Language language)
        {
            var canvas = dd.GetComponentInParent<Canvas>().rootCanvas.transform;
            yield return null;
            yield return null;
            var list = canvas.Find("Dropdown List");
            if (list != null) UnityEngine.Object.Destroy(list.gameObject);
            GameSettings.Language = language;
        }

        static RectTransform Column(RectTransform cols, string title)
        {
            var c = UIKit.NewRect(cols, title);
            UIKit.Size(c, -1, -1, 1);
            UIKit.VLayout(c, UIMetrics.TouchGap);
            UIKit.Size(UISkin.Text(c, title, 30, UIKit.Gold, UISkin.FontBold), 32);
            return c;
        }

        static void ToggleRow(Transform parent, string label, bool value, Action<bool> onChange)
        {
            var row = UIKit.Row(parent, UIMetrics.MinTouch, 20);
            UIKit.Size(UISkin.Text(row, label, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBold), -1, -1, 1);
            Button button = null;
            button = UISkin.Button(row, YesNo(value), () =>
            {
                value = !value;
                UIKit.SetLabel(button, YesNo(value));
                onChange(value);
            }, fontSize: UIMetrics.TextButton, wings: false);
            UIKit.Size(button, -1, 180);
        }

        static string YesNo(bool value) => Loc.T(value ? "OUI" : "NON");

        static void VolumeRow(Transform parent, string label, float value, Action<float> onChange)
        {
            var row = UIKit.Row(parent, UIMetrics.MinTouch, 20);
            UIKit.Size(UISkin.Text(row, label, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBold), -1, 140);
            var slider = NewSlider(row, value);
            UIKit.Size(slider, -1, -1, 1);
            var percent = UISkin.Text(row, Percent(value), UIMetrics.TextBody, UISkin.TextWarm, UISkin.FontBold, TextAnchor.MiddleRight);
            UIKit.Size(percent, -1, 90);
            slider.onValueChanged.AddListener(x =>
            {
                percent.text = Percent(x);
                onChange(x);
            });
        }

        static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)} %";

        /// <summary>Curseur horizontal 0..1 : barre fine, remplissage doré, poignée assez large pour le doigt.</summary>
        static Slider NewSlider(Transform parent, float value)
        {
            const float trackHeight = 12f, handleWidth = 36f, handleHeight = 56f;
            var rt = UIKit.NewRect(parent, "Slider");
            rt.gameObject.AddComponent<Image>().color = Color.clear; // toute la ligne réagit au toucher

            var track = UIKit.Panel(rt, new Color(1, 1, 1, 0.14f), "Track");
            Band(track.rectTransform, trackHeight, 0);
            var fillArea = UIKit.NewRect(rt, "FillArea");
            Band(fillArea, trackHeight, 0);
            var fill = UIKit.Panel(fillArea, UIKit.Gold, "Fill");
            UIKit.Stretch(fill.rectTransform);

            var handleArea = UIKit.NewRect(rt, "HandleArea");
            Band(handleArea, handleHeight, handleWidth * 0.5f);
            var handle = UIKit.Panel(handleArea, UISkin.TextWarm, "Handle");
            handle.rectTransform.sizeDelta = new Vector2(handleWidth, 0);

            var slider = rt.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.SetValueWithoutNotify(value);
            return slider;
        }

        /// <summary>Bande horizontale centrée verticalement, de toute la largeur moins une marge de chaque côté.</summary>
        static void Band(RectTransform rt, float height, float inset)
        {
            rt.anchorMin = new Vector2(0, 0.5f);
            rt.anchorMax = new Vector2(1, 0.5f);
            rt.sizeDelta = new Vector2(-2 * inset, height);
            rt.anchoredPosition = Vector2.zero;
        }
    }
}
