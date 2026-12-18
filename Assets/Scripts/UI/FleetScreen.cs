using System;
using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Fenêtre « FLOTTE » : chaque type de vaisseau de la flotte, avec son nombre, ses caractéristiques
    /// et son vrai modèle 3D qui tourne sur lui-même (rendu dans une texture par une petite caméra dédiée).
    /// </summary>
    public class FleetScreen : MonoBehaviour
    {
        const int StageLayer = 29;                                  // calque réservé aux aperçus 3D
        static readonly Vector3 StageOrigin = new(0f, -5000f, 5000f); // loin de la galaxie, hors de vue de sa caméra
        const float SlotSpacing = 20f, ModelSize = 4f, SpinSpeed = 35f;
        const int PreviewW = 512, PreviewH = 320;
        const float CardW = 330f, CardH = 340f, PreviewH_UI = 200f;

        GameState s;
        FleetData fleet;
        Action onClose;
        Text title, cargoText;
        Button embarkButton, disembarkButton;
        RectTransform grid;
        GameObject stage;
        string signature;
        float checkTimer;
        readonly List<Transform> spinners = new();
        readonly List<RenderTexture> textures = new();

        public static FleetScreen Create(Transform parent, GameState s, FleetData fleet, Action onClose)
        {
            var overlay = UIKit.Overlay(parent, new Color(0, 0, 0, 0.7f));
            overlay.name = "Fleet";
            var screen = overlay.gameObject.AddComponent<FleetScreen>();
            screen.s = s;
            screen.fleet = fleet;
            screen.onClose = onClose;
            screen.Build(overlay.rectTransform);
            return screen;
        }

        void Build(RectTransform root)
        {
            var panel = UISkin.Panel(root, "Panel");
            UIKit.Stretch(panel.rectTransform, 12, 8, 12, 8);
            var inner = UIKit.Stretch(UIKit.NewRect(panel.transform, "Inner"), 26, 18, 26, 16);

            // En-tête : nom de la flotte, nombre de vaisseaux, fermer.
            var head = UIKit.NewRect(inner, "Head");
            head.anchorMin = new Vector2(0, 1);
            head.anchorMax = new Vector2(1, 1);
            head.pivot = new Vector2(0.5f, 1);
            head.offsetMin = new Vector2(0, -UIMetrics.MinTouch);
            head.offsetMax = Vector2.zero;
            UIKit.HLayout(head, UIMetrics.TouchGap);
            title = UISkin.Text(head, "", 34, UISkin.TextSteel, UISkin.FontTitle);
            UIKit.Size(title, -1, -1, 1);
            // Soutes : blindés à bord, embarqués depuis la garnison d'une de vos planètes (ou rendus à celle-ci).
            if (Equipment.Capacity(s.Empire(fleet.ownerId), fleet) > 0)
            {
                cargoText = UISkin.Text(head, "", 26, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleRight);
                UIKit.Size(cargoText, -1, 330);
                embarkButton = UISkin.Button(head, Loc.T("EMBARQUER"), () => { GameRules.Embark(s, fleet); RefreshCargo(); }, fontSize: 26, wings: false);
                UIKit.Size(embarkButton, -1, 230);
                disembarkButton = UISkin.Button(head, Loc.T("DÉBARQUER"), () => { GameRules.Disembark(s, fleet); RefreshCargo(); }, fontSize: 26, wings: false);
                UIKit.Size(disembarkButton, -1, 230);
            }
            UIKit.Size(UISkin.Button(head, Loc.T("FERMER"), () => onClose?.Invoke(), fontSize: 26, wings: false), -1, 170);

            // Cartes des types de vaisseaux (défilement vertical si la flotte est très variée).
            var area = UIKit.Stretch(UIKit.NewRect(inner, "Area"), 0, 0, 0, UIMetrics.MinTouch + 12);
            var viewport = UIKit.Stretch(UIKit.NewRect(area, "Viewport"));
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            grid = UIKit.NewRect(viewport, "Grid");
            grid.anchorMin = new Vector2(0, 1);
            grid.anchorMax = new Vector2(1, 1);
            grid.pivot = new Vector2(0.5f, 1);
            grid.offsetMin = grid.offsetMax = Vector2.zero;
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(CardW, CardH);
            g.spacing = new Vector2(UIMetrics.TouchGap, UIMetrics.TouchGap);
            g.childAlignment = TextAnchor.UpperCenter;
            grid.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = grid;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            Rebuild();
        }

        /// <summary>Blindés à bord et boutons des soutes : on n'embarque et ne débarque qu'en orbite d'une de ses planètes.</summary>
        void RefreshCargo()
        {
            if (cargoText == null) return;
            int cap = Equipment.Capacity(s.Empire(fleet.ownerId), fleet);
            cargoText.text = Loc.F("BLINDÉS À BORD  {0} / {1}", fleet.CargoCount, cap);
            var home = GameRules.HomeOrbit(s, fleet);
            embarkButton.interactable = home != null && home.armored > 0 && GameRules.FreeCargo(s, fleet) > 0;
            disembarkButton.interactable = home != null && fleet.CargoCount > 0;
        }

        string Signature() => string.Join(",", fleet.Ships.Select(t => ((int)t).ToString())) + "|" + string.Join(",", fleet.cargo ?? new List<UnitType>())
                              + string.Concat(fleet.Ships.Distinct().Select(t => "|" + Stats(t)));

        /// <summary>Caractéristiques d'un vaisseau avec son équipement (missiles, boucliers, modules).</summary>
        string Stats(UnitType t)
        {
            var e = s.Empire(fleet.ownerId);
            return Loc.F("Att. {0} • Coque {1} • Vit. {2}", Equipment.Attack(e, t), Equipment.Hull(e, t), Equipment.SpeedClass(e, t));
        }

        void Rebuild()
        {
            signature = Signature();
            ClearStage();
            UIKit.Clear(grid);

            title.text = fleet.CargoCount > 0 ? Loc.F("FLOTTE  •  {0} à bord", GameRules.GroundComposition(fleet.cargo)) : Loc.T("FLOTTE");
            RefreshCargo();

            stage = new GameObject("FleetPreviewStage");
            stage.transform.position = StageOrigin;
            int slot = 0;
            foreach (var grp in fleet.Ships.GroupBy(t => t).OrderByDescending(gr => GameConfig.Units[gr.Key].Hull))
                Card(GameConfig.Units[grp.Key], grp.Count(), slot++);
        }

        void Card(UnitDef def, int count, int slot)
        {
            var card = UIKit.Panel(grid, UIKit.CardColor, "Card");
            var v = UIKit.VLayout(card, 4, 0, TextAnchor.UpperCenter);
            v.padding = new RectOffset(10, 10, 10, 8);

            // Aperçu 3D (ou l'image du vaisseau si le modèle n'a pas encore été exporté).
            var pic = UIKit.NewRect(card.transform, "Preview");
            UIKit.Size(pic, PreviewH_UI);
            var rt = Preview(def, slot);
            if (rt != null)
            {
                var raw = pic.gameObject.AddComponent<RawImage>();
                raw.texture = rt;
                raw.raycastTarget = false;
            }
            else
            {
                var img = pic.gameObject.AddComponent<Image>();
                img.sprite = def.Icon != null ? UISkin.Sprite("vaisseau_" + def.Icon) : null;
                img.preserveAspect = true;
                img.raycastTarget = false;
            }

            var nameRow = UIKit.Row(card.transform, 44, 8);
            UIKit.Size(UISkin.Text(nameRow, def.Name.ToUpperInvariant(), 28, UISkin.TextSteel, UISkin.FontBold), -1, -1, 1);
            UIKit.Size(UISkin.Text(nameRow, $"× {count}", 36, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleRight), -1, 90);
            var stats = UISkin.Text(card.transform, Stats(def.Type), UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody);
            UIKit.Size(stats, 34);
            // Toujours sur une seule ligne : les grands nombres rétrécissent au lieu de sortir de la carte.
            stats.verticalOverflow = VerticalWrapMode.Truncate;
            stats.resizeTextForBestFit = true;
            stats.resizeTextMinSize = 16;
            stats.resizeTextMaxSize = UIMetrics.TextMin;
        }

        /// <summary>Pose le modèle sur la scène d'aperçu et renvoie la texture où sa caméra le dessine (null si pas de modèle).</summary>
        RenderTexture Preview(UnitDef def, int slot)
        {
            if (def.Icon == null) return null;
            var pivot = new GameObject("Slot " + slot).transform;
            pivot.SetParent(stage.transform, false);
            pivot.localPosition = new Vector3(slot * SlotSpacing, 0, 0);
            pivot.gameObject.layer = StageLayer;
            var spin = new GameObject("Spin").transform;
            spin.SetParent(pivot, false);
            spin.localRotation = Quaternion.Euler(0, 140f + slot * 37f, 0); // chaque modèle part d'un angle différent
            spin.gameObject.layer = StageLayer;
            if (ShipModels.Spawn("vaisseau_" + def.Icon, spin, ModelSize, null, StageLayer) == null)
            {
                Destroy(pivot.gameObject);
                return null;
            }
            spinners.Add(spin);

            var rt = new RenderTexture(PreviewW, PreviewH, 16, RenderTextureFormat.ARGB32) { name = "Aperçu " + def.Name, antiAliasing = 2 };
            textures.Add(rt);
            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(pivot, false);
            camGo.transform.localPosition = new Vector3(0, 2.1f, -5.6f);
            camGo.transform.LookAt(pivot.position + new Vector3(0, -0.1f, 0));
            var cam = camGo.AddComponent<Camera>();
            cam.cullingMask = 1 << StageLayer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.fieldOfView = 32f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 50f;
            cam.targetTexture = rt;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            return rt;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime; // tourne aussi quand le jeu est en pause
            foreach (var t in spinners)
                if (t != null) t.Rotate(0, SpinSpeed * dt, 0, Space.Self);

            checkTimer -= dt;
            if (checkTimer > 0) return;
            checkTimer = 0.5f;
            if (!s.fleets.Contains(fleet)) { onClose?.Invoke(); return; } // flotte disparue (colonie fondée, détruite…)
            if (Signature() != signature) Rebuild();
            RefreshCargo();
        }

        void ClearStage()
        {
            spinners.Clear();
            if (stage != null) Destroy(stage);
            stage = null;
            foreach (var rt in textures)
            {
                rt.Release();
                Destroy(rt);
            }
            textures.Clear();
        }

        void OnDestroy() => ClearStage();
    }
}
