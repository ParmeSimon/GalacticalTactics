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
    /// Combat terrestre joué : la colonie attaquée en 3D (GroundBattleView) et les ordres du joueur.
    /// Toucher un de ses blindés le choisit, toucher le sol l'y envoie, toucher un ennemi (blindé ou station) l'attaque.
    /// Glisser pour déplacer la vue, pincer pour zoomer, tourner à deux doigts pour pivoter.
    /// </summary>
    public class GroundBattleScreen : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler, IScrollHandler
    {
        GroundBattle battle;
        GroundBattleView view;
        Action onDone;
        Text ourCount, enemyCount, hint;
        Button speedButton, allButton, finishButton;
        readonly HashSet<GroundUnit> selected = new();
        float speed = 1f, endDelay = 2f;
        bool done, dragging;
        float pinchDistance, pinchAngle;
        string enemyName;

        public static GroundBattleScreen Create(Transform parent, GameState s, StarData st, GroundBattle battle, EmpireData enemy, Action onDone)
        {
            var rt = UIKit.Stretch(UIKit.NewRect(parent, "GroundBattle"));
            var screen = rt.gameObject.AddComponent<GroundBattleScreen>();
            screen.battle = battle;
            screen.onDone = onDone;
            screen.Build(rt, s, st, enemy);
            return screen;
        }

        void Build(RectTransform root, GameState s, StarData st, EmpireData enemy)
        {
            view = GroundBattleView.Create(s, st, battle, s.Player.color, enemy.color);

            // Surface invisible qui reçoit les gestes sur la scène 3D.
            root.gameObject.AddComponent<Image>().color = Color.clear;

            ourCount = Plate(root, 0, UIKit.Good);
            enemyCount = Plate(root, 1, UIKit.Bad);
            enemyName = Loc.T(enemy.name).ToUpperInvariant();

            hint = UISkin.Text(root, "", 26, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter);
            hint.rectTransform.anchorMin = new Vector2(0, 1);
            hint.rectTransform.anchorMax = new Vector2(1, 1);
            hint.rectTransform.offsetMin = new Vector2(420, -72);
            hint.rectTransform.offsetMax = new Vector2(-420, -12);
            hint.raycastTarget = false;
            var title = UISkin.Text(root, Loc.F("DÉBARQUEMENT SUR {0}", st.name.ToUpperInvariant()), 30, UIKit.Gold, UISkin.FontTitle, TextAnchor.MiddleCenter);
            title.rectTransform.anchorMin = new Vector2(0, 1);
            title.rectTransform.anchorMax = new Vector2(1, 1);
            title.rectTransform.offsetMin = new Vector2(420, -118);
            title.rectTransform.offsetMax = new Vector2(-420, -72);
            title.raycastTarget = false;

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
            speedButton = UISkin.Button(bottom, "x1", () =>
            {
                speed = speed >= 4f ? 1f : speed * 2f;
                UIKit.SetLabel(speedButton, $"x{speed:0}");
            }, fontSize: 30, wings: false);
            UIKit.Size(speedButton, -1, 120);
            finishButton = UISkin.Button(bottom, Loc.T("SIMULER LA FIN"), () => { selected.Clear(); battle.Finish(); }, fontSize: 26, wings: false);
            UIKit.Size(finishButton, -1, 270);

            // Un seul blindé : choisi d'office.
            var mine = battle.units.Where(GroundBattle.CanOrder).ToList();
            if (mine.Count == 1) selected.Add(mine[0]);
        }

        static Text Plate(RectTransform root, int side, Color color)
        {
            var p = UIKit.Panel(root, UIKit.PanelColor, "Count");
            UIKit.Place(p.rectTransform, new Vector2(side, 1), new Vector2(side == 0 ? 16 : -16, -12), new Vector2(390, 96));
            var t = UISkin.Text(p.transform, "", 28, color, UISkin.FontBold, side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
            UIKit.Stretch(t.rectTransform, 24, 0, 24, 0);
            return t;
        }

        void OnDestroy()
        {
            if (view != null) Destroy(view.Colony.gameObject);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (!battle.Over)
            {
                battle.Advance(dt * speed);
                view.ShowShots();
            }

            selected.RemoveWhere(x => !x.Alive);
            view.ShowOrders(selected);
            Gestures();

            int tanks = battle.Tanks(1), stations = battle.StationsLeft;
            ourCount.text = Loc.F("VOS BLINDÉS  {0}", battle.Tanks(0));
            enemyCount.text = $"{enemyName}\n" + Loc.F(tanks > 1 ? "{0} blindés" : "{0} blindé", tanks)
                + "  •  " + Loc.F(stations > 1 ? "{0} stations" : "{0} station", stations);
            bool over = battle.Over;
            bool canOrder = !over && battle.units.Any(GroundBattle.CanOrder);
            allButton.interactable = canOrder;
            finishButton.interactable = !over;
            bool landing = battle.units.Any(u => u.side == 0 && u.Alive && !u.Landed);
            hint.text = Loc.T(over ? (battle.Won ? "La planète est à vous." : "Le débarquement est repoussé.")
                : selected.Count == 0 ? (landing ? "Vos blindés débarquent. Touchez-en un pour le diriger." : "Touchez un de vos blindés pour le diriger.")
                : "Touchez le sol pour avancer, un ennemi pour l'attaquer.");

            if (!over || done) return;
            endDelay -= dt; // le temps de voir les dernières explosions
            if (endDelay > 0f) return;
            done = true;
            onDone?.Invoke();
        }

        /// <summary>Deux doigts : pincer pour zoomer, tourner pour pivoter la vue.</summary>
        void Gestures()
        {
            if (Input.touchCount != 2) { pinchDistance = 0; return; }
            var t0 = Input.GetTouch(0);
            var t1 = Input.GetTouch(1);
            var d = t1.position - t0.position;
            float dist = d.magnitude;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            if (t0.phase == TouchPhase.Began || t1.phase == TouchPhase.Began || pinchDistance <= 0) { pinchDistance = dist; pinchAngle = ang; return; }
            if (dist <= 1f) return;
            view.Colony.Zoom(dist / pinchDistance);
            view.Colony.Rotate(Mathf.DeltaAngle(pinchAngle, ang));
            pinchDistance = dist;
            pinchAngle = ang;
        }

        void SelectAll()
        {
            selected.Clear();
            foreach (var x in battle.units) if (GroundBattle.CanOrder(x)) selected.Add(x);
        }

        // ---- Outils de test (captures automatiques) ----
        public void DebugSelectAll() => SelectAll();
        public void DebugZoom(float factor) => view.Colony.Zoom(factor);
        public void DebugFinish() { selected.Clear(); battle.Finish(); }

        public void DebugAttackNearestStation()
        {
            foreach (var x in selected)
            {
                var target = battle.units.Where(u => u.station && u.Alive).OrderBy(u => (u.pos - x.pos).sqrMagnitude).FirstOrDefault();
                if (target != null) battle.OrderAttack(x, target);
            }
        }

        public void OnBeginDrag(PointerEventData e) => dragging = true;

        public void OnDrag(PointerEventData e)
        {
            if (Input.touchCount >= 2) return; // pincement et rotation gérés dans Update
            if (e.button == PointerEventData.InputButton.Right) view.Colony.Rotate(e.delta.x * 0.25f);
            else view.Colony.Pan(e.delta);
        }

        public void OnEndDrag(PointerEventData e) => dragging = false;

        public void OnScroll(PointerEventData e) => view.Colony.Zoom(Mathf.Pow(1.15f, e.scrollDelta.y));

        public void OnPointerClick(PointerEventData e)
        {
            if (battle.Over || e.dragging || dragging || e.button != PointerEventData.InputButton.Left) return;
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
            // Plusieurs blindés : ils gardent leur formation autour du point touché (resserrée).
            var centre = Vector2.zero;
            foreach (var x in selected) centre += x.pos;
            centre /= selected.Count;
            foreach (var x in selected)
            {
                var offset = x.pos - centre;
                if (offset.magnitude > 2.5f) offset = offset.normalized * 2.5f;
                battle.OrderMove(x, to + offset);
            }
        }
    }

    public static partial class BattleDialogs
    {
        /// <summary>
        /// Bilan d'un combat terrestre (ou d'une planète prise sans combat). defending : c'est l'ennemi qui a débarqué chez nous
        /// (dans le rapport, « ours » est toujours l'attaquant).
        /// </summary>
        public static GameObject GroundResult(Transform parent, GroundReport r, string enemyName, bool defending, Action onClose)
        {
            string title = Loc.T(!r.won ? "DÉBARQUEMENT REPOUSSÉ" : defending ? "PLANÈTE PERDUE" : "PLANÈTE CONQUISE");
            var panel = Window(parent, title, r.won != defending ? UIKit.Good : UIKit.Bad, 0.6f,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180, 640), out var overlay);
            UIKit.Size(UISkin.Text(panel, r.planet ?? "", 30, UISkin.TextWarm, UISkin.FontBold, TextAnchor.MiddleCenter), 40);
            var cols = UIKit.Row(panel, 340, 40);
            string enemy = Loc.T(enemyName).ToUpperInvariant();
            if (defending) Losses(cols, enemy, UIKit.Bad, r.ours);
            else Losses(cols, Loc.T("VOS BLINDÉS"), UIKit.Good, r.ours);
            var c = defending ? Side(cols, Loc.T("VOS DÉFENSES"), UIKit.Good) : Side(cols, enemy, UIKit.Bad);
            if (r.theirs.Count == 0 && r.stations == 0)
                UIKit.Size(UISkin.Text(c, Loc.T("aucune défense"), UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody), 34);
            LossLines(c, r.theirs);
            if (r.stations > 0) LossLine(c, r.stations, r.stationsLost, Loc.T("Station de défense"), feminine: true);
            UIKit.Size(UISkin.Button(panel, Loc.T("CONTINUER"), onClose, primary: true, fontSize: 32, wings: false), UIMetrics.MinTouch);
            return overlay;
        }
    }
}
