using System;
using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Diplomatie, présentée comme un appel vidéo : les têtes des peuples à gauche, le dirigeant qui parle au centre,
    /// l'opinion et les accords à droite. Tout tient sans défilement.
    /// L'écran est construit une seule fois ; ensuite Refresh ne change que les textes, couleurs et images.
    /// Visuels : Tools/art/generate_diplomacy.py (diplo_*), portraits « portrait_{race} » et « tete_{race} ».
    /// </summary>
    public class DiplomacyScreen : MonoBehaviour
    {
        const float Margin = 12f, HeadSize = 114f, HeadGap = 10f, ListW = 136f;
        const float RightFrom = 0.57f;       // la colonne de droite occupe le reste de la largeur
        const float PortraitSize = 880f, Pad = 24f;
        const float TypeSpeed = 70f;         // lettres par seconde
        const float MarkGap = 33f;           // écart minimal (en opinion) entre deux étiquettes de la jauge

        static readonly Color Allied = new(0.45f, 0.75f, 1f);
        static readonly Color Bronze = new(0.80f, 0.66f, 0.44f);
        static readonly Color Locked = new(0.50f, 0.55f, 0.64f);
        static readonly Color SoftRed = new(1f, 0.62f, 0.55f);
        static readonly Color Night = new(0.012f, 0.015f, 0.025f, 1f);

        GameState s;
        Action onClose;
        EmpireData selected;
        int signature, listSignature;
        float timer;

        // Colonne de gauche
        RectTransform list;
        readonly List<Head> heads = new();

        // Transmission
        RectTransform root, portraitBox;
        CanvasGroup portraitGroup;
        FadedImage portrait;
        Image halo;
        RawImage scanLines;
        RectTransform scanBand;
        GameObject centre, rightPanel, right, gone, nobody;
        Image emblem, pill;
        Text peopleName, pillText, leaderName, leaderTitle, speech;
        Typewriter typewriter;
        readonly RectTransform[] voice = new RectTransform[7];
        float typed, portraitAge, lift;
        bool talking;

        // Proposition en attente
        GameObject offerCard;
        Text offerText;
        Image offerIcon;
        int offerSeconds = -1;

        // Renseignements et opinion
        Text fleets, planets, opinionText, trendText, deltaText;
        RectTransform powerMine, powerTheirs, gaugeFill, trendMark;
        Image gaugeFillImage, powerTheirsImage;
        readonly Dictionary<Treaty, Mark> marks = new();
        float shownOpinion, deltaTime;
        int shownRounded = int.MinValue;

        // Actions
        readonly Dictionary<Treaty, Tile> tiles = new();
        readonly List<(Button button, Text label, long money)> gifts = new();
        Text treasury, warHint;
        GameObject warButton, warNote, modal, gauge;
        Image flash;
        float flashTime;

        /// <summary>Case de la colonne de gauche (empire nul : peuple encore inconnu).</summary>
        class Head { public EmpireData empire; public RectTransform box; public Image face, frame, halo; public GameObject alert; public Text name; }

        /// <summary>Repère d'un accord sur la jauge d'opinion.</summary>
        class Mark { public RectTransform tick, label; public Image line, icon; public Text value; }

        /// <summary>Tuile d'un accord.</summary>
        class Tile { public Image frame, icon, stateIcon, flash; public Text name, effect, state; public OrnateButtonFx fx; }

        public static DiplomacyScreen Create(Transform parent, GameState s, Action onClose)
        {
            var overlay = UIKit.Overlay(parent, Night);
            overlay.name = "Diplomacy";
            var screen = overlay.gameObject.AddComponent<DiplomacyScreen>();
            screen.s = s;
            screen.onClose = onClose;
            screen.root = overlay.rectTransform;
            screen.Build();
            return screen;
        }

        IEnumerable<EmpireData> Known => Diplomacy.Known(s);

        /// <summary>En ligne : cet empire est dirigé par un autre joueur (pas d'opinion ni de dirigeant de l'IA).</summary>
        bool Human(EmpireData e) => Diplomacy.IsHuman(s, e);

        /// <summary>Nom court sous une tête : le commandant pour un joueur, le peuple sinon.</summary>
        string ShortName(EmpireData e) => Human(e) ? e.commander : Loc.T(e.name);
        // ---------------------------------------------------------------- Construction

        void Build()
        {
            // Le fond déborde de la zone sûre : il passe sous l'encoche et la barre d'accueil.
            var back = Img(root, "Back", "diplo_fond", Color.white);
            UIKit.Stretch(back.rectTransform, -260, -140, -260, -140);
            back.raycastTarget = true;

            BuildPortrait();
            BuildCentre();
            BuildRight();
            BuildNobody();

            var left = UIKit.NewRect(root, "List");
            left.anchorMin = Vector2.zero;
            left.anchorMax = new Vector2(0, 1);
            left.offsetMin = new Vector2(Margin, 0);
            left.offsetMax = new Vector2(Margin + ListW, 0);
            list = UIKit.ScrollArea(left, HeadGap);
            list.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(0, 0, (int)Margin, (int)Margin);

            // Toujours au même endroit, quel que soit l'état de l'écran.
            var close = UISkin.Button(root, Loc.T("FERMER"), () => onClose?.Invoke(), fontSize: 26, wings: false);
            UIKit.Place((RectTransform)close.transform, Vector2.one, new Vector2(-Margin - 18, -Margin - 18), new Vector2(168, UIMetrics.MinTouch));

            // D'abord un peuple qui attend une réponse.
            Select(Known.FirstOrDefault(e => e.offer != Treaty.Aucun) ?? Known.FirstOrDefault());
        }

        static Image Img(Transform parent, string name, string sprite, Color color, bool sliced = false)
        {
            var img = UIKit.NewRect(parent, name).gameObject.AddComponent<Image>();
            if (sprite != null) img.sprite = UISkin.Sprite(sprite);
            if (sliced) img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static Image Icon(Transform parent, string sprite, Color color, float size)
        {
            var img = Img(parent, "Icon", sprite, color);
            img.preserveAspect = true;
            UIKit.Size(img, size, size);
            return img;
        }

        /// <summary>Bandeau pleine largeur, à une distance donnée du haut.</summary>
        static RectTransform Top(RectTransform rt, float top, float height, float left = 0, float right = 0)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(left, -top - height);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        /// <summary>Texte sur une ligne, placé en bandeau.</summary>
        static Text Line(Transform parent, float top, float height, int size, Color color, Font font, TextAnchor anchor, float left = 0, float right = 0)
        {
            var t = UISkin.Text(parent, "", size, color, font, anchor);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Top(t.rectTransform, top, height, left, right);
            return t;
        }

        static void Shade(Text t)
        {
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.85f);
            sh.effectDistance = new Vector2(2, -2);
        }

        /// <summary>Ombre douce derrière un nom : il reste lisible sur un visage clair.</summary>
        static void Dim(Transform parent, float x, float strength)
        {
            var rt = Img(parent, "Shade", "diplo_halo", Alpha(Night, strength)).rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 0.5f);
            rt.sizeDelta = new Vector2(900, 200);
            rt.anchoredPosition = new Vector2(x, -8);
        }

        static Color Alpha(Color c, float a) => new(c.r, c.g, c.b, a);

        /// <summary>Le dirigeant en grand. Il bouge en permanence : un canvas à part évite de redessiner le reste de l'écran.</summary>
        void BuildPortrait()
        {
            var layer = UIKit.NewRect(root, "Portrait");
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = new Vector2(RightFrom, 1);
            layer.offsetMin = new Vector2(Margin + ListW, -60);
            layer.offsetMax = new Vector2(0, 10);
            layer.gameObject.AddComponent<Canvas>();
            portraitGroup = layer.gameObject.AddComponent<CanvasGroup>();
            portraitGroup.blocksRaycasts = false;

            halo = Img(layer, "Halo", "diplo_halo", Color.clear);
            UIKit.Place(halo.rectTransform, new Vector2(0.5f, 1), new Vector2(0, 330), new Vector2(1500, 1300));

            portraitBox = UIKit.NewRect(layer, "Box");
            portraitBox.anchorMin = portraitBox.anchorMax = new Vector2(0.5f, 1);
            portraitBox.pivot = new Vector2(0.5f, 0.6f);
            portrait = UIKit.Stretch(UIKit.NewRect(portraitBox, "Face")).gameObject.AddComponent<FadedImage>();
            portrait.raycastTarget = false;

            // Transmission : fines lignes qui défilent et une bande claire qui descend.
            scanLines = UIKit.Stretch(UIKit.NewRect(layer, "Lines"), -500, 0, -1500, 0).gameObject.AddComponent<RawImage>();
            scanLines.texture = UISkin.Sprite("diplo_lignes")?.texture;
            scanLines.color = new Color(0, 0, 0, 0.13f);
            scanLines.uvRect = new Rect(0, 0, 1, 13);
            scanLines.raycastTarget = false;
            scanBand = Img(layer, "Band", "diplo_halo", new Color(0.6f, 0.8f, 1f, 0.045f)).rectTransform;
            UIKit.Place(scanBand, new Vector2(0.5f, 1), Vector2.zero, new Vector2(900, 150));
        }

        void BuildCentre()
        {
            var area = UIKit.NewRect(root, "Centre");
            area.anchorMin = Vector2.zero;
            area.anchorMax = new Vector2(RightFrom, 1);
            area.offsetMin = new Vector2(Margin + ListW + 14, Margin);
            area.offsetMax = new Vector2(-4, -Margin);
            centre = area.gameObject;

            // Assombrit le bas du portrait, sous les textes.
            var dark = Img(area, "Dark", "diplo_fondu", Alpha(Night, 0.94f)).rectTransform;
            dark.anchorMin = Vector2.zero;
            dark.anchorMax = new Vector2(1, 0);
            dark.pivot = new Vector2(0.5f, 0);
            dark.offsetMin = new Vector2(-500, -90); // déborde : aucun bord visible
            dark.offsetMax = new Vector2(1500, 400);

            // Le peuple : emblème, nom, relation. Un appui ouvre sa fiche.
            var plate = Top(UIKit.NewRect(area, "People"), 0, UIMetrics.MinTouch);
            plate.anchorMax = new Vector2(0, 1);
            plate.offsetMax = new Vector2(400, 0);
            plate.gameObject.AddComponent<Image>().color = Color.clear;
            plate.gameObject.AddComponent<Button>().onClick.AddListener(() => PeopleSheet(selected));
            Dim(plate, 210, 0.6f);
            emblem = Img(plate, "Emblem", null, Color.white);
            UIKit.Place(emblem.rectTransform, new Vector2(0, 1), new Vector2(2, -4), new Vector2(86, 86));
            var names = UIKit.Stretch(UIKit.NewRect(plate, "Names"), 100, 48, 0, 0);
            UIKit.HLayout(names, 12);
            peopleName = UISkin.Text(names, "", 36, Color.white, UISkin.FontTitle);
            peopleName.horizontalOverflow = HorizontalWrapMode.Overflow;
            Shade(peopleName);
            Icon(names, "icon_info", new Color(1, 1, 1, 0.9f), 40);
            pill = Img(plate, "Pill", "diplo_pastille", Color.white, true);
            UIKit.Place(pill.rectTransform, new Vector2(0, 1), new Vector2(100, -50), new Vector2(180, 42));
            UIKit.HLayout(pill, 0, 0, TextAnchor.MiddleCenter).padding = new RectOffset(20, 20, 0, 0);
            pill.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            pillText = UISkin.Text(pill.transform, "", UIMetrics.TextMin, Color.white, UISkin.FontBold, TextAnchor.MiddleCenter);
            pillText.horizontalOverflow = HorizontalWrapMode.Overflow;

            // En bas : le nom, la bulle, puis la proposition à laquelle répondre.
            var stack = UIKit.NewRect(area, "Dialogue");
            stack.anchorMin = Vector2.zero;
            stack.anchorMax = new Vector2(1, 0);
            stack.pivot = new Vector2(0.5f, 0);
            stack.offsetMin = stack.offsetMax = Vector2.zero;
            UIKit.VLayout(stack, 10);
            stack.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var who = UIKit.NewRect(stack, "Who");
            UIKit.Size(who, 82);
            Dim(who, 180, 0.85f);
            leaderName = Line(who, 0, 50, 40, UISkin.TextWarm, UISkin.FontTitle, TextAnchor.MiddleLeft, 10);
            Shade(leaderName);
            leaderTitle = Line(who, 48, 32, 26, UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleLeft, 12);
            Shade(leaderTitle);
            for (int i = 0; i < voice.Length; i++)
            {
                var bar = Img(who, "Voice", "diplo_jauge_plein", Bronze).rectTransform;
                bar.anchorMin = bar.anchorMax = new Vector2(1, 0);
                bar.pivot = new Vector2(0.5f, 0.5f);
                bar.anchoredPosition = new Vector2(-16 - (voice.Length - 1 - i) * 13, 26);
                bar.sizeDelta = new Vector2(6, 44);
                bar.localScale = new Vector3(1, 0.14f, 1);
                voice[i] = bar;
            }

            var bubble = Img(stack, "Bubble", "diplo_cadre_bulle", Color.white, true);
            bubble.raycastTarget = true;
            UIKit.Size(bubble, 134);
            bubble.gameObject.AddComponent<Button>().onClick.AddListener(() => typed = 10000); // texte entier tout de suite
            speech = UISkin.Text(bubble.transform, "", 31, UISkin.TextSteel, UISkin.FontBody);
            speech.lineSpacing = 0.92f;
            UIKit.Stretch(speech.rectTransform, 28, 12, 24, 12);
            typewriter = speech.gameObject.AddComponent<Typewriter>();

            var offer = Img(stack, "Offer", "diplo_cadre_offre", Color.white, true);
            offer.raycastTarget = true;
            UIKit.Size(offer, 124);
            offerCard = offer.gameObject;
            UIKit.HLayout(offer, 12).padding = new RectOffset(20, 14, 14, 14);
            offerIcon = Icon(offer.transform, null, UIKit.Gold, 60);
            offerText = UISkin.Text(offer.transform, "", 28, UISkin.TextWarm, UISkin.FontBold);
            offerText.lineSpacing = 0.9f;
            UIKit.Size(offerText, -1, -1, 1);
            UIKit.Size(UISkin.Button(offer.transform, Loc.T("REFUSER"), () => Answer(false), fontSize: 26, wings: false), -1, 164);
            UIKit.Size(UISkin.Button(offer.transform, Loc.T("ACCEPTER"), () => Answer(true), primary: true, fontSize: 28, wings: false), -1, 184);
        }

        void BuildRight()
        {
            var panel = Img(root, "Right", "diplo_panneau", Color.white, true);
            panel.raycastTarget = true;
            panel.rectTransform.anchorMin = new Vector2(RightFrom, 0);
            panel.rectTransform.anchorMax = Vector2.one;
            panel.rectTransform.offsetMin = new Vector2(Margin, Margin);
            panel.rectTransform.offsetMax = new Vector2(-Margin, -Margin);
            rightPanel = panel.gameObject;

            var col = UIKit.Stretch(UIKit.NewRect(panel.transform, "Column"), Pad, 18, Pad, 18);
            right = col.gameObject;
            UIKit.VLayout(col, 10);

            // Puissance comparée et planètes repérées, à gauche du bouton FERMER.
            var intel = UIKit.NewRect(col, "Intel");
            UIKit.Size(intel, UIMetrics.MinTouch);
            fleets = Line(intel, 2, 32, 26, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleLeft, 0, 180);
            var power = Img(intel, "Power", "diplo_jauge", Color.white, true);
            Top(power.rectTransform, 38, 22, 0, 180);
            powerMine = UIKit.Stretch(Img(power.transform, "Mine", "diplo_jauge_plein", new Color(0.50f, 0.66f, 0.92f), true).rectTransform, 5, 5, 1, 5);
            powerTheirsImage = Img(power.transform, "Theirs", "diplo_jauge_plein", Color.white, true);
            powerTheirs = UIKit.Stretch(powerTheirsImage.rectTransform, 1, 5, 5, 5);
            planets = Line(intel, 64, 30, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleLeft, 0, 180);

            Separator(col);
            BuildGauge(col);

            var row = UIKit.NewRect(col, "Treaties");
            UIKit.Size(row, 168).flexibleHeight = 1; // prend la hauteur disponible
            UIKit.HLayout(row, UIMetrics.TouchGap - 4).childForceExpandWidth = true;
            BuildTile(row, Treaty.Paix, "PAIX", Loc.T("Cessez-le-feu"));
            BuildTile(row, Treaty.Commerce, "COMMERCE", Loc.F("Revenus +{0:0} %", Diplomacy.TradeIncome * 100));
            BuildTile(row, Treaty.Alliance, "ALLIANCE", Loc.T("Radars alliés"));

            var give = UIKit.NewRect(col, "Gifts");
            UIKit.Size(give, 34 + UIMetrics.MinTouch);
            Line(give, 0, 30, 26, Bronze, UISkin.FontBold, TextAnchor.MiddleLeft).text = Loc.T("OFFRIR DE L'ARGENT");
            treasury = Line(give, 0, 30, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleRight);
            var buttons = Top(UIKit.NewRect(give, "Buttons"), 34, UIMetrics.MinTouch);
            UIKit.HLayout(buttons, UIMetrics.TouchGap);
            foreach (long g in Diplomacy.Gifts)
            {
                long money = g;
                var b = UISkin.Button(buttons, "", () => Give(money), fontSize: 30, wings: false);
                UIKit.Size(b, -1, -1, 1);
                gifts.Add((b, b.GetComponentInChildren<Text>(), money));
            }

            Separator(col);

            // La guerre, à l'écart sous le filet. En guerre, la même place dit comment en sortir.
            var war = UIKit.NewRect(col, "War");
            UIKit.Size(war, UIMetrics.MinTouch);
            var wb = UISkin.Button(war, Loc.T("DÉCLARER LA GUERRE"), ConfirmWar, fontSize: 28, wings: false);
            Redden(wb);
            UIKit.Stretch((RectTransform)wb.transform);
            warButton = wb.gameObject;
            var note = UIKit.Stretch(UIKit.NewRect(war, "Note"));
            var noteRow = UIKit.HLayout(note, 16);
            noteRow.padding = new RectOffset(10, 10, 0, 0);
            noteRow.childForceExpandHeight = false;
            Icon(note, "diplo_guerre", UIKit.Bad, 60);
            warHint = UISkin.Text(note, "", 26, SoftRed, UISkin.FontBody);
            UIKit.Size(warHint, -1, -1, 1);
            warNote = note.gameObject;

            // Peuple vaincu : plus rien à négocier.
            var over = UIKit.Stretch(UIKit.NewRect(panel.transform, "Gone"), 40, 40, 40, 120);
            gone = over.gameObject;
            UIKit.VLayout(over, 14, 0, TextAnchor.MiddleCenter).childForceExpandWidth = false;
            Icon(over, "diplo_guerre", Locked, 130);
            UIKit.Size(UISkin.Text(over, Loc.T("PEUPLE VAINCU"), 40, Bronze, UISkin.FontTitle, TextAnchor.MiddleCenter), 56);
            UIKit.Size(Img(over, "Divider", "divider", Color.white), 22, 420);
            UIKit.Size(UISkin.Text(over, Loc.T("Leur dernière planète est tombée.\nPlus aucun accord n'est possible."), 30, UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleCenter), 90);
        }

        static void Separator(Transform parent) =>
            UIKit.Size(Img(parent, "Separator", "divider", new Color(1, 1, 1, 0.75f)), 14);

        /// <summary>Habille un bouton en rouge sombre (guerre).</summary>
        static void Redden(Button b)
        {
            ((Image)b.targetGraphic).sprite = UISkin.Sprite("diplo_cadre_guerre");
            var st = b.spriteState;
            st.highlightedSprite = st.pressedSprite = UISkin.Sprite("diplo_cadre_guerre_appui");
            st.selectedSprite = UISkin.Sprite("diplo_cadre_guerre");
            b.spriteState = st;
            b.GetComponent<OrnateButtonFx>().labelColor = new Color(1f, 0.80f, 0.74f);
        }

        /// <summary>Jauge -100..100 : seuils de paix et d'alliance au-dessus, de commerce au-dessous, tendance sur la barre.</summary>
        void BuildGauge(Transform parent)
        {
            var box = UIKit.NewRect(parent, "Opinion");
            UIKit.Size(box, 140);
            gauge = box.gameObject;
            opinionText = Line(box, 0, 36, 30, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleLeft);
            deltaText = Line(box, 0, 36, 34, UIKit.Good, UISkin.FontBold, TextAnchor.MiddleCenter, 110);
            trendText = Line(box, 0, 36, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleRight);

            var bar = Img(box, "Bar", "diplo_jauge", Color.white, true).rectTransform;
            Top(bar, 74, 30);
            var track = UIKit.Stretch(UIKit.NewRect(bar, "Track"), 6, 0, 6, 0);
            gaugeFillImage = Img(track, "Fill", "diplo_jauge_plein", Color.white, true);
            gaugeFill = gaugeFillImage.rectTransform;
            var zero = Img(track, "Zero", null, new Color(0.85f, 0.9f, 1f, 0.55f)).rectTransform;
            zero.anchorMin = new Vector2(0.5f, 0);
            zero.anchorMax = new Vector2(0.5f, 1);
            zero.offsetMin = new Vector2(-1, 5);
            zero.offsetMax = new Vector2(1, -5);

            BuildMark(track, Treaty.Paix, true);
            BuildMark(track, Treaty.Alliance, true);
            BuildMark(track, Treaty.Commerce, false);

            trendMark = Img(track, "Trend", "diplo_tendance", new Color(0.92f, 0.95f, 1f)).rectTransform;
            trendMark.pivot = new Vector2(0.5f, 0);
            trendMark.sizeDelta = new Vector2(20, 18);
        }

        static string IconName(Treaty t) => t == Treaty.Paix ? "diplo_paix" : t == Treaty.Commerce ? "diplo_commerce" : "diplo_alliance";

        void BuildMark(RectTransform track, Treaty t, bool above)
        {
            var m = new Mark { line = Img(track, "Tick", null, Color.white), label = UIKit.NewRect(track, "Mark") };
            m.tick = m.line.rectTransform;
            m.tick.pivot = new Vector2(0.5f, above ? 1 : 0);
            m.tick.sizeDelta = new Vector2(4, 21);
            m.tick.anchoredPosition = new Vector2(0, above ? 5 : -5);
            m.label.pivot = new Vector2(0.5f, above ? 0 : 1);
            m.label.sizeDelta = new Vector2(88, 32);
            m.label.anchoredPosition = new Vector2(0, above ? 6 : -6);
            UIKit.HLayout(m.label, 5, 0, TextAnchor.MiddleCenter).childForceExpandHeight = false;
            m.icon = Icon(m.label, IconName(t), Color.white, 32);
            m.value = UISkin.Text(m.label, "", UIMetrics.TextMin, Color.white, UISkin.FontBold);
            m.value.horizontalOverflow = HorizontalWrapMode.Overflow;
            marks[t] = m;
        }

        void BuildTile(Transform row, Treaty t, string title, string effect)
        {
            var tile = new Tile { frame = Img(row, title, "diplo_cadre_verrou", Color.white, true) };
            tile.frame.raycastTarget = true;
            UIKit.Size(tile.frame, -1, -1, 1);
            var b = tile.frame.gameObject.AddComponent<Button>();
            b.targetGraphic = tile.frame;
            b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => Tap(t));

            var body = UIKit.Stretch(UIKit.NewRect(tile.frame.transform, "Body"), 6, 10, 6, 10);
            UIKit.VLayout(body, 0, 0, TextAnchor.MiddleCenter).childForceExpandWidth = false;
            tile.icon = Icon(body, IconName(t), Color.white, 58);
            tile.name = UISkin.Text(body, Loc.T(title), 28, Color.white, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Size(tile.name, 30);
            tile.effect = UISkin.Text(body, effect, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter);
            tile.effect.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.Size(tile.effect, 27);
            var state = UIKit.Row(body, 32, 5);
            state.GetComponent<HorizontalLayoutGroup>().childForceExpandHeight = false;
            tile.stateIcon = Icon(state, "lock", Color.white, 24);
            tile.state = UISkin.Text(state, "", UIMetrics.TextMin, Color.white, UISkin.FontBold, TextAnchor.MiddleCenter);
            tile.state.horizontalOverflow = HorizontalWrapMode.Overflow;

            tile.flash = Img(tile.frame.transform, "Flash", "diplo_cadre_offre", Color.clear, true);
            UIKit.Stretch(tile.flash.rectTransform);

            tile.fx = tile.frame.gameObject.AddComponent<OrnateButtonFx>(); // même enfoncement que les autres boutons
            tile.fx.button = b;
            tile.fx.label = tile.name;
            tiles[t] = tile;
        }

        /// <summary>Aucun peuple rencontré : pas de signal.</summary>
        void BuildNobody()
        {
            var box = UIKit.Stretch(UIKit.NewRect(root, "Nobody"), Margin + ListW + 30, 0, 30, 0);
            nobody = box.gameObject;
            UIKit.Place(Img(box, "Glow", "diplo_halo", new Color(0.35f, 0.5f, 0.8f, 0.16f)).rectTransform, new Vector2(0.5f, 1), new Vector2(0, 160), new Vector2(1100, 900));
            UIKit.Place(Img(box, "Shape", "diplo_silhouette", Color.white).rectTransform, new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(500, 500));
            UIKit.Place(UISkin.Text(box, "?", 170, new Color(0.55f, 0.62f, 0.75f, 0.6f), UISkin.FontTitle, TextAnchor.MiddleCenter).rectTransform,
                new Vector2(0.5f, 1), new Vector2(0, -105), new Vector2(200, 200));
            var dark = UIKit.Stretch(Img(box, "Dark", "diplo_fondu", Alpha(Night, 0.96f)).rectTransform, -600, -140, -600, 270);
            dark.SetSiblingIndex(2);
            var plate = Img(box, "Plate", "diplo_panneau", Color.white, true).rectTransform;
            UIKit.Place(plate, new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(900, 270));
            Line(plate, 26, 60, 42, Bronze, UISkin.FontTitle, TextAnchor.MiddleCenter).text = Loc.T("AUCUNE TRANSMISSION");
            UIKit.Place(Img(plate, "Divider", "divider", Color.white).rectTransform, new Vector2(0.5f, 1), new Vector2(0, -90), new Vector2(520, 22));
            var t = Line(plate, 122, 130, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBody, TextAnchor.UpperCenter, 50, 50);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.text = Loc.T("Vous n'avez encore rencontré aucun peuple.\nRepérez une de leurs planètes ou de leurs flottes avec vos radars pour ouvrir le dialogue.");
        }

        // ---------------------------------------------------------------- Colonne de gauche

        /// <summary>Reconstruite seulement quand un nouveau peuple est rencontré.</summary>
        void BuildList()
        {
            UIKit.Clear(list);
            heads.Clear();
            foreach (var e in Known) AddHead(e);
            foreach (var e in s.empires)
                if (e.id != s.playerEmpireId && !e.met) AddHead(null);
            SpreadList();
        }

        /// <summary>Répartit les têtes sur la hauteur de l'écran.</summary>
        void SpreadList()
        {
            if (list == null || heads.Count < 2) return;
            float free = root.rect.height - 2 * Margin - heads.Count * HeadSize;
            list.GetComponent<VerticalLayoutGroup>().spacing = Mathf.Clamp(free / (heads.Count - 1), HeadGap, 20);
        }

        void OnRectTransformDimensionsChange() => SpreadList();

        void AddHead(EmpireData e)
        {
            var cell = UIKit.NewRect(list, e != null ? e.name : "Unknown");
            UIKit.Size(cell, HeadSize);
            var box = UIKit.NewRect(cell, "Box");
            UIKit.Place(box, new Vector2(0, 0.5f), Vector2.zero, new Vector2(HeadSize + 10, HeadSize + 10));
            var h = new Head { empire = e, box = box };

            h.halo = Img(box, "Halo", "diplo_tete_halo", Color.clear);
            UIKit.Stretch(h.halo.rectTransform);
            var mask = Img(box, "Mask", "diplo_tete_masque", new Color(0.045f, 0.053f, 0.075f));
            UIKit.Stretch(mask.rectTransform);
            mask.gameObject.AddComponent<Mask>();
            h.face = Img(mask.transform, "Face", null, Color.white);
            h.face.preserveAspect = true;
            UIKit.Stretch(h.face.rectTransform, 10, 10, 10, 10);
            if (e == null)
            {
                h.face.sprite = UISkin.Sprite("diplo_silhouette");
                UIKit.Stretch(UISkin.Text(mask.transform, "?", 46, new Color(0.62f, 0.69f, 0.8f, 0.8f), UISkin.FontTitle, TextAnchor.MiddleCenter).rectTransform, 0, 22, 0, 0);
            }
            else
            {
                h.face.sprite = UISkin.Sprite("tete_" + e.raceId);
                if (h.face.sprite == null) // portrait absent : l'emblème, un peu plus petit pour laisser voir le nom
                {
                    h.face.sprite = UISkin.Sprite("emblem_" + e.raceId);
                    UIKit.Stretch(h.face.rectTransform, 24, 36, 24, 12);
                }
                var fade = Img(mask.transform, "Fade", "diplo_fondu", Alpha(Night, 0.97f)).rectTransform;
                fade.anchorMin = Vector2.zero;
                fade.anchorMax = new Vector2(1, 0.56f);
                fade.offsetMin = fade.offsetMax = Vector2.zero;
            }
            UIKit.Stretch(Img(box, "Metal", "diplo_tete_cadre", Color.white).rectTransform);
            h.frame = Img(box, "Relation", "diplo_tete_lisere", new Color(0.22f, 0.25f, 0.31f));
            UIKit.Stretch(h.frame.rectTransform);
            if (e != null)
            {
                h.name = UISkin.Text(box, ShortName(e), UIMetrics.TextMin, Color.white, UISkin.FontBold, TextAnchor.LowerCenter);
                h.name.horizontalOverflow = HorizontalWrapMode.Overflow;
                UIKit.Stretch(h.name.rectTransform, 0, 15, 0, 60);
                Shade(h.name);
                var alert = Img(box, "Alert", "diplo_alerte", Color.white);
                UIKit.Place(alert.rectTransform, Vector2.one, new Vector2(0, 0), new Vector2(50, 50));
                h.alert = alert.gameObject;

                var hit = UIKit.Stretch(UIKit.NewRect(cell, "Hit")).gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                hit.gameObject.AddComponent<Button>().onClick.AddListener(() => Select(e));
            }
            heads.Add(h);
        }

        void RefreshList()
        {
            foreach (var h in heads)
            {
                if (h.empire == null) continue;
                bool alive = Diplomacy.IsAlive(s, h.empire), on = h.empire == selected;
                h.frame.color = alive ? RelationColor(h.empire.relation) : new Color(0.30f, 0.32f, 0.36f);
                h.face.color = alive ? Color.white : new Color(0.32f, 0.34f, 0.38f);
                h.name.color = !alive ? Locked : on ? UISkin.TextWarm : UISkin.TextSteel;
                h.halo.color = on ? new Color(1f, 0.80f, 0.42f, 0.95f) : Color.clear;
                h.box.anchoredPosition = new Vector2(on ? 12 : 0, 0); // le peuple choisi s'avance vers l'écran
                h.alert.SetActive(alive && h.empire.offer != Treaty.Aucun);
            }
        }

        // ---------------------------------------------------------------- Affichage

        static Color RelationColor(Relation r) => r switch
        {
            Relation.Guerre => UIKit.Bad,
            Relation.Paix => UIKit.Good,
            Relation.Neutre => Neutral,
            _ => Allied,
        };

        static readonly Color Neutral = new(0.78f, 0.74f, 0.62f);

        static Color OpinionColor(float o) => o <= -15 ? UIKit.Bad : o < 15 ? UISkin.TextSteel : UIKit.Good;

        /// <summary>1 : leurs flottes sont plus puissantes, -1 : plus faibles, 0 : comparables.</summary>
        static int Balance(double ratio) => ratio > 1.5 ? 1 : ratio < 0.67 ? -1 : 0;

        int KnownPlanets(EmpireData e)
        {
            int n = 0;
            foreach (var st in s.stars)
                if (st.ownerId == e.id && s.knownStars.Contains(st.id)) n++;
            return n;
        }

        /// <summary>Empreinte de tout ce qui est affiché : l'écran n'est mis à jour que si elle change.</summary>
        int Signature()
        {
            var h = new HashCode();
            foreach (var e in s.empires)
            {
                if (e.id == s.playerEmpireId || !e.met) continue;
                h.Add(e.id);
                h.Add((int)e.relation);
                h.Add((int)e.offer);
                h.Add((int)Diplomacy.Pending(s, e));
                h.Add(Diplomacy.IsAlive(s, e));
            }
            if (selected == null) return h.ToHashCode();
            h.Add(selected.id);
            h.Add(selected.trade);
            h.Add(Mathf.RoundToInt(selected.opinion));
            h.Add(Mathf.CeilToInt(selected.distrust));
            h.Add(Mathf.RoundToInt(Diplomacy.NaturalOpinion(s, selected)));
            h.Add(KnownPlanets(selected));
            h.Add(Balance(Diplomacy.PowerRatio(s, selected)));
            h.Add(Diplomacy.Required(s, selected, Treaty.Paix));
            h.Add(GameConfig.Money(s.Player.money));
            return h.ToHashCode();
        }

        void Select(EmpireData e)
        {
            selected = e;
            CloseModal();
            deltaTime = 0;
            if (e != null)
            {
                shownOpinion = e.opinion;
                SetPortrait(e);
            }
            Refresh();
            if (e != null) Say(DiploEvent.Accueil);
        }

        void SetPortrait(EmpireData e)
        {
            var face = UISkin.Sprite("portrait_" + e.raceId);
            bool real = face != null;
            if (!real) face = UISkin.Sprite("emblem_" + e.raceId);
            portrait.SetTexture(face != null ? face.texture : null, real ? 0.2f : 0.001f);
            portraitBox.sizeDelta = Vector2.one * (real ? PortraitSize : 340);
            portraitAge = 0;
            lift = e.offer != Treaty.Aucun ? 48 : 0;
        }

        void Refresh()
        {
            signature = Signature();
            int count = Known.Count() * 100 + s.empires.Count;
            if (listSignature != count)
            {
                listSignature = count;
                BuildList();
            }
            RefreshList();

            var e = selected;
            bool alive = e != null && Diplomacy.IsAlive(s, e);
            nobody.SetActive(e == null);
            centre.SetActive(e != null);
            portraitGroup.gameObject.SetActive(e != null);
            rightPanel.SetActive(e != null);
            right.SetActive(alive);
            gone.SetActive(!alive);
            if (e == null) return;

            var race = RaceCatalog.Of(e);
            halo.color = Alpha(race.Color, alive ? 0.16f : 0.05f);
            portrait.color = alive ? Color.white : new Color(0.48f, 0.52f, 0.60f);
            emblem.sprite = UISkin.Sprite("emblem_" + e.raceId);
            emblem.color = alive ? Color.white : new Color(0.5f, 0.52f, 0.56f);
            bool human = Human(e);
            peopleName.text = Loc.T(e.name).ToUpperInvariant();
            peopleName.color = Color.Lerp(race.Color, Color.white, 0.45f);
            pill.color = alive ? RelationColor(e.relation) : Locked;
            pillText.text = alive ? Diplomacy.Name(e.relation).ToUpperInvariant() : Loc.T("VAINCUS");
            pillText.color = Color.Lerp(pill.color, Color.white, 0.25f);
            leaderName.text = human ? e.commander : DiplomacyDialogue.LeaderName(e.raceId);
            leaderTitle.text = human ? Loc.T("Commandant (joueur)") : DiplomacyDialogue.LeaderTitle(e.raceId);

            offerCard.SetActive(alive && e.offer != Treaty.Aucun);
            offerSeconds = -1;
            if (offerCard.activeSelf)
            {
                offerIcon.sprite = UISkin.Sprite(IconName(e.offer));
                RefreshOfferTime();
            }
            if (!alive) return;

            int balance = Balance(Diplomacy.PowerRatio(s, e));
            fleets.text = Loc.T(balance > 0 ? "Leurs flottes : plus puissantes" : balance < 0 ? "Leurs flottes : plus faibles" : "Leurs flottes : comparables");
            fleets.color = balance > 0 ? SoftRed : balance < 0 ? UIKit.Good : UISkin.TextSteel;
            float share = balance > 0 ? 0.3f : balance < 0 ? 0.7f : 0.5f; // vous en bleu à gauche, eux à leur couleur à droite
            powerMine.anchorMax = new Vector2(share, 1);
            powerTheirs.anchorMin = new Vector2(share, 0);
            powerTheirsImage.color = Color.Lerp(race.Color, Color.black, 0.15f);
            int n = KnownPlanets(e);
            planets.text = n > 1 ? Loc.F("{0} planètes repérées", n) : Loc.T(n == 1 ? "1 planète repérée" : "Aucune planète repérée");

            gauge.SetActive(!human); // un joueur n'a pas d'opinion chiffrée : il répond lui-même
            float natural = Diplomacy.NaturalOpinion(s, e);
            trendText.text = Mathf.Abs(natural - e.opinion) < 1 ? Loc.T("Stable") : Loc.F("Tend vers {0:+0;-0;0}", natural);
            Anchor(trendMark, natural, 0);
            int peace = Diplomacy.Required(s, e, Treaty.Paix), ally = Diplomacy.Required(s, e, Treaty.Alliance);
            SetMark(e, Treaty.Alliance, ally, ally);
            SetMark(e, Treaty.Paix, peace, Mathf.Min(peace, ally - MarkGap));
            int trade = Diplomacy.Required(s, e, Treaty.Commerce);
            SetMark(e, Treaty.Commerce, trade, trade);
            ShowOpinion();

            foreach (var pair in tiles) RefreshTile(e, pair.Key, pair.Value);

            treasury.text = Loc.F("Vous avez {0}", GameConfig.Money(s.Player.money));
            foreach (var (button, label, money) in gifts)
            {
                button.interactable = Diplomacy.CanGive(s, e, money);
                string effect = s.Player.money < money ? Loc.T("Fonds insuffisants")
                    : human ? Loc.T("virement")
                    : e.distrust > 0 ? Loc.F("rancune -{0:0.#} min", Diplomacy.Forgiveness(e, money)) : Loc.F("opinion +{0:0}", Diplomacy.GiftEffect(e, money));
                if (button.interactable) effect = $"<color=#{UIKit.Hex(UIKit.Good)}>{effect}</color>";
                label.text = $"{GameConfig.Money(money)}\n<size={UIMetrics.TextMin}>{effect}</size>";
            }

            bool war = e.relation == Relation.Guerre;
            warButton.SetActive(!war);
            warNote.SetActive(war);
            bool ready = e.distrust <= 0 && (human || e.offer == Treaty.Paix || Math.Round(e.opinion) >= peace);
            warHint.color = ready ? UIKit.Gold : SoftRed;
            int missing = peace - (int)Math.Round(e.opinion);
            warHint.text = e.distrust > 0 ? Loc.F("Vous les avez trahis : aucun accord avant {0}. L'argent réduit ce délai.", Minutes(e.distrust))
                : e.offer == Treaty.Paix ? Loc.T("Acceptez leur proposition pour cesser les combats.")
                : human && Diplomacy.Pending(s, e) == Treaty.Paix ? Loc.T("Votre proposition de paix attend sa réponse.")
                : human ? Loc.T("Proposez la paix : ce commandant devra l'accepter.")
                : missing <= 0 ? Loc.T("Ils sont prêts à signer la paix.")
                : Loc.F(missing > 1 ? "Pour obtenir la paix, il manque {0} points d'opinion." : "Pour obtenir la paix, il manque {0} point d'opinion.", missing);
        }

        static string Minutes(float m) => Loc.F("{0} min", Mathf.CeilToInt(m));

        void RefreshOfferTime()
        {
            int left = Mathf.Max(0, Mathf.CeilToInt((float)(selected.offerUntil - s.gameTime)));
            if (left == offerSeconds) return;
            offerSeconds = left;
            string what = Loc.T(selected.offer == Treaty.Paix ? "Proposition\nde paix" : selected.offer == Treaty.Commerce ? "Proposition\nde commerce" : "Proposition\nd'alliance");
            string expires = Loc.F("Expire dans {0}:{1:00}", left / 60, left % 60);
            offerText.text = $"{what}\n<size={UIMetrics.TextMin}><color=#{UIKit.Hex(Bronze)}>{expires}</color></size>";
        }

        static void Anchor(RectTransform rt, float opinion, float y) =>
            rt.anchorMin = rt.anchorMax = new Vector2(Mathf.Clamp01(0.5f + opinion / 200f), y);

        /// <summary>Place un seuil sur la jauge ; labelAt décale l'étiquette quand deux seuils sont trop proches.</summary>
        void SetMark(EmpireData e, Treaty t, int required, float labelAt)
        {
            var m = marks[t];
            float y = t == Treaty.Commerce ? 0 : 1;
            Anchor(m.tick, required, y);
            Anchor(m.label, Mathf.Clamp(labelAt, -84, 84), y);
            bool signed = Diplomacy.IsSigned(e, t), reached = Math.Round(e.opinion) >= required;
            var c = signed ? UIKit.Good : reached ? UIKit.Gold : new Color(0.62f, 0.68f, 0.78f);
            m.icon.color = m.value.color = m.line.color = c;
            m.value.text = $"{required:+0;-0;0}";
        }

        void RefreshTile(EmpireData e, Treaty t, Tile tile)
        {
            bool offered = e.offer == t, signed = Diplomacy.IsSigned(e, t), can = offered || Diplomacy.CanPropose(s, e, t, out _);
            bool needsPeace = t != Treaty.Paix && !Diplomacy.IsSigned(e, Treaty.Paix), open = signed || can;
            bool sent = Diplomacy.Pending(s, e) == t;
            var accent = signed ? UIKit.Good : can ? UIKit.Gold : Locked;
            tile.frame.sprite = UISkin.Sprite(signed ? "diplo_cadre_signe" : can ? "diplo_cadre_possible" : "diplo_cadre_verrou");
            tile.icon.color = accent;
            tile.fx.labelColor = open ? Color.Lerp(accent, Color.white, 0.6f) : new Color(0.70f, 0.75f, 0.83f);
            tile.effect.color = open ? UISkin.TextSteel : UISkin.TextDim;
            tile.state.color = open ? accent : SoftRed;
            tile.state.text = signed ? Loc.T("EN VIGUEUR") : offered ? Loc.T("ACCEPTER") : can ? Loc.T("PROPOSER")
                : sent ? Loc.T("ENVOYÉE") : Human(e) && Diplomacy.Pending(s, e) != Treaty.Aucun && !needsPeace ? Loc.T("En attente")
                : needsPeace ? Loc.T("Paix d'abord") : e.distrust > 0 ? Loc.F("Dans {0}", Minutes(e.distrust)) : Loc.F("Opinion {0:+0;-0;0}", Diplomacy.Required(s, e, t));
            tile.stateIcon.gameObject.SetActive(signed || !can);
            tile.stateIcon.sprite = UISkin.Sprite(signed ? "diplo_coche" : "lock");
            tile.stateIcon.color = signed ? UIKit.Good : Color.white;
        }

        // ---------------------------------------------------------------- Actions

        void Say(DiploEvent ev)
        {
            speech.text = Human(selected) ? HumanLine(selected, ev) : DiplomacyDialogue.Line(s, selected, ev);
            typed = 0;
            talking = true;
            typewriter.Show(0);
        }

        /// <summary>Face à un autre joueur, la bulle résume la situation au lieu de faire parler un dirigeant.</summary>
        string HumanLine(EmpireData e, DiploEvent ev)
        {
            var pending = Diplomacy.Pending(s, e);
            if (!Diplomacy.IsAlive(s, e)) return Loc.F("{0} a perdu sa dernière planète.", e.commander);
            if (e.offer != Treaty.Aucun) return Loc.F("{0} vous propose {1}. À vous de répondre.", e.commander, Diplomacy.Name(e.offer));
            if (pending != Treaty.Aucun) return Loc.F("Vous avez proposé {0} à {1}. La proposition attend sa réponse.", Diplomacy.Name(pending), e.commander);
            if (ev == DiploEvent.Cadeau) return Loc.F("{0} a reçu votre virement.", e.commander);
            return e.relation switch
            {
                Relation.Guerre => Loc.F("Vous êtes en guerre contre {0}. Proposez la paix pour cesser les combats.", e.commander),
                Relation.Neutre => Loc.F("{0} commande les {1}. Ni guerre ni accord entre vous pour l'instant.", e.commander, Loc.T(e.name)),
                _ => Loc.F("{0} commande les {1}. Vos accords tiennent.", e.commander, Loc.T(e.name)),
            };
        }

        /// <summary>Après une action : le dirigeant répond et l'opinion gagnée ou perdue s'affiche.</summary>
        void React(DiploEvent ev, float before)
        {
            float delta = Mathf.Round(selected.opinion) - Mathf.Round(before);
            if (delta != 0)
            {
                deltaText.text = $"({delta:+0;-0})";
                deltaText.color = delta > 0 ? UIKit.Good : UIKit.Bad;
                deltaTime = 2.5f;
            }
            Refresh();
            Say(ev);
        }

        void Answer(bool accept)
        {
            float before = selected.opinion;
            if (Orders.Answer(s, selected, accept)) React(accept ? DiploEvent.Accepte : DiploEvent.PropositionRefusee, before);
            else Refresh();
        }

        void Give(long money)
        {
            float before = selected.opinion;
            if (Orders.Give(s, selected, money)) React(DiploEvent.Cadeau, before);
        }

        void Tap(Treaty t)
        {
            var e = selected;
            if (Diplomacy.IsSigned(e, t)) return;
            if (e.offer == t) { Answer(true); return; }
            float before = e.opinion;
            bool human = Human(e);
            if (Orders.Propose(s, e, t)) React(human && !Diplomacy.IsSigned(e, t) ? DiploEvent.Accueil : DiploEvent.Accepte, before);
            else if (t != Treaty.Paix && !Diplomacy.IsSigned(e, Treaty.Paix)) Flash(tiles[Treaty.Paix].flash); // montre ce qu'il faut signer d'abord
            else Say(DiploEvent.Refuse);
        }

        void Flash(Image img)
        {
            flash = img;
            flashTime = 1f;
        }

        void ConfirmWar()
        {
            var e = selected;
            if (!Diplomacy.CanDeclareWar(s, e)) return;
            bool ally = e.relation == Relation.Alliance, neutral = e.relation == Relation.Neutre;
            string broken = Loc.T(neutral ? "Vos flottes pourront attaquer leurs planètes, et les leurs les vôtres."
                : e.trade
                ? ally ? "L'alliance et l'accord commercial seront rompus." : "La paix et l'accord commercial seront rompus."
                : ally ? "L'alliance sera rompue." : "La paix sera rompue.");
            string after = neutral
                ? Human(e) ? Loc.F("{0} devra accepter la paix pour que les combats cessent.", e.commander)
                           : Loc.F("Les {0} vous en voudront, mais ce n'est pas une trahison.", Loc.T(e.name))
                : Loc.F("Les {0} ne vous feront plus confiance avant très longtemps, et les autres peuples se méfieront de vous.", Loc.T(e.name));
            var box = OpenModal(Loc.T("DÉCLARER LA GUERRE ?"), 440, "diplo_guerre", UIKit.Bad,
                $"<color=#{UIKit.Hex(SoftRed)}>{broken}</color>\n" + after);
            var row = ModalButtons(box);
            UIKit.Size(UISkin.Button(row, Loc.T("ANNULER"), CloseModal, fontSize: 28, wings: false), -1, -1, 1);
            var yes = UISkin.Button(row, Loc.T("CONFIRMER LA GUERRE"), () =>
            {
                CloseModal();
                float before = e.opinion;
                if (Orders.DeclareWar(s, e)) React(DiploEvent.GuerreDeclaree, before);
            }, fontSize: 28, wings: false);
            Redden(yes);
            UIKit.Size(yes, -1, -1, 1.35f);
        }

        /// <summary>Fiche d'un peuple : son histoire et sa façon de jouer.</summary>
        void PeopleSheet(EmpireData e)
        {
            var race = RaceCatalog.Of(e);
            var box = OpenModal(race.Name.ToUpperInvariant(), 600, "emblem_" + e.raceId, Color.white,
                $"<color=#{UIKit.Hex(UISkin.TextWarm)}>{race.Tagline}</color>\n{race.Lore}\n<size=14> </size>\n<color=#{UIKit.Hex(UIKit.Gold)}>{AiDoctrine.Get(e.raceId).Style}</color>");
            UIKit.Size(UISkin.Button(ModalButtons(box), Loc.T("RETOUR"), CloseModal, fontSize: 28, wings: false), -1, -1, 1);
        }

        RectTransform OpenModal(string title, float height, string icon, Color iconColor, string body)
        {
            CloseModal();
            var dim = UIKit.Overlay(root, new Color(0, 0, 0, 0.74f));
            UIKit.Stretch(dim.rectTransform, -260, -140, -260, -140);
            var away = dim.gameObject.AddComponent<Button>(); // un appui à côté annule
            away.transition = Selectable.Transition.None;
            away.onClick.AddListener(CloseModal);
            modal = dim.gameObject;
            var box = Img(dim.transform, "Box", "diplo_panneau", Color.white, true);
            box.raycastTarget = true;
            UIKit.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880, height));
            UIKit.Stretch(Img(box.transform, "Solid", null, new Color(0.035f, 0.042f, 0.06f, 0.97f)).rectTransform, 24, 24, 24, 24); // rien ne transparaît sous le texte
            var pic = Img(box.transform, "Icon", icon, iconColor);
            pic.preserveAspect = true;
            UIKit.Place(pic.rectTransform, new Vector2(0, 1), new Vector2(40, -30), new Vector2(84, 84));
            Line(box.transform, 30, 84, 40, UISkin.TextWarm, UISkin.FontTitle, TextAnchor.MiddleLeft, 148, 30).text = title;
            var text = UISkin.Text(box.transform, body, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBody);
            UIKit.Stretch(text.rectTransform, 44, 138, 44, 122);
            return box.rectTransform;
        }

        static RectTransform ModalButtons(RectTransform box)
        {
            var row = UIKit.NewRect(box, "Buttons");
            row.anchorMin = Vector2.zero;
            row.anchorMax = new Vector2(1, 0);
            row.offsetMin = new Vector2(34, 30);
            row.offsetMax = new Vector2(-34, 130);
            UIKit.HLayout(row, 20);
            return row;
        }

        void CloseModal()
        {
            if (modal != null) Destroy(modal);
            modal = null;
        }

        // ---------------------------------------------------------------- Au fil du temps

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            timer -= dt;
            if (timer <= 0)
            {
                timer = 0.25f;
                FollowGame();
            }
            if (selected == null) return;
            AnimatePortrait(dt);
            AnimateVoice(dt);

            if (shownOpinion != selected.opinion)
            {
                shownOpinion = Mathf.MoveTowards(shownOpinion, selected.opinion, dt * (6f + 2.5f * Mathf.Abs(selected.opinion - shownOpinion)));
                ShowOpinion();
            }
            if (deltaText.enabled || deltaTime > 0)
            {
                deltaTime -= dt;
                deltaText.enabled = deltaTime > 0;
                deltaText.canvasRenderer.SetAlpha(Mathf.Clamp01(deltaTime * 1.5f));
            }
            if (flash != null)
            {
                flashTime -= dt;
                flash.color = new Color(1, 1, 1, Mathf.Max(0, flashTime) * 0.55f * (0.5f + 0.5f * Mathf.Cos(flashTime * 18f)));
                if (flashTime <= 0) flash = null;
            }
        }

        /// <summary>La partie continue pendant l'appel : s'ils changent de position (offre, rupture, défaite), ils le disent.</summary>
        void FollowGame()
        {
            if (selected == null)
            {
                var first = Known.FirstOrDefault(); // premier contact pendant que l'écran est ouvert
                if (first != null) Select(first);
                return;
            }
            if (Signature() != signature)
            {
                string relation = pillText.text;
                bool hadOffer = offerCard.activeSelf;
                Refresh();
                if (pillText.text != relation || (offerCard.activeSelf && !hadOffer))
                {
                    CloseModal();
                    Say(DiploEvent.Accueil);
                }
            }
            if (offerCard.activeSelf) RefreshOfferTime();
        }

        void ShowOpinion()
        {
            // Remplie depuis le milieu (0) vers la gauche ou la droite.
            float x = 0.5f + shownOpinion / 200f;
            gaugeFill.anchorMin = new Vector2(Mathf.Min(0.5f, x), 0);
            gaugeFill.anchorMax = new Vector2(Mathf.Max(0.5f, x), 1);
            gaugeFill.offsetMin = new Vector2(-1, 6);
            gaugeFill.offsetMax = new Vector2(1, -6);
            int rounded = Mathf.RoundToInt(shownOpinion);
            if (rounded == shownRounded) return;
            shownRounded = rounded;
            var c = OpinionColor(shownOpinion);
            gaugeFillImage.color = Color.Lerp(c, Color.black, 0.12f);
            opinionText.color = c;
            opinionText.text = Loc.F("Opinion : {0}  {1:+0;-0;0}", Diplomacy.OpinionName(shownOpinion), rounded);
        }

        void AnimatePortrait(float dt)
        {
            portraitAge += dt;
            float t = Time.unscaledTime;
            bool alive = !gone.activeSelf, real = portraitBox.sizeDelta.x >= PortraitSize;
            // Apparition de la transmission, puis respiration lente.
            float appear = Mathf.SmoothStep(0, 1, portraitAge / 0.45f);
            portraitGroup.alpha = appear;
            float breath = alive ? Mathf.Sin(t * 1.1f) : 0;
            float zoom = 1f + 0.008f * breath + 0.03f * (1 - appear);
            portraitBox.localScale = new Vector3(zoom, zoom, 1);
            lift = Mathf.Lerp(lift, offerCard.activeSelf ? 48 : 0, 1 - Mathf.Exp(-6f * dt)); // l'encart de proposition ne cache pas le visage
            portraitBox.anchoredPosition = new Vector2(Mathf.Sin(t * 0.31f) * 4f, (real ? -0.4f * PortraitSize : -270) + lift + breath * 2f);
            scanLines.uvRect = new Rect(0, t * 0.12f % 1f, 1, 13);
            scanBand.anchoredPosition = new Vector2(0, 150 - t * 70f % 1000f);
        }

        void AnimateVoice(float dt)
        {
            if (talking)
            {
                typed += dt * TypeSpeed;
                typewriter.Show(typed / Mathf.Max(1, speech.text.Length));
                talking = typed < speech.text.Length;
            }
            float t = Time.unscaledTime;
            for (int i = 0; i < voice.Length; i++)
            {
                float now = voice[i].localScale.y;
                float target = talking ? 0.25f + 0.75f * Mathf.Abs(Mathf.Sin(t * (7f + i * 1.7f) + i * 2.1f)) : 0.14f;
                if (now != target) voice[i].localScale = new Vector3(1, Mathf.MoveTowards(now, target, dt * 7f), 1);
            }
        }

        /// <summary>Choisit un peuple (aussi utilisé par l'outil de captures automatiques).</summary>
        public void DebugSelect(EmpireData e) => Select(e);
    }

    /// <summary>Image dont les côtés et le bas s'effacent en fondu (portrait opaque posé sur le décor).</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class FadedImage : MaskableGraphic
    {
        const int Cells = 20;
        Texture texture;
        float fade = 0.2f;
        bool fadeTop;

        public override Texture mainTexture => texture != null ? texture : base.mainTexture;

        /// <summary>fadeWidth : largeur du fondu, en part de l'image ; top : estompe aussi le haut.</summary>
        public void SetTexture(Texture t, float fadeWidth, bool top = false)
        {
            fadeTop = top;
            texture = t;
            fade = fadeWidth;
            SetAllDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (texture == null) return;
            var r = GetPixelAdjustedRect();
            for (int y = 0; y <= Cells; y++)
                for (int x = 0; x <= Cells; x++)
                {
                    float u = x / (float)Cells, v = y / (float)Cells;
                    Color c = color;
                    // Le haut reste net quand il touche le bord de l'écran.
                    c.a *= Mathf.SmoothStep(0, 1, Mathf.Min(u, 1 - u) / fade) * Mathf.SmoothStep(0, 1, (fadeTop ? Mathf.Min(v, 1 - v) : v) / fade);
                    vh.AddVert(new Vector3(r.x + r.width * u, r.y + r.height * v), c, new Vector2(u, v));
                }
            for (int y = 0; y < Cells; y++)
                for (int x = 0; x < Cells; x++)
                {
                    int i = y * (Cells + 1) + x;
                    vh.AddTriangle(i, i + Cells + 1, i + Cells + 2);
                    vh.AddTriangle(i, i + Cells + 2, i + 1);
                }
        }
    }

    /// <summary>Effet machine à écrire : cache la fin du texte sans le changer (les mots ne sautent pas de ligne, aucune allocation).</summary>
    [RequireComponent(typeof(Text))]
    public class Typewriter : BaseMeshEffect
    {
        float shown = 1;

        public void Show(float part)
        {
            part = Mathf.Clamp01(part);
            if (part == shown) return;
            shown = part;
            graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || shown >= 1) return;
            var v = new UIVertex();
            for (int i = Mathf.CeilToInt(vh.currentVertCount / 4 * shown) * 4; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                v.color.a = 0;
                vh.SetUIVertex(v, i);
            }
        }
    }
}
