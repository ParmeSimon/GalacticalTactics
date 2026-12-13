using System;
using System.Collections.Generic;
using System.Text;
using GalacticTactics.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Carte d'une planète en vue isométrique : terrain, obstacles, bâtiments et chantiers.
    /// On y choisit l'emplacement des nouveaux bâtiments, on consulte et on démolit les bâtiments existants.
    /// Glisser pour se déplacer, pincer (ou molette) pour zoomer, toucher pour choisir.
    /// </summary>
    public class SurfaceScreen : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler, IScrollHandler
    {
        // Taille d'une case dans l'interface (les visuels sont dessinés au double).
        const float TileW = 128f, TileH = 64f;
        const float MinZoom = 0.45f, MaxZoom = 2.2f;

        GameState s;
        StarData st;
        PlanetSurface map;
        Action onClose;
        Canvas canvas;

        RectTransform world, tilesLayer, marksLayer, objectsLayer, overlayLayer;
        float zoom = 1f;
        bool dragging;
        float pinchDistance;

        // Interface
        Text titleText, subtitleText, popText, needsText;
        RectTransform infoCard, infoContent;
        readonly List<(BuildingDef def, Button button, Image frame, Text sub)> cards = new();
        readonly List<Action> liveUpdates = new();
        readonly List<(ProductionItem q, RectTransform fill)> siteBars = new();

        // Placement d'un nouveau bâtiment
        BuildingType? placing;
        Vector2Int ghostAt;
        Image ghostImage, ghostMark;

        // Sélection d'un bâtiment existant ou d'un chantier
        int selectedIndex = -1;
        ProductionItem selectedSite;
        Image selectionMark;

        string objectsSignature, infoSignature;

        public StarData Star => st;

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
            screen.Build(rt);
            return screen;
        }

        // ---------------- Construction ----------------

        void Build(RectTransform root)
        {
            // Ciel (reçoit aussi les gestes sur la carte).
            var sky = root.gameObject.AddComponent<Image>();
            sky.sprite = UISkin.Sprite("surface_ciel");
            sky.color = Color.white;

            world = UIKit.NewRect(root, "World");
            world.anchorMin = world.anchorMax = new Vector2(0.5f, 0.5f);
            world.pivot = new Vector2(0.5f, 0.5f);
            world.sizeDelta = Vector2.zero;
            tilesLayer = Layer("Tiles");
            marksLayer = Layer("Marks");
            objectsLayer = Layer("Objects");
            overlayLayer = Layer("Overlay");
            BuildTiles();

            selectionMark = MarkImage();
            selectionMark.color = new Color(0.45f, 0.85f, 1f, 0.95f);
            selectionMark.gameObject.SetActive(false);
            ghostMark = MarkImage();
            ghostMark.gameObject.SetActive(false);
            ghostImage = UIKit.NewRect(overlayLayer, "Ghost").gameObject.AddComponent<Image>();
            ghostImage.raycastTarget = false;
            ghostImage.rectTransform.pivot = new Vector2(0.5f, 0f);
            ghostImage.gameObject.SetActive(false);

            BuildSummary(root);
            BuildBuildList(root);
            BuildInfoCard(root);

            // Retour à la galaxie (à gauche du bouton MENU du HUD).
            var back = UISkin.Button(root, "GALAXIE", Close, fontSize: 30, wings: false);
            UIKit.Place((RectTransform)back.transform, new Vector2(1, 1), new Vector2(-198, -20), new Vector2(210, UIMetrics.MinTouch));

            // Vue de départ : centrée sur le centre de la colonie.
            ApplyZoom();
            var c = Center(map.Center.x + 0.5f, map.Center.y + 0.5f);
            world.anchoredPosition = new Vector2(-c.x * zoom - 150f, -c.y * zoom);
            ClampPan();
            RebuildObjects();
        }

        RectTransform Layer(string name)
        {
            var rt = UIKit.NewRect(world, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            return rt;
        }

        Image MarkImage()
        {
            var img = UIKit.NewRect(marksLayer, "Mark").gameObject.AddComponent<Image>();
            img.sprite = UISkin.Sprite("sol_selection");
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Centre d'une case (ou d'un point en coordonnées de case) dans le repère de la carte.</summary>
        Vector2 Center(float i, float j)
        {
            float c = (map.Size - 1) * 0.5f;
            return new Vector2((i - j) * TileW * 0.5f, -(i + j - 2 * c) * TileH * 0.5f);
        }

        /// <summary>Sommet bas de l'emprise d'un objet de size x size cases posé en (i, j).</summary>
        Vector2 Foot(Vector2Int at, int size) => Center(at.x + size - 1, at.y + size - 1) + new Vector2(0, -TileH * 0.5f);

        Vector2 FootprintCenter(Vector2Int at, int size) => Center(at.x + (size - 1) * 0.5f, at.y + (size - 1) * 0.5f);

        void BuildTiles()
        {
            string biome = Surface.BiomeKey(map.Biome);
            var order = new List<Vector2Int>();
            for (int y = 0; y < map.Size; y++)
            for (int x = 0; x < map.Size; x++)
                if (map.IsLand(x, y)) order.Add(new Vector2Int(x, y));
            order.Sort((a, b) => (a.x + a.y).CompareTo(b.x + b.y) != 0 ? (a.x + a.y).CompareTo(b.x + b.y) : a.x.CompareTo(b.x));
            foreach (var t in order)
            {
                var img = UIKit.NewRect(tilesLayer, "Tile").gameObject.AddComponent<Image>();
                img.sprite = UISkin.Sprite($"sol_{biome}_{map.Variant[t.y * map.Size + t.x]}");
                img.raycastTarget = false;
                var rt = img.rectTransform;
                float h = img.sprite != null ? img.sprite.rect.height * 0.5f : 84f;
                rt.sizeDelta = new Vector2(TileW, h);
                rt.pivot = new Vector2(0.5f, (h - TileH * 0.5f) / h);
                rt.anchoredPosition = Center(t.x, t.y);
            }
        }

        // ---------------- Objets (obstacles, bâtiments, chantiers) ----------------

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
            UIKit.Clear(objectsLayer);
            foreach (Transform child in overlayLayer) if (child != ghostImage.transform) Destroy(child.gameObject);
            siteBars.Clear();

            var items = new List<(int key, Action create)>();
            string biome = Surface.BiomeKey(map.Biome);
            for (int y = 0; y < map.Size; y++)
            for (int x = 0; x < map.Size; x++)
            {
                int d = map.DecorAt(x, y);
                if (d == 0) continue;
                var at = new Vector2Int(x, y);
                string sprite = d == 1 ? $"deco_rocher_{biome}" : $"deco_cratere_{biome}";
                items.Add((SortKey(at, 1), () => Sprite(objectsLayer, sprite, Foot(at, 1))));
            }
            for (int i = 0; i < st.buildings.Count && i < st.buildingTiles.Count; i++)
            {
                var def = GameConfig.Buildings[st.buildings[i]];
                var at = st.buildingTiles[i];
                items.Add((SortKey(at, def.Size), () => Sprite(objectsLayer, "bat_" + def.Sprite, Foot(at, def.Size))));
            }
            foreach (var q in st.queue)
            {
                if (!q.isBuilding || q.tileX < 0) continue;
                var def = GameConfig.Buildings[q.building];
                var at = new Vector2Int(q.tileX, q.tileY);
                var item = q;
                items.Add((SortKey(at, def.Size), () =>
                {
                    Sprite(objectsLayer, "bat_construction" + def.Size, Foot(at, def.Size));
                    SiteBar(item, FootprintCenter(at, def.Size) + new Vector2(0, 70f * def.Size));
                }));
            }
            items.Sort((a, b) => a.key.CompareTo(b.key));
            foreach (var (_, create) in items) create();

            // La sélection disparaît si le bâtiment n'existe plus.
            if (selectedIndex >= st.buildings.Count) selectedIndex = -1;
            if (selectedSite != null && !st.queue.Contains(selectedSite)) { selectedSite = null; }
            RefreshSelection();
        }

        static int SortKey(Vector2Int at, int size) => (at.x + at.y + 2 * (size - 1)) * 1000 + (at.x - at.y + 500);

        Image Sprite(RectTransform layer, string sprite, Vector2 foot)
        {
            var img = UIKit.NewRect(layer, sprite).gameObject.AddComponent<Image>();
            img.sprite = UISkin.Sprite(sprite);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.pivot = new Vector2(0.5f, 0f);
            if (img.sprite != null) rt.sizeDelta = img.sprite.rect.size * 0.5f;
            rt.anchoredPosition = foot;
            return img;
        }

        void SiteBar(ProductionItem q, Vector2 pos)
        {
            var bg = UIKit.Panel(overlayLayer, new Color(0, 0, 0, 0.75f), "SiteBar");
            bg.raycastTarget = false;
            var rt = bg.rectTransform;
            rt.sizeDelta = new Vector2(110, 16);
            rt.anchoredPosition = pos;
            var fill = UIKit.NewRect(rt, "Fill");
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(q.Ratio, 1);
            fill.offsetMin = new Vector2(3, 3);
            fill.offsetMax = new Vector2(-3, -3);
            var fi = fill.gameObject.AddComponent<Image>();
            fi.color = UIKit.Gold;
            fi.raycastTarget = false;
            siteBars.Add((q, fill));
        }

        void RefreshSelection()
        {
            if (selectedIndex >= 0)
            {
                var def = GameConfig.Buildings[st.buildings[selectedIndex]];
                PlaceMark(selectionMark, st.buildingTiles[selectedIndex], def.Size);
            }
            else if (selectedSite != null)
            {
                var def = GameConfig.Buildings[selectedSite.building];
                PlaceMark(selectionMark, new Vector2Int(selectedSite.tileX, selectedSite.tileY), def.Size);
            }
            else selectionMark.gameObject.SetActive(false);
            RebuildInfo();
        }

        void PlaceMark(Image mark, Vector2Int at, int size)
        {
            mark.gameObject.SetActive(true);
            mark.rectTransform.sizeDelta = new Vector2(TileW * size, TileH * size);
            mark.rectTransform.anchoredPosition = FootprintCenter(at, size);
        }

        // ---------------- Panneaux ----------------

        void BuildSummary(RectTransform root)
        {
            var panel = UIKit.Panel(root, UIKit.PanelColor, "Summary");
            UIKit.Place(panel.rectTransform, new Vector2(0, 1), new Vector2(16, -136), new Vector2(600, 170));
            var v = UIKit.VLayout(panel, 2);
            v.padding = new RectOffset(24, 24, 12, 12);
            titleText = UISkin.Text(panel.transform, st.name.ToUpperInvariant(), 36, UISkin.TextSteel, UISkin.FontTitle);
            UIKit.Size(titleText, 46);
            subtitleText = UISkin.Text(panel.transform, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody);
            UIKit.Size(subtitleText, 28);
            popText = UISkin.Text(panel.transform, "", 28, UISkin.TextSteel, UISkin.FontBold);
            UIKit.Size(popText, 34);
            needsText = UISkin.Text(panel.transform, "", UIMetrics.TextMin, UIKit.Good, UISkin.FontBold);
            UIKit.Size(needsText, 30);
            subtitleText.text = $"{(st.isCapital ? "Capitale" : "Colonie")}  •  sol {Surface.BiomeName(map.Biome).ToLowerInvariant()}";
            liveUpdates.Add(() =>
            {
                var p = Population.Stats(st);
                popText.text = $"{GameConfig.People(st.population)} hab.   •   Moral {st.morale:0} %   •   Énergie {p.EnergyProduced}/{p.EnergyNeeded}";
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
                UIKit.Size(card, 112);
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

                var name = UISkin.Text(card.transform, d.Name, 26, UISkin.TextSteel, UISkin.FontBold, TextAnchor.UpperLeft);
                UIKit.Stretch(name.rectTransform, 118, 50, 8, 8);
                var sub = UISkin.Text(card.transform, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.LowerLeft);
                UIKit.Stretch(sub.rectTransform, 118, 6, 8, 40);
                cards.Add((d, button, card, sub));
            }
            liveUpdates.Add(UpdateCards);
        }

        void UpdateCards()
        {
            foreach (var (def, button, frame, sub) in cards)
            {
                bool can = GameRules.CanBuild(s, st, def.Type, out var reason);
                button.interactable = can;
                bool selected = placing == def.Type;
                frame.color = selected ? new Color(0.35f, 0.27f, 0.1f, 0.98f) : UIKit.CardColor;
                string price = GameConfig.Money(def.Cost);
                sub.text = can || reason == null
                    ? $"{def.Description}\n<color=#{UIKit.Hex(UIKit.Gold)}>{price}</color>"
                    : $"{def.Description}\n<color=#{UIKit.Hex(UIKit.Bad)}>{price}  •  {reason}</color>";
            }
        }

        void BuildInfoCard(RectTransform root)
        {
            var panel = UIKit.Panel(root, UIKit.PanelColor, "Info");
            infoCard = panel.rectTransform;
            UIKit.Place(infoCard, new Vector2(0, 1), new Vector2(16, -318), new Vector2(600, 270));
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
                    hint.text = ok ? "Touchez la carte pour déplacer, puis validez." : "Emplacement occupé : touchez une zone libre.";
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
                    float left = (q.total - q.progress) * 100f / Mathf.Max(1, st.fabrication);
                    bool first = st.queue.Count > 0 && st.queue[0] == q;
                    status.text = first ? $"En construction : {q.Ratio * 100:0} %  •  reste {GameConfig.Duration(left)}" : "En attente dans la file de production";
                });
                var row = InfoButtons();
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
            selectionMark.gameObject.SetActive(false);
            var def = GameConfig.Buildings[type];
            ghostAt = Surface.FindSpot(s, st, type) ?? map.Center;
            ghostImage.sprite = UISkin.Sprite("bat_" + def.Sprite);
            if (ghostImage.sprite != null) ghostImage.rectTransform.sizeDelta = ghostImage.sprite.rect.size * 0.5f;
            ghostImage.gameObject.SetActive(true);
            ghostMark.gameObject.SetActive(true);
            UpdateGhost();
            FocusOn(FootprintCenter(ghostAt, def.Size));
            RebuildInfo();
        }

        void UpdateGhost()
        {
            if (placing == null) return;
            var def = GameConfig.Buildings[placing.Value];
            bool ok = Surface.CanPlace(s, st, placing.Value, ghostAt);
            PlaceMark(ghostMark, ghostAt, def.Size);
            ghostMark.color = ok ? new Color(0.4f, 1f, 0.5f, 0.95f) : new Color(1f, 0.35f, 0.3f, 0.95f);
            ghostImage.rectTransform.anchoredPosition = Foot(ghostAt, def.Size);
            ghostImage.color = ok ? new Color(1f, 1f, 1f, 0.78f) : new Color(1f, 0.55f, 0.5f, 0.6f);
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
            ghostImage.gameObject.SetActive(false);
            ghostMark.gameObject.SetActive(false);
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
            if (Input.touchCount >= 2) return; // pincement géré dans Update
            world.anchoredPosition += e.delta / canvas.scaleFactor;
            ClampPan();
        }

        public void OnEndDrag(PointerEventData e) => dragging = false;

        public void OnScroll(PointerEventData e) => ZoomAt(e.position, Mathf.Pow(1.15f, e.scrollDelta.y));

        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging || dragging) return;
            Tap(e.position);
        }

        void Tap(Vector2 screenPos)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(world, screenPos, null, out var local)) return;
            var (fi, fj) = ToTile(local);

            if (placing != null)
            {
                int size = GameConfig.Buildings[placing.Value].Size;
                ghostAt = new Vector2Int(Mathf.RoundToInt(fi - (size - 1) * 0.5f), Mathf.RoundToInt(fj - (size - 1) * 0.5f));
                UpdateGhost();
                return;
            }

            var tile = new Vector2Int(Mathf.RoundToInt(fi), Mathf.RoundToInt(fj));
            selectedIndex = Surface.BuildingAt(st, tile);
            selectedSite = selectedIndex < 0 ? Surface.SiteAt(st, tile) : null;
            if (selectedIndex < 0 && selectedSite == null) selectedIndex = PickTallBuilding(local);
            RefreshSelection();
        }

        (float i, float j) ToTile(Vector2 local)
        {
            float c = (map.Size - 1) * 0.5f;
            float a = local.x / (TileW * 0.5f);         // i - j
            float b = -local.y / (TileH * 0.5f) + 2 * c; // i + j
            return ((a + b) * 0.5f, (b - a) * 0.5f);
        }

        /// <summary>Toucher le haut d'un grand bâtiment (au-dessus de son emprise) le sélectionne aussi.</summary>
        int PickTallBuilding(Vector2 local)
        {
            int best = -1, bestKey = int.MinValue;
            for (int i = 0; i < st.buildings.Count && i < st.buildingTiles.Count; i++)
            {
                var def = GameConfig.Buildings[st.buildings[i]];
                var sprite = UISkin.Sprite("bat_" + def.Sprite);
                if (sprite == null) continue;
                var foot = Foot(st.buildingTiles[i], def.Size);
                var size = sprite.rect.size * 0.5f;
                float halfW = TileW * 0.5f * def.Size * 0.75f;
                if (local.x < foot.x - halfW || local.x > foot.x + halfW || local.y < foot.y || local.y > foot.y + size.y) continue;
                int key = SortKey(st.buildingTiles[i], def.Size);
                if (key > bestKey) { bestKey = key; best = i; }
            }
            return best;
        }

        void ZoomAt(Vector2 screenPos, float factor)
        {
            float newZoom = Mathf.Clamp(zoom * factor, MinZoom, MaxZoom);
            if (Mathf.Approximately(newZoom, zoom)) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(world, screenPos, null, out var p);
            world.anchoredPosition += p * (zoom - newZoom);
            zoom = newZoom;
            ApplyZoom();
            ClampPan();
        }

        void ApplyZoom() => world.localScale = new Vector3(zoom, zoom, 1);

        void ClampPan()
        {
            float hw = map.Size * TileW * 0.5f * zoom, hh = map.Size * TileH * 0.5f * zoom;
            var p = world.anchoredPosition;
            world.anchoredPosition = new Vector2(Mathf.Clamp(p.x, -hw, hw), Mathf.Clamp(p.y, -hh, hh));
        }

        void FocusOn(Vector2 mapPoint)
        {
            world.anchoredPosition = new Vector2(-mapPoint.x * zoom - 150f, -mapPoint.y * zoom);
            ClampPan();
        }

        public void Close() => onClose?.Invoke();

        // ---------------- Rafraîchissement ----------------

        void Update()
        {
            if (st.ownerId != s.playerEmpireId) { Close(); return; }

            // Pincer pour zoomer.
            if (Input.touchCount == 2)
            {
                var t0 = Input.GetTouch(0);
                var t1 = Input.GetTouch(1);
                float d = Vector2.Distance(t0.position, t1.position);
                if (t0.phase == TouchPhase.Began || t1.phase == TouchPhase.Began || pinchDistance <= 0) pinchDistance = d;
                else if (d > 1f)
                {
                    ZoomAt((t0.position + t1.position) * 0.5f, d / pinchDistance);
                    pinchDistance = d;
                }
            }
            else pinchDistance = 0;

            if (ObjectsSignature() != objectsSignature) RebuildObjects();
            if (InfoSignature() != infoSignature) RebuildInfo();
            foreach (var (q, fill) in siteBars) fill.anchorMax = new Vector2(q.Ratio, 1);
            foreach (var u in liveUpdates) u();
            foreach (var u in infoLive) u();
        }

        // ---------------- Captures automatiques ----------------

        public void DebugSelectBuilding(BuildingType type)
        {
            CancelPlacement();
            selectedIndex = st.buildings.IndexOf(type);
            selectedSite = null;
            RefreshSelection();
        }

        public void DebugConfirm() => ConfirmPlacement();

        public void DebugZoom(float z)
        {
            zoom = Mathf.Clamp(z, MinZoom, MaxZoom);
            ApplyZoom();
            var c = Center(map.Center.x + 0.5f, map.Center.y + 0.5f);
            FocusOn(c);
        }
    }
}
