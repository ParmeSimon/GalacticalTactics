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
    /// À droite : la difficulté (grille 2 × 2), sa description, et le bouton SUIVANT qui ouvre le choix de la taille
    /// de la galaxie (durée indicative de chaque taille) avant le lancement.
    /// En mode tutoriel, la colonne de droite explique la spécialité du peuple choisi et lance la partie guidée.
    /// Toutes les zones tactiles font au moins 96 unités (≈ 44 pt), voir UIMetrics.
    /// </summary>
    public class NewGameScreen : MonoBehaviour
    {
        static readonly Color StoneText = new(0.78f, 0.74f, 0.67f);

        GameApp app;
        bool tutorial;
        readonly GameSetup setup = new() { mapSize = MapSize.Moyenne };

        readonly List<(RaceDef race, Button button, Image frame, Text name)> raceItems = new();
        readonly List<Button> launchButtons = new();
        static Material grayscale;
        /// <summary>Peuple affiché dans la fiche : il peut être verrouillé (setup.playerRaceId, lui, est toujours jouable).</summary>
        string viewedRaceId;
        readonly List<(DifficultyDef def, Button button, Image frame, Text name)> diffItems = new();
        readonly List<(MapSizeDef def, Button button, Image frame, Text name)> sizeItems = new();
        RectTransform detail;
        Text diffTagline;
        RectTransform diffEffects;
        Text specialty;
        GameObject sizeModal;

        public static GameObject Create(RectTransform root, GameApp app, bool tutorial = false)
        {
            var rt = UIKit.Stretch(UIKit.NewRect(root, tutorial ? "Tutorial" : "NewGame"));
            var screen = rt.gameObject.AddComponent<NewGameScreen>();
            screen.app = app;
            screen.tutorial = tutorial;
            screen.viewedRaceId = screen.setup.playerRaceId;
            screen.Build(rt);
            screen.Refresh();
            return rt.gameObject;
        }

        // ------------------------------------------------------------ construction

        void Build(RectTransform root)
        {
            var dim = UIKit.Overlay(root, new Color(0, 0, 0, 0.35f));
            dim.raycastTarget = false;

            // L'image du titre est écrite en français : dans les autres langues (et pour le tutoriel), un texte la remplace.
            if (Loc.Current == Language.Francais && !tutorial)
            {
                var header = Img(root, UISkin.Sprite("header_new_game"));
                UIKit.Place(header.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(560, 64));
            }
            else
            {
                var header = UISkin.Text(root, Loc.T(tutorial ? "TUTORIEL" : "NOUVELLE PARTIE"), 48, StoneText, UISkin.FontTitle, TextAnchor.MiddleCenter);
                header.raycastTarget = false;
                UIKit.Place(header.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(560, 64));
            }
            var div = Img(root, UISkin.Sprite("divider"));
            UIKit.Place(div.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -80), new Vector2(500, 24));

            var back = UISkin.Button(root, Loc.T("RETOUR"), app.ShowModes, fontSize: UIMetrics.TextButton);
            UIKit.Place((RectTransform)back.transform, new Vector2(0, 1), new Vector2(76, -8), new Vector2(210, UIMetrics.MinTouch));

            // Bloc de 1400 × 676, centré en bas (l'écran le plus étroit fait 1440 de large).
            var block = UIKit.NewRect(root, "Columns");
            UIKit.Place(block, new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(1400, 676));

            BuildRaces(Column(block, 0, 880, 676));
            if (tutorial) BuildTutorialIntro(Column(block, 910, 490, 676));
            else BuildDifficulty(Column(block, 910, 490, 676));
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

            // Tous les peuples, visage en avant : ceux à débloquer dans la boutique sont grisés, avec un cadenas.
            // Tuiles de 140 de haut (≈ 65 pt), au moins 100 de large (≈ 46 pt).
            var tiles = UIKit.Row(panel.transform, 140, 12);
            tiles.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            foreach (var race in RaceCatalog.All)
            {
                if (!race.Playable && race.Price <= 0) continue;
                var r = race;
                bool owned = Profile.Data.OwnsRace(r);
                var (btn, frame) = FrameButton(tiles, () => Choose(r));
                UIKit.Size(btn, -1, -1, 1);
                UIKit.VLayout(btn, 2, 0, TextAnchor.MiddleCenter).padding = new RectOffset(16, 16, 16, 10);
                // Le visage reste à l'intérieur du cadre (ses coins biseautés mordraient sur l'image).
                var face = Img(btn.transform, UISkin.Sprite("tete_" + r.Id), "Face");
                UIKit.Size(face, 74);
                var name = UISkin.Text(btn.transform, r.Name.ToUpperInvariant(), 22, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter);
                name.resizeTextForBestFit = true; // NYSSÉENS ou SYNTHARI tiennent sur une ligne
                name.resizeTextMinSize = 14;
                name.resizeTextMaxSize = 22;
                UIKit.Size(name, 30);
                if (!owned)
                {
                    Gray(face);
                    face.color = new Color(1, 1, 1, 0.55f);
                    var lockIcon = Img(btn.transform, UISkin.Sprite("lock"), "Lock");
                    lockIcon.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                    UIKit.Place(lockIcon.rectTransform, Vector2.one, new Vector2(-10, -10), new Vector2(34, 34));
                }
                raceItems.Add((r, btn, frame, name));
            }

            UIKit.Spacer(panel.transform, 4);
            detail = UIKit.NewRect(panel.transform, "Detail");
            UIKit.Size(detail, 440);
        }

        /// <summary>Niveaux de gris (shader Resources/Shaders/UIGrayscale).</summary>
        internal static void Gray(Graphic g)
        {
            if (grayscale == null)
            {
                var shader = Resources.Load<Shader>("Shaders/UIGrayscale");
                if (shader == null) return;
                grayscale = new Material(shader);
            }
            g.material = grayscale;
        }

        /// <summary>Un peuple jouable devient celui de la partie ; un peuple verrouillé est seulement présenté.</summary>
        void Choose(RaceDef r)
        {
            viewedRaceId = r.Id;
            if (Profile.Data.OwnsRace(r)) setup.playerRaceId = r.Id;
            Refresh();
        }

        void AskUnlock(RaceDef r)
        {
            if (Profile.Data.crystals < r.Price)
            {
                Ask(Loc.F("Il vous faut {0} cristaux pour débloquer les {1} (vous en avez {2}). Aller à la boutique ?", r.Price, r.Name, Profile.Data.crystals),
                    Loc.T("BOUTIQUE"), () => app.ShowShop(ShopScreen.Tab.Crystals, () => app.ShowNewGame(tutorial, r.Id)));
                return;
            }
            Ask(Loc.F("Débloquer les {0} pour {1} cristaux ? Vous pourrez les jouer en solo et en ligne.", r.Name, r.Price), Loc.T("ACHETER"), () =>
            {
                if (!Profile.Data.BuyRace(r)) return;
                Profile.Save();
                app.ShowNewGame(tutorial, r.Id); // reconstruit l'écran : la tuile n'est plus grisée
            });
        }

        GameObject ask;

        void Ask(string question, string yes, Action onYes)
        {
            if (ask != null) Destroy(ask);
            var overlay = UIKit.Overlay(transform, new Color(0, 0, 0, 0.6f));
            ask = overlay.gameObject;
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 320));
            var v = UIKit.VLayout(panel, UIMetrics.TouchGap);
            v.padding = new RectOffset(50, 50, 40, 40);
            UIKit.Size(UISkin.Text(panel.transform, question, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter), 120);
            var row = UIKit.Row(panel.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            row.GetComponent<LayoutElement>().flexibleHeight = 0;
            UIKit.Size(UISkin.Button(row, yes, () => { Destroy(ask); onYes(); }, primary: true, fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1);
            UIKit.Size(UISkin.Button(row, Loc.T("ANNULER"), () => Destroy(ask), fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1);
        }

        void BuildDetail(RaceDef r)
        {
            UIKit.Clear(detail);
            var row = UIKit.NewRect(detail, "Row");
            UIKit.Stretch(row);
            var h = UIKit.HLayout(row, 30, 0, TextAnchor.UpperLeft);
            h.childForceExpandHeight = true;

            Portrait(row, r);
            if (!Profile.Data.OwnsRace(r))
            {
                // Sous le visage : le prix, à la place du nom du dirigeant.
                var holder = row.transform.Find("Portrait");
                foreach (Transform child in holder)
                    if (child.GetComponent<Text>() != null) child.gameObject.SetActive(false);
                var unlock = UISkin.Button(holder, Loc.F("DÉBLOQUER · {0} CRISTAUX", r.Price), () => AskUnlock(r), primary: true, fontSize: 24, wings: false);
                UIKit.Place((RectTransform)unlock.transform, new Vector2(0.5f, 0), new Vector2(0, 8), new Vector2(340, UIMetrics.MinTouch));
                // Le cadenas à gauche, le texte décalé à sa droite (il rétrécit au besoin).
                var label = unlock.GetComponentInChildren<Text>();
                UIKit.Stretch(label.rectTransform, 62, 6, 18, 6);
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 16;
                label.resizeTextMaxSize = 24;
                var lockIcon = Img(unlock.transform, UISkin.Sprite("lock"), "Lock");
                UIKit.Place(lockIcon.rectTransform, new Vector2(0, 0.5f), new Vector2(22, 0), new Vector2(32, 32));
            }

            // Textes.
            var texts = UIKit.NewRect(row, "Texts");
            UIKit.Size(texts, -1, -1, 1);
            UIKit.VLayout(texts, 6);
            var nameColor = Color.Lerp(r.Color, Color.white, 0.35f);
            var title = UIKit.Row(texts, 58, 12);
            title.GetComponent<LayoutElement>().flexibleHeight = 0;
            UIKit.Size(Img(title, UISkin.Sprite("emblem_" + r.Id), "Emblem"), -1, 54);
            UIKit.Size(UISkin.Text(title, r.Name.ToUpperInvariant(), 48, nameColor, UISkin.FontTitle), -1, -1, 1);
            UIKit.Size(UISkin.Text(texts, r.Tagline.ToUpperInvariant(), 26, UISkin.TextDim, UISkin.FontBold), 30);
            var d = Img(texts, UISkin.Sprite("divider"));
            d.preserveAspect = false;
            UIKit.Size(d, 18);
            var lore = UISkin.Text(texts, r.Lore, 26, UISkin.TextSteel, UISkin.FontBody, TextAnchor.UpperLeft);
            lore.lineSpacing = 1.05f;
            UIKit.Size(UISkin.Text(texts, Loc.T("TRAITS"), 26, StoneText, UISkin.FontTitle), 34);
            foreach (var trait in r.Traits) Bullet(texts, trait, 26, UISkin.TextSteel);
        }

        /// <summary>Le dirigeant du peuple, fondu dans le panneau comme à l'écran de diplomatie, avec son nom dessous.</summary>
        static void Portrait(Transform row, RaceDef r)
        {
            const float Size = 410;
            var holder = UIKit.NewRect(row, "Portrait");
            UIKit.Size(holder, -1, 340);
            var face = UIKit.NewRect(holder, "Face").gameObject.AddComponent<FadedImage>();
            face.raycastTarget = false;
            var sprite = UISkin.Sprite("portrait_" + r.Id);
            face.SetTexture(sprite != null ? sprite.texture : null, 0.16f, top: true);
            UIKit.Place(face.rectTransform, new Vector2(0.5f, 1), new Vector2(0, 6), new Vector2(Size, Size));

            var name = UISkin.Text(holder, DiplomacyDialogue.LeaderName(r.Id), 32, UISkin.TextWarm, UISkin.FontTitle, TextAnchor.MiddleCenter);
            UIKit.Place(name.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 54), new Vector2(340, 40));
            var title = UISkin.Text(holder, DiplomacyDialogue.LeaderTitle(r.Id), UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleCenter);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(340, 30));
        }

        // ------------------------------------------------------------ difficulté

        void BuildDifficulty(RectTransform col)
        {
            var holder = UIKit.NewRect(col, "DiffHolder");
            holder.anchorMin = new Vector2(0, 1);
            holder.anchorMax = new Vector2(1, 1);
            holder.pivot = new Vector2(0.5f, 1);
            holder.sizeDelta = new Vector2(0, 556);
            var panel = UISkin.Panel(holder, "DiffPanel");
            UIKit.Stretch(panel.rectTransform);
            var v = UIKit.VLayout(panel, 10);
            v.padding = new RectOffset(32, 32, 30, 26);

            SectionTitle(panel.transform, Loc.T("DIFFICULTÉ"));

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

            diffTagline = UISkin.Text(panel.transform, "", 30, UISkin.TextWarm, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Size(diffTagline, 36);
            diffEffects = UIKit.NewRect(panel.transform, "Effects");
            UIKit.VLayout(diffEffects, 2);

            var launch = UISkin.Button(col, Loc.T("SUIVANT"), OpenMapSize, primary: true, fontSize: 38);
            launchButtons.Add(launch);
            var lrt = (RectTransform)launch.transform;
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0.5f, 0);
            lrt.anchoredPosition = new Vector2(0, 4);
            lrt.sizeDelta = new Vector2(360, 108);
        }

        // ------------------------------------------------------------ tutoriel

        /// <summary>Colonne de droite du tutoriel : comment jouer le peuple choisi, le programme, puis le lancement.</summary>
        void BuildTutorialIntro(RectTransform col)
        {
            var holder = UIKit.NewRect(col, "IntroHolder");
            holder.anchorMin = new Vector2(0, 1);
            holder.anchorMax = new Vector2(1, 1);
            holder.pivot = new Vector2(0.5f, 1);
            holder.sizeDelta = new Vector2(0, 556);
            var panel = UISkin.Panel(holder, "IntroPanel");
            UIKit.Stretch(panel.rectTransform);
            var v = UIKit.VLayout(panel, 10);
            v.padding = new RectOffset(32, 32, 30, 26);

            SectionTitle(panel.transform, Loc.T("SPÉCIALITÉ"));
            specialty = UISkin.Text(panel.transform, "", UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody, TextAnchor.UpperLeft);
            specialty.resizeTextForBestFit = true; // les traductions plus longues rétrécissent au lieu de déborder
            specialty.resizeTextMinSize = 18;
            specialty.resizeTextMaxSize = UIMetrics.TextMin;
            specialty.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Size(specialty, 236);

            SectionTitle(panel.transform, Loc.T("AU PROGRAMME"));
            foreach (var line in new[]
            {
                Loc.T("Une petite galaxie de 4 planètes"),
                Loc.T("Argent, moral, besoins et bâtiments"),
                Loc.T("Recherche, colonisation et conquête"),
            })
                Bullet(panel.transform, line, UIMetrics.TextMin, UISkin.TextSteel);

            var launch = UISkin.Button(col, Loc.T("COMMENCER"), Launch, primary: true, fontSize: 38);
            launchButtons.Add(launch);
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
                bool sel = race.Id == viewedRaceId;
                bool owned = Profile.Data.OwnsRace(race);
                SetFrame(button, frame, sel);
                name.color = sel ? Color.Lerp(race.Color, Color.white, 0.4f) : owned ? UISkin.TextSteel : UISkin.TextDim;
            }

            foreach (var (def, button, frame, name) in diffItems)
            {
                bool sel = def.Level == setup.difficulty;
                SetFrame(button, frame, sel);
                name.color = sel ? UISkin.TextWarm : UISkin.TextSteel;
            }

            var chosen = RaceCatalog.Get(viewedRaceId);
            // On ne lance qu'avec un peuple débloqué.
            foreach (var b in launchButtons) b.interactable = Profile.Data.OwnsRace(chosen);
            if (diffTagline != null)
            {
                var diff = DifficultyCatalog.Get(setup.difficulty);
                diffTagline.text = diff.Tagline;
                UIKit.Clear(diffEffects);
                foreach (var e in diff.Effects) Bullet(diffEffects, e, 26, UISkin.TextSteel);
            }
            if (specialty != null) specialty.text = chosen.Specialty;

            BuildDetail(chosen);
        }

        /// <summary>Utilisé par l'outil de captures automatiques.</summary>
        public void DebugSelect(string raceId, Difficulty difficulty)
        {
            Choose(RaceCatalog.Get(raceId));
            setup.difficulty = difficulty;
            Refresh();
        }

        /// <summary>Présente d'emblée un peuple (après un achat, par exemple).</summary>
        public void Show(string raceId)
        {
            var r = RaceCatalog.Get(raceId);
            if (r == null) return;
            Choose(r);
        }

        // ------------------------------------------------------------ taille de la galaxie

        /// <summary>Dernière étape : la taille de la galaxie, avec la durée indicative de la partie, puis le lancement.</summary>
        void OpenMapSize()
        {
            if (sizeModal != null) return;
            var overlay = UIKit.Overlay(transform, new Color(0, 0, 0, 0.7f));
            sizeModal = overlay.gameObject;
            var panel = UISkin.Panel(overlay.transform, "MapSizePanel");
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1300, 640));
            var v = UIKit.VLayout(panel, 14);
            v.padding = new RectOffset(40, 40, 30, 30);

            SectionTitle(panel.transform, Loc.T("TAILLE DE LA GALAXIE"));
            var cards = UIKit.Row(panel.transform, 330, UIMetrics.TouchGap);
            cards.GetComponent<LayoutElement>().flexibleHeight = 0;
            sizeItems.Clear();
            foreach (var def in MapSizeCatalog.All)
            {
                var d = def;
                var (btn, frame) = FrameButton(cards, () => { setup.mapSize = d.Size; RefreshMapSize(); });
                UIKit.Size(btn, -1, -1, 1);
                var bv = UIKit.VLayout(btn, 8, 0, TextAnchor.MiddleCenter);
                bv.padding = new RectOffset(16, 16, 24, 24);
                var name = UISkin.Text(btn.transform, d.Name.ToUpperInvariant(), 34, UISkin.TextSteel, UISkin.FontTitle, TextAnchor.MiddleCenter);
                UIKit.Size(name, 44);
                UIKit.Size(Img(btn.transform, UISkin.Sprite("divider")), 16);
                UIKit.Size(UISkin.Text(btn.transform, d.Duration, 40, UISkin.TextWarm, UISkin.FontBold, TextAnchor.MiddleCenter), 52);
                int rivals = d.Empires - 1;
                UIKit.Size(UISkin.Text(btn.transform, Loc.F(rivals > 1 ? "{0} rivaux\n{1} planètes" : "{0} rival\n{1} planètes", rivals, d.Stars), 26,
                    UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleCenter), 70);
                sizeItems.Add((d, btn, frame, name));
            }
            UIKit.Size(UISkin.Text(panel.transform, Loc.T("Durée indicative d'une partie en vitesse x1."), UIMetrics.TextMin, UISkin.TextDim,
                UISkin.FontBody, TextAnchor.MiddleCenter), 32);

            var row = UIKit.Row(panel.transform, 108, UIMetrics.TouchGap);
            row.GetComponent<LayoutElement>().flexibleHeight = 0;
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            UIKit.Size(UISkin.Button(row, Loc.T("RETOUR"), CloseMapSize, fontSize: UIMetrics.TextButton), -1, 260);
            UIKit.Size(UISkin.Button(row, Loc.T("LANCER LA PARTIE"), Launch, primary: true, fontSize: 38), -1, 420);
            RefreshMapSize();
        }

        void RefreshMapSize()
        {
            foreach (var (def, button, frame, name) in sizeItems)
            {
                bool sel = def.Size == setup.mapSize;
                SetFrame(button, frame, sel);
                name.color = sel ? UISkin.TextWarm : UISkin.TextSteel;
            }
        }

        void CloseMapSize()
        {
            if (sizeModal != null) Destroy(sizeModal);
            sizeModal = null;
        }

        void Launch()
        {
            setup.seed = Environment.TickCount;
            setup.tutorial = tutorial;
            app.StartNewGame(setup);
        }
    }
}
