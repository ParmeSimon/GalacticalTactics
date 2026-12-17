using System;
using System.Collections.Generic;
using System.Text;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Colonie en vue 3D : terrain en relief, bâtiments, routes, toujours de nuit (rendu par ColonyView3D),
    /// avec par-dessus les panneaux de construction et d'information.
    /// Glisser pour se déplacer, pincer (ou molette) pour zoomer, tourner à deux doigts (ou clic droit) pour pivoter,
    /// toucher pour choisir.
    /// </summary>
    public class SurfaceScreen : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler, IScrollHandler
    {
        GameState s;
        StarData st;
        PlanetSurface map;
        Action onClose;
        Canvas canvas;
        RectTransform root;
        ColonyView3D view;

        bool dragging;
        float pinchDistance, pinchAngle;

        // Interface
        Text titleText, subtitleText, popText, needsText;
        RectTransform infoCard, infoContent, barsLayer;
        readonly List<(BuildingDef def, Button button, Image frame, Text sub)> cards = new();
        readonly List<Action> liveUpdates = new();
        readonly List<(ProductionItem q, RectTransform bar, RectTransform fill)> siteBars = new();

        // Placement d'un nouveau bâtiment
        BuildingType? placing;
        Vector2Int ghostAt;

        // Sélection d'un bâtiment existant ou d'un chantier
        int selectedIndex = -1;
        ProductionItem selectedSite;

        string objectsSignature, infoSignature;
        float signatureTimer;

        /// <summary>La colonie est toujours vue de nuit : c'est l'éclairage voulu (le jour était trop clair).</summary>
        public float Night => 1f;

        public StarData Star => st;
        public ColonyView3D View3D => view;

        public static SurfaceScreen Create(RectTransform parent, GameState s, StarData st, Action onClose)
        {
            var rt = UIKit.Stretch(UIKit.NewRect(parent, "PlanetSurface"));
            rt.SetSiblingIndex(0); // sous la barre du haut et les notifications du HUD
            var screen = rt.gameObject.AddComponent<SurfaceScreen>();
            screen.s = s;
            screen.st = st;
            screen.onClose = onClose;
            screen.map = Surface.Get(s, st);
            screen.canvas = parent.GetComponentInParent<Canvas>().rootCanvas;
            screen.root = rt;
            screen.Build(rt);
            return screen;
        }

        // ---------------- Construction ----------------

        void Build(RectTransform root)
        {
            view = ColonyView3D.Create(s, st);

            // Surface invisible qui reçoit les gestes sur la scène 3D.
            var catcher = root.gameObject.AddComponent<Image>();
            catcher.color = new Color(0, 0, 0, 0);

            barsLayer = UIKit.Stretch(UIKit.NewRect(root, "SiteBars"));

            BuildSummary(root);
            BuildBuildList(root);
            BuildInfoCard(root);

            // Retour à la galaxie (à gauche du bouton MENU du HUD).
            var back = UISkin.Button(root, "GALAXIE", Close, fontSize: 30, wings: false);
            UIKit.Place((RectTransform)back.transform, new Vector2(1, 1), new Vector2(-198, -20), new Vector2(210, UIMetrics.MinTouch));
            view.Night = 1f; // toujours de nuit

            RebuildObjects();
        }

        void OnDestroy()
        {
            if (view != null) Destroy(view.gameObject);
        }

        // ---------------- Objets ----------------

        string ObjectsSignature()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < st.buildings.Count; i++) sb.Append((int)st.buildings[i]).Append(st.buildingTiles.Count > i ? st.buildingTiles[i].ToString() : "?");
            sb.Append('|');
            foreach (var q in st.queue) if (q.isBuilding) sb.Append(q.GetHashCode()).Append(',');
            return sb.ToString();
        }

        void RebuildObjects()
        {
            objectsSignature = ObjectsSignature();
            view.RebuildObjects();
            UIKit.Clear(barsLayer);
            siteBars.Clear();
            foreach (var q in st.queue)
                if (q.isBuilding && q.tileX >= 0) SiteBar(q);

            // La sélection disparaît si le bâtiment n'existe plus.
            if (selectedIndex >= st.buildings.Count) selectedIndex = -1;
            if (selectedSite != null && !st.queue.Contains(selectedSite)) selectedSite = null;
            RefreshSelection();
        }

        void SiteBar(ProductionItem q)
        {
            var bg = UIKit.Panel(barsLayer, new Color(0, 0, 0, 0.75f), "SiteBar");
            bg.raycastTarget = false;
            var rt = bg.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.sizeDelta = new Vector2(110, 16);
            var fill = UIKit.NewRect(rt, "Fill");
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(q.Ratio, 1);
            fill.offsetMin = new Vector2(3, 3);
            fill.offsetMax = new Vector2(-3, -3);
            var fi = fill.gameObject.AddComponent<Image>();
            fi.color = UIKit.Gold;
            fi.raycastTarget = false;
            siteBars.Add((q, rt, fill));
        }

        void UpdateSiteBars()
        {
            foreach (var (q, bar, fill) in siteBars)
            {
                fill.anchorMax = new Vector2(q.Ratio, 1);
                int size = GameConfig.Buildings[q.building].Tiles;
                var world = view.FootprintCenter(new Vector2Int(q.tileX, q.tileY), size, 0.9f * size + 0.8f); // au-dessus de la grue
                var sp = view.Cam.WorldToScreenPoint(world);
                bool visible = sp.z > 0;
                bar.gameObject.SetActive(visible);
                if (!visible) continue;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(barsLayer, sp, null, out var local);
                bar.anchoredPosition = local + barsLayer.rect.size * 0.5f;
            }
        }

        void RefreshSelection()
        {
            if (selectedIndex >= 0)
                view.ShowSelection(st.buildingTiles[selectedIndex], GameConfig.Buildings[st.buildings[selectedIndex]].Tiles);
            else if (selectedSite != null)
                view.ShowSelection(new Vector2Int(selectedSite.tileX, selectedSite.tileY), GameConfig.Buildings[selectedSite.building].Tiles);
            else view.ShowSelection(null, 1);
            RebuildInfo();
        }

        // ---------------- Panneaux ----------------

        void BuildSummary(RectTransform root)
        {
            var panel = UIKit.Panel(root, UIKit.PanelColor, "Summary");
            UIKit.Place(panel.rectTransform, new Vector2(0, 1), new Vector2(16, -136), new Vector2(600, 170));
            var v = UIKit.VLayout(panel, 2);
            v.padding = new RectOffset(24, 24, 12, 12);
            // Hauteur selon le contenu : la ligne « Manque » peut passer sur deux lignes.
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            titleText = UISkin.Text(panel.transform, st.name.ToUpperInvariant(), 36, UISkin.TextSteel, UISkin.FontTitle);
            UIKit.Size(titleText, 46);
            subtitleText = UISkin.Text(panel.transform, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody);
            UIKit.Size(subtitleText, 28);
            popText = UISkin.Text(panel.transform, "", 28, UISkin.TextSteel, UISkin.FontBold);
            UIKit.Size(popText, 34);
            needsText = UISkin.Text(panel.transform, "", UIMetrics.TextMin, UIKit.Good, UISkin.FontBold);
            subtitleText.text = $"{(st.isCapital ? "Capitale" : "Colonie")}  •  sol {Surface.BiomeName(map.Biome).ToLowerInvariant()}";
            liveUpdates.Add(() =>
            {
                var p = Population.Stats(st);
                popText.text = $"{GameConfig.People(st.population)} hab.   •   Moral {st.morale:0} %";
                var missing = new List<string>();
                foreach (var n in Population.Needs(st, p)) if (!n.Met) missing.Add(n.Name);
                needsText.text = missing.Count == 0 ? "Tous les besoins sont satisfaits" : "Manque : " + string.Join(", ", missing);
                needsText.color = missing.Count == 0 ? UIKit.Good : UIKit.Bad;
            });
        }

        void BuildBuildList(RectTransform root)
        {
            var panel = UISkin.Panel(root, "BuildList");
            var rt = panel.rectTransform;
            rt.anchorMin = new Vector2(1, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(1, 0.5f);
            rt.offsetMin = new Vector2(-430, 16);
            rt.offsetMax = new Vector2(-16, -132);
            var inner = UIKit.Stretch(UIKit.NewRect(rt, "Inner"), 26, 24, 26, 24);
            var content = UIKit.ScrollArea(inner, 10);
            UIKit.Size(UISkin.Text(content, "CONSTRUIRE", 28, new Color(0.78f, 0.74f, 0.67f), UISkin.FontTitle), 40);

            foreach (var def in GameConfig.Buildings.Values)
            {
                if (!def.Buildable) continue;
                var d = def;
                var card = UIKit.Panel(content, UIKit.CardColor, "Card");
                UIKit.Size(card, 136);
                var button = card.gameObject.AddComponent<Button>();
                button.targetGraphic = card;
                var cb = button.colors;
                cb.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.55f);
                button.colors = cb;
                button.onClick.AddListener(() => StartPlacement(d.Type));

                var icon = UIKit.NewRect(card.transform, "Icon").gameObject.AddComponent<Image>();
                icon.sprite = UISkin.Sprite("bat_" + d.Sprite);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                UIKit.Place(icon.rectTransform, new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(104, 104));

                // Trois bandes fixes (nom / description / prix) : le texte rétrécit au lieu de déborder.
                var name = UISkin.Text(card.transform, d.Name, 26, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleLeft);
                CardBand(name, 18, 98, 6);   // haut : 32 px
                var desc = UISkin.Text(card.transform, d.Description, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleLeft);
                CardBand(desc, 16, 38, 38);  // milieu : 60 px (deux lignes)
                var sub = UISkin.Text(card.transform, "", UIMetrics.TextMin, UIKit.Gold, UISkin.FontBody, TextAnchor.MiddleLeft);
                CardBand(sub, 16, 6, 100);   // bas : 30 px
                cards.Add((d, button, card, sub));
            }
            liveUpdates.Add(UpdateCards);
        }

        /// <summary>Place un texte de carte dans une bande horizontale (marges en px depuis le bas et le haut de la carte), une seule taille de police qui rétrécit si besoin.</summary>
        static void CardBand(Text t, int minSize, float bottom, float top)
        {
            var r = t.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(118, bottom);
            r.offsetMax = new Vector2(-8, -top);
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = minSize;
            t.resizeTextMaxSize = t.fontSize;
        }

        void UpdateCards()
        {
            var empire = s.Empire(st.ownerId);
            foreach (var (def, button, frame, sub) in cards)
            {
                // Bâtiments pas encore débloqués par la recherche : on ne les montre pas.
                bool unlocked = empire == null || Research.IsUnlocked(empire, def.Type);
                if (frame.gameObject.activeSelf != unlocked) frame.gameObject.SetActive(unlocked);
                if (!unlocked) continue;

                bool can = GameRules.CanBuild(s, st, def.Type, out var reason);
                button.interactable = can;
                bool selected = placing == def.Type;
                frame.color = selected ? new Color(0.35f, 0.27f, 0.1f, 0.98f) : UIKit.CardColor;
                string price = GameConfig.Money(def.Cost);
                sub.text = can || reason == null ? price : $"{price}  •  {reason}";
                sub.color = can || reason == null ? UIKit.Gold : UIKit.Bad;
            }
        }

        void BuildInfoCard(RectTransform root)
        {
            var panel = UIKit.Panel(root, UIKit.PanelColor, "Info");
            infoCard = panel.rectTransform;
            UIKit.Place(infoCard, new Vector2(0, 1), new Vector2(16, -350), new Vector2(600, 270));
            infoContent = UIKit.Stretch(UIKit.NewRect(infoCard, "Content"), 24, 14, 24, 12);
            var v = UIKit.VLayout(infoContent, 4);
            v.childForceExpandHeight = false;
            infoCard.gameObject.SetActive(false);
        }

        void RebuildInfo()
        {
            infoSignature = InfoSignature();
            UIKit.Clear(infoContent);
            infoLive.Clear();
            bool show = placing != null || selectedIndex >= 0 || selectedSite != null;
            infoCard.gameObject.SetActive(show);
            if (!show) return;

            if (placing != null)
            {
                var def = GameConfig.Buildings[placing.Value];
                InfoTitle($"PLACER : {def.Name.ToUpperInvariant()}");
                InfoLine($"{def.Description}  •  {GameConfig.Money(def.Cost)}", UISkin.TextSteel);
                var hint = InfoLine("", UISkin.TextDim);
                infoLive.Add(() =>
                {
                    bool ok = Surface.CanPlace(s, st, placing.Value, ghostAt);
                    hint.text = ok ? "Touchez la carte pour déplacer, puis validez." : "Impossible ici : il faut un sol libre et constructible.";
                    hint.color = ok ? UISkin.TextDim : UIKit.Bad;
                });
                var row = InfoButtons();
                var ok2 = UISkin.Button(row, "CONSTRUIRE ICI", ConfirmPlacement, primary: true, fontSize: 28, wings: false);
                UIKit.Size(ok2, -1, 300);
                infoLive.Add(() => ok2.interactable = Surface.CanPlace(s, st, placing.Value, ghostAt) && GameRules.CanBuild(s, st, placing.Value, out _));
                UIKit.Size(UISkin.Button(row, "ANNULER", CancelPlacement, fontSize: 28, wings: false), -1, 220);
                return;
            }

            if (selectedSite != null)
            {
                var q = selectedSite;
                var def = GameConfig.Buildings[q.building];
                InfoTitle(def.Name.ToUpperInvariant());
                InfoLine(def.Description, UISkin.TextSteel);
                var status = InfoLine("", UIKit.Gold);
                infoLive.Add(() =>
                {
                    float left = GameRules.SecondsLeft(st, q);
                    bool first = GameRules.IsActive(st, q);
                    status.text = first ? $"En construction : {q.Ratio * 100:0} %  •  reste {GameConfig.Duration(left)}" : "En attente dans la file de production";
                });
                var row = InfoButtons();
                if (!GameRules.IsColonyCentre(q)) // le centre d'une nouvelle colonie ne s'annule pas
                    UIKit.Size(UISkin.Button(row, "ANNULER LE CHANTIER", () => { GameRules.CancelProduction(s, st, q); selectedSite = null; RebuildObjects(); }, fontSize: 26, wings: false), -1, 330);
                UIKit.Size(UISkin.Button(row, "FERMER", ClearSelection, fontSize: 26, wings: false), -1, 190);
                return;
            }

            {
                int index = selectedIndex;
                var def = GameConfig.Buildings[st.buildings[index]];
                InfoTitle(def.Name.ToUpperInvariant());
                InfoLine(def.Description, UISkin.TextSteel);
                var detail = InfoLine("", UISkin.TextDim);
                infoLive.Add(() =>
                {
                    var p = Population.Stats(st);
                    float f = def.Energy < 0 ? p.Efficiency : def.Workers > 0 ? p.WorkerRatio : 1f;
                    string energy = def.Energy == 0 ? "" : def.Energy > 0 ? $"  •  produit {def.Energy} d'énergie" : $"  •  consomme {-def.Energy} d'énergie";
                    string staff = def.Workers > 0 ? $"{GameConfig.People(def.Workers)} employés" : "Aucun employé";
                    detail.text = $"{staff}{energy}\nFonctionne à {f * 100:0} %" + (f < 0.995f ? "  (manque d'énergie ou de main-d'œuvre)" : "");
                    detail.color = f < 0.995f ? UIKit.Bad : UISkin.TextDim;
                });
                var row = InfoButtons();
                if (GameRules.CanDemolish(st, index))
                {
                    long refund = (long)(def.Cost * GameRules.DemolishRefund);
                    UIKit.Size(UISkin.Button(row, $"DÉMOLIR  +{GameConfig.Money(refund)}", () =>
                    {
                        GameRules.Demolish(s, st, index);
                        selectedIndex = -1;
                        RebuildObjects();
                    }, fontSize: 26, wings: false), -1, 330);
                }
                UIKit.Size(UISkin.Button(row, "FERMER", ClearSelection, fontSize: 26, wings: false), -1, 190);
            }
        }

        readonly List<Action> infoLive = new();

        string InfoSignature() => $"{placing}|{selectedIndex}|{selectedSite?.GetHashCode()}";

        void InfoTitle(string text) => UIKit.Size(UISkin.Text(infoContent, text, 30, UISkin.TextWarm, UISkin.FontTitle), 40);

        Text InfoLine(string text, Color color)
        {
            var t = UISkin.Text(infoContent, text, UIMetrics.TextMin, color, UISkin.FontBody, TextAnchor.UpperLeft);
            var fitter = t.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return t;
        }

        RectTransform InfoButtons()
        {
            UIKit.Spacer(infoContent, 4);
            return UIKit.Row(infoContent, UIMetrics.MinTouch, 16);
        }

        // ---------------- Placement ----------------

        public void StartPlacement(BuildingType type)
        {
            placing = type;
            selectedIndex = -1;
            selectedSite = null;
            view.ShowSelection(null, 1);
            var def = GameConfig.Buildings[type];
            ghostAt = Surface.FindSpot(s, st, type) ?? map.Center;
            UpdateGhost();
            view.Focus(view.FootprintCenter(ghostAt, def.Tiles));
            RebuildInfo();
        }

        void UpdateGhost()
        {
            if (placing == null) { view.ShowGhost(null, default, false); return; }
            view.ShowGhost(placing, ghostAt, Surface.CanPlace(s, st, placing.Value, ghostAt));
        }

        void ConfirmPlacement()
        {
            if (placing == null) return;
            var type = placing.Value;
            if (!GameRules.Build(s, st, type, ghostAt)) { UpdateGhost(); return; }
            CancelPlacement();
            RebuildObjects();
        }

        void CancelPlacement()
        {
            placing = null;
            UpdateGhost();
            RebuildInfo();
        }

        void ClearSelection()
        {
            selectedIndex = -1;
            selectedSite = null;
            RefreshSelection();
        }

        // ---------------- Gestes ----------------

        public void OnBeginDrag(PointerEventData e) => dragging = true;

        public void OnDrag(PointerEventData e)
        {
            if (Input.touchCount >= 2) return; // pincement et rotation gérés dans Update
            if (e.button == PointerEventData.InputButton.Right) view.Rotate(e.delta.x * 0.25f);
            else view.Pan(e.delta);
        }

        public void OnEndDrag(PointerEventData e) => dragging = false;

        public void OnScroll(PointerEventData e) => view.Zoom(Mathf.Pow(1.15f, e.scrollDelta.y));

        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging || dragging || e.button != PointerEventData.InputButton.Left) return;
            Tap(e.position);
        }

        void Tap(Vector2 screenPos)
        {
            if (!view.ScreenToCell(screenPos, out var cell)) return;

            if (placing != null)
            {
                int size = GameConfig.Buildings[placing.Value].Tiles;
                ghostAt = new Vector2Int(Mathf.FloorToInt(cell.x - (size - 1) * 0.5f), Mathf.FloorToInt(cell.y - (size - 1) * 0.5f));
                UpdateGhost();
                return;
            }

            var tile = new Vector2Int(Mathf.FloorToInt(cell.x), Mathf.FloorToInt(cell.y));
            selectedIndex = Surface.BuildingAt(st, tile);
            selectedSite = selectedIndex < 0 ? Surface.SiteAt(st, tile) : null;
            RefreshSelection();
        }

        public void Close() => onClose?.Invoke();

        // ---------------- Rafraîchissement ----------------

        void Update()
        {
            if (st.ownerId != s.playerEmpireId) { Close(); return; }

            // Deux doigts : pincer pour zoomer, tourner pour pivoter la vue.
            if (Input.touchCount == 2)
            {
                var t0 = Input.GetTouch(0);
                var t1 = Input.GetTouch(1);
                var d = t1.position - t0.position;
                float dist = d.magnitude;
                float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                if (t0.phase == TouchPhase.Began || t1.phase == TouchPhase.Began || pinchDistance <= 0) { pinchDistance = dist; pinchAngle = ang; }
                else if (dist > 1f)
                {
                    view.Zoom(dist / pinchDistance);
                    view.Rotate(Mathf.DeltaAngle(pinchAngle, ang));
                    pinchDistance = dist;
                    pinchAngle = ang;
                }
            }
            else pinchDistance = 0;

            // Changements de la colonie : vérifiés 5 fois par seconde, pas à chaque image (moins de travail et de mémoire).
            if ((signatureTimer -= Time.unscaledDeltaTime) <= 0f)
            {
                signatureTimer = 0.2f;
                if (ObjectsSignature() != objectsSignature) RebuildObjects();
                if (InfoSignature() != infoSignature) RebuildInfo();
            }
            UpdateSiteBars();
            foreach (var u in liveUpdates) u();
            foreach (var u in infoLive) u();
        }

        // ---------------- Captures automatiques ----------------

        public void DebugNight(bool on)
        {
            view.Night = 1f; // la colonie est toujours de nuit
        }

        public void DebugSelectBuilding(BuildingType type)
        {
            CancelPlacement();
            selectedIndex = st.buildings.IndexOf(type);
            selectedSite = null;
            RefreshSelection();
            if (selectedIndex >= 0) view.Focus(view.FootprintCenter(st.buildingTiles[selectedIndex], GameConfig.Buildings[type].Tiles));
        }

        public void DebugConfirm() => ConfirmPlacement();

        /// <summary>Zoom des captures : 1 = vue normale, plus petit = plus loin.</summary>
        public void DebugZoom(float z)
        {
            view.Distance = 13f / Mathf.Max(0.1f, z);
            view.Focus(view.FootprintCenter(map.Center, 2));
        }

        public void DebugRotate(float degrees) => view.Rotate(degrees);
    }
}
