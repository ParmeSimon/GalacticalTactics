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
        RectTransform infoCard, infoContent, barsLayer;
        readonly List<(BuildingDef def, Image frame, Image icon, Text price, Text sub, GameObject family)> cards = new();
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
            var back = UISkin.Button(root, Loc.T("GALAXIE"), Close, fontSize: 30, wings: false);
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

        // Trois bandes fines autour de la carte, qui reste visible sur toute la largeur :
        // en haut l'en-tête du HUD puis la ligne de la planète, en bas les bâtiments à construire.
        const float Margin = 16f;
        const float StripTop = 130f, StripHeight = 48f;                 // sous l'en-tête du HUD (112 de haut, à 12 du bord)
        const float DockHeight = 148f, CardWidth = 240f, CardHeight = 128f;
        const float InfoHeight = 116f, InfoWidth = 1240f;

        /// <summary>Bas de la ligne de la planète (distance au haut de l'écran) : les notifications du HUD se placent dessous.</summary>
        public const float StripBottom = StripTop + StripHeight;

        /// <summary>Ligne de la planète : nom, habitants, moral, revenus, besoins. Laisse passer les gestes vers la carte.</summary>
        void BuildSummary(RectTransform root)
        {
            var panel = UIKit.Panel(root, UIKit.PanelColor, "Summary");
            panel.raycastTarget = false;
            UIKit.Place(panel.rectTransform, new Vector2(0, 1), new Vector2(Margin, -StripTop), new Vector2(900, StripHeight));
            var h = UIKit.HLayout(panel, 26);
            h.padding = new RectOffset(22, 22, 2, 2);
            panel.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            Text Cell(string text, int size, Color color, Font font) => UISkin.Text(panel.transform, text, size, color, font);
            Cell(st.name.ToUpperInvariant(), 28, UISkin.TextSteel, UISkin.FontTitle);
            var pop = Cell("", 26, UISkin.TextSteel, UISkin.FontBold);
            var morale = Cell("", 26, UIKit.Good, UISkin.FontBold);
            var income = Cell("", 26, UIKit.Gold, UISkin.FontBold);
            var needs = Cell("", UIMetrics.TextMin, UIKit.Good, UISkin.FontBold);
            liveUpdates.Add(() =>
            {
                var p = Population.Stats(st);
                pop.text = Loc.F("{0} hab.", GameConfig.Millions(st.population));
                float target = Population.TargetMorale(st);
                string trend = target > st.morale + 0.5f || target < st.morale - 0.5f ? Loc.F("  (vers {0:0} %)", target) : "";
                morale.text = Loc.F("Moral {0:0} %{1}", st.morale, trend);
                morale.color = st.morale < Population.GrowthMorale || target < st.morale - 0.5f ? UIKit.Bad : UIKit.Good;
                income.text = Loc.F("{0}/min", GameConfig.SignedMoney(GameRules.PlanetIncomePerMin(st)));
                var missing = new List<string>();
                foreach (var n in Population.Needs(st, p)) if (!n.Met) missing.Add(Loc.T(n.Name));
                // Trois besoins au plus : la ligne tient sur l'écran le plus étroit.
                string more = missing.Count > 3 ? $" +{missing.Count - 3}" : "";
                needs.text = missing.Count == 0 ? Loc.T("Besoins satisfaits") : Loc.F("Manque : {0}", string.Join(", ", missing.GetRange(0, Mathf.Min(3, missing.Count))) + more);
                needs.color = missing.Count == 0 ? UIKit.Good : UIKit.Bad;
            });
        }

        static readonly string[] Families = { "HABITANTS", "ÉNERGIE", "ÉCONOMIE", "INDUSTRIE", "RECHERCHE", "DÉFENSE" };

        static int Family(BuildingDef d) =>
            d.Energy > 0 ? 1 : d.Infrastructure ? 0 : d.IncomePercent > 0 ? 2 : d.ShipsPerMin > 0 || d.TanksPerMin > 0 ? 3
            : d.Type is BuildingType.RechercheBatiments or BuildingType.RechercheVaisseaux or BuildingType.RechercheBlindes ? 4 : 5;

        /// <summary>Bâtiments à construire : une bande en bas, à faire glisser de côté, rangée par famille.</summary>
        void BuildBuildList(RectTransform root)
        {
            var dock = UIKit.Panel(root, UIKit.PanelColor, "BuildList");
            var rt = dock.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.offsetMin = new Vector2(Margin, 10);
            rt.offsetMax = new Vector2(-Margin, 10 + DockHeight);

            var viewport = UIKit.Stretch(UIKit.NewRect(rt, "Viewport"), 10, 0, 10, 0);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear; // pour recevoir le glisser
            var content = UIKit.NewRect(viewport, "Content");
            content.anchorMin = Vector2.zero;
            content.anchorMax = new Vector2(0, 1);
            content.pivot = new Vector2(0, 0.5f);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var h = UIKit.HLayout(content, 8);
            h.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = dock.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 60f;

            for (int f = 0; f < Families.Length; f++)
            {
                var label = FamilyLabel(content, Loc.T(Families[f]));
                foreach (var def in GameConfig.Buildings.Values)
                    if (def.Buildable && Family(def) == f) BuildCard(content, def, label);
            }
            liveUpdates.Add(UpdateCards);
        }

        /// <summary>Nom de la famille, écrit à la verticale devant ses cartes.</summary>
        static GameObject FamilyLabel(Transform parent, string text)
        {
            var box = UIKit.NewRect(parent, "Family");
            UIKit.Size(box, CardHeight, 30);
            var t = UISkin.Text(box, text, UIMetrics.TextMin, new Color(0.78f, 0.74f, 0.67f), UISkin.FontBold, TextAnchor.MiddleCenter);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.Place(t.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CardHeight, 30));
            t.rectTransform.localRotation = Quaternion.Euler(0, 0, 90);
            return box.gameObject;
        }

        void BuildCard(Transform parent, BuildingDef d, GameObject family)
        {
            var frame = UIKit.NewRect(parent, "Card").gameObject.AddComponent<Image>();
            frame.sprite = UISkin.Sprite("btn_normal");
            frame.type = Image.Type.Sliced;
            UIKit.Size(frame, CardHeight, CardWidth);
            var button = frame.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            // Toujours touchable : la fiche explique l'effet du bâtiment, et ce qui empêche de le construire.
            button.onClick.AddListener(() => { if (placing == d.Type) CancelPlacement(); else StartPlacement(d.Type); });

            var icon = UIKit.NewRect(frame.transform, "Icon").gameObject.AddComponent<Image>();
            icon.sprite = UISkin.Sprite("bat_" + d.Sprite);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            UIKit.Place(icon.rectTransform, Vector2.zero, new Vector2(12, 10), new Vector2(78, 76));

            CardBand(UISkin.Text(frame.transform, d.Name, 26, UISkin.TextSteel, UISkin.FontBold), 18, 84, 10, 16); // toute la largeur, au-dessus de l'image
            var price = UISkin.Text(frame.transform, GameConfig.Money(d.Cost), 26, UIKit.Gold, UISkin.FontBold);
            CardBand(price, 20, 48, 46, 96);
            var sub = UISkin.Text(frame.transform, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody);
            CardBand(sub, 16, 14, 82, 96);
            cards.Add((d, frame, icon, price, sub, family));
        }

        /// <summary>Place un texte de carte dans une bande horizontale (marges en px depuis le bas et le haut de la carte) ; il rétrécit si besoin.</summary>
        static void CardBand(Text t, int minSize, float bottom, float top, float left)
        {
            UIKit.Stretch(t.rectTransform, left, bottom, 12, top);
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = minSize;
            t.resizeTextMaxSize = t.fontSize;
        }

        void UpdateCards()
        {
            var empire = s.Empire(st.ownerId);
            GameObject family = null;
            bool any = false;
            foreach (var (def, frame, icon, price, sub, label) in cards)
            {
                if (label != family) { ShowFamily(family, any); family = label; any = false; }
                // Bâtiments pas encore débloqués par la recherche : on ne les montre pas.
                bool unlocked = empire == null || Research.IsUnlocked(empire, def.Type);
                if (frame.gameObject.activeSelf != unlocked) frame.gameObject.SetActive(unlocked);
                if (!unlocked) continue;
                any = true;

                bool can = GameRules.CanBuild(s, st, def.Type, out var reason);
                frame.sprite = UISkin.Sprite(placing == def.Type ? "btn_primary" : "btn_normal");
                icon.color = can ? Color.white : new Color(0.5f, 0.5f, 0.5f, 0.7f);
                price.color = can ? UIKit.Gold : UIKit.Bad;
                sub.text = can ? Loc.F("{0} empl.", GameConfig.People(def.Workers)) : reason;
                sub.color = can ? UISkin.TextDim : UIKit.Bad;
            }
            ShowFamily(family, any);
        }

        static void ShowFamily(GameObject label, bool show)
        {
            if (label != null && label.activeSelf != show) label.SetActive(show);
        }

        /// <summary>Fiche du bâtiment choisi (à poser ou déjà construit) : une bande juste au-dessus des bâtiments à construire.</summary>
        void BuildInfoCard(RectTransform root)
        {
            var panel = UIKit.Panel(root, UIKit.PanelColor, "Info");
            infoCard = panel.rectTransform;
            UIKit.Place(infoCard, new Vector2(0.5f, 0), new Vector2(0, 10 + DockHeight + 8), new Vector2(InfoWidth, InfoHeight));
            infoContent = UIKit.Stretch(UIKit.NewRect(infoCard, "Content"), 24, 10, 14, 10);
            UIKit.HLayout(infoContent, 14);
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
                var type = placing.Value;
                var def = GameConfig.Buildings[type];
                var body = InfoTexts(def.Name);
                string effect = def.Description;
                if (def.CommerceWeight > 0)
                    effect += $" ({Population.CommerceMorale(st, type) - Population.CommerceMorale(st):0.#})";
                if (def.Energy < 0) effect += Loc.F("  •  énergie {0}", def.Energy);
                var ok = UISkin.Button(infoContent, Loc.T("CONSTRUIRE ICI"), ConfirmPlacement, primary: true, fontSize: 28, wings: false);
                UIKit.Size(ok, UIMetrics.MinTouch, 280);
                UIKit.Size(UISkin.Button(infoContent, Loc.T("ANNULER"), CancelPlacement, fontSize: 28, wings: false), UIMetrics.MinTouch, 190);
                infoLive.Add(() =>
                {
                    bool can = GameRules.CanBuild(s, st, type, out var reason);
                    bool free = Surface.CanPlace(s, st, type, ghostAt);
                    ok.interactable = can && free;
                    body.text = !can ? $"{effect}\n{reason}" : free ? effect + "\n" + Loc.T("Touchez la carte pour déplacer.") : Loc.T("Impossible ici : il faut un sol libre et constructible.");
                    body.color = can && free ? UISkin.TextSteel : UIKit.Bad;
                });
                return;
            }

            if (selectedSite != null)
            {
                var q = selectedSite;
                var def = GameConfig.Buildings[q.building];
                var body = InfoTexts(def.Name);
                infoLive.Add(() => body.text = def.Description + "\n" + (GameRules.IsActive(st, q)
                    ? Loc.F("En construction : {0:0} %  •  reste {1}", q.Ratio * 100, GameConfig.Duration(GameRules.SecondsLeft(st, q)))
                    : Loc.T("En attente dans la file de production")));
                if (!GameRules.IsColonyCentre(q)) // le centre d'une nouvelle colonie ne s'annule pas
                    UIKit.Size(UISkin.Button(infoContent, Loc.T("ANNULER LE CHANTIER"), () => { GameRules.CancelProduction(s, st, q); selectedSite = null; RebuildObjects(); }, fontSize: 26, wings: false), UIMetrics.MinTouch, 320);
                UIKit.Size(UISkin.Button(infoContent, Loc.T("FERMER"), ClearSelection, fontSize: 26, wings: false), UIMetrics.MinTouch, 170);
                return;
            }

            {
                int index = selectedIndex;
                var def = GameConfig.Buildings[st.buildings[index]];
                var body = InfoTexts(def.Name);
                infoLive.Add(() =>
                {
                    var p = Population.Stats(st);
                    float f = def.Energy < 0 ? p.Efficiency : def.Workers > 0 ? p.WorkerRatio : 1f;
                    string energy = def.Energy < 0 ? Loc.F("  •  énergie {0}", def.Energy) : "";
                    string staff = def.Workers > 0 ? Loc.F("{0} employés", GameConfig.People(def.Workers)) : Loc.T("Aucun employé");
                    string lack = f >= 0.995f ? "" : p.WorkerRatio < 0.995f ? Loc.T(" (manque d'employés)") : Loc.T(" (manque d'énergie)");
                    body.text = def.Description + "\n" + Loc.F("{0}{1}  •  fonctionne à {2:0} %{3}", staff, energy, f * 100, lack);
                    body.color = f < 0.995f ? UIKit.Bad : UISkin.TextSteel;
                });
                if (GameRules.CanDemolish(st, index))
                {
                    long refund = (long)(def.Cost * GameRules.DemolishRefund);
                    UIKit.Size(UISkin.Button(infoContent, Loc.F("DÉMOLIR  +{0}", GameConfig.Money(refund)), () =>
                    {
                        GameRules.Demolish(s, st, index);
                        selectedIndex = -1;
                        RebuildObjects();
                    }, fontSize: 26, wings: false), UIMetrics.MinTouch, 320);
                }
                UIKit.Size(UISkin.Button(infoContent, Loc.T("FERMER"), ClearSelection, fontSize: 26, wings: false), UIMetrics.MinTouch, 170);
            }
        }

        readonly List<Action> infoLive = new();

        string InfoSignature() => $"{placing}|{selectedIndex}|{selectedSite?.GetHashCode()}";

        /// <summary>Partie gauche de la fiche : le nom, puis deux lignes de texte (renvoyées pour être mises à jour).</summary>
        Text InfoTexts(string title)
        {
            var box = UIKit.NewRect(infoContent, "Texts");
            UIKit.Size(box, -1, -1, 1);
            UIKit.VLayout(box, 0, 0, TextAnchor.MiddleLeft);
            UIKit.Size(UISkin.Text(box, title.ToUpperInvariant(), 28, UISkin.TextWarm, UISkin.FontTitle), 34);
            var body = UISkin.Text(box, "", UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody);
            UIKit.Size(body, 60);
            body.verticalOverflow = VerticalWrapMode.Truncate;
            body.resizeTextForBestFit = true;
            body.resizeTextMinSize = 18;
            body.resizeTextMaxSize = UIMetrics.TextMin;
            return body;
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
