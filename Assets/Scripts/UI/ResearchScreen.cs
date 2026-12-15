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
        const float CardW = 300f, CardH = 132f, ColW = 360f, RowH = 158f, Margin = 24f, LabelW = 150f;

        static readonly Color KnownColor = new(0.1f, 0.24f, 0.16f, 0.97f);
        static readonly Color ActiveColor = new(0.34f, 0.25f, 0.08f, 0.98f);
        static readonly Color AvailableColor = new(0.1f, 0.15f, 0.3f, 0.97f);
        static readonly Color LockedColor = new(0.07f, 0.08f, 0.12f, 0.95f);

        GameState s;
        EmpireData e;
        Action onClose;

        RectTransform tree, viewportRect;
        Text labsText, currentText, currentTime;
        RectTransform currentFill;
        GameObject currentBar;
        RectTransform detail;
        TechDef selected;
        string signature;
        readonly Dictionary<string, (Image frame, Text state, Outline ring)> cards = new();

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
            UIKit.Stretch(panel.rectTransform, 24, 16, 24, 16);
            var inner = UIKit.Stretch(UIKit.NewRect(panel.transform, "Inner"), 40, 30, 40, 28);

            // En-tête : titre, laboratoires, fermer.
            var head = UIKit.NewRect(inner, "Head");
            UIKit.HLayout(head, 20);
            Band(head, 0, UIMetrics.MinTouch);
            UIKit.Size(UISkin.Text(head, "RECHERCHE", 40, new Color(0.78f, 0.74f, 0.67f), UISkin.FontTitle), -1, 300);
            labsText = UISkin.Text(head, "", 26, UISkin.TextSteel, UISkin.FontBold);
            UIKit.Size(labsText, -1, -1, 1);
            UIKit.Size(UISkin.Button(head, "FERMER", () => onClose?.Invoke(), fontSize: 30, wings: false), -1, 210);

            // Recherche en cours.
            var current = UIKit.Panel(inner, UIKit.CardColor, "Current");
            Band(current.rectTransform, UIMetrics.MinTouch + 10, 64);
            currentText = UISkin.Text(current.transform, "", 26, UISkin.TextSteel, UISkin.FontBold);
            UIKit.Stretch(currentText.rectTransform, 20, 0, 560, 0);
            var bar = UIKit.Panel(current.transform, new Color(0, 0, 0, 0.6f), "Bar");
            currentBar = bar.gameObject;
            bar.rectTransform.anchorMin = new Vector2(1, 0.5f);
            bar.rectTransform.anchorMax = new Vector2(1, 0.5f);
            bar.rectTransform.pivot = new Vector2(1, 0.5f);
            bar.rectTransform.sizeDelta = new Vector2(380, 22);
            bar.rectTransform.anchoredPosition = new Vector2(-150, 0);
            currentFill = UIKit.NewRect(bar.transform, "Fill");
            currentFill.anchorMin = Vector2.zero;
            currentFill.anchorMax = new Vector2(0, 1);
            currentFill.offsetMin = new Vector2(3, 3);
            currentFill.offsetMax = new Vector2(-3, -3);
            currentFill.gameObject.AddComponent<Image>().color = UIKit.Gold;
            currentTime = UISkin.Text(current.transform, "", 26, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleRight);
            UIKit.Stretch(currentTime.rectTransform, 0, 0, 20, 0);

            // Arbre (défilant dans les deux sens).
            var area = UIKit.NewRect(inner, "TreeArea");
            UIKit.Stretch(area, 0, 140 + 10, 0, UIMetrics.MinTouch + 10 + 64 + 10);
            var viewport = UIKit.Stretch(UIKit.NewRect(area, "Viewport"));
            viewportRect = viewport;
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            tree = UIKit.NewRect(viewport, "Tree");
            tree.anchorMin = tree.anchorMax = new Vector2(0, 1);
            tree.pivot = new Vector2(0, 1);
            int tiers = Research.Techs.Max(t => t.Level) + 1;
            int rows = Research.Techs.Max(t => t.Row) + 1;
            tree.sizeDelta = new Vector2(LabelW + tiers * ColW + Margin, rows * RowH + Margin);
            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = tree;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            BuildTree();

            // Détail de la technologie choisie.
            var det = UIKit.Panel(inner, UIKit.CardColor, "Detail");
            detail = det.rectTransform;
            detail.anchorMin = new Vector2(0, 0);
            detail.anchorMax = new Vector2(1, 0);
            detail.pivot = new Vector2(0.5f, 0);
            detail.offsetMin = Vector2.zero;
            detail.offsetMax = new Vector2(0, 140);
            UIKit.HLayout(det, 20, 14).padding = new RectOffset(24, 16, 10, 10);

            var first = Research.Techs.FirstOrDefault(t => Research.CanResearch(s, e, t, out _))
                        ?? Research.Techs.FirstOrDefault(t => !Research.Knows(e, t.Id));
            Select(Research.Get(e.researching) ?? first);
            Refresh(true);
        }

        static Color CategoryColor(TechCategory c) => c switch
        {
            TechCategory.Batiments => new Color(0.55f, 0.85f, 0.9f),
            TechCategory.Vaisseaux => new Color(0.65f, 0.7f, 1f),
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
            // Bandeaux des catégories.
            foreach (TechCategory cat in Enum.GetValues(typeof(TechCategory)))
            {
                var techs = Research.Techs.Where(t => t.Category == cat).ToList();
                int r0 = techs.Min(t => t.Row), r1 = techs.Max(t => t.Row);
                var tint = CategoryColor(cat);
                var band = UIKit.Panel(tree, new Color(tint.r * 0.5f, tint.g * 0.5f, tint.b * 0.5f, 0.16f), "Band");
                band.raycastTarget = false;
                var rt = band.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
                rt.pivot = new Vector2(0, 1);
                rt.anchoredPosition = new Vector2(0, -(Margin * 0.5f + r0 * RowH) + 10);
                rt.sizeDelta = new Vector2(tree.sizeDelta.x, (r1 - r0 + 1) * RowH - 6);
                var label = UISkin.Text(rt, Research.CategoryName(cat).ToUpperInvariant(), 24, tint, UISkin.FontTitle, TextAnchor.MiddleCenter);
                UIKit.Place(label.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(LabelW, 60));
            }

            // Liens vers les prérequis (sous les cartes).
            foreach (var t in Research.Techs)
                foreach (var req in t.Requires)
                {
                    var r = Research.Get(req);
                    var a = CardPos(r) + new Vector2(CardW, -CardH * 0.5f);
                    var b = CardPos(t) + new Vector2(0, -CardH * 0.5f);
                    Link(a, b, Research.Knows(e, req) ? new Color(0.5f, 0.8f, 0.6f, 0.7f) : new Color(0.5f, 0.55f, 0.7f, 0.45f));
                }

            foreach (var t in Research.Techs) Card(t);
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

            // Visuel du premier bâtiment débloqué.
            float textLeft = 16;
            if (t.Buildings.Length > 0)
            {
                var def = GameConfig.Buildings[t.Buildings[0]];
                var icon = UIKit.NewRect(frame.transform, "Icon").gameObject.AddComponent<Image>();
                icon.sprite = UISkin.Sprite("bat_" + def.Sprite);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                UIKit.Place(icon.rectTransform, new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(86, 86));
                textLeft = 98;
            }
            var name = UISkin.Text(frame.transform, t.Name, 25, UISkin.TextSteel, UISkin.FontBold, TextAnchor.UpperLeft);
            name.lineSpacing = 0.85f;
            UIKit.Stretch(name.rectTransform, textLeft, 44, 10, 10);
            var state = UISkin.Text(frame.transform, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBold, TextAnchor.LowerLeft);
            state.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.Stretch(state.rectTransform, textLeft, 10, 10, 90);
            cards[t.Id] = (frame, state, ring);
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
            labsText.text = "Niveaux techniques :  " + string.Join("   •   ",
                Enum.GetValues(typeof(TechCategory)).Cast<TechCategory>().Select(c => $"{Research.CategoryName(c)} {Research.Level(s, e, c)}"));

            var active = Research.Get(e.researching);
            currentBar.SetActive(active != null);
            if (active != null)
            {
                float speed = Research.Speed(s, e, active);
                currentText.text = Research.IsStalled(s, e)
                    ? $"En attente : {active.Name}   ({(e.money <= 0 ? "plus d'argent" : "centres de recherche manquants")})"
                    : $"En cours : {active.Name}   (vitesse x{speed:0.0})";
                currentFill.anchorMax = new Vector2(Research.Progress(e), 1);
                float left = Research.SecondsLeft(s, e);
                currentTime.text = float.IsInfinity(left) ? "bloquée" : GameConfig.Duration(left);
            }
            else
            {
                currentText.text = "Aucune recherche en cours : choisissez une technologie.";
                currentTime.text = "";
            }

            var sig = Signature();
            if (!force && sig == signature) return;
            signature = sig;

            foreach (var t in Research.Techs)
            {
                var (frame, state, ring) = cards[t.Id];
                bool known = Research.Knows(e, t.Id);
                bool running = e.researching == t.Id;
                bool can = Research.CanResearch(s, e, t, out var reason);
                frame.color = known ? KnownColor : running ? ActiveColor : can ? AvailableColor : LockedColor;
                if (known) { state.text = "CONNUE"; state.color = UIKit.Good; }
                else if (running) { state.text = "EN COURS"; state.color = UIKit.Gold; }
                else if (can) { state.text = Research.Progress(e, t) > 0 ? $"Arrêtée à {Research.Progress(e, t) * 100:0} %" : $"Niv. {t.Level}  •  {GameConfig.Money(t.Cost)}"; state.color = UISkin.TextSteel; }
                else if (reason.StartsWith("Nécessite")) { state.text = "VERROUILLÉE"; state.color = UISkin.TextDim; }
                else if (reason.StartsWith("Niveau")) { state.text = $"Niveau {t.Level} requis"; state.color = UIKit.Bad; }
                else if (Research.Progress(e, t) > 0) { state.text = $"Arrêtée à {Research.Progress(e, t) * 100:0} %"; state.color = UIKit.Gold; }
                else { state.text = $"Niv. {t.Level}  •  {GameConfig.Money(t.Cost)}"; state.color = UISkin.TextDim; }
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
            var tv = UIKit.VLayout(textBox, 2);
            tv.childForceExpandHeight = false;
            UIKit.Size(UISkin.Text(textBox, t.Name.ToUpperInvariant(), 28, UISkin.TextWarm, UISkin.FontTitle), 36);
            UIKit.Size(UISkin.Text(textBox, t.Description, UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody), 28);
            string req = t.Requires.Length > 0 ? "Après : " + string.Join(", ", t.Requires.Select(r => Research.Get(r).Name)) : "";
            string cost = Research.Progress(e, t) > 0 ? $"reste {GameConfig.Money(Research.CostLeft(e, t))}" : GameConfig.Money(t.Cost);
            string info = t.StartsKnown ? "Connue dès le départ."
                : $"{Research.CategoryName(t.Category)} niveau {t.Level} ({t.Level} centre(s))  •  {cost} prélevés pendant la recherche  •  {GameConfig.Duration(t.Seconds)}" + (req != "" ? "  •  " + req : "");
            UIKit.Size(UISkin.Text(textBox, info, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody), 28);
            if (!Research.Knows(e, t.Id) && e.researching != t.Id && !Research.CanResearch(s, e, t, out var why))
                UIKit.Size(UISkin.Text(textBox, why, UIMetrics.TextMin, UIKit.Bad, UISkin.FontBold), 28);

            if (Research.Knows(e, t.Id))
            {
                UIKit.Size(UISkin.Text(detail, "CONNUE", 30, UIKit.Good, UISkin.FontBold, TextAnchor.MiddleCenter), -1, 260);
            }
            else if (e.researching == t.Id)
            {
                UIKit.Size(UISkin.Button(detail, "ARRÊTER", () => { Research.Stop(e); signature = null; }, fontSize: 28, wings: false), -1, 260);
            }
            else
            {
                bool can = Research.CanResearch(s, e, t, out _);
                var b = UISkin.Button(detail, "RECHERCHER", () => { if (Research.Start(s, e, t)) signature = null; }, primary: true, fontSize: 30, wings: false);
                b.interactable = can;
                UIKit.Size(b, -1, 260);
            }
        }

        // ---------------- Captures automatiques ----------------

        public void DebugSelect(string id)
        {
            Select(Research.Get(id));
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
