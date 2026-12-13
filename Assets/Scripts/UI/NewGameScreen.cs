using System;
using System.Collections.Generic;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Écran « Nouvelle partie » (format mobile paysage).
    /// À gauche : les 3 peuples jouables en grandes tuiles, puis la fiche du peuple choisi.
    /// À droite : la difficulté (grille 2 × 2), sa description, et le bouton de lancement.
    /// Toutes les zones tactiles font au moins 96 unités (≈ 44 pt), voir UIMetrics.
    /// </summary>
    public class NewGameScreen : MonoBehaviour
    {
        static readonly Color StoneText = new(0.78f, 0.74f, 0.67f);

        GameApp app;
        readonly GameSetup setup = new();

        readonly List<(RaceDef race, Button button, Image frame, Text name)> raceItems = new();
        readonly List<(DifficultyDef def, Button button, Image frame, Text name)> diffItems = new();
        RectTransform detail;
        Text diffTagline;
        RectTransform diffEffects;

        public static GameObject Create(RectTransform root, GameApp app)
        {
            var rt = UIKit.Stretch(UIKit.NewRect(root, "NewGame"));
            var screen = rt.gameObject.AddComponent<NewGameScreen>();
            screen.app = app;
            screen.Build(rt);
            screen.Refresh();
            return rt.gameObject;
        }

        // ------------------------------------------------------------ construction

        void Build(RectTransform root)
        {
            var dim = UIKit.Overlay(root, new Color(0, 0, 0, 0.35f));
            dim.raycastTarget = false;

            var header = Img(root, UISkin.Sprite("header_new_game"));
            UIKit.Place(header.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(560, 64));
            var div = Img(root, UISkin.Sprite("divider"));
            UIKit.Place(div.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -80), new Vector2(500, 24));

            var back = UISkin.Button(root, "RETOUR", app.ShowHub, fontSize: UIMetrics.TextButton);
            UIKit.Place((RectTransform)back.transform, new Vector2(0, 1), new Vector2(76, -8), new Vector2(210, UIMetrics.MinTouch));

            // Bloc de 1400 × 676, centré en bas (l'écran le plus étroit fait 1440 de large).
            var block = UIKit.NewRect(root, "Columns");
            UIKit.Place(block, new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(1400, 676));

            BuildRaces(Column(block, 0, 880, 676));
            BuildDifficulty(Column(block, 910, 490, 676));
        }

        static RectTransform Column(RectTransform parent, float x, float w, float h)
        {
            var rt = UIKit.NewRect(parent, "Column");
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, 0);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        static Image Img(Transform parent, Sprite sprite, string name = "Image")
        {
            var img = UIKit.NewRect(parent, name).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        static void SectionTitle(Transform parent, string text)
        {
            UIKit.Size(UISkin.Text(parent, text, 30, StoneText, UISkin.FontTitle, TextAnchor.MiddleCenter), 38);
            UIKit.Size(Img(parent, UISkin.Sprite("divider")), 20);
        }

        /// <summary>Cadre cliquable sans texte, pour y placer un contenu sur mesure.</summary>
        static (Button, Image) FrameButton(Transform parent, Action onClick)
        {
            var rt = UIKit.NewRect(parent, "Item");
            var img = rt.gameObject.AddComponent<Image>();
            img.type = Image.Type.Sliced;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.SpriteSwap;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick());
            return (btn, img);
        }

        static void SetFrame(Button b, Image img, bool selected)
        {
            img.sprite = UISkin.Sprite(selected ? "btn_primary" : "btn_normal");
            var hover = UISkin.Sprite(selected ? "btn_primary_hover" : "btn_hover");
            b.spriteState = new SpriteState { highlightedSprite = hover, pressedSprite = hover, selectedSprite = img.sprite };
        }

        static void Bullet(Transform parent, string text, int size, Color color)
        {
            var row = UIKit.Row(parent, size + 8, 12);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandHeight = false;
            UIKit.Size(Img(row, UISkin.Sprite("pip_on")), 20, 20);
            var t = UISkin.Text(row, text, size, color, UISkin.FontBody);
            UIKit.Size(t, -1, -1, 1);
        }

        // ------------------------------------------------------------ peuples

        void BuildRaces(RectTransform col)
        {
            var panel = UISkin.Panel(col, "RacePanel");
            UIKit.Stretch(panel.rectTransform);
            var v = UIKit.VLayout(panel, 14);
            v.padding = new RectOffset(34, 34, 30, 30);

            // Tuiles : emblème au-dessus du nom (124 de haut ≈ 57 pt).
            var tiles = UIKit.Row(panel.transform, 124, UIMetrics.TouchGap);
            tiles.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            foreach (var race in RaceCatalog.All)
            {
                if (!race.Playable) continue; // les autres peuples ne sont joués que par l'IA
                var r = race;
                var (btn, frame) = FrameButton(tiles, () => { setup.playerRaceId = r.Id; Refresh(); });
                UIKit.Size(btn, -1, -1, 1);
                var tv = UIKit.VLayout(btn, 2, 0, TextAnchor.MiddleCenter);
                tv.padding = new RectOffset(12, 12, 12, 10);
                tv.childForceExpandWidth = true;
                UIKit.Size(Img(btn.transform, UISkin.Sprite("emblem_" + r.Id)), 64);
                var name = UISkin.Text(btn.transform, r.Name.ToUpperInvariant(), 30, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter);
                UIKit.Size(name, 34);
                raceItems.Add((r, btn, frame, name));
            }

            UIKit.Spacer(panel.transform, 4);
            detail = UIKit.NewRect(panel.transform, "Detail");
            UIKit.Size(detail, 470);
        }

        void BuildDetail(RaceDef r)
        {
            UIKit.Clear(detail);
            var row = UIKit.NewRect(detail, "Row");
            UIKit.Stretch(row);
            var h = UIKit.HLayout(row, 30, 0, TextAnchor.UpperLeft);
            h.childForceExpandHeight = true;

            // Grand emblème avec halo.
            var holder = UIKit.NewRect(row, "EmblemHolder");
            UIKit.Size(holder, -1, 230);
            var halo = Img(holder, ProceduralArt.Glow, "Halo");
            halo.preserveAspect = false;
            halo.color = new Color(r.Color.r, r.Color.g, r.Color.b, 0.35f);
            UIKit.Place(halo.rectTransform, new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(420, 420));
            var emblem = Img(holder, UISkin.Sprite("emblem_" + r.Id), "Emblem");
            UIKit.Place(emblem.rectTransform, new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(220, 220));

            // Textes.
            var texts = UIKit.NewRect(row, "Texts");
            UIKit.Size(texts, -1, -1, 1);
            UIKit.VLayout(texts, 6);
            var nameColor = Color.Lerp(r.Color, Color.white, 0.35f);
            UIKit.Size(UISkin.Text(texts, r.Name.ToUpperInvariant(), 54, nameColor, UISkin.FontTitle), 62);
            UIKit.Size(UISkin.Text(texts, r.Tagline.ToUpperInvariant(), 26, UISkin.TextDim, UISkin.FontBold), 32);
            var d = Img(texts, UISkin.Sprite("divider"));
            d.preserveAspect = false;
            UIKit.Size(d, 18);
            var lore = UISkin.Text(texts, r.Lore, 28, UISkin.TextSteel, UISkin.FontBody, TextAnchor.UpperLeft);
            lore.lineSpacing = 1.05f;
            UIKit.Spacer(texts, 6);
            UIKit.Size(UISkin.Text(texts, "TRAITS", 26, StoneText, UISkin.FontTitle), 34);
            foreach (var trait in r.Traits) Bullet(texts, trait, 28, UISkin.TextSteel);
        }

        // ------------------------------------------------------------ difficulté

        void BuildDifficulty(RectTransform col)
        {
            var holder = UIKit.NewRect(col, "DiffHolder");
            holder.anchorMin = new Vector2(0, 1);
            holder.anchorMax = new Vector2(1, 1);
            holder.pivot = new Vector2(0.5f, 1);
            holder.sizeDelta = new Vector2(0, 544);
            var panel = UISkin.Panel(holder, "DiffPanel");
            UIKit.Stretch(panel.rectTransform);
            var v = UIKit.VLayout(panel, 10);
            v.padding = new RectOffset(32, 32, 30, 26);

            SectionTitle(panel.transform, "DIFFICULTÉ");

            // Grille 2 × 2 : chaque case fait 205 × 100 (≈ 95 × 46 pt).
            var gridRt = UIKit.NewRect(panel.transform, "Grid");
            UIKit.Size(gridRt, 2 * 100 + UIMetrics.TouchGap);
            var grid = gridRt.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(205, 100);
            grid.spacing = new Vector2(UIMetrics.TouchGap, UIMetrics.TouchGap);
            grid.childAlignment = TextAnchor.MiddleCenter;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;

            foreach (var def in DifficultyCatalog.All)
            {
                var d = def;
                var (btn, frame) = FrameButton(gridRt, () => { setup.difficulty = d.Level; Refresh(); });
                var bv = UIKit.VLayout(btn, 4, 0, TextAnchor.MiddleCenter);
                bv.padding = new RectOffset(10, 10, 14, 14);
                var name = UISkin.Text(btn.transform, d.Name.ToUpperInvariant(), 30, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter);
                UIKit.Size(name, 34);
                var pips = UIKit.Row(btn.transform, 20, 6);
                var ph = pips.GetComponent<HorizontalLayoutGroup>();
                ph.childAlignment = TextAnchor.MiddleCenter;
                ph.childControlWidth = false;
                for (int i = 0; i < 4; i++)
                {
                    var pip = Img(pips, UISkin.Sprite(i <= (int)d.Level ? "pip_on" : "pip_off"));
                    pip.rectTransform.sizeDelta = new Vector2(20, 20);
                }
                diffItems.Add((d, btn, frame, name));
            }

            UIKit.Spacer(panel.transform, 6);
            diffTagline = UISkin.Text(panel.transform, "", 30, UISkin.TextWarm, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Size(diffTagline, 36);
            diffEffects = UIKit.NewRect(panel.transform, "Effects");
            UIKit.VLayout(diffEffects, 2);

            var launch = UISkin.Button(col, "LANCER LA PARTIE", Launch, primary: true, fontSize: 38);
            var lrt = (RectTransform)launch.transform;
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0.5f, 0);
            lrt.anchoredPosition = new Vector2(0, 4);
            lrt.sizeDelta = new Vector2(360, 108);
        }

        // ------------------------------------------------------------ état

        void Refresh()
        {
            foreach (var (race, button, frame, name) in raceItems)
            {
                bool sel = race.Id == setup.playerRaceId;
                SetFrame(button, frame, sel);
                name.color = sel ? Color.Lerp(race.Color, Color.white, 0.4f) : UISkin.TextSteel;
            }

            foreach (var (def, button, frame, name) in diffItems)
            {
                bool sel = def.Level == setup.difficulty;
                SetFrame(button, frame, sel);
                name.color = sel ? UISkin.TextWarm : UISkin.TextSteel;
            }

            var diff = DifficultyCatalog.Get(setup.difficulty);
            diffTagline.text = diff.Tagline;
            UIKit.Clear(diffEffects);
            foreach (var e in diff.Effects) Bullet(diffEffects, e, 26, UISkin.TextSteel);

            BuildDetail(RaceCatalog.Get(setup.playerRaceId));
        }

        /// <summary>Utilisé par l'outil de captures automatiques.</summary>
        public void DebugSelect(string raceId, Difficulty difficulty)
        {
            if (RaceCatalog.Get(raceId).Playable) setup.playerRaceId = raceId;
            setup.difficulty = difficulty;
            Refresh();
        }

        void Launch()
        {
            setup.seed = Environment.TickCount;
            app.StartNewGame(setup);
        }
    }
}
