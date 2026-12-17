using System;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>Fenêtre des paramètres (jeu et son), ouverte depuis le hub ou le menu en partie.</summary>
    public static class SettingsScreen
    {
        static readonly Color TitleColor = new(0.78f, 0.74f, 0.67f);

        public static GameObject Open(Transform parent)
        {
            var overlay = UIKit.Overlay(parent, new Color(0, 0, 0, 0.6f));
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240, 730));
            var v = UIKit.VLayout(panel, UIMetrics.TouchGap);
            v.padding = new RectOffset(60, 60, 30, 30);
            UIKit.Size(UISkin.Text(panel.transform, "PARAMÈTRES", 40, TitleColor, UISkin.FontTitle, TextAnchor.MiddleCenter), 54);

            var cols = UIKit.Row(panel.transform, 4 * UIMetrics.MinTouch + 3 * UIMetrics.TouchGap + 48, 60);
            cols.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.UpperLeft;

            var game = Column(cols, "JEU");
            UIKit.Size(UISkin.Text(game, "Simuler les combats", UIMetrics.TextBody, UISkin.TextWarm, UISkin.FontBold), 36);
            ToggleRow(game, "Spatiaux", GameSettings.SimulateSpaceBattles, x => GameSettings.SimulateSpaceBattles = x);
            ToggleRow(game, "Terrestres", GameSettings.SimulateGroundBattles, x => GameSettings.SimulateGroundBattles = x);
            var help = UISkin.Text(game, "Oui : le combat se règle de lui-même, seul le bilan s'affiche.\n"
                + "Non : vous commandez vos vaisseaux, ou vos blindés au sol.", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.UpperLeft);
            UIKit.Size(help, 70);

            var sound = Column(cols, "SON");
            VolumeRow(sound, "Général", GameSettings.MasterVolume, x => GameSettings.MasterVolume = x);
            VolumeRow(sound, "Musique", GameSettings.MusicVolume, x => GameSettings.MusicVolume = x);
            VolumeRow(sound, "Effets", GameSettings.EffectsVolume, x => GameSettings.EffectsVolume = x);
            ToggleRow(sound, "Couper le son", GameSettings.Muted, x => GameSettings.Muted = x);

            var row = UIKit.Row(panel.transform, UIMetrics.MinTouch);
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            UIKit.Size(UISkin.Button(row, "RETOUR", () =>
            {
                PlayerPrefs.Save();
                UnityEngine.Object.Destroy(overlay.gameObject);
            }, primary: true, fontSize: UIMetrics.TextButton), -1, 320);
            return overlay.gameObject;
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

        static string YesNo(bool value) => value ? "OUI" : "NON";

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
