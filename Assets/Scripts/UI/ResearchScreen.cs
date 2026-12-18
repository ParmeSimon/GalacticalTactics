using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GalacticTactics.Core;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Recherche de l'empire : un onglet par domaine et, dessous, uniquement les technologies que le joueur peut
    /// débloquer (Research.Available). Ni technologies verrouillées, ni technologies déjà connues.
    /// Toucher une carte affiche son détail en bas, avec le bouton pour la rechercher ou l'arrêter.
    /// </summary>
    public class ResearchScreen : MonoBehaviour
    {
        const float CardMinW = 400f, CardH = 246f, Gap = 14f, DetailH = 124f, ScrollW = 10f;
        const float CardPad = 30f, PicSize = 122f;
        const float NoticeH = 112f;      // bandeau « construisez un centre… »
        const float SlowRefresh = 0.2f;  // textes qui défilent (durées) : 5 fois par seconde suffisent

        static readonly Color BarBack = new(0.02f, 0.025f, 0.04f, 0.95f);
        static readonly TechCategory[] Categories = (TechCategory[])Enum.GetValues(typeof(TechCategory));

        /// <summary>Éléments d'une carte mis à jour sans la reconstruire.</summary>
        class CardView
        {
            public TechDef Tech;
            public RectTransform Rect;
            public GameObject Ring;
            public Text Left, Right;
            public Image Bar;       // null si la recherche n'a jamais commencé
        }

        class TabView
        {
            public TechCategory Category;
            public Text Status;
            public GameObject BarRoot;
            public Image Bar;
        }

        GameState s;
        EmpireData e;
        Action onClose;

        TechCategory tab;
        TechDef selected;
        RectTransform tabsRow, area, viewport, content, detail, notice;
        ScrollRect scroll;
        readonly List<CardView> cards = new();
        readonly List<TabView> tabs = new();
        string gridSignature;
        float laidOutWidth, laidOutHeight, timer;

        // Détail affiché en bas.
        TechDef detailFor;      // null : à reconstruire
        Text detailInfo, detailLast;
        Button startButton;     // null pendant la recherche de la technologie affichée

        public static ResearchScreen Create(Transform parent, GameState s, Action onClose)
        {
            var overlay = UIKit.Overlay(parent, new Color(0, 0, 0, 0.7f));
            overlay.name = "Research";
            var screen = overlay.gameObject.AddComponent<ResearchScreen>();
            screen.s = s;
            screen.e = s.Player;
            screen.onClose = onClose;
            screen.Build(overlay.rectTransform);
            return screen;
        }

        // ---------------- Construction ----------------

        void Build(RectTransform root)
        {
            var panel = UISkin.Panel(root, "Panel");
            UIKit.Stretch(panel.rectTransform, 12, 8, 12, 8);
            var inner = UIKit.Stretch(UIKit.NewRect(panel.transform, "Inner"), 26, 18, 26, 18);

            // En-tête : les trois domaines et fermer.
            var head = UIKit.NewRect(inner, "Head");
            FromTop(head, 0, UIMetrics.MinTouch, 0);
            UIKit.HLayout(head, UIMetrics.TouchGap);
            tabsRow = UIKit.NewRect(head, "Tabs");
            UIKit.Size(tabsRow, -1, -1, 1);
            UIKit.HLayout(tabsRow, UIMetrics.TouchGap);
            UIKit.Size(UISkin.Button(head, Loc.T("FERMER"), () => onClose?.Invoke(), fontSize: 26, wings: false), -1, 170);

            // Grille des technologies disponibles (défilement vertical).
            area = UIKit.NewRect(inner, "Grid");
            viewport = UIKit.Stretch(UIKit.NewRect(area, "Viewport"));
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear; // pour recevoir le glisser
            content = UIKit.NewRect(viewport, "Content");
            FromTop(content, 0, 0, 0);
            scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            BuildScrollbar();

            // Détail de la technologie choisie.
            var det = UISkin.Panel(inner, "Detail");
            detail = det.rectTransform;
            FromBottom(detail, 0, DetailH, 0);
            UIKit.HLayout(det, 18).padding = new RectOffset(36, 30, 14, 14);

            ShowTab(FirstTab());
        }

        /// <summary>Repère de défilement : sans lui, rien ne dit qu'il y a d'autres cartes plus bas.</summary>
        void BuildScrollbar()
        {
            var track = UIKit.Panel(area, BarBack, "Scrollbar");
            track.raycastTarget = false;
            var rt = track.rectTransform;
            rt.anchorMin = new Vector2(1, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(1, 0.5f);
            rt.sizeDelta = new Vector2(ScrollW, 0);
            var handle = UIKit.Panel(rt, new Color(0.55f, 0.52f, 0.46f), "Handle");
            handle.raycastTarget = false;
            UIKit.Stretch(handle.rectTransform);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.transition = Selectable.Transition.None;
            bar.handleRect = handle.rectTransform;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        /// <summary>Domaine de la recherche en cours, sinon le premier qui a quelque chose à proposer.</summary>
        TechCategory FirstTab()
        {
            var running = Research.Get(e.researching);
            if (running != null) return running.Category;
            foreach (var c in Categories)
                if (Research.Available(s, e, c).Any()) return c;
            foreach (var c in Categories)
                if (Research.WaitingForCentres(s, e, c).Any()) return c;
            return TechCategory.Urbain;
        }

        void ShowTab(TechCategory c)
        {
            tab = c;
            selected = null;
            scroll.StopMovement();
            content.anchoredPosition = Vector2.zero;
            BuildTabs();
            RebuildGrid();
        }

        // ---------------- Onglets ----------------

        void BuildTabs()
        {
            UIKit.Clear(tabsRow);
            tabs.Clear();
            foreach (var cat in Categories)
            {
                var c = cat;
                bool current = c == tab;
                var b = UISkin.Button(tabsRow, "", () => { if (tab != c) ShowTab(c); }, primary: current, wings: false);
                UIKit.Size(b, -1, -1, 1);

                var emblem = Picture(b.transform, EmblemSprite(c));
                UIKit.Place(emblem.rectTransform, new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(74, 74));
                var name = UISkin.Text(b.transform, Research.CategoryName(c).ToUpperInvariant(), 30,
                    current ? UISkin.TextWarm : UISkin.TextSteel, UISkin.FontBold);
                FromTop(name.rectTransform, 10, 40, 102, 14);
                var status = UISkin.Text(b.transform, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBold);
                status.horizontalOverflow = HorizontalWrapMode.Overflow;
                FromTop(status.rectTransform, 46, 30, 102, 14);

                var (back, fill) = Bar(b.transform);
                FromBottom(back, 11, 9, 102, 26);
                tabs.Add(new TabView { Category = c, Status = status, BarRoot = back.gameObject, Bar = fill });
            }
        }

        /// <summary>Sous le nom du domaine : son niveau et ce qu'il propose, ou la recherche qui s'y déroule.</summary>
        void RefreshTabs()
        {
            var running = Research.Get(e.researching);
            foreach (var t in tabs)
            {
                int level = Research.Level(s, e, t.Category);
                string centres = level == 0 ? Loc.T("Aucun centre") : level == 1 ? Loc.T("1 centre") : Loc.F("{0} centres", level);
                bool active = running != null && running.Category == t.Category;
                t.BarRoot.SetActive(active);
                if (active)
                {
                    bool stalled = Stalled();
                    string state = stalled ? Loc.T("En attente") : Loc.F("En cours {0}", GameConfig.Duration(Research.SecondsLeft(s, e)));
                    t.Status.text = $"{centres}  •  <color=#{UIKit.Hex(stalled ? UIKit.Bad : UIKit.Gold)}>{state}</color>";
                    continue;
                }
                int count = Research.Available(s, e, t.Category).Count();
                t.Status.text = count > 0 ? $"{centres}  •  <color=#{UIKit.Hex(UIKit.Gold)}>{Loc.F("{0} à découvrir", count)}</color>"
                              : AllKnown(t.Category) ? Loc.T("Tout est découvert") : centres;
            }
        }

        // ---------------- Grille ----------------

        /// <summary>Ce que la grille affiche : elle n'est reconstruite que si la liste ou l'état d'une carte change.</summary>
        string GridSignature()
        {
            var sb = new StringBuilder();
            foreach (var c in Categories) sb.Append(Research.Level(s, e, c)).Append('/');
            sb.Append(e.techs.Count).Append('|').Append(e.researching);
            foreach (var id in e.pausedTechs) sb.Append(',').Append(id);
            return sb.ToString();
        }

        void RebuildGrid()
        {
            gridSignature = GridSignature();
            var techs = Research.Available(s, e, tab).OrderBy(t => t.Cost).ToList();

            // Garde la sélection ; si elle vient d'être découverte, passe à ce qu'elle ouvre.
            if (selected == null || !techs.Contains(selected))
            {
                var done = selected;
                selected = techs.FirstOrDefault(t => t.Id == e.researching)
                           ?? (done != null ? techs.FirstOrDefault(t => t.Requires.Contains(done.Id)) : null)
                           ?? techs.FirstOrDefault();
            }

            UIKit.Clear(content);
            cards.Clear();
            notice = null;
            detail.gameObject.SetActive(techs.Count > 0);
            UIKit.Stretch(area, 0, techs.Count > 0 ? DetailH + 10 : 0, 0, UIMetrics.MinTouch + 10);

            if (techs.Count == 0) EmptyDomain();
            else
            {
                foreach (var t in techs) cards.Add(Card(t));
                var message = NextStep();
                if (message != null) notice = Notice(message);
            }
            laidOutWidth = 0; // à replacer
            LayoutGrid();
            detailFor = null;
            RefreshLive(true);
        }

        /// <summary>Place les cartes selon la largeur de l'écran (3 colonnes en 16:9, 4 sur un écran très allongé).</summary>
        void LayoutGrid()
        {
            Canvas.ForceUpdateCanvases();
            float full = viewport.rect.width, height = viewport.rect.height;
            if (full <= 0 || (Mathf.Approximately(full, laidOutWidth) && Mathf.Approximately(height, laidOutHeight))) return;
            laidOutWidth = full;
            laidOutHeight = height;
            if (cards.Count == 0)
            {
                content.sizeDelta = new Vector2(0, height);
                return;
            }
            float width = full - ScrollW - 8;
            int cols = Mathf.Max(1, Mathf.FloorToInt((width + Gap) / (CardMinW + Gap)));
            float w = (width - (cols - 1) * Gap) / cols;
            for (int i = 0; i < cards.Count; i++)
                UIKit.Place(cards[i].Rect, new Vector2(0, 1), new Vector2(i % cols * (w + Gap), -(i / cols) * (CardH + Gap)), new Vector2(w, CardH));
            float total = ((cards.Count - 1) / cols + 1) * (CardH + Gap) - Gap;
            if (notice != null)
            {
                UIKit.Place(notice, new Vector2(0, 1), new Vector2(0, -total - Gap), new Vector2(width, NoticeH));
                total += Gap + NoticeH;
            }
            content.sizeDelta = new Vector2(0, total);
            // La position de défilement est gardée, dans les limites du nouveau contenu.
            ScrollTo(content.anchoredPosition.y);
        }

        void ScrollTo(float y) =>
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(y, 0, Mathf.Max(0, content.sizeDelta.y - viewport.rect.height)));

        CardView Card(TechDef t)
        {
            bool running = e.researching == t.Id;
            bool started = running || Research.Progress(e, t) > 0;
            var state = running ? TechCardState.EnCours : started ? TechCardState.Arretee : TechCardState.Disponible;

            var frame = UIKit.NewRect(content, "Tech_" + t.Id).gameObject.AddComponent<Image>();
            var skin = ResearchSkin.CardFrame(tab, state);
            frame.sprite = skin != null ? skin : UISkin.Sprite("panel");
            frame.type = Image.Type.Sliced;
            if (skin == null && running) frame.color = new Color(1f, 0.86f, 0.6f);
            var button = frame.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => Select(t));

            // Carte choisie : liseré ivoire lumineux sur le bord (le cadre doré, lui, signale la recherche en cours).
            var ring = UIKit.NewRect(frame.transform, "Ring").gameObject.AddComponent<Image>();
            ring.sprite = SelectionRing;
            ring.type = Image.Type.Sliced;
            ring.raycastTarget = false;
            UIKit.Stretch(ring.rectTransform);

            var name = UISkin.Text(frame.transform, t.Name, 30, running ? UISkin.TextWarm : Color.white, UISkin.FontBold);
            FromTop(name.rectTransform, 14, 38, CardPad + 8, CardPad);
            UIKit.Place(Picture(frame.transform, TechSprite(t)).rectTransform, new Vector2(0, 1), new Vector2(CardPad - 4, -56), new Vector2(PicSize, PicSize));
            var effect = UISkin.Text(frame.transform, Effect(t, true), UIMetrics.TextMin, UISkin.TextSteel);
            effect.lineSpacing = 0.88f;
            UIKit.Stretch(effect.rectTransform, CardPad + PicSize + 8, 60, CardPad - 10, 50);

            var view = new CardView { Tech = t, Rect = frame.rectTransform, Ring = ring.gameObject };
            if (started)
            {
                var (back, fill) = Bar(frame.transform);
                FromBottom(back, 50, 12, CardPad);
                view.Bar = fill;
            }
            else
            {
                // Filet de la couleur du domaine, à la place de la barre de progression.
                var line = UIKit.NewRect(frame.transform, "Line").gameObject.AddComponent<Image>();
                var accent = ResearchSkin.Accent(tab);
                line.color = new Color(accent.r, accent.g, accent.b, 0.35f);
                line.raycastTarget = false;
                FromBottom(line.rectTransform, 54, 2, CardPad);
            }
            view.Left = UISkin.Text(frame.transform, "", 26, UISkin.TextWarm, UISkin.FontBold);
            view.Right = UISkin.Text(frame.transform, "", 26, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleRight);
            foreach (var text in new[] { view.Left, view.Right })
            {
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                FromBottom(text.rectTransform, 14, 34, CardPad);
            }
            return view;
        }

        /// <summary>Bandeau sous les cartes : comment ouvrir la suite du domaine.</summary>
        RectTransform Notice(string message)
        {
            var bg = UISkin.Panel(content, "Notice");
            bg.raycastTarget = false;
            UIKit.HLayout(bg, 20).padding = new RectOffset(20, 20, 8, 8);
            UIKit.Size(Picture(bg.transform, CentreSprite(tab)), -1, 110);
            UIKit.Size(UISkin.Text(bg.transform, message, 28, UISkin.TextWarm, UISkin.FontBold), -1, -1, 1);
            return bg.rectTransform;
        }

        /// <summary>Rien à rechercher ici : une grande image et la marche à suivre.</summary>
        void EmptyDomain()
        {
            bool done = AllKnown(tab);
            var box = UIKit.Stretch(UIKit.NewRect(content, "Empty"), 60, 0, 60, 0);
            UIKit.VLayout(box, 12, 0, TextAnchor.MiddleCenter);
            UIKit.Size(Picture(box, done ? EmblemSprite(tab) : CentreSprite(tab)), 260);
            UIKit.Size(UISkin.Text(box, done ? Loc.T("DOMAINE MAÎTRISÉ") : Loc.T("AUCUNE RECHERCHE POSSIBLE ICI"), 40, UISkin.TextWarm,
                UISkin.FontTitle, TextAnchor.MiddleCenter), 60);
            UIKit.Size(UISkin.Text(box, NextStep(), UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleCenter), 80);
        }

        bool AllKnown(TechCategory c) => Research.Techs.All(t => t.Category != c || Research.Knows(e, t.Id));

        /// <summary>
        /// Une phrase sur la suite du domaine, sans nommer les technologies verrouillées.
        /// Null quand il n'y a rien d'utile à dire (les recherches proposées suffiront à ouvrir la suite).
        /// </summary>
        string NextStep()
        {
            if (AllKnown(tab)) return Loc.T("Tout est découvert dans ce domaine.");
            var waiting = Research.WaitingForCentres(s, e, tab).ToList();
            if (waiting.Count > 0)
            {
                int level = Research.Level(s, e, tab), need = waiting.Min(t => t.Level);
                int count = waiting.Count(t => t.Level == need);
                string centre = GameConfig.Buildings[Research.CentreOf(tab)].Name; // le nom du menu de construction
                string build = need - level > 1 ? Loc.F("Construisez {0} centres de plus ({1})", need - level, centre)
                             : level == 0 ? Loc.F("Construisez un {0}", centre)
                             : Loc.F("Construisez un {0}e {1}", need, centre);
                return count > 1 ? Loc.F("{0} pour ouvrir {1} nouvelles technologies.", build, count) : Loc.F("{0} pour ouvrir {1} nouvelle technologie.", build, count);
            }
            if (Research.Available(s, e, tab).Any()) return null;
            return Loc.T("La suite de ce domaine dépend de vos recherches dans les autres domaines.");
        }

        // ---------------- Mise à jour ----------------

        void Update()
        {
            if (!Mathf.Approximately(viewport.rect.width, laidOutWidth) || !Mathf.Approximately(viewport.rect.height, laidOutHeight)) LayoutGrid();
            timer -= Time.unscaledDeltaTime;
            bool slow = timer <= 0;
            if (slow)
            {
                timer = SlowRefresh;
                if (GridSignature() != gridSignature) { RebuildGrid(); return; } // recherche terminée, centre construit…
            }
            RefreshLive(slow);
        }

        /// <summary>Barres à chaque image ; textes (durées, coûts) à un rythme plus lent.</summary>
        void RefreshLive(bool texts)
        {
            foreach (var t in tabs) Fill(t.Bar, Research.Progress(e));
            foreach (var c in cards)
                if (c.Bar != null) Fill(c.Bar, Research.Progress(e, c.Tech));
            if (!texts) return;
            RefreshTabs();
            foreach (var c in cards) RefreshCard(c);
            RefreshDetail();
        }

        void RefreshCard(CardView c)
        {
            var t = c.Tech;
            c.Ring.SetActive(t == selected);
            float progress = Research.Progress(e, t);
            if (e.researching == t.Id)
            {
                bool stalled = Stalled();
                c.Left.text = stalled ? Loc.T("EN ATTENTE") : Loc.F("EN COURS  {0}", Percent(progress));
                c.Left.color = stalled ? UIKit.Bad : UIKit.Gold;
                c.Right.text = stalled ? Percent(progress) : GameConfig.Duration(TimeLeft(t));
                return;
            }
            c.Left.text = progress > 0 ? Loc.F("Arrêtée à {0}", Percent(progress)) : GameConfig.Money(t.Cost);
            c.Left.color = progress > 0 ? UISkin.TextSteel : UISkin.TextWarm;
            c.Right.text = progress > 0 ? Loc.F("reste {0}", GameConfig.Duration(TimeLeft(t))) : GameConfig.Duration(TimeLeft(t));
        }

        void Select(TechDef t)
        {
            selected = t;
            RefreshLive(true);
        }

        // ---------------- Détail ----------------

        void RefreshDetail()
        {
            var t = selected;
            if (t == null) return;
            if (detailFor != t) BuildDetail(t);
            bool running = e.researching == t.Id;
            bool can = Research.CanResearch(s, e, t, out var why);
            if (startButton != null) startButton.interactable = can;

            string costTime = $"{GameConfig.Money(Research.CostLeft(e, t))}  •  {GameConfig.Duration(TimeLeft(t))}";
            detailInfo.text = Research.Progress(e, t) > 0 ? Loc.F("Reste {0}", costTime) : costTime;

            // Dernière ligne : ce qui bloque, sinon ce que la technologie ouvre ensuite.
            var current = Research.Get(e.researching);
            if (running && Stalled())
                Last(e.money <= 0 ? Loc.T("En attente : vos caisses sont vides.") : Loc.T("En attente : il manque des centres de recherche."), UIKit.Bad);
            else if (!running && current != null)
                Last(Stalled()
                    ? Loc.F("Une seule recherche à la fois : {0} ({1}) est en attente.", current.Name, Research.CategoryName(current.Category))
                    : Loc.F("Une seule recherche à la fois : {0} ({1}) se termine dans {2}.", current.Name, Research.CategoryName(current.Category), GameConfig.Duration(Research.SecondsLeft(s, e))), UIKit.Gold);
            else if (!running && !can)
                Last(why, UIKit.Bad);
            else
            {
                var next = Research.LeadsTo(t).Where(x => !Research.Knows(e, x.Id)).Select(x => x.Name).ToList();
                Last(next.Count == 0 ? "" : Loc.F("Mène à : {0}", string.Join(", ", next.Take(3)) + (next.Count > 3 ? $" (+{next.Count - 3})" : "")), UISkin.TextDim);
            }
        }

        void Last(string text, Color color)
        {
            detailLast.gameObject.SetActive(text != ""); // sans cette ligne, les deux autres se recentrent
            detailLast.text = text;
            detailLast.color = color;
        }

        void BuildDetail(TechDef t)
        {
            detailFor = t;
            startButton = null;
            UIKit.Clear(detail);

            var box = UIKit.NewRect(detail, "Text");
            UIKit.Size(box, -1, -1, 1);
            UIKit.VLayout(box, 0, 0, TextAnchor.MiddleLeft);
            var top = UIKit.Row(box, 36, 24);
            top.GetComponent<LayoutElement>().flexibleHeight = 0;
            UISkin.Text(top, t.Name.ToUpperInvariant(), 28, UISkin.TextWarm, UISkin.FontTitle).horizontalOverflow = HorizontalWrapMode.Overflow;
            detailInfo = UISkin.Text(top, "", 26, UISkin.TextSteel, UISkin.FontBold);
            detailInfo.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.Size(UISkin.Text(box, Effect(t, false), UIMetrics.TextMin, UISkin.TextSteel), 30);
            detailLast = UISkin.Text(box, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBold);
            UIKit.Size(detailLast, 30);

            if (e.researching == t.Id)
                UIKit.Size(UISkin.Button(detail, Loc.T("ARRÊTER"), () => { Orders.StopResearch(s); RebuildGrid(); }, fontSize: 28, wings: false), -1, 250);
            else
            {
                startButton = UISkin.Button(detail, Loc.T("RECHERCHER"), () => { if (Orders.StartResearch(s, t)) RebuildGrid(); }, primary: true, fontSize: 28, wings: false);
                UIKit.Size(startButton, -1, 250);
            }
        }

        // ---------------- Outils ----------------

        bool Stalled() => Research.IsStalled(s, e);
        static string Percent(float p) => $"{Mathf.FloorToInt(p * 100)} %";

        /// <summary>Durée réelle restante d'une technologie, avec les centres actuels et l'avancement déjà acquis.</summary>
        float TimeLeft(TechDef t)
        {
            float speed = Research.Speed(s, e, t);
            return speed <= 0 ? float.PositiveInfinity : t.Seconds * (1 - Research.Progress(e, t)) / speed;
        }

        /// <summary>
        /// Ce que fait une technologie, sans la phrase « Demande… » : tout ce qui est affiché ici a déjà ses prérequis.
        /// En version courte (cartes), seulement la première phrase.
        /// </summary>
        static string Effect(TechDef t, bool brief)
        {
            string text = t.Description.Replace(" M hab", "\u00A0M\u00A0hab"); // jamais « 16 » et « M hab. » sur deux lignes
            // Phrase des prérequis, selon la langue : « . Demande … », « . Requires … », « . … 필요. » (toujours la dernière).
            bool korean = Loc.Current == Language.Korean;
            int cut = korean
                ? (text.EndsWith(" 필요.", StringComparison.Ordinal) ? text.LastIndexOf(". ", text.Length - 2, StringComparison.Ordinal) : -1)
                : text.IndexOf(Loc.Current == Language.English ? ". Requires" : ". Demande", StringComparison.Ordinal);
            if (cut >= 0) text = text.Substring(0, cut + 1);
            for (int i = 0; brief && i + 2 < text.Length; i++)
                if (text[i] == '.' && text[i + 1] == ' ' && (korean ? !char.IsWhiteSpace(text[i + 2]) : char.IsUpper(text[i + 2]))) return text.Substring(0, i + 1);
            return text;
        }

        /// <summary>Illustration de la technologie ; à défaut, le bâtiment ou le vaisseau débloqué, puis l'emblème du domaine.</summary>
        static Sprite TechSprite(TechDef t)
        {
            var pic = ResearchSkin.Icon(t);
            if (pic == null && t.Buildings.Length > 0) pic = UISkin.Sprite("bat_" + GameConfig.Buildings[t.Buildings[0]].Sprite);
            if (pic == null && t.Units.Length > 0 && GameConfig.Units[t.Units[0]].Icon != null) pic = UISkin.Sprite("vaisseau_" + GameConfig.Units[t.Units[0]].Icon);
            return pic != null ? pic : EmblemSprite(t.Category);
        }

        static Sprite EmblemSprite(TechCategory c)
        {
            var emblem = ResearchSkin.CategoryIcon(c);
            return emblem != null ? emblem : CentreSprite(c);
        }

        static Sprite CentreSprite(TechCategory c) => UISkin.Sprite("bat_" + GameConfig.Buildings[Research.CentreOf(c)].Sprite);

        static Image Picture(Transform parent, Sprite sprite)
        {
            var img = UIKit.NewRect(parent, "Picture").gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Barre de progression : rainure sombre et remplissage doré (voir Fill).</summary>
        static (RectTransform back, Image fill) Bar(Transform parent)
        {
            var back = UIKit.Panel(parent, BarBack, "Bar");
            back.raycastTarget = false;
            var fill = UIKit.NewRect(back.transform, "Fill").gameObject.AddComponent<Image>();
            fill.color = UIKit.Gold;
            fill.raycastTarget = false;
            UIKit.Stretch(fill.rectTransform, 2, 2, 2, 2);
            var shine = UIKit.NewRect(fill.transform, "Shine").gameObject.AddComponent<Image>(); // reflet sur la moitié haute
            shine.color = new Color(1f, 1f, 1f, 0.3f);
            shine.raycastTarget = false;
            UIKit.Stretch(shine.rectTransform).anchorMin = new Vector2(0, 0.55f);
            return (back.rectTransform, fill);
        }

        static Sprite selectionRing;

        /// <summary>Liseré de sélection étirable : trait clair aux coins coupés, avec une lueur vers l'intérieur.</summary>
        static Sprite SelectionRing
        {
            get
            {
                if (selectionRing != null) return selectionRing;
                const int size = 128, border = 56;   // 2 pixels par unité d'écran
                const float cut = 28f, line = 6f, glow = 36f;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        // Distance au bord droit le plus proche, puis au coin coupé.
                        float dx = Mathf.Min(x + 0.5f, size - x - 0.5f), dy = Mathf.Min(y + 0.5f, size - y - 0.5f);
                        float d = Mathf.Min(Mathf.Min(dx, dy), (dx + dy - cut) * 0.7071f);
                        float stroke = Mathf.Clamp01(d + 0.5f) * Mathf.Clamp01(line - d + 0.5f);
                        float halo = d > 0 ? 0.45f * Mathf.Pow(Mathf.Clamp01(1 - (d - line) / glow), 2) : 0;
                        pixels[y * size + x] = new Color(1f, 0.94f, 0.8f, Mathf.Max(stroke, halo));
                    }
                tex.SetPixels(pixels);
                tex.Apply();
                return selectionRing = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 200, 0,
                    SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            }
        }

        static void Fill(Image bar, float progress) => bar.rectTransform.anchorMax = new Vector2(progress, 1);

        /// <summary>Bande horizontale à une distance donnée du haut (right &lt; 0 : même marge qu'à gauche).</summary>
        static void FromTop(RectTransform rt, float top, float height, float left, float right = -1)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(left, -top - height);
            rt.offsetMax = new Vector2(right < 0 ? -left : -right, -top);
        }

        /// <summary>Bande horizontale à une distance donnée du bas.</summary>
        static void FromBottom(RectTransform rt, float bottom, float height, float left, float right = -1)
        {
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(right < 0 ? -left : -right, bottom + height);
        }

        // ---------------- Accès direct (radars, captures automatiques) ----------------

        /// <summary>
        /// Ouvre le domaine d'une technologie et la choisit si elle est affichée. Verrouillée ou déjà connue,
        /// elle n'a pas de carte : on montre simplement son domaine.
        /// </summary>
        public void DebugSelect(string id)
        {
            var t = Research.Get(id);
            if (t == null) return;
            if (t.Category != tab) ShowTab(t.Category);
            var card = cards.FirstOrDefault(c => c.Tech == t);
            if (card == null) return;
            Select(t);
            LayoutGrid();
            ScrollTo(-card.Rect.anchoredPosition.y + (CardH - viewport.rect.height) * 0.5f);
        }
    }
}
