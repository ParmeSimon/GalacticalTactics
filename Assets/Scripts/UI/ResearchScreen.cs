using System;
using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Arbre de recherche de l'empire : technologies civiles et militaires, reliées à leurs prérequis.
    /// Toucher une technologie affiche son détail en bas, avec le bouton pour la rechercher.
    /// </summary>
    public class ResearchScreen : MonoBehaviour
    {
        // Cartes plus serrées pour voir davantage de l'arbre sur un téléphone.
        const float CardW = 270f, CardH = 112f, ColW = 316f, RowH = 132f, Margin = 16f, LabelW = 8f, DetailH = 100f;

        static readonly Color KnownColor = new(0.1f, 0.24f, 0.16f, 0.97f);
        static readonly Color ActiveColor = new(0.34f, 0.25f, 0.08f, 0.98f);
        static readonly Color AvailableColor = new(0.1f, 0.15f, 0.3f, 0.97f);
        static readonly Color LockedColor = new(0.07f, 0.08f, 0.12f, 0.95f);

        GameState s;
        EmpireData e;
        Action onClose;

        RectTransform tree, viewportRect;
        RectTransform detail;
        TechDef selected;
        string signature;
        TechCategory tab = TechCategory.Urbain;   // domaine affiché : urbain, spatial ou terrestre
        RectTransform tabsRow;
        ScrollRect scroll;
        readonly Dictionary<string, (Image frame, Text state, Outline ring, RectTransform fill)> cards = new();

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

        void Build(RectTransform root)
        {
            var panel = UISkin.Panel(root, "Panel");
            UIKit.Stretch(panel.rectTransform, 12, 8, 12, 8);
            var inner = UIKit.Stretch(UIKit.NewRect(panel.transform, "Inner"), 26, 18, 26, 16);

            // Une seule ligne d'en-tête : les trois domaines (avec leur niveau) et fermer.
            // La recherche en cours s'affiche directement sur sa carte (barre de progression + temps).
            var head = UIKit.NewRect(inner, "Head");
            UIKit.HLayout(head, UIMetrics.TouchGap);
            Band(head, 0, UIMetrics.MinTouch);
            tabsRow = UIKit.NewRect(head, "Tabs");
            UIKit.Size(tabsRow, -1, -1, 1);
            UIKit.HLayout(tabsRow, UIMetrics.TouchGap);
            UIKit.Size(UISkin.Button(head, "FERMER", () => onClose?.Invoke(), fontSize: 26, wings: false), -1, 170);

            // Arbre du domaine choisi (défilant dans les deux sens).
            var area = UIKit.NewRect(inner, "TreeArea");
            UIKit.Stretch(area, 0, DetailH + 8, 0, UIMetrics.MinTouch + 8);
            var viewport = UIKit.Stretch(UIKit.NewRect(area, "Viewport"));
            viewportRect = viewport;
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            tree = UIKit.NewRect(viewport, "Tree");
            tree.anchorMin = tree.anchorMax = new Vector2(0, 1);
            tree.pivot = new Vector2(0, 1);
            scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = tree;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            // Détail de la technologie choisie.
            var det = UIKit.Panel(inner, UIKit.CardColor, "Detail");
            detail = det.rectTransform;
            detail.anchorMin = new Vector2(0, 0);
            detail.anchorMax = new Vector2(1, 0);
            detail.pivot = new Vector2(0.5f, 0);
            detail.offsetMin = Vector2.zero;
            detail.offsetMax = new Vector2(0, DetailH);
            UIKit.HLayout(det, 16, 8).padding = new RectOffset(20, 8, 6, 6);

            var running = Research.Get(e.researching);
            ShowTab(running != null ? running.Category : TechCategory.Urbain);
        }

        IEnumerable<TechDef> TabTechs => Research.Techs.Where(t => t.Category == tab);

        /// <summary>Affiche l'arbre d'un domaine : urbain, spatial ou terrestre.</summary>
        void ShowTab(TechCategory c)
        {
            tab = c;
            UIKit.Clear(tabsRow);
            foreach (TechCategory cat in Enum.GetValues(typeof(TechCategory)))
            {
                var k = cat;
                // Le niveau du domaine (nombre de centres) remplace l'ancienne ligne « Niveaux techniques ».
                string label = $"{Research.CategoryName(cat).ToUpperInvariant()}  {Research.Level(s, e, cat)}";
                var b = UISkin.Button(tabsRow, label, () => ShowTab(k), primary: cat == tab, fontSize: 26, wings: false);
                UIKit.Size(b, -1, -1, 1);
            }

            UIKit.Clear(tree);
            cards.Clear();
            var techs = TabTechs.ToList();
            int tiers = techs.Max(t => t.Level) + 1;
            int rows = techs.Max(t => t.Row) + 1;
            tree.sizeDelta = new Vector2(LabelW + tiers * ColW + Margin, rows * RowH + Margin);
            tree.anchoredPosition = Vector2.zero;
            BuildTree();

            var running = Research.Get(e.researching);
            var first = techs.FirstOrDefault(t => Research.CanResearch(s, e, t, out _)) ?? techs.FirstOrDefault(t => !Research.Knows(e, t.Id)) ?? techs[0];
            Select(running != null && running.Category == tab ? running : first);
            Refresh(true);
        }

        static Color CategoryColor(TechCategory c) => c switch
        {
            TechCategory.Urbain => new Color(0.55f, 0.85f, 0.9f),
            TechCategory.Spatial => new Color(0.65f, 0.7f, 1f),
            TechCategory.Terrestre => new Color(1f, 0.65f, 0.5f),
            _ => new Color(1f, 0.65f, 0.5f),
        };

        /// <summary>Bande pleine largeur, à une distance donnée du haut.</summary>
        static void Band(RectTransform rt, float top, float height)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(0, -top - height);
            rt.offsetMax = new Vector2(0, -top);
        }

        Vector2 CardPos(TechDef t) => new(LabelW + t.Level * ColW, -(Margin * 0.5f + t.Row * RowH));

        void BuildTree()
        {
            // Fond teinté du domaine (sans étiquette : l'onglet suffit).
            var tint = CategoryColor(tab);
            var band = UIKit.Panel(tree, new Color(tint.r * 0.5f, tint.g * 0.5f, tint.b * 0.5f, 0.1f), "Band");
            band.raycastTarget = false;
            UIKit.Stretch(band.rectTransform);

            // Liens vers les prérequis (sous les cartes), dans le même domaine.
            foreach (var t in TabTechs)
                foreach (var req in t.Requires)
                {
                    var r = Research.Get(req);
                    if (r.Category != tab) continue;
                    var a = CardPos(r) + new Vector2(CardW, -CardH * 0.5f);
                    var b = CardPos(t) + new Vector2(0, -CardH * 0.5f);
                    Link(a, b, Research.Knows(e, req) ? new Color(0.5f, 0.8f, 0.6f, 0.7f) : new Color(0.5f, 0.55f, 0.7f, 0.45f));
                }

            foreach (var t in TabTechs) Card(t);
        }

        void Link(Vector2 a, Vector2 b, Color color)
        {
            // Coude : horizontal, vertical, horizontal.
            float mx = (a.x + b.x) * 0.5f;
            Segment(a, new Vector2(mx, a.y), color);
            Segment(new Vector2(mx, a.y), new Vector2(mx, b.y), color);
            Segment(new Vector2(mx, b.y), b, color);
        }

        void Segment(Vector2 a, Vector2 b, Color color)
        {
            var img = UIKit.NewRect(tree, "Link").gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 0.5f);
            rt.anchoredPosition = a;
            var d = b - a;
            rt.sizeDelta = new Vector2(d.magnitude + 4, 4);
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        void Card(TechDef t)
        {
            var frame = UIKit.Panel(tree, LockedColor, "Tech_" + t.Id);
            var rt = frame.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = CardPos(t);
            rt.sizeDelta = new Vector2(CardW, CardH);
            var button = frame.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            button.onClick.AddListener(() => Select(t));

            // Contour de sélection.
            var ring = frame.gameObject.AddComponent<Outline>();
            ring.effectColor = new Color(1f, 0.8f, 0.4f, 1f);
            ring.effectDistance = new Vector2(4, -4);
            ring.enabled = false;

            // Visuel du premier bâtiment ou vaisseau débloqué.
            float textLeft = 16;
            Sprite pic = null;
            if (t.Buildings.Length > 0) pic = UISkin.Sprite("bat_" + GameConfig.Buildings[t.Buildings[0]].Sprite);
            else if (t.Units.Length > 0 && GameConfig.Units[t.Units[0]].Icon != null) pic = UISkin.Sprite("vaisseau_" + GameConfig.Units[t.Units[0]].Icon);
            if (pic != null)
            {
                var icon = UIKit.NewRect(frame.transform, "Icon").gameObject.AddComponent<Image>();
                icon.sprite = pic;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                UIKit.Place(icon.rectTransform, new Vector2(0, 0.5f), new Vector2(4, 0), new Vector2(72, 72));
                textLeft = 80;
            }
            var name = UISkin.Text(frame.transform, t.Name, 24, UISkin.TextSteel, UISkin.FontBold, TextAnchor.UpperLeft);
            name.lineSpacing = 0.85f;
            UIKit.Stretch(name.rectTransform, textLeft, 38, 8, 8);
            var state = UISkin.Text(frame.transform, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBold, TextAnchor.LowerLeft);
            state.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.Stretch(state.rectTransform, textLeft, 10, 8, 70);

            // Barre de progression (visible sur la recherche en cours ou arrêtée).
            var fill = UIKit.NewRect(frame.transform, "Progress");
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0, 0);
            fill.pivot = Vector2.zero;
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = new Vector2(0, 6);
            var fillImg = fill.gameObject.AddComponent<Image>();
            fillImg.color = UIKit.Gold;
            fillImg.raycastTarget = false;
            cards[t.Id] = (frame, state, ring, fill);
        }

        void Select(TechDef t)
        {
            selected = t;
            signature = null; // force la mise à jour du détail
        }

        string Signature()
        {
            var parts = Research.Techs.Select(t => Research.CanResearch(s, e, t, out var r) ? "1" : r);
            var labs = string.Join("/", Enum.GetValues(typeof(TechCategory)).Cast<TechCategory>().Select(c => Research.Level(s, e, c)));
            return $"{selected?.Id}|{e.researching}|{string.Join(",", e.techs)}|{labs}|{string.Join(",", parts)}";
        }

        void Update() => Refresh(false);

        void Refresh(bool force)
        {
            // La recherche en cours vit sur sa carte : barre et temps restant mis à jour à chaque image.
            if (cards.TryGetValue(e.researching ?? "", out var live))
            {
                live.fill.anchorMax = new Vector2(Research.Progress(e), 0);
                float left = Research.SecondsLeft(s, e);
                bool stalled = Research.IsStalled(s, e) || float.IsInfinity(left);
                live.state.text = stalled ? (e.money <= 0 ? "EN ATTENTE : fonds" : "EN ATTENTE") : "EN COURS  " + GameConfig.Duration(left);
                live.state.color = stalled ? UIKit.Bad : UIKit.Gold;
            }

            var sig = Signature();
            if (!force && sig == signature) return;
            signature = sig;

            foreach (var t in TabTechs)
            {
                if (!cards.TryGetValue(t.Id, out var card)) continue;
                var (frame, state, ring, fill) = card;
                bool known = Research.Knows(e, t.Id);
                bool running = e.researching == t.Id;
                bool can = Research.CanResearch(s, e, t, out var reason);
                float progress = Research.Progress(e, t);
                frame.color = known ? KnownColor : running ? ActiveColor : can ? AvailableColor : LockedColor;
                fill.gameObject.SetActive(!known && (running || progress > 0));
                fill.anchorMax = new Vector2(running ? Research.Progress(e) : progress, 0);
                if (known) { state.text = "CONNUE"; state.color = UIKit.Good; }
                else if (running) { state.text = "EN COURS"; state.color = UIKit.Gold; }
                else if (progress > 0) { state.text = $"Arrêtée à {progress * 100:0} %"; state.color = UIKit.Gold; }
                else if (can) { state.text = GameConfig.Money(t.Cost); state.color = UISkin.TextSteel; }
                else if (reason.StartsWith("Nécessite")) { state.text = "VERROUILLÉE"; state.color = UISkin.TextDim; }
                else if (reason.StartsWith("Niveau")) { state.text = $"Niveau {t.Level} requis"; state.color = UIKit.Bad; }
                else { state.text = GameConfig.Money(t.Cost); state.color = UISkin.TextDim; }
                ring.enabled = selected == t;
            }
            RebuildDetail();
        }

        void RebuildDetail()
        {
            UIKit.Clear(detail);
            var t = selected;
            if (t == null) return;
            var textBox = UIKit.NewRect(detail, "Text");
            UIKit.Size(textBox, -1, -1, 1);
            var tv = UIKit.VLayout(textBox, 0);
            tv.childForceExpandHeight = false;
            tv.childAlignment = TextAnchor.MiddleLeft;
            // Trois lignes courtes : nom, effet, puis coût et durée (ou ce qui bloque, en rouge).
            UIKit.Size(UISkin.Text(textBox, t.Name.ToUpperInvariant(), 26, UISkin.TextWarm, UISkin.FontTitle), 30);
            UIKit.Size(UISkin.Text(textBox, t.Description, UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody), 28);
            bool known = Research.Knows(e, t.Id), running = e.researching == t.Id;
            bool can = Research.CanResearch(s, e, t, out var why);
            if (!known)
            {
                string cost = Research.Progress(e, t) > 0 ? $"reste {GameConfig.Money(Research.CostLeft(e, t))}" : GameConfig.Money(t.Cost);
                bool blocked = !running && !can;
                UIKit.Size(UISkin.Text(textBox, blocked ? why : $"{cost}  •  {GameConfig.Duration(t.Seconds)}",
                    UIMetrics.TextMin, blocked ? UIKit.Bad : UISkin.TextDim, UISkin.FontBold), 28);
            }

            if (known) return; // l'état « CONNUE » est déjà sur la carte : pas de bouton inutile
            if (running)
            {
                UIKit.Size(UISkin.Button(detail, "ARRÊTER", () => { Research.Stop(e); signature = null; }, fontSize: 26, wings: false), -1, 230);
            }
            else
            {
                var b = UISkin.Button(detail, "RECHERCHER", () => { if (Research.Start(s, e, t)) signature = null; }, primary: true, fontSize: 28, wings: false);
                b.interactable = can;
                UIKit.Size(b, -1, 230);
            }
        }

        // ---------------- Captures automatiques ----------------

        public void DebugSelect(string id)
        {
            var t = Research.Get(id);
            if (t != null && t.Category != tab) ShowTab(t.Category);
            Select(t);
            ScrollTo(selected);
        }

        /// <summary>Fait défiler l'arbre pour montrer une technologie.</summary>
        void ScrollTo(TechDef t)
        {
            if (t == null) return;
            Canvas.ForceUpdateCanvases();
            var view = viewportRect.rect.size;
            var pos = CardPos(t);
            float maxX = Mathf.Max(0, tree.sizeDelta.x - view.x), maxY = Mathf.Max(0, tree.sizeDelta.y - view.y);
            tree.anchoredPosition = new Vector2(-Mathf.Clamp(pos.x + CardW * 0.5f - view.x * 0.5f, 0, maxX),
                                                Mathf.Clamp(-pos.y + CardH * 0.5f - view.y * 0.5f, 0, maxY));
        }
    }
}
