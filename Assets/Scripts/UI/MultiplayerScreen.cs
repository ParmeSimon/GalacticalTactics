using System;
using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.Net;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Multijoueur (format mobile paysage), relié au serveur des parties en ligne :
    /// - PARTIES : les parties publiques en attente, à rejoindre d'un toucher, ou une partie privée par son code ;
    ///   créer une partie : taille de la galaxie (elle fixe le nombre de places, de 2 à 7), difficulté, publique ou privée ;
    /// - MES PARTIES : les parties en cours, sauvegardées par le serveur, à reprendre ;
    /// - CLASSEMENT : score Elo des commandants ;
    /// - le salon d'attente : les commandants et leur peuple (plusieurs peuvent jouer le même ; les peuples payants
    ///   se débloquent dans la boutique), le code à partager ; le créateur lance la partie.
    /// Les places sans commandant sont jouées par l'IA. La vitesse est fixe (x2).
    /// </summary>
    public class MultiplayerScreen : MonoBehaviour
    {
        static readonly Color StoneText = new(0.78f, 0.74f, 0.67f);
        const string RaceKey = "mp.race";

        enum Page { Browse, MyGames, Ranking }

        GameApp app;
        ServerConnection net;
        RectTransform body, page; // page : le contenu affiché, recréé à chaque changement
        Text status, me;
        Button meButton;
        GameObject account;       // fenêtre du nom / du compte, ouverte par-dessus
        Text accountError;
        InputField nameField;
        Page current = Page.Browse;
        bool waitingStart;

        // Création
        MapSize size = MapSize.Petite;
        bool isPrivate;
        InputField codeField;
        RectTransform openList, gamesList, boardList;

        /// <summary>Peuple choisi pour les parties en ligne : une race gratuite, ou débloquée dans la boutique.</summary>
        static string MyRace
        {
            get
            {
                var race = RaceCatalog.All.Find(r => r.Id == PlayerPrefs.GetString(RaceKey, ""));
                return race != null && Profile.Data.OwnsRace(race) ? race.Id : RaceCatalog.All.First(r => r.Free).Id;
            }
            set => PlayerPrefs.SetString(RaceKey, value);
        }

        public static GameObject Create(RectTransform root, GameApp app)
        {
            var rt = UIKit.Stretch(UIKit.NewRect(root, "Multiplayer"));
            var screen = rt.gameObject.AddComponent<MultiplayerScreen>();
            screen.app = app;
            screen.net = ServerConnection.Ensure();
            screen.Build(rt);
            return rt.gameObject;
        }

        void OnDestroy()
        {
            if (net == null) return;
            net.Message -= OnMessage;
            net.Lost -= OnLost;
        }

        void Build(RectTransform root)
        {
            UIKit.Overlay(root, new Color(0, 0, 0, 0.35f)).raycastTarget = false;
            var header = UISkin.Text(root, Loc.T("MULTIJOUEUR"), 48, StoneText, UISkin.FontTitle, TextAnchor.MiddleCenter);
            UIKit.Place(header.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(700, 64));
            var divider = Img(root, "divider");
            UIKit.Place(divider.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -80), new Vector2(500, 24));
            var back = UISkin.Button(root, Loc.T("RETOUR"), Back, fontSize: UIMetrics.TextButton);
            UIKit.Place((RectTransform)back.transform, new Vector2(0, 1), new Vector2(76, -8), new Vector2(210, UIMetrics.MinTouch));
            // Votre nom et votre score : toucher ouvre le compte (changer de nom, supprimer le compte).
            meButton = UIKit.NewRect(root, "Me").gameObject.AddComponent<Button>();
            meButton.gameObject.AddComponent<Image>().color = Color.clear;
            meButton.targetGraphic = meButton.GetComponent<Image>();
            meButton.onClick.AddListener(() => ShowAccount(firstTime: false));
            UIKit.Place((RectTransform)meButton.transform, new Vector2(1, 1), new Vector2(-60, -8), new Vector2(500, UIMetrics.MinTouch));
            me = UISkin.Text(meButton.transform, "", UIMetrics.TextMin, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleRight);
            UIKit.Stretch(me.rectTransform, 0, 0, 16, 0);

            body = UIKit.NewRect(root, "Body");
            UIKit.Place(body, new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(1400, 676));
            status = UISkin.Text(root, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter);
            UIKit.Place(status.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -104), new Vector2(1200, 30));

            net.Message += OnMessage;
            net.Lost += OnLost;
            if (net.IsConnected && net.Room != null)
            {
                ShowMe();
                ShowLobby(net.Room); // de retour de la boutique : le salon est toujours là
            }
            else Connect();
        }

        /// <summary>Retour : depuis un salon, on le quitte ; sinon retour aux modes de jeu.</summary>
        void Back()
        {
            if (net.Room != null)
            {
                OnlineGame.End();
                net.Leave();
                waitingStart = false;
                Show(Page.Browse);
                return;
            }
            OnlineGame.End();
            app.ShowModes();
        }

        // ---------------- Connexion ----------------

        async void Connect()
        {
            Clear();
            Message(Loc.T("Connexion au serveur…"));
            try
            {
                await net.ConnectAsync();
                if (this == null) return;
                ShowMe();
                Show(current);
                if (net.NeedsName) ShowAccount(firstTime: true); // nouveau compte : on choisit d'abord son nom
            }
            catch (Exception ex)
            {
                if (this == null) return;
                Retry(ex.Message);
            }
        }

        void OnLost(string reason)
        {
            if (this == null) return;
            waitingStart = false;
            Retry(reason);
        }

        void Retry(string reason)
        {
            Clear();
            Message(reason);
            UIKit.Size(UISkin.Button(page, Loc.T("RÉESSAYER"), Connect, primary: true, fontSize: UIMetrics.TextButton), UIMetrics.MinTouch, 320);
        }

        void ShowMe()
        {
            var p = net.Me;
            meButton.gameObject.SetActive(p != null);
            if (p == null) { me.text = ""; return; }
            if (string.IsNullOrEmpty(p.name)) { me.text = Loc.T("Choisir un nom"); return; }
            me.text = (p.games > 0 ? Loc.F("{0}  •  {1} pts  •  {2}e", p.name, p.elo, p.rank) : Loc.F("{0}  •  {1} pts  •  non classé", p.name, p.elo));
        }

        void OnMessage(NetMessage m)
        {
            if (this == null) return;
            switch (m.t)
            {
                case Protocol.Rooms: FillOpen(m.rooms); break;
                case Protocol.Lobby: ShowLobby(m.room); break;
                case Protocol.Games: FillGames(m.games); break;
                case Protocol.Board:
                    ShowMe();
                    FillBoard(m.board);
                    break;
                case Protocol.Start:
                    waitingStart = false;
                    SetStatus(Loc.T("La partie commence…"));
                    break;
                case Protocol.Named:
                    ShowMe();
                    CloseAccount();
                    break;
                case Protocol.Deleted:
                    CloseAccount();
                    OnlineGame.End();
                    app.ShowModes();
                    break;
                case Protocol.Error:
                    waitingStart = false;
                    if (account != null && accountError != null) accountError.text = Loc.T(m.text);
                    else SetStatus(Loc.T(m.text));
                    break;
            }
        }

        // ---------------- Onglets ----------------

        void Show(Page p)
        {
            current = p;
            Clear();
            SetStatus("");
            var v = UIKit.VLayout(page, 16, 0, TextAnchor.UpperCenter);
            v.childForceExpandHeight = false;
            var tabs = UIKit.Row(page, UIMetrics.MinTouch, UIMetrics.TouchGap);
            tabs.GetComponent<LayoutElement>().flexibleHeight = 0;
            foreach (var (tab, label) in new[] { (Page.Browse, "PARTIES"), (Page.MyGames, "MES PARTIES"), (Page.Ranking, "CLASSEMENT") })
            {
                var t = tab;
                UIKit.Size(UISkin.Button(tabs, Loc.T(label), () => Show(t), primary: t == current, fontSize: 28, wings: false), -1, -1, 1);
            }
            var content = UIKit.NewRect(page, "Content");
            UIKit.Size(content, 676 - UIMetrics.MinTouch - 16);
            switch (p)
            {
                case Page.Browse: Browse(content); break;
                case Page.MyGames: MyGames(content); break;
                default: Ranking(content); break;
            }
        }

        // ---------------- Parties ouvertes ----------------

        void Browse(RectTransform area)
        {
            var h = UIKit.HLayout(area, 30, 0, TextAnchor.UpperLeft);
            h.childForceExpandHeight = true;
            h.childForceExpandWidth = false;

            // Gauche : parties publiques et code.
            var left = UISkin.Panel(area, "Open");
            UIKit.Size(left, -1, 820);
            var lv = UIKit.VLayout(left, 12);
            lv.padding = new RectOffset(34, 34, 22, 22);
            lv.childForceExpandHeight = false;
            SectionTitle(left.transform, Loc.T("PARTIES OUVERTES"));
            var listArea = UIKit.NewRect(left.transform, "List");
            UIKit.Size(listArea, 250).flexibleHeight = 1; // la liste prend la place libre, la ligne du code reste en bas
            openList = UIKit.ScrollArea(listArea, UIMetrics.TouchGap);
            var codeRow = UIKit.Row(left.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            codeRow.GetComponent<LayoutElement>().flexibleHeight = 0;
            codeField = CodeField(codeRow);
            UIKit.Size(codeField, -1, -1, 1);
            UIKit.Size(UISkin.Button(codeRow, Loc.T("REJOINDRE"), () => Join(new NetMessage { t = Protocol.Join, code = codeField.text }), fontSize: 28, wings: false), -1, 220);
            UIKit.Size(UISkin.Button(codeRow, Loc.T("ACTUALISER"), () => net.Send(new NetMessage { t = Protocol.List }), fontSize: 28, wings: false), -1, 230);

            // Droite : créer une partie.
            var right = UISkin.Panel(area, "Create");
            UIKit.Size(right, -1, 550);
            BuildCreate(right.transform);

            UIKit.Size(UISkin.Text(openList, Loc.T("Recherche des parties…"), UIMetrics.TextBody, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 80);
            net.Send(new NetMessage { t = Protocol.List });
        }

        void FillOpen(List<RoomInfo> rooms)
        {
            if (openList == null) return;
            UIKit.Clear(openList);
            if (rooms.Count == 0)
                UIKit.Size(UISkin.Text(openList, Loc.T("Aucune partie ouverte pour l'instant : créez la vôtre !"), UIMetrics.TextBody, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 80);
            foreach (var info in rooms)
            {
                var id = info.id;
                var card = UIKit.Panel(openList, UIKit.CardColor, "Room");
                UIKit.Size(card, 100);
                var ch = UIKit.HLayout(card, UIMetrics.TouchGap);
                ch.padding = new RectOffset(24, 12, 7, 7);
                var map = MapSizeCatalog.Get((MapSize)info.map);
                string host = info.players.Find(p => p.playerId == info.host)?.name ?? "?";
                string details = Loc.F("{0} / {1} commandants", info.players.Count, info.seats)
                               + (map != null ? "  •  " + Loc.F("galaxie {0}", map.Name.ToLowerInvariant()) : "");
                var text = $"<b>{Loc.F("Partie de {0}", host)}</b>\n<size={UIMetrics.TextMin}><color=#{UIKit.Hex(UISkin.TextDim)}>{details}</color></size>";
                UIKit.Size(UISkin.Text(card.transform, text, 30, UISkin.TextSteel), -1, -1, 1);
                UIKit.Size(UISkin.Button(card.transform, Loc.T("REJOINDRE"), () => Join(new NetMessage { t = Protocol.Join, roomId = id }), true, 28, false), -1, 220);
            }
        }

        void BuildCreate(Transform panel)
        {
            var v = UIKit.VLayout(panel.GetComponent<RectTransform>(), 12);
            v.padding = new RectOffset(30, 30, 22, 22);
            v.childForceExpandHeight = false;
            SectionTitle(panel, Loc.T("CRÉER UNE PARTIE"));

            // Taille : elle donne le nombre de places (une par empire). La difficulté n'existe pas en ligne :
            // les places libres sont tenues par une IA de niveau normal.
            var sizes = new List<(MapSize, Button, Image)>();
            Button visibility = null;
            var grid = UIKit.NewRect(panel, "Sizes");
            UIKit.Size(grid, 2 * UIMetrics.MinTouch + 12).flexibleHeight = 0;
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(237, UIMetrics.MinTouch);
            g.spacing = new Vector2(16, 12);
            g.childAlignment = TextAnchor.UpperCenter;
            foreach (var def in MapSizeCatalog.All)
            {
                var d = def;
                var b = UISkin.Button(grid, $"{d.Name.ToUpperInvariant()}\n<size=22>{Loc.F("{0} places", d.Empires)}</size>", () => { size = d.Size; Refresh(); }, fontSize: 26, wings: false);
                sizes.Add((d.Size, b, b.GetComponent<Image>()));
            }

            var note = UISkin.Text(panel, Loc.T("Places libres jouées par l'IA (niveau normal)  •  vitesse x2"), 22, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter);
            UIKit.Size(note, 30).flexibleHeight = 0;
            UIKit.Size(UIKit.Spacer(panel), 0).flexibleHeight = 1;

            var actions = UIKit.Row(panel, UIMetrics.MinTouch, UIMetrics.TouchGap);
            actions.GetComponent<LayoutElement>().flexibleHeight = 0;
            visibility = UISkin.Button(actions, "", () => { isPrivate = !isPrivate; Refresh(); }, fontSize: 24, wings: false);
            UIKit.Size(visibility, -1, -1, 1);
            var create = UISkin.Button(actions, Loc.T("CRÉER"), () => Join(new NetMessage
            {
                t = Protocol.Create, map = (int)size, difficulty = (int)Difficulty.Moyen, isPrivate = isPrivate,
            }), primary: true, fontSize: UIMetrics.TextButton, wings: false);
            UIKit.Size(create, -1, -1, 1);

            void Refresh()
            {
                foreach (var (s, b, img) in sizes) Select(b, img, s == size);
                UIKit.SetLabel(visibility, isPrivate ? Loc.T("PRIVÉE (SUR CODE)") : Loc.T("PUBLIQUE"));
            }
            Refresh();
        }

        /// <summary>Créer ou rejoindre : la partie attend son départ, le serveur répond par le salon.</summary>
        void Join(NetMessage m)
        {
            if (!net.IsConnected) { Connect(); return; }
            m.raceId = MyRace;
            OnlineGame.Begin(net, app);
            SetStatus(Loc.T("Connexion…"));
            net.Send(m);
        }

        // ---------------- Mes parties ----------------

        void MyGames(RectTransform area)
        {
            var panel = UISkin.Panel(area, "Games");
            UIKit.Stretch(panel.rectTransform);
            var v = UIKit.VLayout(panel, 12);
            v.padding = new RectOffset(34, 34, 22, 22);
            v.childForceExpandHeight = false;
            SectionTitle(panel.transform, Loc.T("PARTIES EN COURS"));
            Line(panel.transform, Loc.T("Le serveur sauvegarde vos parties. Pendant votre absence, l'IA dirige votre empire si d'autres commandants jouent."));
            var listArea = UIKit.NewRect(panel.transform, "List");
            UIKit.Size(listArea, 380);
            gamesList = UIKit.ScrollArea(listArea, UIMetrics.TouchGap);
            UIKit.Size(UISkin.Text(gamesList, Loc.T("Chargement…"), UIMetrics.TextBody, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 80);
            net.Send(new NetMessage { t = Protocol.MyGames });
        }

        void FillGames(List<GameInfo> games)
        {
            if (gamesList == null) return;
            UIKit.Clear(gamesList);
            if (games.Count == 0)
                UIKit.Size(UISkin.Text(gamesList, Loc.T("Aucune partie en cours."), UIMetrics.TextBody, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 80);
            foreach (var g in games)
            {
                var id = g.id;
                var race = RaceCatalog.Get(g.raceId);
                var map = MapSizeCatalog.Get((MapSize)g.map);
                var card = UIKit.Panel(gamesList, UIKit.CardColor, "Game");
                UIKit.Size(card, 104);
                var ch = UIKit.HLayout(card, UIMetrics.TouchGap, 0, TextAnchor.MiddleLeft);
                ch.padding = new RectOffset(18, 12, 8, 8);
                ch.childForceExpandWidth = false;
                UIKit.Size(Img(card.transform, "emblem_" + race.Id), 70, 70);
                string title = Loc.F("Galaxie {0} • {1}", map != null ? map.Name.ToLowerInvariant() : "?", race.Name);
                string details = string.Join(", ", g.commanders) + "  •  " + Loc.F("{0} min de jeu", Mathf.RoundToInt(g.minutes))
                               + (g.running ? "  •  " + Loc.T("en cours en ce moment") : "");
                var text = $"<b>{title}</b>\n<size={UIMetrics.TextMin}><color=#{UIKit.Hex(UISkin.TextDim)}>{details}</color></size>";
                UIKit.Size(UISkin.Text(card.transform, text, 30, UISkin.TextSteel), -1, -1, 1);
                UIKit.Size(UISkin.Button(card.transform, Loc.T("REPRENDRE"), () => Resume(id), true, 28, false), -1, 230);
            }
        }

        void Resume(string gameId)
        {
            OnlineGame.Begin(net, app);
            SetStatus(Loc.T("Connexion à la partie…"));
            net.Send(new NetMessage { t = Protocol.Resume, gameId = gameId });
        }

        // ---------------- Classement ----------------

        void Ranking(RectTransform area)
        {
            var panel = UISkin.Panel(area, "Ranking");
            UIKit.Stretch(panel.rectTransform);
            var v = UIKit.VLayout(panel, 10);
            v.padding = new RectOffset(34, 34, 22, 22);
            v.childForceExpandHeight = false;
            SectionTitle(panel.transform, Loc.T("CLASSEMENT DES COMMANDANTS"));
            Line(panel.transform, Loc.T("Score Elo : gagner contre des commandants mieux classés rapporte davantage. Il faut au moins deux commandants pour qu'une partie compte."));
            var listArea = UIKit.NewRect(panel.transform, "List");
            UIKit.Size(listArea, 360);
            boardList = UIKit.ScrollArea(listArea, 6);
            UIKit.Size(UISkin.Text(boardList, Loc.T("Chargement…"), UIMetrics.TextBody, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 80);
            net.Send(new NetMessage { t = Protocol.Leaderboard });
        }

        void FillBoard(List<RankRow> rows)
        {
            if (boardList == null) return;
            UIKit.Clear(boardList);
            if (rows.Count == 0)
                UIKit.Size(UISkin.Text(boardList, Loc.T("Personne n'est encore classé : jouez la première partie !"), UIMetrics.TextBody, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 80);
            var mine = net.Me;
            foreach (var r in rows)
            {
                bool isMe = mine != null && mine.games > 0 && r.rank == mine.rank && r.name == mine.name;
                var card = UIKit.Panel(boardList, isMe ? new Color(0.25f, 0.2f, 0.08f, 0.9f) : UIKit.CardColor, "Row");
                UIKit.Size(card, 60);
                var ch = UIKit.HLayout(card, 12, 0, TextAnchor.MiddleLeft);
                ch.padding = new RectOffset(18, 18, 4, 4);
                ch.childForceExpandWidth = false;
                var color = r.rank == 1 ? UIKit.Gold : r.rank <= 3 ? new Color(0.85f, 0.78f, 0.62f) : UISkin.TextSteel;
                UIKit.Size(UISkin.Text(card.transform, r.rank.ToString(), 30, color, UISkin.FontBold, TextAnchor.MiddleCenter), -1, 70);
                UIKit.Size(UISkin.Text(card.transform, r.name, 30, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleLeft), -1, -1, 1);
                UIKit.Size(UISkin.Text(card.transform, Loc.F("{0} parties • {1} victoires", r.games, r.wins), UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleRight), -1, 360);
                UIKit.Size(UISkin.Text(card.transform, Loc.F("{0} pts", r.elo), 30, color, UISkin.FontBold, TextAnchor.MiddleRight), -1, 150);
            }
        }

        // ---------------- Salon d'attente ----------------

        void ShowLobby(RoomInfo room)
        {
            if (room == null) return;
            if (OnlineGame.Active == null) OnlineGame.Begin(net, app);
            Clear();
            SetStatus(waitingStart ? Loc.T("Lancement…") : "");
            var myId = net.Me?.id;
            bool isHost = room.host == myId;
            var h = UIKit.HLayout(page, 30, 0, TextAnchor.UpperLeft);
            h.childForceExpandHeight = true;
            h.childForceExpandWidth = false;

            // Gauche : les commandants.
            var left = UISkin.Panel(page, "Players");
            UIKit.Size(left, -1, 820);
            var lv = UIKit.VLayout(left, 10);
            lv.padding = new RectOffset(34, 34, 26, 26);
            lv.childForceExpandHeight = false;
            string host = room.players.Find(p => p.playerId == room.host)?.name ?? "?";
            SectionTitle(left.transform, Loc.F("Partie de {0}", host).ToUpperInvariant());
            var map = MapSizeCatalog.Get((MapSize)room.map);
            Line(left.transform, Loc.F("Galaxie {0}  •  {1} / {2} commandants  •  vitesse x2", map.Name.ToLowerInvariant(), room.players.Count, room.seats), 34);
            PlayerTable(left.transform, room, myId);
            UIKit.Size(UIKit.Spacer(left.transform), 0).flexibleHeight = 1;
            Line(left.transform, Loc.T("Les places libres sont jouées par l'IA. Diplomatie ouverte : les peuples se découvrent neutres."), 34);

            // Droite : code, peuple, lancement.
            var right = UISkin.Panel(page, "Mine");
            UIKit.Size(right, -1, 550);
            var rv = UIKit.VLayout(right, 10);
            rv.padding = new RectOffset(30, 30, 22, 22);
            rv.childForceExpandHeight = false;
            string code = string.IsNullOrEmpty(room.code) ? "—" : room.code;
            UIKit.Size(UISkin.Text(right.transform, $"<size=26><color=#{UIKit.Hex(StoneText)}>{Loc.T("CODE DE LA PARTIE")}</color></size>   {code}", 48, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleCenter), 60);

            SectionTitle(right.transform, Loc.T("VOTRE PEUPLE"));
            string mine = room.players.Find(p => p.playerId == myId)?.raceId ?? MyRace;
            var grid = UIKit.NewRect(right.transform, "Races");
            UIKit.Size(grid, 2 * 104 + 10);
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(112, 104);
            g.spacing = new Vector2(8, 10);
            g.childAlignment = TextAnchor.UpperCenter;
            foreach (var race in RaceCatalog.All)
            {
                var r = race;
                bool owned = Profile.Data.OwnsRace(r);
                var b = UISkin.Button(grid, "", () => ChooseRace(r), wings: false);
                Select(b, b.GetComponent<Image>(), r.Id == mine);
                var face = Img(b.transform, "tete_" + r.Id);
                if (face.sprite == null) face.sprite = UISkin.Sprite("emblem_" + r.Id);
                if (!owned)
                {
                    NewGameScreen.Gray(face);
                    face.color = new Color(1, 1, 1, 0.55f);
                }
                UIKit.Place(face.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(62, 62));
                var name = UISkin.Text(b.transform, r.Name.ToUpperInvariant(), 17, owned ? UISkin.TextSteel : UISkin.TextDim, UISkin.FontBold, TextAnchor.MiddleCenter);
                UIKit.Place(name.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(110, 22));
                if (!owned)
                {
                    var lockIcon = Img(b.transform, "lock");
                    UIKit.Place(lockIcon.rectTransform, Vector2.one, new Vector2(-20, -20), new Vector2(30, 30));
                }
            }

            if (!isHost) Line(right.transform, Loc.T("En attente du lancement par le créateur…"));
            else if (room.players.Count < 2) Line(right.transform, Loc.T("Seul : la partie ne comptera pas pour le classement."));
            UIKit.Size(UIKit.Spacer(right.transform), 0).flexibleHeight = 1;
            var buttons = UIKit.Row(right.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            buttons.GetComponent<LayoutElement>().flexibleHeight = 0;
            UIKit.Size(UISkin.Button(buttons, Loc.T("QUITTER"), Back, fontSize: 28, wings: false), -1, -1, 1);
            if (isHost)
            {
                var launch = UISkin.Button(buttons, Loc.T("LANCER"), Launch, primary: true, fontSize: UIMetrics.TextButton, wings: false);
                UIKit.Size(launch, -1, -1, 1.4f);
                launch.interactable = !waitingStart;
            }
        }

        void ChooseRace(RaceDef r)
        {
            if (!Profile.Data.OwnsRace(r))
            {
                // Peuple payant : on l'achète sans quitter le salon. Sans assez de Cristaux, la boutique s'ouvre
                // et RETOUR (ou l'achat) ramène ici : la place dans le salon est gardée pendant ce temps.
                if (Profile.Data.crystals < r.Price)
                {
                    Confirm(Loc.F("Il vous faut {0} cristaux pour débloquer les {1} (vous en avez {2}). Aller à la boutique ?", r.Price, r.Name, Profile.Data.crystals),
                        Loc.T("BOUTIQUE"), () => app.ShowShop(ShopScreen.Tab.Crystals, app.ShowMultiplayer));
                    return;
                }
                Confirm(Loc.F("Débloquer les {0} pour {1} cristaux ? Vous pourrez les jouer en solo et en ligne.", r.Name, r.Price), Loc.T("ACHETER"), () =>
                {
                    if (!Profile.Data.BuyRace(r)) return;
                    Profile.Save();
                    ChooseRace(r);
                    if (net.Room != null) ShowLobby(net.Room); // la tuile n'est plus verrouillée
                });
                return;
            }
            MyRace = r.Id;
            net.Send(new NetMessage { t = Protocol.Race, raceId = r.Id, races = Profile.Data.races }); // avec les races achetées depuis la connexion
        }

        void Launch()
        {
            if (waitingStart) return;
            waitingStart = true;
            SetStatus(Loc.T("Lancement…"));
            net.Send(new NetMessage { t = Protocol.Start });
        }

        // ---------------- Compte ----------------

        /// <summary>
        /// Nom de commandant : visible des autres joueurs et dans le classement, unique sur le serveur.
        /// firstTime : nouveau compte, on ne peut pas jouer sans nom (pas d'annulation) ; sinon on peut aussi supprimer le compte.
        /// </summary>
        void ShowAccount(bool firstTime)
        {
            if (!net.IsConnected) return;
            CloseAccount();
            var overlay = UIKit.Overlay((RectTransform)transform, new Color(0, 0, 0, 0.75f));
            account = overlay.gameObject;
            var panel = UISkin.Panel(overlay.transform, "Account");
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880, firstTime ? 520 : 600));
            var v = UIKit.VLayout(panel, 12);
            v.padding = new RectOffset(56, 56, 34, 34);
            v.childForceExpandHeight = false;
            SectionTitle(panel.transform, Loc.T(firstTime ? "VOTRE NOM DE COMMANDANT" : "VOTRE COMPTE EN LIGNE"));
            var help = UISkin.Text(panel.transform, Loc.T("Visible par les autres joueurs et dans le classement. De 3 à 16 caractères : lettres, chiffres, espaces, tirets."),
                UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleCenter);
            UIKit.Size(help, 64).flexibleHeight = 0;

            nameField = NameField(panel.transform);
            UIKit.Size(nameField, UIMetrics.MinTouch).flexibleHeight = 0;
            string suggestion = net.Me != null && !string.IsNullOrEmpty(net.Me.name) ? net.Me.name
                : Auth.AuthService.Instance != null ? Auth.AuthService.Instance.DisplayName : "";
            nameField.text = Names.Clean(suggestion ?? "");
            accountError = UISkin.Text(panel.transform, "", UIMetrics.TextMin, new Color(1f, 0.5f, 0.45f), UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Size(accountError, 34).flexibleHeight = 0;
            UIKit.Size(UIKit.Spacer(panel.transform), 0).flexibleHeight = 1;

            var row = UIKit.Row(panel.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            row.GetComponent<LayoutElement>().flexibleHeight = 0;
            if (!firstTime)
                UIKit.Size(UISkin.Button(row, Loc.T("ANNULER"), CloseAccount, fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1);
            else
                UIKit.Size(UISkin.Button(row, Loc.T("PLUS TARD"), () => { CloseAccount(); OnlineGame.End(); app.ShowModes(); }, fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1);
            UIKit.Size(UISkin.Button(row, Loc.T("VALIDER"), SubmitName, primary: true, fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1.4f);

            if (!firstTime)
            {
                var delete = UISkin.Button(panel.transform, Loc.T("SUPPRIMER MON COMPTE EN LIGNE"), AskDelete, fontSize: 22, wings: false);
                UIKit.Size(delete, 64).flexibleHeight = 0;
                delete.GetComponentInChildren<Text>().color = new Color(1f, 0.55f, 0.5f);
            }
        }

        void SubmitName()
        {
            var problem = Names.Problem(nameField.text);
            if (problem != null) { accountError.text = Loc.T(problem); return; }
            if (net.Me != null && Names.Clean(nameField.text) == net.Me.name) { CloseAccount(); return; }
            accountError.text = "";
            net.SetName(nameField.text);
        }

        void AskDelete()
        {
            CloseAccount();
            Confirm(Loc.T("Supprimer votre compte en ligne ? Votre nom, votre score et vos parties en cours seront effacés. Vos achats restent sur cet appareil."),
                Loc.T("SUPPRIMER"), () =>
                {
                    OnlineGame.End();
                    net.DeleteAccount();
                });
        }

        void CloseAccount()
        {
            if (account != null) Destroy(account);
            account = null;
            accountError = null;
        }

        /// <summary>Champ du nom (le clavier de l'iPhone s'ouvre au toucher).</summary>
        static InputField NameField(Transform parent)
        {
            var rt = UIKit.NewRect(parent, "Name");
            var bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = UISkin.Sprite("btn_normal");
            bg.type = Image.Type.Sliced;
            var field = rt.gameObject.AddComponent<InputField>();
            field.targetGraphic = bg;
            var text = UISkin.Text(rt, "", 34, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Stretch(text.rectTransform, 24, 6, 24, 6);
            text.supportRichText = false;
            var hint = UISkin.Text(rt, Loc.T("Votre nom"), 30, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter);
            UIKit.Stretch(hint.rectTransform, 24, 6, 24, 6);
            field.textComponent = text;
            field.placeholder = hint;
            field.characterLimit = Protocol.NameLength;
            field.lineType = InputField.LineType.SingleLine;
            return field;
        }

        // ---------------- Outils ----------------

        /// <summary>Message par-dessus l'écran (par exemple au retour au hub quand la connexion a été perdue).</summary>
        public static void Notice(RectTransform root, string text)
        {
            var overlay = UIKit.Overlay(root, new Color(0, 0, 0, 0.6f));
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 360));
            var v = UIKit.VLayout(panel, UIMetrics.TouchGap, 0, TextAnchor.MiddleCenter);
            v.padding = new RectOffset(60, 60, 40, 40);
            UIKit.Size(UISkin.Text(panel.transform, Loc.T("MULTIJOUEUR"), 40, StoneText, UISkin.FontTitle, TextAnchor.MiddleCenter), 54);
            UIKit.Size(UISkin.Text(panel.transform, text, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleCenter), 110);
            UIKit.Size(UISkin.Button(panel.transform, Loc.T("OK"), () => Destroy(overlay.gameObject), primary: true, fontSize: UIMetrics.TextButton), UIMetrics.MinTouch);
        }

        void Confirm(string question, string yes, Action onYes)
        {
            var overlay = UIKit.Overlay((RectTransform)transform, new Color(0, 0, 0, 0.6f));
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(800, 300));
            var v = UIKit.VLayout(panel, UIMetrics.TouchGap);
            v.padding = new RectOffset(50, 50, 40, 40);
            UIKit.Size(UISkin.Text(panel.transform, question, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter), 100);
            var row = UIKit.Row(panel.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            row.GetComponent<LayoutElement>().flexibleHeight = 0;
            UIKit.Size(UISkin.Button(row, yes, () => { Destroy(overlay.gameObject); onYes(); }, primary: true, fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1);
            UIKit.Size(UISkin.Button(row, Loc.T("ANNULER"), () => Destroy(overlay.gameObject), fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1);
        }

        void Clear()
        {
            if (page != null) Destroy(page.gameObject);
            page = UIKit.Stretch(UIKit.NewRect(body, "Page"));
            openList = gamesList = boardList = null;
        }

        void SetStatus(string text)
        {
            if (status != null) status.text = text;
        }

        void Message(string text)
        {
            if (page.GetComponent<VerticalLayoutGroup>() == null)
            {
                var v = UIKit.VLayout(page, 24, 0, TextAnchor.MiddleCenter);
                v.childForceExpandWidth = false;
                v.childForceExpandHeight = false;
            }
            UIKit.Size(UISkin.Text(page, text, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleCenter), 80, 1100);
        }

        static void Line(Transform parent, string text, float height = 52) =>
            UIKit.Size(UISkin.Text(parent, text, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleLeft), height).flexibleHeight = 0;

        /// <summary>
        /// Tableau des commandants du salon (les places restantes seront jouées par l'IA).
        /// Une étoile marque le créateur de la partie, votre ligne est soulignée en or.
        /// </summary>
        void PlayerTable(Transform parent, RoomInfo room, string myId)
        {
            float rowH = room.seats > 5 ? 50 : 58;
            const float Host = 26, Emblem = 40, RaceW = 190, EloW = 110;

            var table = UIKit.NewRect(parent, "Table");
            var tv = UIKit.VLayout(table, 6);
            tv.childForceExpandHeight = false;
            UIKit.Size(table, 34 + room.players.Count * (rowH + 6)).flexibleHeight = 0;

            // En-tête.
            var head = UIKit.Row(table, 34, 12);
            var hh = head.GetComponent<HorizontalLayoutGroup>();
            hh.padding = new RectOffset(16, 20, 0, 0);
            hh.childForceExpandWidth = false;
            Cell(head, "#", 36, TextAnchor.MiddleCenter);
            Cell(head, "", Host + 12 + Emblem, TextAnchor.MiddleLeft);
            Cell(head, Loc.T("COMMANDANT"), -1, TextAnchor.MiddleLeft);
            Cell(head, Loc.T("PEUPLE"), RaceW, TextAnchor.MiddleLeft);
            Cell(head, Loc.T("ELO"), EloW, TextAnchor.MiddleRight);

            for (int i = 0; i < room.players.Count; i++)
            {
                var p = room.players[i];
                bool me = p.playerId == myId, host = p.playerId == room.host;
                var row = UIKit.Panel(table, me ? new Color(0.36f, 0.27f, 0.10f, 0.85f) : UIKit.CardColor, "Seat");
                UIKit.Size(row, rowH);
                if (me)
                {
                    var outline = row.gameObject.AddComponent<Outline>();
                    outline.effectColor = new Color(UIKit.Gold.r, UIKit.Gold.g, UIKit.Gold.b, 0.8f);
                    outline.effectDistance = new Vector2(2, -2);
                }
                var rh = UIKit.HLayout(row, 12, 0, TextAnchor.MiddleLeft);
                rh.padding = new RectOffset(16, 20, 4, 4);
                rh.childForceExpandWidth = false;

                Cell(row.transform, (i + 1).ToString(), 36, TextAnchor.MiddleCenter, UISkin.TextSteel);
                var star = Img(row.transform, "host_icon"); // étoile pleine, une seule couleur
                star.color = UIKit.Gold;
                UIKit.Size(star, Host, Host);
                star.enabled = host;
                var race = RaceCatalog.Get(p.raceId);
                UIKit.Size(Img(row.transform, "emblem_" + race.Id), Emblem, Emblem);
                string name = $"<b>{p.name}</b>" + (me ? $"  <size={UIMetrics.TextMin - 2}><color=#{UIKit.Hex(UIKit.Gold)}>{Loc.T("(vous)")}</color></size>" : "");
                Cell(row.transform, name, -1, TextAnchor.MiddleLeft, host ? UISkin.TextWarm : UISkin.TextSteel, size: 28);
                Cell(row.transform, race.Name, RaceW, TextAnchor.MiddleLeft, Color.Lerp(race.Color, Color.white, 0.35f), size: 26);
                Cell(row.transform, p.elo.ToString(), EloW, TextAnchor.MiddleRight, UISkin.TextSteel, size: 26);
            }
        }

        static Text Cell(Transform row, string text, float width, TextAnchor align, Color? color = null, int size = 20)
        {
            var t = UISkin.Text(row, text, size, color ?? StoneText, size <= 20 ? UISkin.FontBold : UISkin.FontBody, align);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (width < 0) UIKit.Size(t, -1, -1, 1);
            else UIKit.Size(t, -1, width);
            return t;
        }

        static Image Img(Transform parent, string sprite)
        {
            var img = UIKit.NewRect(parent, "Image").gameObject.AddComponent<Image>();
            img.sprite = UISkin.Sprite(sprite);
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        static void SectionTitle(Transform parent, string text)
        {
            UIKit.Size(UISkin.Text(parent, text, 30, StoneText, UISkin.FontTitle, TextAnchor.MiddleCenter), 38);
            UIKit.Size(Img(parent, "divider"), 20);
        }

        static void Select(Button b, Image img, bool selected)
        {
            img.sprite = UISkin.Sprite(selected ? "btn_primary" : "btn_normal");
            var hover = UISkin.Sprite(selected ? "btn_primary_hover" : "btn_hover");
            b.spriteState = new SpriteState { highlightedSprite = hover, pressedSprite = hover, selectedSprite = img.sprite, disabledSprite = UISkin.Sprite("btn_disabled") };
        }

        /// <summary>Champ du code de partie (le clavier de l'iPhone s'ouvre au toucher).</summary>
        static InputField CodeField(Transform parent)
        {
            var rt = UIKit.NewRect(parent, "Code");
            var bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = UISkin.Sprite("btn_normal");
            bg.type = Image.Type.Sliced;
            var field = rt.gameObject.AddComponent<InputField>();
            field.targetGraphic = bg;
            var text = UISkin.Text(rt, "", 32, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Stretch(text.rectTransform, 20, 6, 20, 6);
            text.supportRichText = false;
            var placeholder = UISkin.Text(rt, Loc.T("CODE"), 28, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter);
            UIKit.Stretch(placeholder.rectTransform, 20, 6, 20, 6);
            field.textComponent = text;
            field.placeholder = placeholder;
            field.characterLimit = 8;
            field.contentType = InputField.ContentType.Alphanumeric;
            field.characterValidation = InputField.CharacterValidation.Alphanumeric;
            field.keyboardType = TouchScreenKeyboardType.ASCIICapable;
            return field;
        }
    }
}
