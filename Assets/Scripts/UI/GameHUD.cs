using System.Collections.Generic;
using System.Linq;
using System.Text;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Interface en partie (temps réel) : trésorerie, horloge, vitesse du jeu, panneau de planète,
    /// ordres de déplacement, notifications radar, menu.
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        GameApp app;
        GameState s;
        Visibility vis;
        GalaxyView galaxy;
        CameraController camCtrl;
        Camera cam;

        Text moneyText, incomeText, workersText, energyText;
        GameObject workersPlate, energyPlate; // barre du haut, seulement sur une planète
        Button idleButton, radarButton, researchButton, diplomacyButton;
        GameObject researchModal;
        GameObject diplomacyModal;
        GameObject radarModal;
        GameObject fleetModal;
        RectTransform radarList;
        string radarSignature;
        RectTransform radarFill;
        Text radarTime;
        readonly List<(float speed, Button button, Image frame, Image glyph)> speedButtons = new();
        RectTransform starPanel, starContent;
        RectTransform hudRoot, planetMenu;
        Text productionNote;
        GameObject productionBadge;
        readonly List<(RectTransform rt, Vector2 dir)> planetMenuButtons = new();
        FleetCard fleetCard;         // fiche de la flotte sélectionnée (bas gauche, à la place des notifications)
        string fleetWarning;         // ordre refusé, affiché un moment dans cette fiche
        float fleetWarningTimer;
        GameObject eventsPanel;
        Text eventsText;
        float eventsTimer;
        readonly List<string> recentEvents = new();
        GameObject menuModal;
        GameObject battleModal;      // choix ou bilan d'une bataille
        BattleScreen battleScreen;   // bataille jouée en cours
        GroundBattleScreen groundScreen; // combat terrestre joué en cours
        float speedBeforeBattle, zoomBeforeBattle;
        float speedBeforeMenu = 1f;
        GameObject toolsBar;
        SurfaceScreen surface;
        public SurfaceScreen SurfaceView => surface;

        /// <summary>Planète sélectionnée sur la carte (null si aucune).</summary>
        public StarData Selected => selected;
        /// <summary>La fiche d'information de la planète sélectionnée est ouverte.</summary>
        public bool ShowsInformation => selected != null && page == PanelPage.Information;

        enum PanelPage { Accueil, Production, Information, Vaisseaux, Blindes, Equipement }
        UnitType designUnit; // modèle affiché sur la page Équipement
        readonly Dictionary<UnitType, int> unitQty = new(); // quantité choisie par type d'unité (gardée pendant la partie)
        const int MaxUnitQty = 20;
        StarData selected;
        PanelPage page = PanelPage.Accueil;
        FleetData ordering; // vaisseau en attente d'une destination
        int idleIndex;
        string panelSignature;
        float panelTimer;
        readonly List<(ProductionItem item, StarData star, RectTransform fill, Text time)> progressBars = new();
        readonly List<System.Action> liveUpdates = new();

        EmpireData Player => s.Player;

        public static GameHUD Create(RectTransform root, GameApp app, GameState state, Visibility vis, GalaxyView galaxy, CameraController camCtrl)
        {
            var rt = UIKit.Stretch(UIKit.NewRect(root, "HUD"));
            var hud = rt.gameObject.AddComponent<GameHUD>();
            hud.app = app;
            hud.s = state;
            hud.vis = vis;
            hud.galaxy = galaxy;
            hud.camCtrl = camCtrl;
            hud.cam = camCtrl.GetComponent<Camera>();
            hud.Build(rt);
            if (state.tutorial) TutorialGuide.Create(rt, app, state, hud); // au-dessus du HUD, sous les fenêtres ouvertes ensuite
            camCtrl.OnTap += hud.HandleTap;
            hud.RefreshSpeedButtons();
            return hud;
        }

        void OnDestroy()
        {
            if (camCtrl != null) camCtrl.OnTap -= HandleTap;
            if (battleScreen != null) Destroy(battleScreen.gameObject); // à côté du HUD, pas dedans
            if (groundScreen != null) Destroy(groundScreen.gameObject);
        }

        // ---------------- Construction de l'interface ----------------

        void Build(RectTransform root)
        {
            // Haut gauche, dans l'ordre : vitesse du jeu | trésorerie | horloge.
            var top = UIKit.Panel(root, UIKit.PanelColor, "TopBar");
            UIKit.Place(top.rectTransform, new Vector2(0, 1), new Vector2(16, -12), new Vector2(924, 112));
            var h = UIKit.HLayout(top, 12);
            h.padding = new RectOffset(8, 8, 8, 8);
            h.childForceExpandWidth = false;
            // La barre prend juste la largeur de son contenu.
            top.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            var speeds = UIKit.NewRect(top.transform, "Speed");
            speeds.gameObject.SetActive(!s.multiplayer); // en ligne : vitesse fixe (GameConfig.OnlineSpeed)
            UIKit.Size(speeds, -1, 4 * UIMetrics.MinTouch + 3 * 8);
            var sh = UIKit.HLayout(speeds, 8);
            sh.childForceExpandWidth = false;
            foreach (var (glyphName, speed) in new[] { ("pause", 0f), ("play1", 1f), ("play2", 2f), ("play3", 4f) })
            {
                float sp = speed;
                var b = UISkin.Button(speeds, "", () =>
                {
                    app.Speed = sp;
                    RefreshSpeedButtons();
                }, fontSize: 30, wings: false);
                UIKit.Size(b, -1, UIMetrics.MinTouch);
                var glyph = UIKit.NewRect(b.transform, "Glyph").gameObject.AddComponent<Image>();
                glyph.sprite = UISkin.Sprite("speed_" + glyphName);
                glyph.preserveAspect = true;
                glyph.raycastTarget = false;
                UIKit.Place(glyph.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(52, 52));
                speedButtons.Add((sp, b, b.GetComponent<Image>(), glyph));
            }

            // Trésorerie : plaque métallique (même cadre que les boutons), pièce gravée, montant et revenus.
            var moneyBox = UIKit.NewRect(top.transform, "Money");
            var plate = moneyBox.gameObject.AddComponent<Image>();
            plate.sprite = UISkin.Sprite("btn_normal");
            plate.type = Image.Type.Sliced;
            plate.raycastTarget = false;
            UIKit.Size(moneyBox, -1, 226);
            var mh = UIKit.HLayout(moneyBox, 6, 0, TextAnchor.MiddleLeft);
            mh.padding = new RectOffset(12, 14, 6, 6);
            mh.childForceExpandHeight = false;
            var coin = UIKit.NewRect(moneyBox, "Coin").gameObject.AddComponent<Image>();
            coin.sprite = UISkin.Sprite("icon_credits");
            coin.preserveAspect = true;
            coin.raycastTarget = false;
            UIKit.Size(coin, 46, 46);
            var lines = UIKit.NewRect(moneyBox, "Lines");
            UIKit.Size(lines, -1, -1, 1);
            var mv = UIKit.VLayout(lines, 0, 0, TextAnchor.MiddleLeft);
            mv.childForceExpandHeight = false;
            moneyText = UISkin.Text(lines, "", 30, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleLeft);
            UIKit.Size(moneyText, 34);
            incomeText = UISkin.Text(lines, "", UIMetrics.TextMin, UIKit.Good, UISkin.FontBold, TextAnchor.MiddleLeft);
            UIKit.Size(incomeText, 26);
            // Les grosses sommes rétrécissent au lieu de déborder de la plaque.
            moneyText.resizeTextForBestFit = true;
            moneyText.resizeTextMinSize = 22;
            moneyText.resizeTextMaxSize = 30;
            moneyText.horizontalOverflow = HorizontalWrapMode.Wrap;

            // Sur une planète : main-d'œuvre disponible et énergie en trop.
            (workersPlate, workersText) = SurplusPlate(top.transform, "Main-d'œuvre", 190);
            (energyPlate, energyText) = SurplusPlate(top.transform, "Énergie", 140);

            // Haut droite : menu.
            var menuButton = UISkin.Button(root, Loc.T("MENU"), OpenMenu, fontSize: 30, wings: false);
            UIKit.Place((RectTransform)menuButton.transform, new Vector2(1, 1), new Vector2(-16, -20), new Vector2(170, UIMetrics.MinTouch));

            // Bas droite : diplomatie avec les peuples découverts, recherche.
            // Les boutons RADAR et INACTIFS sont gardés mais masqués pour l'instant.
            var tools = UIKit.NewRect(root, "Tools");
            toolsBar = tools.gameObject;
            UIKit.Place(tools, new Vector2(1, 0), new Vector2(-16, 16), new Vector2(690, UIMetrics.MinTouch));
            var th = UIKit.HLayout(tools, 16);
            th.childForceExpandWidth = false;
            th.childAlignment = TextAnchor.MiddleRight;
            diplomacyButton = UISkin.Button(tools, Loc.T("DIPLOMATIE"), OpenDiplomacy, fontSize: 28, wings: false);
            UIKit.Size(diplomacyButton, -1, 250);
            researchButton = UISkin.Button(tools, "", OpenResearch, fontSize: 28, wings: false);
            UIKit.Size(researchButton, -1, 250);
            radarButton = UISkin.Button(tools, "", OpenRadar, fontSize: 28, wings: false);
            UIKit.Size(radarButton, -1, 190);
            radarButton.gameObject.SetActive(false);
            idleButton = UISkin.Button(tools, "", NextIdleShip, fontSize: 28, wings: false);
            UIKit.Size(idleButton, -1, 218);
            idleButton.gameObject.SetActive(false);
            // Panneau de planète (droite)
            var sp2 = UISkin.Panel(root, "PlanetPanel");
            starPanel = sp2.rectTransform;
            starPanel.anchorMin = new Vector2(1, 0);
            starPanel.anchorMax = new Vector2(1, 1);
            starPanel.pivot = new Vector2(1, 0.5f);
            starPanel.offsetMin = new Vector2(-600, 128);
            starPanel.offsetMax = new Vector2(-16, -132);
            var inner = UIKit.Stretch(UIKit.NewRect(starPanel, "Inner"), 30, 26, 30, 26);
            starContent = UIKit.ScrollArea(inner, 8);
            starPanel.gameObject.SetActive(false);

            // Menu autour de la planète sélectionnée (suit la planète à l'écran)
            hudRoot = root;
            planetMenu = UIKit.NewRect(root, "PlanetMenu");
            planetMenu.anchorMin = planetMenu.anchorMax = new Vector2(0.5f, 0.5f);
            planetMenu.sizeDelta = Vector2.zero;
            // Trois boutons ronds en arc au-dessus de la planète (le nom reste lisible dessous).
            var prodButton = PlanetMenuButton("production", 150f, () => SetPage(PanelPage.Production));
            PlanetMenuButton("info", 90f, () => SetPage(PanelPage.Information));
            PlanetMenuButton("goto", 30f, () => { if (selected != null) GoToPlanet(selected); });
            // Pastille : nombre d'éléments en production.
            var badge = UIKit.Panel(prodButton.transform, new Color(0.75f, 0.5f, 0.18f, 1f), "Badge");
            UIKit.Place(badge.rectTransform, new Vector2(1, 1), new Vector2(-4, -4), new Vector2(40, 40));
            productionNote = UISkin.Text(badge.transform, "", 26, Color.white, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Stretch(productionNote.rectTransform);
            productionBadge = badge.gameObject;
            planetMenu.gameObject.SetActive(false);

            // Notifications (bas gauche) : toucher pour fermer
            var ev = UIKit.Panel(root, UIKit.PanelColor, "Events");
            UIKit.Place(ev.rectTransform, new Vector2(0, 0), new Vector2(16, 16), new Vector2(EventsWidth, 200));
            ev.gameObject.AddComponent<Button>().onClick.AddListener(() => eventsPanel.SetActive(false));
            eventsText = UISkin.Text(ev.transform, "", 28, UISkin.TextSteel, UISkin.FontBody, TextAnchor.UpperLeft);
            UIKit.Stretch(eventsText.rectTransform, 28, 16, 28, 16);
            eventsPanel = ev.gameObject;
            eventsPanel.SetActive(false);

            // Flotte sélectionnée : sa fiche, au même endroit (jamais les deux à la fois).
            fleetCard = FleetCard.Create(root, OpenFleet, CancelOrder);
        }

        /// <summary>Plaque de la barre du haut : une valeur (+ ou −) et son nom dessous. Masquée au départ.</summary>
        static (GameObject plate, Text value) SurplusPlate(Transform parent, string label, float width)
        {
            var box = UIKit.NewRect(parent, label);
            var plate = box.gameObject.AddComponent<Image>();
            plate.sprite = UISkin.Sprite("btn_normal");
            plate.type = Image.Type.Sliced;
            plate.raycastTarget = false;
            UIKit.Size(box, -1, width);
            var v = UIKit.VLayout(box, 0, 0, TextAnchor.MiddleCenter);
            v.padding = new RectOffset(12, 12, 6, 6);
            var value = UISkin.Text(box, "", 30, UIKit.Good, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Size(value, 34);
            UIKit.Size(UISkin.Text(box, Loc.T(label), UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 28);
            box.gameObject.SetActive(false);
            return (box.gameObject, value);
        }

        void UpdateSurplus()
        {
            bool show = surface != null;
            if (workersPlate.activeSelf != show)
            {
                workersPlate.SetActive(show);
                energyPlate.SetActive(show);
            }
            if (!show) return;
            var p = Population.Stats(surface.Star);
            workersText.text = (p.FreeWorkers < 0 ? "-" : "+") + GameConfig.People(System.Math.Abs(p.FreeWorkers));
            workersText.color = p.FreeWorkers < 0 ? UIKit.Bad : UIKit.Good;
            energyText.text = p.FreeEnergy.ToString("+0;-0;0");
            energyText.color = p.FreeEnergy < 0 ? UIKit.Bad : UIKit.Good;
        }

        // ---------------- Rafraîchissement ----------------

        void Update()
        {
            if (s == null) return;

            moneyText.text = GameConfig.Money(Player.money);
            double net = GameRules.NetPerMin(s, Player);
            incomeText.text = Loc.F("{0}/min", GameConfig.SignedMoney(net));
            incomeText.color = net >= 0 ? UIKit.Good : UIKit.Bad;
            UpdateSurplus();
            if (!Mathf.Approximately(shownSpeed, app.Speed)) RefreshSpeedButtons();

            UIKit.SetLabel(radarButton, Loc.F("RADAR  {0:0}", GameRules.RadarRange(Player, GameRules.CurrentRadar(Player))));
            UIKit.SetLabel(researchButton, string.IsNullOrEmpty(Player.researching) ? Loc.T("RECHERCHE") : Loc.F("RECHERCHE {0:0} %", Research.Progress(Player) * 100));
            int offers = s.empires.Count(x => x.offer != Treaty.Aucun); // propositions en attente
            UIKit.SetLabel(diplomacyButton, offers > 0 ? Loc.F("DIPLOMATIE ({0})", offers) : Loc.T("DIPLOMATIE"));
            UpdateRadarModal();

            int idle = s.fleets.Count(f => f.ownerId == Player.id && !f.IsMoving);
            UIKit.SetLabel(idleButton, Loc.F("INACTIFS : {0}", idle));
            idleButton.interactable = idle > 0;

            // Barres de progression : mises à jour à chaque image.
            foreach (var update in liveUpdates) update(); // valeurs qui changent en continu (habitants, moral…)
            foreach (var (item, star, fill, time) in progressBars)
            {
                fill.anchorMax = new Vector2(item.Ratio, 1);
                float left = GameRules.SecondsLeft(star, item);
                time.text = Player.money <= 0 && !item.isBuilding ? Loc.T("sans fonds") : float.IsInfinity(left) ? Loc.T("pas d'usine") : GameConfig.Duration(left);
            }

            // Le panneau n'est reconstruit que si son contenu change (pas à chaque image).
            panelTimer -= Time.unscaledDeltaTime;
            if (panelTimer <= 0)
            {
                panelTimer = 0.25f;
                var sig = PanelSignature();
                if (sig != panelSignature) RebuildStarPanel();
            }

            if (ordering != null && !s.fleets.Contains(ordering))
            {
                // Colonie fondée, ou flotte fusionnée : on garde alors la flotte rejointe sélectionnée.
                CloseFleet();
                SelectFleet(GameRules.JoinTarget(s, ordering));
            }
            UpdatePlanetMenu();

            if (ordering != null) ShowFleetInfo(ordering); // fiche de la flotte sélectionnée : trajet mis à jour
            else if (eventsPanel.activeSelf && (eventsTimer -= Time.unscaledDeltaTime) <= 0) eventsPanel.SetActive(false);

            // En ligne, les combats sont réglés automatiquement (AiWar) : pas de bataille jouée.
            if (!s.multiplayer && battleModal == null && battleScreen == null && groundScreen == null && menuModal == null)
            {
                // D'abord les flottes ennemies (en orbite de la planète visée aussi), puis le débarquement.
                if (Battle.FindEncounter(s) is { } met) StartEncounter(met.player, met.enemy);
                else if (GameRules.FindAssault(s) is { } assault) StartAssault(assault.fleet, assault.star);
                else if (GameRules.FindInvasion(s) is { } invasion) StartInvasion(invasion.fleet, invasion.star);
            }
        }

        float shownSpeed = -1f;

        void RefreshSpeedButtons()
        {
            shownSpeed = app.Speed;
            foreach (var (speed, button, frame, glyph) in speedButtons)
            {
                bool sel = Mathf.Approximately(speed, app.Speed);
                glyph.color = sel ? new Color(1f, 0.82f, 0.45f) : new Color(0.78f, 0.84f, 0.92f);
                frame.sprite = UISkin.Sprite(sel ? "btn_primary" : "btn_normal");
                var hover = UISkin.Sprite(sel ? "btn_primary_hover" : "btn_hover");
                button.spriteState = new SpriteState { highlightedSprite = hover, pressedSprite = hover, selectedSprite = frame.sprite, disabledSprite = UISkin.Sprite("btn_disabled") };
            }
        }

        string PanelSignature()
        {
            if (selected == null) return "";
            var st = selected;
            var sb = new StringBuilder();
            sb.Append((int)page).Append('|').Append(st.id).Append('|').Append(st.ownerId).Append('|').Append((int)(s.Empire(st.ownerId)?.relation ?? Relation.Guerre)).Append('|').Append(st.armored).Append('|');
            sb.Append(GameConfig.Radar(s, st)).Append('|');
            foreach (var b in st.buildings) sb.Append((int)b);
            sb.Append('|');
            foreach (var q in st.queue) sb.Append(q.GetHashCode()).Append(',');
            sb.Append('|').Append(vis.starsInRadar.Contains(st.id));
            if (st.ownerId == Player.id)
            {
                foreach (var b in GameConfig.Buildings.Keys) sb.Append(GameRules.CanBuild(s, st, b, out _) ? '1' : '0');
                foreach (var u in GameConfig.Units.Keys) sb.Append(GameRules.CanRecruit(s, st, u, out _) ? '1' : '0');
            }
            else if (st.ownerId < 0)
                sb.Append(GameRules.FindColonist(s, Player.id, st) != null ? 'c' : '-'); // bouton COLONISER actif ou non
            sb.Append('|');
            foreach (var f in s.fleets)
            {
                if (f.ownerId != Player.id) continue;
                if (f.starId == st.id && !f.IsMoving) sb.Append('o').Append(f.id);
                if (f.targetStarId == st.id) sb.Append('i').Append(f.id);
            }
            return sb.ToString();
        }

        static Color StatColor(int v) => v switch
        {
            <= 50 => new Color(1f, 0.42f, 0.38f),
            <= 75 => new Color(1f, 0.7f, 0.4f),
            <= 100 => UISkin.TextSteel,
            <= 150 => new Color(0.6f, 0.95f, 0.6f),
            <= 200 => new Color(0.35f, 1f, 0.5f),
            _ => new Color(1f, 0.82f, 0.35f),
        };

        void RebuildStarPanel()
        {
            panelSignature = PanelSignature();
            progressBars.Clear();
            liveUpdates.Clear();
            UIKit.Clear(starContent);
            bool ownSelected = selected != null && selected.ownerId == Player.id;
            starPanel.gameObject.SetActive(surface == null && selected != null && !(ownSelected && page == PanelPage.Accueil));
            galaxy.SetSelected(selected);
            if (selected == null) return;

            var st = selected;
            var owner = s.Empire(st.ownerId);
            bool mine = owner != null && owner.isPlayer;

            // En-tête
            var head = UIKit.Row(starContent, UIMetrics.MinTouch);
            var name = UISkin.Text(head, st.name.ToUpperInvariant(), 40, UISkin.TextSteel, UISkin.FontTitle);
            UIKit.Size(name, -1, -1, 1);
            UIKit.Size(UISkin.Button(head, "X", () => Select(null), fontSize: 34, wings: false), -1, UIMetrics.MinTouch);

            if (owner == null) Line(Loc.T("Planète libre — colonisable"), 28, UIKit.Good);
            else if (mine) Line(st.isCapital ? Loc.T("Votre capitale") : Loc.T("Votre colonie"), 28, Player.color);
            else Line(Loc.F("Contrôlée par les {0} ({1})", owner.Display, Diplomacy.Name(owner.relation).ToLowerInvariant()), 28, owner.color);

            if (!mine)
            {
                if (owner == null) ColonizeButton(st);
                // Planète libre ou adverse : seulement les informations.
                InformationPage(st, false);
                if (owner != null) Defenses(st);
                OrbitAndIncoming(st);
                return;
            }

            switch (page)
            {
                case PanelPage.Accueil:
                    break; // les boutons sont autour de la planète

                case PanelPage.Production:
                    PageTitle(Loc.T("PRODUCTION"));
                    OrbitAndIncoming(st);
                    // Seulement les unités : les bâtiments se choisissent et se placent à la main sur la planète.
                    var units = st.queue.Where(q => !q.isBuilding).ToList();
                    if (units.Count > 0)
                    {
                        Section(Loc.T("EN PRODUCTION"));
                        foreach (var q in units) QueueRow(st, q, GameRules.IsActive(st, q));
                    }
                    Section(Loc.T("UNITÉS"));
                    var unitsRow = UIKit.Row(starContent, UIMetrics.MinTouch + 30, UIMetrics.TouchGap);
                    UIKit.Size(UISkin.Button(unitsRow, Loc.T("VAISSEAUX"), () => SetPage(PanelPage.Vaisseaux), primary: true, fontSize: 30, wings: false), -1, -1, 1);
                    UIKit.Size(UISkin.Button(unitsRow, Loc.T("BLINDÉS"), () => SetPage(PanelPage.Blindes), primary: true, fontSize: 30, wings: false), -1, -1, 1);
                    break;

                case PanelPage.Vaisseaux:
                case PanelPage.Blindes:
                    UnitsPage(st, page == PanelPage.Vaisseaux);
                    break;

                case PanelPage.Equipement:
                    DesignPage(st, designUnit);
                    break;

                case PanelPage.Information:
                    PageTitle(Loc.T("INFORMATION"));
                    InformationPage(st, true);
                    break;
            }
        }

        Button PlanetMenuButton(string icon, float angleDeg, System.Action action)
        {
            var rt = UIKit.NewRect(planetMenu, "Btn_" + icon);
            UIKit.Place(rt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(UIMetrics.MinTouch, UIMetrics.MinTouch));
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = UISkin.Sprite("icon_" + icon);
            img.preserveAspect = true;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.transition = Selectable.Transition.SpriteSwap;
            var hover = UISkin.Sprite("icon_" + icon + "_hover");
            b.spriteState = new SpriteState { highlightedSprite = hover, pressedSprite = hover, selectedSprite = img.sprite };
            b.onClick.AddListener(() => action());
            float a = angleDeg * Mathf.Deg2Rad;
            planetMenuButtons.Add((rt, new Vector2(Mathf.Cos(a), Mathf.Sin(a))));
            return b;
        }

        /// <summary>Place le menu sur la planète sélectionnée (elle peut bouger à l'écran : glisser, zoom).</summary>
        void UpdatePlanetMenu()
        {
            bool show = surface == null && selected != null && selected.ownerId == Player.id && page == PanelPage.Accueil
                        && ordering == null && menuModal == null && radarModal == null && researchModal == null;
            if (planetMenu.gameObject.activeSelf != show) planetMenu.gameObject.SetActive(show);
            if (!show) return;

            var screen = cam.WorldToScreenPoint(new Vector3(selected.x, selected.y, 0));
            var canvas = hudRoot.GetComponentInParent<Canvas>().rootCanvas;
            var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(hudRoot, screen, uiCam, out var local))
                planetMenu.anchoredPosition = local;

            // Écartement selon la taille de la planète à l'écran (zoom) : les boutons ne la couvrent jamais.
            float unitsPerWorld = hudRoot.rect.height / (cam.orthographicSize * 2f);
            float radius = Mathf.Max(110f, 1.4f * selected.scale * unitsPerWorld + UIMetrics.MinTouch * 0.5f + 12f);
            foreach (var (rt, dir) in planetMenuButtons) rt.anchoredPosition = dir * radius;

            productionBadge.SetActive(selected.queue.Count > 0);
            productionNote.text = selected.queue.Count.ToString();
        }

        void SetPage(PanelPage p)
        {
            page = p;
            RebuildStarPanel();
        }

        /// <summary>Titre de sous-page avec retour à l'accueil de la planète.</summary>
        void PageTitle(string title, PanelPage back = PanelPage.Accueil)
        {
            var row = UIKit.Row(starContent, UIMetrics.MinTouch);
            UIKit.Size(UISkin.Text(row, title, 32, new Color(0.78f, 0.74f, 0.67f), UISkin.FontTitle), -1, -1, 1);
            UIKit.Size(UISkin.Button(row, Loc.T("RETOUR"), () => SetPage(back), fontSize: 28, wings: false), -1, 180);
        }

        /// <summary>
        /// Vaisseaux ou blindés : uniquement les unités déjà découvertes par la recherche,
        /// avec une quantité à choisir avant de lancer la construction.
        /// </summary>
        void UnitsPage(StarData st, bool ships)
        {
            PageTitle(ships ? Loc.T("VAISSEAUX") : Loc.T("BLINDÉS"), PanelPage.Production);
            if (ships) OrbitAndIncoming(st);
            else Line(Loc.F("Garnison : {0}.", GameRules.GroundComposition(st)), 26, UISkin.TextSteel);

            var units = GameConfig.Units.Values.Where(d => d.IsShip == ships && Research.IsUnlocked(Player, d.Type)).ToList();
            if (units.Count == 0)
            {
                Line(ships ? Loc.T("Aucun vaisseau découvert : lancez une recherche.") : Loc.T("Aucun blindé découvert : lancez une recherche."),
                    26, UISkin.TextDim);
                return;
            }
            var yard = units[0].RequiredBuilding;
            if (!GameRules.HasFactory(st, ships ? GameRules.Lane.Vaisseaux : GameRules.Lane.Blindes))
                Line(Loc.F("Nécessite : {0} sur cette planète.", GameConfig.Buildings[yard].Name), 26, UIKit.Bad);

            var queued = st.queue.Where(q => !q.isBuilding && GameConfig.Units[q.unit].IsShip == ships).ToList();
            if (queued.Count > 0)
            {
                Section(Loc.T("EN PRODUCTION"));
                foreach (var q in queued) QueueRow(st, q, GameRules.IsActive(st, q));
            }
            Section(ships ? Loc.T("VAISSEAUX DÉCOUVERTS") : Loc.T("BLINDÉS DÉCOUVERTS"));
            foreach (var def in units) UnitOrderRow(st, def);
        }

        /// <summary>Unité : caractéristiques, puis [-] quantité [+] et CONSTRUIRE (prix total).</summary>
        void UnitOrderRow(StarData st, UnitDef def)
        {
            long unitCost = Equipment.UnitCost(Player, def.Type);
            string sub = def.Type != UnitType.VaisseauColon
                ? $"{UnitStats(def.Type)} • {Seconds(st, unitCost, GameRules.LaneOf(def.Type))} • {GameConfig.Money(unitCost)}"
                : $"{def.Description}  •  {Seconds(st, unitCost, GameRules.LaneOf(def.Type))} • {GameConfig.Money(unitCost)}";
            var head = ItemRow(def.Group > 1 ? $"{def.Name} × {def.Group}" : def.Name, sub, UISkin.TextDim, def.Icon != null ? "vaisseau_" + def.Icon : null);
            if (def.MissileSlots + def.ShieldSlots + def.ModuleSlots > 0)
                UIKit.Size(UISkin.Button(head, Loc.T("ÉQUIPER"), () => { designUnit = def.Type; SetPage(PanelPage.Equipement); }, fontSize: 24, wings: false), -1, 150);

            if (!unitQty.TryGetValue(def.Type, out int qty)) qty = 1;
            var row = UIKit.Row(starContent, UIMetrics.MinTouch, 10);
            Text qtyText = null;
            Button build = null;

            void Refresh()
            {
                int n = unitQty.TryGetValue(def.Type, out int v) ? v : 1;
                qtyText.text = n.ToString();
                long total = Equipment.UnitCost(Player, def.Type) * n;
                build.GetComponentInChildren<Text>().text = Loc.F("CONSTRUIRE  {0}", GameConfig.Money(total));
                build.interactable = GameRules.CanRecruit(s, st, def.Type, out _); // payé au fil de la fabrication
            }

            void Change(int delta)
            {
                int n = unitQty.TryGetValue(def.Type, out int v) ? v : 1;
                unitQty[def.Type] = Mathf.Clamp(n + delta, 1, MaxUnitQty);
                Refresh();
            }

            UIKit.Size(UISkin.Button(row, "-", () => Change(-1), fontSize: 34, wings: false), -1, UIMetrics.MinTouch);
            qtyText = UISkin.Text(row, qty.ToString(), 32, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Size(qtyText, -1, 60);
            UIKit.Size(UISkin.Button(row, "+", () => Change(+1), fontSize: 34, wings: false), -1, UIMetrics.MinTouch);
            build = UISkin.Button(row, "", () =>
            {
                int n = unitQty.TryGetValue(def.Type, out int v) ? v : 1;
                int done = 0;
                for (int k = 0; k < n; k++)
                    if (Orders.Recruit(s, st, def.Type)) done++;
                    else break;
                if (done > 0)
                {
                    ShowEvents(new List<string> { Loc.F("{0} : {1} {2} en production.", st.name, done, done > 1 ? def.PluralName : def.LowerName) });
                    RebuildStarPanel();
                }
            }, primary: true, fontSize: 24, wings: false);
            UIKit.Size(build, -1, -1, 1);
            Refresh();
            liveUpdates.Add(Refresh); // le bouton s'active dès que l'argent suffit
        }

        void InformationPage(StarData st, bool mine)
        {
            if (!vis.starsInRadar.Contains(st.id)) Line(Loc.T("Hors de portée radar : informations anciennes"), UIMetrics.TextMin, UISkin.TextDim);
            if (mine) PopulationSection(st);

            Section(Loc.T("CARACTÉRISTIQUES"));
            var stats = UIKit.Row(starContent, 96, 12);
            stats.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            StatBox(stats, Loc.T("FABRICATION"), st.fabrication);
            StatBox(stats, Loc.T("DÉMOGRAPHIE"), st.demography);
            if (!mine) return;

            Line(Loc.F("Production {0} %   •   Capacité {1} habitants", st.fabrication, GameConfig.People(Population.Capacity(st))), UIMetrics.TextMin, UISkin.TextDim);
            Line(Loc.F("Production par minute : vaisseaux {0}   •   blindés {1}", PerMin(st, GameRules.Lane.Vaisseaux), PerMin(st, GameRules.Lane.Blindes)), UIMetrics.TextMin, UISkin.TextDim);
            Line(Loc.F("Garnison : {0}   •   {1} : portée {2:0}", GameRules.GroundComposition(st), GameRules.CurrentRadar(Player).Name, GameRules.RadarRange(Player, GameRules.CurrentRadar(Player))), UIMetrics.TextMin, UISkin.TextSteel);
        }

        /// <summary>Planète ennemie : ses défenses au sol (si le radar la voit) et comment l'attaquer.</summary>
        void Defenses(StarData st)
        {
            Section(Loc.T("DÉFENSES"));
            if (!vis.starsInRadar.Contains(st.id))
            {
                Line(Loc.T("Inconnues : la planète est hors de portée radar."), UIMetrics.TextMin, UISkin.TextDim);
                return;
            }
            int stations = GameRules.Stations(st);
            Line(Loc.F("Garnison : {0}", GameRules.GroundComposition(st)), UIMetrics.TextMin, UISkin.TextSteel);
            Line(stations == 0 ? Loc.T("Aucune station de défense") : stations > 1 ? Loc.F("{0} stations de défense", stations) : Loc.F("{0} station de défense", stations), UIMetrics.TextMin, UISkin.TextSteel);
            Line(GameRules.HasDefenses(st)
                    ? Loc.T("Pour l'attaquer : une flotte avec des blindés à bord.")
                    : Loc.T("Sans défense : des blindés à bord suffisent à la prendre."),
                UIMetrics.TextMin, UISkin.TextDim);
        }

        /// <summary>Habitants, moral, impôts, revenus et besoins : valeurs mises à jour en continu.</summary>
        void PopulationSection(StarData st)
        {
            // Habitants + moral
            var row = UIKit.Row(starContent, 110, 12);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            var (popValue, popSub) = LiveBox(row, Loc.T("HABITANTS"));
            var (moraleValue, moraleSub) = LiveBox(row, Loc.T("MORAL"));
            liveUpdates.Add(() =>
            {
                popValue.text = GameConfig.Millions(st.population);
                double g = Population.GrowthPerMinute(st);
                popSub.text = Loc.F("{0} / min", (g >= 0 ? "+" : "-") + GameConfig.People(System.Math.Abs(g)));
                popSub.color = g >= 0 ? UIKit.Good : UIKit.Bad;
                moraleValue.text = $"{st.morale:0} %";
                moraleValue.color = MoraleColor(st.morale);
                float target = Population.TargetMorale(st);
                moraleSub.text = Mathf.Abs(target - st.morale) < 0.5f ? Loc.T("stable") : Loc.F("tend vers {0:0} %", target);
                moraleSub.color = target >= st.morale - 0.5f ? UISkin.TextDim : UIKit.Bad;
            });

            // Impôts : − valeur +
            Section(Loc.T("IMPÔTS"));
            var taxRow = UIKit.Row(starContent, UIMetrics.MinTouch, 12);
            Button minus = null, plus = null;
            minus = UISkin.Button(taxRow, "-", () => Orders.SetTax(s, st, st.taxLevel - 1), fontSize: 44, wings: false);
            UIKit.Size(minus, -1, UIMetrics.MinTouch);
            var taxText = UISkin.Text(taxRow, "", 32, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Size(taxText, -1, -1, 1);
            plus = UISkin.Button(taxRow, "+", () => Orders.SetTax(s, st, st.taxLevel + 1), fontSize: 44, wings: false);
            UIKit.Size(plus, -1, UIMetrics.MinTouch);
            var taxHint = UISkin.Text(starContent, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter);
            liveUpdates.Add(() =>
            {
                var tax = Population.Tax(st);
                taxText.text = $"{Loc.T(tax.Name).ToUpperInvariant()}  {tax.Rate} %";
                minus.interactable = st.taxLevel > 0;
                plus.interactable = st.taxLevel < Population.TaxLevels.Length - 1;
                taxHint.text = tax.Morale == 0 ? Loc.T("Sans effet sur le moral.") : Loc.F("Moral : {0}{1:0}", tax.Morale > 0 ? "+" : "", tax.Morale);
                taxHint.color = tax.Morale > 0 ? UIKit.Good : tax.Morale < 0 ? UIKit.Bad : UISkin.TextDim;
            });

            // Ce que rapporte la planète
            Section(Loc.T("RAPPORT"));
            var taxes = UISkin.Text(starContent, "", UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody);
            var buildings = UISkin.Text(starContent, "", UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody);
            var total = UISkin.Text(starContent, "", 30, UIKit.Good, UISkin.FontBold);
            liveUpdates.Add(() =>
            {
                taxes.text = Population.IsRioting(st)
                    ? Loc.T("Impôts : 0 €  (ÉMEUTES : moral trop bas)")
                    : Loc.F("Impôts : {0} / min   (perçus à {1:0} %)", GameConfig.SignedMoney(Population.TaxIncomePerMin(st)), Population.Collection(st) * 100);
                taxes.color = Population.IsRioting(st) ? UIKit.Bad : UISkin.TextSteel;
                double b = GameRules.BuildingIncomePerMin(st);
                float eff = Population.Stats(st).Efficiency;
                string effText = eff < 0.995f ? Loc.F("   (rendement {0:0} %)", eff * 100) : "";
                buildings.text = b > 0 ? Loc.F("Commerce : {0} / min{1}   •   moral {2:0.#}", GameConfig.SignedMoney(b), effText, Population.CommerceMorale(st)) : Loc.T("Commerce : aucun revenu");
                total.text = Loc.F("Total : {0} / min", GameConfig.SignedMoney(GameRules.PlanetIncomePerMin(st)));
            });

            // Besoins : seulement les titres de ceux qui manquent, au joueur de poser les bons bâtiments.
            var missing = UISkin.Text(starContent, "", 28, UIKit.Bad, UISkin.FontBold);
            liveUpdates.Add(() =>
            {
                var names = Population.Needs(st).Where(n => !n.Met).Select(n => Loc.T(n.Name)).ToList();
                missing.text = names.Count > 0 ? Loc.F("Manque : {0}", string.Join(", ", names)) : "";
                missing.gameObject.SetActive(names.Count > 0);
            });
        }

        static Color MoraleColor(float m) =>
            m >= 70 ? new Color(0.5f, 0.95f, 0.55f) : m >= 45 ? UISkin.TextSteel : m >= 30 ? new Color(1f, 0.7f, 0.4f) : new Color(1f, 0.42f, 0.38f);

        (Text value, Text sub) LiveBox(RectTransform parent, string label)
        {
            var box = UIKit.Panel(parent, UIKit.CardColor, "Live");
            UIKit.Size(box, -1, -1, 1);
            var v = UIKit.VLayout(box, 0, 0, TextAnchor.MiddleCenter);
            v.padding = new RectOffset(8, 8, 6, 6);
            UIKit.Size(UISkin.Text(box.transform, label, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBold, TextAnchor.MiddleCenter), 28);
            var value = UISkin.Text(box.transform, "", 38, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Size(value, 42);
            var sub = UISkin.Text(box.transform, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter);
            UIKit.Size(sub, 28);
            return (value, sub);
        }
        /// <summary>
        /// Planète libre : COLONISER envoie le vaisseau colon disponible le plus proche ;
        /// s'il voyage dans une flotte de guerre, il la quitte et part seul.
        /// </summary>
        void ColonizeButton(StarData st)
        {
            var enRoute = GameRules.ColonistHeadingTo(s, Player.id, st);
            if (enRoute != null)
            {
                Line(Loc.F("Vaisseau colon en route : arrivée dans {0}.", GameConfig.Duration(GameRules.TravelSeconds(enRoute, st))), 26, UIKit.Accent);
                return;
            }
            var from = GameRules.FindColonist(s, Player.id, st);
            var btn = UISkin.Button(starContent, Loc.T("COLONISER"), () =>
            {
                var source = GameRules.FindColonist(s, Player.id, st);
                if (source == null) return;
                bool detached = !GameRules.IsLoneColonist(source);
                var founded = new List<string>();
                var colon = Orders.SendColonist(s, source, st, founded);
                if (founded.Count > 0) { ShowEvents(founded); RebuildStarPanel(); return; } // déjà en orbite : colonie fondée
                if (colon == null) return;
                string eta = GameConfig.Duration(GameRules.TravelSeconds(colon, st));
                ShowEvents(new List<string>
                {
                    detached ? Loc.F("Le vaisseau colon quitte sa flotte et part vers {0} : arrivée dans {1}.", st.name, eta)
                             : Loc.F("Vaisseau colon en route vers {0} : arrivée dans {1}.", st.name, eta),
                });
                RebuildStarPanel();
            }, primary: true, fontSize: 34);
            UIKit.Size(btn, UIMetrics.MinTouch + 20);
            btn.interactable = from != null;
            if (from == null)
                Line(Loc.T("Aucun vaisseau colon disponible : construisez-en un au chantier spatial."), UIMetrics.TextMin, UISkin.TextDim);
        }

        void OrbitAndIncoming(StarData st)
        {
            var orbiting = s.fleets.Where(f => f.ownerId == Player.id && f.starId == st.id && !f.IsMoving).ToList();
            if (orbiting.Count > 0)
            {
                Section(Loc.T("EN ORBITE"));
                foreach (var f in orbiting) ShipRow(f);
            }

            int incoming = s.fleets.Count(f => f.ownerId == Player.id && f.targetStarId == st.id);
            if (incoming > 0) Line(Loc.F("{0} de vos vaisseaux en approche.", incoming), 26, UIKit.Accent);
        }

        /// <summary>Ouvre la carte de la planète (vue isométrique de la colonie).</summary>
        void GoToPlanet(StarData st)
        {
            if (surface != null) return;
            CancelOrder();
            page = PanelPage.Accueil;
            surface = SurfaceScreen.Create(hudRoot, s, st, CloseSurface);
            PlaceEvents();
            toolsBar.SetActive(false);
            camCtrl.enabled = false;
            RebuildStarPanel();
        }

        public void CloseSurface()
        {
            if (surface == null) return;
            var st = surface.Star;
            Destroy(surface.gameObject);
            surface = null;
            PlaceEvents();
            toolsBar.SetActive(true);
            camCtrl.enabled = true;
            if (st != null) camCtrl.FocusOn(st.Position);
            RebuildStarPanel();
        }

        /// <summary>Notifications : en bas à gauche de la galaxie ; sur une planète, en haut sous sa ligne d'information (les bâtiments sont en bas).</summary>
        void PlaceEvents()
        {
            var rt = (RectTransform)eventsPanel.transform;
            bool top = surface != null;
            UIKit.Place(rt, new Vector2(0, top ? 1 : 0), new Vector2(16, top ? -SurfaceScreen.StripBottom - 10 : 16), rt.sizeDelta);
        }

        public void DebugGoToPlanet(StarData st) => GoToPlanet(st);

        void StatBox(RectTransform parent, string label, int value)
        {
            var box = UIKit.Panel(parent, UIKit.CardColor, "Stat");
            UIKit.Size(box, -1, -1, 1);
            var v = UIKit.VLayout(box, 0, 0, TextAnchor.MiddleCenter);
            v.padding = new RectOffset(8, 8, 8, 8);
            UIKit.Size(UISkin.Text(box.transform, label, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBold, TextAnchor.MiddleCenter), 28);
            UIKit.Size(UISkin.Text(box.transform, value + " %", 40, StatColor(value), UISkin.FontBold, TextAnchor.MiddleCenter), 46);
        }

        void Line(string text, int size, Color color)
        {
            UISkin.Text(starContent, text, size, color, UISkin.FontBody);
        }

        void Section(string title)
        {
            UIKit.Spacer(starContent, 6);
            UIKit.Size(UISkin.Text(starContent, title, 26, new Color(0.78f, 0.74f, 0.67f), UISkin.FontTitle), 36);
        }

        RectTransform ItemRow(string title, string subtitle, Color subColor, string icon = null)
        {
            var row = UIKit.Row(starContent, 100);
            var sprite = icon != null ? UISkin.Sprite(icon) : null;
            if (sprite != null)
            {
                var img = UIKit.NewRect(row, "Icône").gameObject.AddComponent<Image>();
                img.sprite = sprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
                UIKit.Size(img.rectTransform, 96, 96);
            }
            var text = $"{title}\n<size={UIMetrics.TextMin}><color=#{UIKit.Hex(subColor)}>{subtitle}</color></size>";
            UIKit.Size(UISkin.Text(row, text, 30, UISkin.TextSteel, UISkin.FontBold), -1, -1, 1);
            return row;
        }

        void QueueRow(StarData st, ProductionItem q, bool active)
        {
            var row = UIKit.NewRect(starContent, "Queue");
            UIKit.Size(row, 64);
            var label = UISkin.Text(row, q.Name, 28, active ? UISkin.TextSteel : UISkin.TextDim, UISkin.FontBold);
            UIKit.Stretch(label.rectTransform, 0, 26, 120, 0);
            var time = UISkin.Text(row, "", 26, UISkin.TextDim, UISkin.FontBold, TextAnchor.MiddleRight);
            UIKit.Stretch(time.rectTransform, 0, 26, 0, 0);

            var bar = UIKit.NewRect(row, "Bar");
            bar.anchorMin = new Vector2(0, 0);
            bar.anchorMax = new Vector2(1, 0);
            bar.pivot = new Vector2(0.5f, 0);
            bar.sizeDelta = new Vector2(0, 14);
            bar.anchoredPosition = new Vector2(0, 4);
            bar.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.08f);
            var fill = UIKit.NewRect(bar, "Fill");
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(q.Ratio, 1);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            fill.gameObject.AddComponent<Image>().color = active ? UIKit.Gold : new Color(0.5f, 0.5f, 0.55f);
            progressBars.Add((q, st, fill, time));
        }

        static string PerMin(StarData st, GameRules.Lane lane)
        {
            double cap = GameRules.Capacity(st, lane);
            return cap <= 0 ? "-" : GameConfig.Money((long)cap);
        }

        string Seconds(StarData st, double euros, GameRules.Lane lane)
        {
            float sec = GameRules.BuildSeconds(st, euros, lane);
            return float.IsInfinity(sec) ? Loc.T("pas d'usine") : GameConfig.Duration(sec);
        }

        /// <summary>Caractéristiques d'un modèle avec l'équipement choisi par le joueur.</summary>
        string UnitStats(UnitType t)
        {
            var def = GameConfig.Units[t];
            string speed = def.IsShip ? Loc.F("Vit. {0} • ", Equipment.SpeedClass(Player, t)) : "";
            int carry = Equipment.Capacity(Player, t);
            int range = def.IsShip ? 0 : Equipment.Range(Player, t);
            return speed + Loc.F("Att. {0} • Coque {1}", Equipment.Attack(Player, t), Equipment.Hull(Player, t))
                 + (carry > 0 ? Loc.F(" • Blindés {0}", carry) : "") + (range > 0 ? Loc.F(" • Portée +{0}", range) : "");
        }

        /// <summary>
        /// Équipement d'un modèle : pour chaque type d'emplacement (missiles, boucliers, modules),
        /// choisir parmi les équipements découverts. S'applique à toutes les unités de ce modèle.
        /// </summary>
        void DesignPage(StarData st, UnitType t)
        {
            var def = GameConfig.Units[t];
            PageTitle(Loc.T("ÉQUIPEMENT"), def.IsShip ? PanelPage.Vaisseaux : PanelPage.Blindes);
            ItemRow(def.Name, def.Group > 1
                    ? Loc.F("{0} • {1} l'escadrille de {2}", UnitStats(t), GameConfig.Money(Equipment.UnitCost(Player, t)), def.Group)
                    : Loc.F("{0} • {1} l'unité", UnitStats(t), GameConfig.Money(Equipment.UnitCost(Player, t))), UIKit.Gold,
                def.Icon != null ? "vaisseau_" + def.Icon : null);
            var refit = UISkin.Text(starContent, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody);
            liveUpdates.Add(() =>
            {
                int built = GameRules.UnitsInService(s, Player, t);
                refit.text = built == 0 ? Loc.T("Aucune unité en service : seul le prix de fabrication change.")
                    : Loc.F("{0} en service : le prix sur le bouton les rééquipe toutes. Retirer est gratuit, sans remboursement.", built);
            });

            var design = Equipment.Design(Player, t);
            foreach (EquipSlot slot in System.Enum.GetValues(typeof(EquipSlot)))
            {
                int n = Equipment.Slots(def, slot);
                if (n <= 0) continue;
                Section(n > 1 ? Loc.F("{0}  ({1} emplacements)", Equipment.SlotName(slot, true).ToUpperInvariant(), n)
                              : Loc.F("{0}  ({1} emplacement)", Equipment.SlotName(slot, true).ToUpperInvariant(), n));
                string current = design?.Get(slot);
                var choices = Equipment.Available(Player, def, slot).ToList();
                EquipChoice(t, slot, null, Loc.T("Aucun"), "", current == null || Equipment.Get(current) == null);
                foreach (var eq in choices)
                    EquipChoice(t, slot, eq.Id, eq.Name, n > 1 && (eq.Attack > 0 || eq.Hull > 0 || eq.Cargo > 0)
                        ? Loc.F("{0} par emplacement • +{1} l'unité", eq.Effect, GameConfig.Money(eq.Cost * n))
                        : Loc.F("{0} • +{1} l'unité", eq.Effect, GameConfig.Money(eq.Cost * n)), current == eq.Id);
                if (choices.Count == 0)
                    Line(def.IsShip ? Loc.T("Aucun équipement découvert : voir la recherche spatiale.") : Loc.T("Aucun équipement découvert : voir la recherche terrestre."), UIMetrics.TextMin, UISkin.TextDim);
            }
        }

        void EquipChoice(UnitType t, EquipSlot slot, string id, string name, string effect, bool chosen)
        {
            var row = ItemRow(name, effect, chosen ? UIKit.Good : UISkin.TextDim);
            if (chosen)
            {
                UIKit.Size(UISkin.Text(row, Loc.T("MONTÉ"), 26, UIKit.Good, UISkin.FontBold, TextAnchor.MiddleCenter), -1, 190);
                return;
            }
            var b = UISkin.Button(row, Loc.T("CHOISIR"), () =>
            {
                if (Orders.Equip(s, t, slot, id)) RebuildStarPanel();
            }, fontSize: 26, wings: false);
            UIKit.Size(b, -1, 190);
            // Prix pour rééquiper les unités déjà construites (il suit leur nombre et l'argent disponible).
            liveUpdates.Add(() =>
            {
                long cost = GameRules.RefitCost(s, Player, t, slot, id);
                UIKit.SetLabel(b, cost > 0 ? GameConfig.Money(cost) : Loc.T("CHOISIR"));
                b.interactable = GameRules.CanEquip(s, Player, t, slot, id);
            });
        }

        void ShipRow(FleetData f)
        {
            var def = GameConfig.Units[f.type];
            // Une seule ligne sous le nom (le nom donne déjà le contenu, « Flotte (2V 4C) ») : rien ne déborde.
            var row = ItemRow(GameRules.FleetName(f), Loc.F("vitesse {0}  •  radar {1:0.#}", GameRules.SpeedClass(f), GameConfig.ShipRadar(s, f)),
                UISkin.TextDim, def.Icon != null ? "vaisseau_" + def.Icon : null);
            UIKit.Size(UISkin.Button(row, Loc.T("ENVOYER"), () => StartOrder(f), primary: true, fontSize: 26, wings: false), -1, 190);
        }

        // ---------------- Interaction ----------------

        void HandleTap(Vector2 screenPos)
        {
            if (battleModal != null || battleScreen != null) return;
            if (menuModal != null || radarModal != null || researchModal != null || fleetModal != null || diplomacyModal != null) return;
            Vector2 world = cam.ScreenToWorldPoint(screenPos);
            // Rayon de sélection ≥ 22 pt (cible de 44 pt) : 12 % de la demi-hauteur visible.
            float radius = Mathf.Max(1.5f, cam.orthographicSize * 0.12f);
            var star = galaxy.PickStar(world, radius);
            var fleet = galaxy.PickFleet(world, radius, Player.id);
            // Flotte en orbite d'une autre planète que celle touchée : c'est la planète qu'on vise.
            if (fleet != null && star != null && !fleet.IsMoving && fleet.starId >= 0 && fleet.starId != star.id) fleet = null;

            if (ordering != null)
            {
                // Toucher une autre de ses flottes : la rejoindre et fusionner.
                if (fleet != null && fleet != ordering) { JoinSelectedFleet(fleet); return; }
                // Nouveau toucher sur la flotte sélectionnée elle-même, ou sur la planète où elle stationne : ce n'est pas
                // un ordre de déplacement. On passe à la planète en dessous, sinon on désélectionne.
                if (fleet == ordering || (star != null && !ordering.IsMoving && ordering.starId == star.id))
                {
                    SelectFleet(null);
                    Select(star);
                    return;
                }
                SendSelectedFleet(star, world);
                return;
            }

            if (fleet != null) SelectFleet(fleet); // en orbite : toucher de nouveau pour choisir la planète
            else Select(star);
        }

        void JoinSelectedFleet(FleetData target)
        {
            var f = ordering;
            if (!Orders.OrderJoin(s, f, target))
            {
                fleetWarning = Loc.T("Ce vaisseau colon part fonder une colonie : choisissez une autre cible");
                fleetWarningTimer = 4f;
                return;
            }
            SelectFleet(null);
            ShowEvents(new List<string> { JoinText(f, target) });
        }

        /// <summary>« Flotte (1C) rejoint Flotte (2V) : fusion dans 01:20 » (durée seulement si la cible ne bouge pas).</summary>
        static string JoinText(FleetData f, FleetData target) => target.IsMoving
            ? Loc.F("{0} rejoint {1} en mouvement", GameRules.FleetName(f), GameRules.FleetName(target))
            : Loc.F("{0} rejoint {1} : fusion dans {2}", GameRules.FleetName(f), GameRules.FleetName(target), GameConfig.Duration(GameRules.TravelSeconds(f, target.Position)));

        void SendSelectedFleet(StarData star, Vector2 world)
        {
            var f = ordering;
            if (star != null)
            {
                Orders.OrderMove(s, f, star);
            }
            else
            {
                // N'importe où dans l'espace (un peu au-delà de la carte au maximum).
                const float m = 20f;
                var p = new Vector2(Mathf.Clamp(world.x, -m, s.width + m), Mathf.Clamp(world.y, -m, s.height + m));
                Orders.OrderMoveTo(s, f, p);
            }
            SelectFleet(null);
        }

        void SelectFleet(FleetData f)
        {
            ordering = f;
            galaxy.SetSelectedFleet(f);
            eventsPanel.SetActive(false); // la fiche et les notifications partagent le même coin
            if (f == null)
            {
                fleetCard.Hide();
                return;
            }
            Select(null);
            fleetWarning = null;
            ShowFleetInfo(f);
        }

        void Select(StarData star)
        {
            if (star == null || selected == null || star.id != selected.id) page = PanelPage.Accueil;
            selected = star;
            RebuildStarPanel();
        }

        void StartOrder(FleetData f)
        {
            SelectFleet(f);
        }

        void CancelOrder() => SelectFleet(null);

        /// <summary>Fenêtre de la flotte sélectionnée : nombre de vaisseaux par type, modèles 3D qui tournent.</summary>
        void OpenFleet()
        {
            if (ordering == null || fleetModal != null || researchModal != null || diplomacyModal != null || menuModal != null) return;
            fleetModal = FleetScreen.Create(transform, s, ordering, CloseFleet).gameObject;
        }

        void CloseFleet()
        {
            if (fleetModal != null) Destroy(fleetModal);
            fleetModal = null;
        }

        void NextIdleShip()
        {
            var idle = s.fleets.Where(f => f.ownerId == Player.id && !f.IsMoving).OrderBy(f => f.id).ToList();
            if (idle.Count == 0) return;
            idleIndex = (idleIndex + 1) % idle.Count;
            var f = idle[idleIndex];
            camCtrl.FocusOn(f.Position);
            SelectFleet(f);
        }
        /// <summary>Affiche des notifications (les plus récentes en bas, 5 au maximum).</summary>
        public void ShowEvents(List<string> lines)
        {
            if (lines.Count == 0) return;
            recentEvents.AddRange(lines);
            while (recentEvents.Count > 5) recentEvents.RemoveAt(0);
            if (ordering != null) return; // la fiche de la flotte sélectionnée occupe la place
            eventsText.text = string.Join("\n", recentEvents.Select(l => "• " + l));
            var rt = (RectTransform)eventsPanel.transform;
            rt.sizeDelta = new Vector2(EventsWidth, 40 + 36 * recentEvents.Count);
            eventsPanel.SetActive(true);
            eventsTimer = 6f;
        }

        const float EventsWidth = 700f;

        /// <summary>Fiche de la flotte sélectionnée, mise à jour à chaque image ; un ordre refusé y reste affiché un moment.</summary>
        void ShowFleetInfo(FleetData f)
        {
            if (fleetWarning != null && (fleetWarningTimer -= Time.unscaledDeltaTime) <= 0) fleetWarning = null;
            fleetCard.Show(FleetSummary.Of(s, f), f, fleetWarning);
        }

        // ---------------- Radars ----------------

        void OpenResearch() => OpenResearch(null);

        void OpenResearch(string selectId)
        {
            if (researchModal != null || radarModal != null || diplomacyModal != null || menuModal != null) return;
            var screen = ResearchScreen.Create(transform, s, CloseResearch);
            if (selectId != null) screen.DebugSelect(selectId);
            researchModal = screen.gameObject;
        }

        void CloseResearch()
        {
            if (researchModal != null) Destroy(researchModal);
            researchModal = null;
        }

        /// <summary>Diplomatie avec les peuples découverts.</summary>
        void OpenDiplomacy()
        {
            if (diplomacyModal != null || researchModal != null || radarModal != null || fleetModal != null || menuModal != null) return;
            diplomacyModal = DiplomacyScreen.Create(transform, s, CloseDiplomacy).gameObject;
        }

        void CloseDiplomacy()
        {
            if (diplomacyModal != null) Destroy(diplomacyModal);
            diplomacyModal = null;
        }

        /// <summary>Utilisé par l'outil de captures automatiques.</summary>
        public DiplomacyScreen DebugOpenDiplomacy()
        {
            OpenDiplomacy();
            return diplomacyModal != null ? diplomacyModal.GetComponent<DiplomacyScreen>() : null;
        }

        public void DebugCloseDiplomacy() => CloseDiplomacy();

        public ResearchScreen DebugOpenResearch()
        {
            OpenResearch();
            return researchModal != null ? researchModal.GetComponent<ResearchScreen>() : null;
        }

        public void DebugCloseResearch() => CloseResearch();

        /// <summary>Les radars s'améliorent par la recherche (domaine vaisseaux) : ouvre l'arbre sur le prochain radar.</summary>
        void OpenRadar()
        {
            var next = Research.Techs.Where(t => t.RadarLevel > Player.radarLevel).OrderBy(t => t.RadarLevel).FirstOrDefault();
            OpenResearch(next?.Id ?? "radar4");
        }

        /// <summary>Utilisé par l'outil de captures automatiques.</summary>
        public void DebugOpenRadar() => OpenRadar();

        /// <summary>Utilisé par l'outil de captures automatiques (0 accueil, 1 production, 2 information).</summary>
        public void DebugPage(int p) => SetPage((PanelPage)p);

        /// <summary>Utilisé par l'outil de captures automatiques : fait défiler le panneau (1 = haut, 0 = bas).</summary>
        public void DebugScroll(float pos) { var sr = starPanel.GetComponentInChildren<ScrollRect>(); if (sr != null) sr.verticalNormalizedPosition = pos; }

        /// <summary>Utilisé par l'outil de captures automatiques : simule un toucher à une position du monde.</summary>
        public void DebugTap(Vector2 world) => HandleTap(cam.WorldToScreenPoint(new Vector3(world.x, world.y, 0)));

        void CloseRadar()
        {
            if (radarModal != null) Destroy(radarModal);
            radarModal = null;
        }

        void UpdateRadarModal()
        {
            if (radarModal == null) return;
            var e = Player;
            string sig = $"{e.radarLevel}|{e.radarUpgrading}|{GameRules.CanUpgradeRadar(e, out _)}";
            if (sig != radarSignature)
            {
                radarSignature = sig;
                RebuildRadarList();
            }
            if (radarFill != null)
            {
                var next = GameRules.NextRadar(e);
                if (next != null)
                {
                    radarFill.anchorMax = new Vector2(Mathf.Clamp01(e.radarProgress / next.UpgradeSeconds), 1);
                    radarTime.text = GameConfig.Duration(next.UpgradeSeconds - e.radarProgress);
                }
            }
        }

        void RebuildRadarList()
        {
            UIKit.Clear(radarList);
            radarFill = null;
            var e = Player;
            for (int i = 0; i < GameConfig.Radars.Length; i++)
            {
                var def = GameConfig.Radars[i];
                var card = UIKit.Panel(radarList, i == e.radarLevel ? new Color(0.2f, 0.16f, 0.08f, 0.95f) : UIKit.CardColor, "Radar");
                UIKit.Size(card, 106);
                var h = UIKit.HLayout(card, 16);
                h.padding = new RectOffset(28, 14, 5, 5);

                string sub = Loc.F("Portée {0:0}", GameRules.RadarRange(e, def));
                if (i == e.radarLevel + 1 && !e.radarUpgrading) sub += $"  •  {GameConfig.Duration(def.UpgradeSeconds)}";
                if (i > e.radarLevel + 1) sub += Loc.F("  •  nécessite : {0}", GameConfig.Radars[i - 1].Name);
                var text = $"{def.Name.ToUpperInvariant()}\n<size={UIMetrics.TextMin}><color=#{UIKit.Hex(UISkin.TextDim)}>{sub}</color></size>";
                UIKit.Size(UISkin.Text(card.transform, text, 32, i <= e.radarLevel ? UISkin.TextWarm : UISkin.TextSteel, UISkin.FontBold), -1, -1, 1);

                if (i == e.radarLevel)
                    UIKit.Size(UISkin.Text(card.transform, Loc.T("ACTIF"), 30, UIKit.Good, UISkin.FontBold, TextAnchor.MiddleCenter), -1, 240);
                else if (i < e.radarLevel)
                    UIKit.Size(UISkin.Text(card.transform, Loc.T("ACQUIS"), 28, UISkin.TextDim, UISkin.FontBold, TextAnchor.MiddleCenter), -1, 240);
                else if (i == e.radarLevel + 1 && e.radarUpgrading)
                    RadarProgress(card.transform);
                else if (i == e.radarLevel + 1)
                {
                    var b = UISkin.Button(card.transform, GameConfig.Money(def.Cost), () =>
                    {
                        if (Orders.StartRadarUpgrade(s)) radarSignature = null;
                    }, primary: true, fontSize: 28, wings: false);
                    b.interactable = GameRules.CanUpgradeRadar(e, out _);
                    UIKit.Size(b, -1, 240);
                }
                else
                {
                    var lockRow = UIKit.NewRect(card.transform, "Lock");
                    UIKit.Size(lockRow, -1, 240);
                    var img = UIKit.NewRect(lockRow, "Icon").gameObject.AddComponent<Image>();
                    img.sprite = UISkin.Sprite("lock");
                    img.preserveAspect = true;
                    UIKit.Place(img.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40, 40));
                }
            }
        }

        void RadarProgress(Transform parent)
        {
            var holder = UIKit.NewRect(parent, "Progress");
            UIKit.Size(holder, -1, 240);
            radarTime = UISkin.Text(holder, "", 28, UISkin.TextWarm, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Stretch(radarTime.rectTransform, 0, 40, 0, 10);
            var bar = UIKit.NewRect(holder, "Bar");
            bar.anchorMin = new Vector2(0, 0.5f);
            bar.anchorMax = new Vector2(1, 0.5f);
            bar.sizeDelta = new Vector2(-20, 14);
            bar.anchoredPosition = new Vector2(0, -22);
            bar.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.1f);
            radarFill = UIKit.NewRect(bar, "Fill");
            radarFill.anchorMin = Vector2.zero;
            radarFill.anchorMax = new Vector2(0, 1);
            radarFill.offsetMin = radarFill.offsetMax = Vector2.zero;
            radarFill.gameObject.AddComponent<Image>().color = UIKit.Gold;
        }

        // ---------------- Batailles ----------------

        /// <summary>
        /// Une flotte du joueur en rencontre une ennemie : pause et zoom sur elles. Selon les paramètres, la bataille
        /// se règle d'elle-même (bilan seul) ou s'ouvre pour que le joueur la commande.
        /// </summary>
        void StartEncounter(FleetData mine, FleetData enemy)
        {
            PauseForBattle((mine.Position + enemy.Position) * 0.5f);
            if (GameSettings.SimulateSpaceBattles)
            {
                var b = new Battle(s, mine, enemy);
                b.Finish();
                EndBattle(b, enemy.ownerId);
            }
            else Fight(mine, enemy);
        }

        void Fight(FleetData mine, FleetData enemy)
        {
            var b = new Battle(s, mine, enemy);
            ShowHud(false);
            camCtrl.enabled = false;
            battleScreen = BattleScreen.Create(transform.parent, s, b, s.Empire(enemy.ownerId), () =>
            {
                Destroy(battleScreen.gameObject);
                battleScreen = null;
                camCtrl.enabled = true;
                ShowHud(true);
                EndBattle(b, enemy.ownerId);
            });
        }

        void EndBattle(Battle b, int enemyId)
        {
            if (battleModal != null) Destroy(battleModal);
            var report = b.Apply(s);
            battleModal = BattleDialogs.Result(transform, report, Loc.T(s.Empire(enemyId).name), () =>
            {
                Destroy(battleModal);
                battleModal = null;
                app.Speed = speedBeforeBattle;
                camCtrl.FocusOn(cam.transform.position, zoom: zoomBeforeBattle);
            });
        }

        /// <summary>Ferme les fenêtres, met le jeu en pause et zoome sur le lieu du combat.</summary>
        void PauseForBattle(Vector2 at)
        {
            CloseSurface();
            CloseResearch();
            CloseDiplomacy();
            CloseRadar();
            CloseFleet();
            CancelOrder();
            Select(null);
            speedBeforeBattle = app.Speed;
            zoomBeforeBattle = cam.orthographicSize;
            app.Speed = 0f;
            camCtrl.FocusOn(at, zoom: camCtrl.minSize);
        }

        /// <summary>
        /// Une flotte du joueur avec des blindés à bord est en orbite d'une planète ennemie : elle débarque.
        /// Sans défense au sol, la planète est prise tout de suite ; sinon combat terrestre, réglé de lui-même
        /// ou commandé par le joueur selon les paramètres.
        /// </summary>
        void StartAssault(FleetData fleet, StarData st)
        {
            PauseForBattle(st.Position);
            var defender = s.Empire(st.ownerId);
            if (!GameRules.HasDefenses(st))
            {
                var tanks = fleet.cargo.ToList();
                fleet.cargo.Clear();
                GameRules.Conquer(s, st, Player.id, tanks);
                var report = new GroundReport
                {
                    won = true, planet = st.name, theirs = new List<(UnitType, int, int)>(),
                    ours = tanks.GroupBy(t => t).Select(g => (g.Key, g.Count(), 0)).ToList(),
                };
                EndGround(report, Loc.T(defender.name));
                return;
            }
            var b = new GroundBattle(s, fleet, st);
            if (GameSettings.SimulateGroundBattles)
            {
                b.Finish();
                EndGround(b.Apply(s), Loc.T(defender.name));
                return;
            }
            ShowHud(false);
            camCtrl.enabled = false;
            groundScreen = GroundBattleScreen.Create(transform.parent, s, st, b, defender, () =>
            {
                Destroy(groundScreen.gameObject);
                groundScreen = null;
                camCtrl.enabled = true;
                ShowHud(true);
                EndGround(b.Apply(s), Loc.T(defender.name));
            });
        }

        /// <summary>
        /// Une flotte ennemie débarque ses blindés sur une planète du joueur : la garnison et les stations se défendent
        /// toutes seules, puis le bilan s'affiche. Sans défense, la planète est perdue.
        /// </summary>
        void StartInvasion(FleetData fleet, StarData st)
        {
            PauseForBattle(st.Position);
            var attacker = s.Empire(fleet.ownerId);
            GroundReport report;
            if (GameRules.HasDefenses(st))
            {
                var b = new GroundBattle(s, fleet, st);
                b.Finish();
                report = b.Apply(s);
            }
            else
            {
                var tanks = fleet.cargo.ToList();
                fleet.cargo.Clear();
                GameRules.Conquer(s, st, attacker.id, tanks);
                report = new GroundReport
                {
                    won = true, planet = st.name, theirs = new List<(UnitType, int, int)>(),
                    ours = tanks.GroupBy(t => t).Select(g => (g.Key, g.Count(), 0)).ToList(),
                };
            }
            EndGround(report, Loc.T(attacker.name), defending: true);
        }

        void EndGround(GroundReport report, string enemyName, bool defending = false)
        {
            if (battleModal != null) Destroy(battleModal);
            if (report.won && defending) ShowEvents(new List<string> { Loc.F("{0} est tombée aux mains des {1}.", report.planet, enemyName) });
            else if (report.won) ShowEvents(new List<string> { Loc.F("{0} est conquise : elle rejoint votre empire.", report.planet) });
            battleModal = BattleDialogs.GroundResult(transform, report, enemyName, defending, () =>
            {
                Destroy(battleModal);
                battleModal = null;
                app.Speed = speedBeforeBattle;
                camCtrl.FocusOn(cam.transform.position, zoom: zoomBeforeBattle);
            });
        }

        void ShowHud(bool visible)
        {
            var group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = visible ? 1f : 0f;
            group.interactable = group.blocksRaycasts = visible;
        }

        // ---------------- Menu ----------------

        void OpenMenu()
        {
            if (menuModal != null) return;
            speedBeforeMenu = app.Speed;
            if (!s.multiplayer) app.Speed = 0; // le jeu se met en pause pendant le menu (pas en ligne : les autres jouent)
            RefreshSpeedButtons();

            var overlay = UIKit.Overlay(transform, new Color(0, 0, 0, 0.6f));
            menuModal = overlay.gameObject;
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600, s.tutorial || s.multiplayer ? 610 : 726));
            var v = UIKit.VLayout(panel, UIMetrics.TouchGap, 0, TextAnchor.MiddleCenter);
            v.padding = new RectOffset(90, 90, 40, 40);
            UIKit.Size(UISkin.Text(panel.transform, Loc.T("MENU"), 44, new Color(0.78f, 0.74f, 0.67f), UISkin.FontTitle, TextAnchor.MiddleCenter), 60);
            UIKit.Size(UISkin.Button(panel.transform, Loc.T("REPRENDRE"), CloseMenu, primary: true, fontSize: UIMetrics.TextButton), 100);
            if (!s.tutorial && !s.multiplayer) // le tutoriel et les parties en ligne ne sont jamais sauvegardés
                UIKit.Size(UISkin.Button(panel.transform, Loc.T("SAUVEGARDER"), () =>
                {
                    SaveSystem.Save(s);
                    CloseMenu();
                    ShowEvents(new List<string> { Loc.T("Partie sauvegardée.") });
                }, fontSize: UIMetrics.TextButton), 100);
            UIKit.Size(UISkin.Button(panel.transform, Loc.T("PARAMÈTRES"), () => SettingsScreen.Open(overlay.transform), fontSize: UIMetrics.TextButton), 100);
            UIKit.Size(UISkin.Button(panel.transform, Loc.T(s.tutorial ? "QUITTER LE TUTORIEL" : s.multiplayer ? "QUITTER LA PARTIE EN LIGNE" : "QUITTER VERS LE HUB"), () =>
            {
                SaveSystem.Save(s);
                app.ShowHub();
            }, fontSize: UIMetrics.TextButton), 100);
            // Temps de jeu (retiré du bandeau du haut).
            UIKit.Size(UISkin.Text(panel.transform, Loc.F("Temps de jeu : {0}", GameConfig.Duration(s.gameTime)), UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 36);
        }

        void CloseMenu()
        {
            if (menuModal != null) Destroy(menuModal);
            menuModal = null;
            if (!s.multiplayer) app.Speed = speedBeforeMenu;
            RefreshSpeedButtons();
        }

        /// <summary>
        /// Langue changée depuis les paramètres : l'interface est reconstruite dans la nouvelle langue, avec le menu et
        /// les paramètres rouverts ; la vitesse d'avant le menu est conservée.
        /// </summary>
        public GameHUD Rebuild()
        {
            float speed = menuModal != null ? speedBeforeMenu : app.Speed;
            Destroy(gameObject);
            var hud = Create((RectTransform)transform.parent, app, s, vis, galaxy, camCtrl);
            hud.OpenMenu();
            hud.speedBeforeMenu = speed;
            SettingsScreen.Open(hud.menuModal.transform);
            return hud;
        }

        public void FocusCapital()
        {
            var capital = s.Star(Player.capitalStarId);
            if (capital == null) return;
            camCtrl.FocusOn(capital.Position, true);
            Select(capital);
        }
    }
}
