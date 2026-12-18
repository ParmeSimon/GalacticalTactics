using System;
using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Bataille jouée : la scène 3D (BattleView) et les ordres du joueur. Toucher un de ses gros vaisseaux le choisit,
    /// toucher l'espace l'y envoie, toucher un ennemi l'attaque. Les chasseurs se battent tout seuls.
    /// </summary>
    public class BattleScreen : MonoBehaviour, IPointerClickHandler
    {
        Battle battle;
        BattleView view;
        Action onDone;
        Text ourCount, enemyCount, hint;
        Button speedButton, allButton, finishButton;
        readonly HashSet<BattleShip> selected = new();
        float speed = 1f, wait = BattleView.IntroSeconds, endDelay = 1.6f;
        bool done;

        public static BattleScreen Create(Transform parent, GameState s, Battle battle, EmpireData enemy, Action onDone)
        {
            var rt = UIKit.Stretch(UIKit.NewRect(parent, "Battle"));
            var screen = rt.gameObject.AddComponent<BattleScreen>();
            screen.battle = battle;
            screen.onDone = onDone;
            screen.Build(rt, s, enemy);
            return screen;
        }

        void Build(RectTransform root, GameState s, EmpireData enemy)
        {
            view = BattleView.Create(battle, s.Player.color, enemy.color);

            // Surface invisible qui reçoit les touchers sur la scène 3D.
            root.gameObject.AddComponent<Image>().color = Color.clear;

            ourCount = Plate(root, 0, UIKit.Good);
            enemyCount = Plate(root, 1, UIKit.Bad);
            enemyName = Loc.T(enemy.name).ToUpperInvariant();

            var bottom = UIKit.NewRect(root, "Bottom");
            bottom.anchorMin = Vector2.zero;
            bottom.anchorMax = new Vector2(1, 0);
            bottom.pivot = new Vector2(0.5f, 0);
            bottom.offsetMin = new Vector2(16, 12);
            bottom.offsetMax = new Vector2(-16, 12 + UIMetrics.MinTouch);
            UIKit.HLayout(bottom, UIMetrics.TouchGap);
            allButton = UISkin.Button(bottom, Loc.T("TOUS"), SelectAll, fontSize: 28, wings: false);
            UIKit.Size(allButton, -1, 170);
            UIKit.Spacer(bottom, -1, 1);
            // En haut, entre les deux compteurs : en bas, le texte passerait sur nos vaisseaux.
            hint = UISkin.Text(root, "", 26, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter);
            hint.rectTransform.anchorMin = new Vector2(0, 1);
            hint.rectTransform.anchorMax = new Vector2(1, 1);
            hint.rectTransform.offsetMin = new Vector2(400, -72);
            hint.rectTransform.offsetMax = new Vector2(-400, -12);
            speedButton = UISkin.Button(bottom, "x1", () =>
            {
                speed = speed >= 4f ? 1f : speed * 2f;
                UIKit.SetLabel(speedButton, $"x{speed:0}");
            }, fontSize: 30, wings: false);
            UIKit.Size(speedButton, -1, 120);
            finishButton = UISkin.Button(bottom, Loc.T("SIMULER LA FIN"), () => battle.Finish(), fontSize: 26, wings: false);
            UIKit.Size(finishButton, -1, 270);

            // Un seul gros vaisseau : choisi d'office.
            var mine = battle.ships.Where(Battle.CanOrder).ToList();
            if (mine.Count == 1) selected.Add(mine[0]);
        }

        string enemyName;

        static Text Plate(RectTransform root, int side, Color color)
        {
            var p = UIKit.Panel(root, UIKit.PanelColor, "Count");
            UIKit.Place(p.rectTransform, new Vector2(side, 1), new Vector2(side == 0 ? 16 : -16, -12), new Vector2(370, 60));
            var t = UISkin.Text(p.transform, "", 30, color, UISkin.FontBold, side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
            UIKit.Stretch(t.rectTransform, 24, 0, 24, 0);
            return t;
        }

        void OnDestroy()
        {
            if (view != null) Destroy(view.gameObject);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (wait > 0f) wait -= dt; // la caméra s'approche
            else if (!battle.Over)
            {
                battle.Advance(dt * speed);
                view.ShowShots();
            }

            selected.RemoveWhere(x => !x.Alive);
            view.ShowOrders(selected);

            ourCount.text = Loc.F("VOTRE FLOTTE  {0}", battle.Count(0));
            enemyCount.text = $"{enemyName}  {battle.Count(1)}";
            bool over = battle.Over;
            bool canOrder = !over && battle.ships.Any(Battle.CanOrder);
            allButton.interactable = canOrder;
            finishButton.interactable = !over;
            hint.text = over ? "" : Loc.T(!canOrder ? "Vos chasseurs se battent tout seuls."
                : selected.Count == 0 ? "Touchez un de vos gros vaisseaux pour le diriger."
                : "Touchez l'espace pour déplacer, un ennemi pour attaquer.");

            if (!over || done) return;
            endDelay -= dt; // le temps de voir la dernière explosion
            if (endDelay > 0f) return;
            done = true;
            onDone?.Invoke();
        }

        void SelectAll()
        {
            selected.Clear();
            foreach (var x in battle.ships) if (Battle.CanOrder(x)) selected.Add(x);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (battle.Over || e.dragging) return;
            var hit = view.Pick(e.position);
            if (hit != null && hit.side == 0)
            {
                // De nouveau sur le même : on le relâche.
                bool only = selected.Count == 1 && selected.Contains(hit);
                selected.Clear();
                if (!only) selected.Add(hit);
                return;
            }
            if (selected.Count == 0) return;
            if (hit != null)
            {
                foreach (var x in selected) battle.OrderAttack(x, hit);
                return;
            }
            if (!view.GroundPoint(e.position, out var to)) return;
            // Plusieurs vaisseaux : ils gardent leur formation autour du point touché.
            var centre = Vector2.zero;
            foreach (var x in selected) centre += x.pos;
            centre /= selected.Count;
            foreach (var x in selected) battle.OrderMove(x, to + (x.pos - centre));
        }
    }

    /// <summary>Fenêtre de bilan d'une bataille.</summary>
    public static partial class BattleDialogs
    {
        public static GameObject Result(Transform parent, BattleReport r, string enemyName, Action onClose)
        {
            string title = Loc.T(r.won ? "VICTOIRE" : r.draw ? "MATCH NUL" : "DÉFAITE");
            var panel = Window(parent, title, r.won ? UIKit.Good : r.draw ? UIKit.Gold : UIKit.Bad, 0.6f,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180, 620), out var overlay);
            var cols = UIKit.Row(panel, 370, 40);
            Losses(cols, Loc.T("VOTRE FLOTTE"), UIKit.Good, r.ours);
            Losses(cols, Loc.T(enemyName).ToUpperInvariant(), UIKit.Bad, r.theirs);
            UIKit.Size(UISkin.Button(panel, Loc.T("CONTINUER"), onClose, primary: true, fontSize: 32, wings: false), UIMetrics.MinTouch);
            return overlay;
        }

        static Transform Window(Transform parent, string title, Color color, float dim, Vector2 anchor, Vector2 pos, Vector2 size, out GameObject overlay)
        {
            var o = UIKit.Overlay(parent, new Color(0, 0, 0, dim));
            overlay = o.gameObject;
            var panel = UISkin.Panel(o.transform);
            UIKit.Place(panel.rectTransform, anchor, pos, size);
            var v = UIKit.VLayout(panel, 10);
            v.padding = new RectOffset(60, 60, 30, 30);
            UIKit.Size(UISkin.Text(panel.transform, title, 40, color, UISkin.FontTitle, TextAnchor.MiddleCenter), 54);
            return panel.transform;
        }

        static RectTransform Side(RectTransform cols, string name, Color color)
        {
            var c = UIKit.NewRect(cols, "Side");
            UIKit.Size(c, -1, -1, 1);
            UIKit.VLayout(c, 2);
            UIKit.Size(UISkin.Text(c, name, 30, color, UISkin.FontBold), 38);
            return c;
        }

        static void Losses(RectTransform cols, string name, Color color, List<(UnitType type, int count, int lost)> list) =>
            LossLines(Side(cols, name, color), list);

        static void LossLines(RectTransform c, List<(UnitType type, int count, int lost)> list)
        {
            foreach (var (type, count, lost) in list) LossLine(c, count, lost, GameConfig.Units[type].Name);
        }

        static void LossLine(RectTransform c, int count, int lost, string name, bool feminine = false)
        {
            string loss = lost == 0 ? Loc.T("aucune perte")
                : lost == count && count > 1 ? Loc.T(feminine ? "toutes perdues" : "tous perdus")
                : Loc.F(feminine ? (lost > 1 ? "{0} perdues" : "{0} perdue") : (lost > 1 ? "{0} perdus" : "{0} perdu"), lost);
            UIKit.Size(UISkin.Text(c, $"{count} × {name}  <color=#{UIKit.Hex(lost > 0 ? UIKit.Bad : UIKit.Good)}>{loss}</color>",
                UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody), 34);
        }
    }
}
