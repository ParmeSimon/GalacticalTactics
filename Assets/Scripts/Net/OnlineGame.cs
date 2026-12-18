using System;
using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using UnityEngine;

namespace GalacticTactics.Net
{
    /// <summary>
    /// Une partie en ligne, en temps réel, tenue par le serveur :
    /// - le serveur fait tourner la galaxie entière (IA, combats, diplomatie), à vitesse fixe (GameConfig.OnlineSpeed),
    ///   et envoie son état chaque seconde ;
    /// - le jeu fait avancer sa copie entre deux états (Replica) et envoie ses ordres au serveur (Orders.Sink) ;
    /// - un commandant qui se déconnecte laisse son empire à l'IA jusqu'à son retour ; la partie est sauvegardée par le serveur
    ///   et se reprend depuis « Mes parties » ;
    /// - les événements qui viennent des autres (propositions, déclarations de guerre, combats) sont retrouvés en comparant
    ///   deux états successifs.
    /// </summary>
    public class OnlineGame : MonoBehaviour
    {
        public static OnlineGame Active { get; private set; }

        ServerConnection net;
        GameApp app;
        GameState state;
        int empireId = -1;
        string gameId;
        int lastCombat;
        readonly List<string> scratch = new();

        public GameState State => state;
        public string GameId => gameId;

        /// <summary>Avant de créer, rejoindre ou reprendre une partie : attend son départ.</summary>
        public static OnlineGame Begin(ServerConnection net, GameApp app)
        {
            if (Active == null) Active = net.gameObject.AddComponent<OnlineGame>();
            Active.net = net;
            Active.app = app;
            Active.state = null;
            Active.empireId = -1;
            return Active;
        }

        /// <summary>Quitte la partie en ligne (ou son salon) : l'IA reprend l'empire, la connexion reste ouverte.</summary>
        public static void End()
        {
            if (Active == null) return;
            var game = Active;
            Active = null;
            Orders.Sink = null;
            if (game.net != null) game.net.Leave();
            Destroy(game);
        }

        void OnEnable()
        {
            if (net == null) net = GetComponent<ServerConnection>();
            net.Message += OnMessage;
            net.Snapshot += OnSnapshot;
            net.Lost += OnLost;
        }

        void OnDisable()
        {
            if (net == null) return;
            net.Message -= OnMessage;
            net.Snapshot -= OnSnapshot;
            net.Lost -= OnLost;
        }

        // ---------------- Messages ----------------

        void OnMessage(NetMessage m)
        {
            switch (m.t)
            {
                case Protocol.Start:
                    // La partie commence (ou on la retrouve) : l'état complet suit tout de suite.
                    empireId = m.empireId;
                    gameId = m.gameId;
                    state = null;
                    break;
                case Protocol.Presence:
                {
                    if (state == null || m.empireId == state.playerEmpireId) break;
                    var e = state.Empire(m.empireId);
                    if (e != null) Notify(m.online
                        ? Loc.F("{0} est de retour aux commandes des {1}.", m.name, Loc.T(e.name))
                        : Loc.F("{0} s'est déconnecté : l'IA dirige les {1} en attendant son retour.", m.name, Loc.T(e.name)));
                    break;
                }
                case Protocol.Info:
                case Protocol.Error:
                    if (state != null && !string.IsNullOrEmpty(m.text)) Notify(Loc.T(m.text));
                    break;
                case Protocol.Ended:
                    if (state != null) Notify(Result(m.result));
                    var seasonEvents = new List<string>();
                    SeasonTracker.OnlineEnded(state, m.result, seasonEvents);
                    foreach (var line in seasonEvents) Notify(line);
                    break;
            }
        }

        public static string Result(GameResult r)
        {
            if (r == null) return Loc.T("La partie est terminée.");
            string place = r.placement == 1 ? Loc.T("Victoire ! Vous êtes le dernier commandant debout.")
                : Loc.F("Partie terminée : vous finissez {0}e sur {1}. Victoire de {2}.", r.placement, r.players, r.winner ?? "?");
            if (!r.ranked) return place;
            return place + " " + Loc.F("Classement : {0} → {1} ({2:+0;-0;0}).", r.eloBefore, r.eloAfter, r.eloAfter - r.eloBefore);
        }

        void OnSnapshot(string json)
        {
            if (empireId < 0) return;
            GameState incoming;
            try { incoming = JsonUtility.FromJson<GameState>(json); }
            catch (Exception ex) { Debug.LogWarning($"État de la partie illisible : {ex.Message}"); return; }
            if (incoming == null) return;

            if (state == null)
            {
                // Premier état : la partie s'ouvre.
                Replica.Adopt(incoming, empireId);
                state = incoming;
                lastCombat = incoming.nextCombatId - 1; // les combats d'avant notre arrivée sont passés
                Orders.Sink = cmd => net.Send(new NetMessage { t = Protocol.Command, cmd = cmd });
                app.JoinOnlineGame(incoming);
                return;
            }
            if (app.State != state) return;

            var before = state.empires.Select(Snap).ToList();
            Replica.Merge(state, incoming);
            Research.SyncBonuses(state);
            // L'état a déjà un demi aller-retour de retard : on le rattrape tout de suite.
            float lag = Mathf.Min(net.RoundTrip * 0.5f, 0.5f) * GameConfig.OnlineSpeed * GameApp.TimeScale;
            for (; lag > 0f; lag -= 0.25f) GameRules.Tick(state, Mathf.Min(lag, 0.25f), scratch);
            scratch.Clear();
            DiplomacyNews(before);
        }

        /// <summary>Ce qu'un empire montre de sa relation avec nous, pour repérer ce qui a changé d'un état à l'autre.</summary>
        static (bool met, Relation relation, bool trade, Treaty offer) Snap(EmpireData e) => (e.met, e.relation, e.trade, e.offer);

        void DiplomacyNews(List<(bool met, Relation relation, bool trade, Treaty offer)> before)
        {
            for (int i = 0; i < state.empires.Count && i < before.Count; i++)
            {
                var e = state.empires[i];
                if (e.id == state.playerEmpireId) continue;
                var was = before[i];
                string who = e.Display;
                if (e.met && !was.met) Notify(Loc.F("Premier contact avec les {0} : la diplomatie est ouverte.", who));
                if (e.offer != Treaty.Aucun && e.offer != was.offer) Notify(Diplomacy.OfferText(e, e.offer));
                if (e.relation == was.relation && e.trade == was.trade) continue;
                if (e.relation == Relation.Guerre && was.relation != Relation.Guerre)
                    Notify(was.relation == Relation.Neutre ? Loc.F("Les {0} vous déclarent la guerre !", who) : Loc.F("Les {0} rompent la paix et vous déclarent la guerre !", who));
                else if (e.relation == Relation.Alliance && was.relation != Relation.Alliance) Notify(Loc.F("Alliance conclue avec les {0}.", who));
                else if (e.relation == Relation.Paix && (was.relation == Relation.Guerre || was.relation == Relation.Neutre)) Notify(Loc.F("Paix signée avec les {0}.", who));
                if (e.trade && !was.trade) Notify(Loc.F("Accord commercial signé avec les {0}.", who));
            }
        }

        void OnLost(string reason)
        {
            bool playing = state != null && app.State == state;
            if (Active == this) Active = null;
            Orders.Sink = null;
            Destroy(this);
            if (playing) app.OnlineGameLost(reason + "\n" + Loc.T("La partie continue sans vous : reprenez-la depuis « Mes parties »."));
        }

        // ---------------- Partie ----------------

        void Update()
        {
            if (state == null || app.State != state || app.Loading) return;
            // Combats réglés automatiquement : ceux de notre empire.
            scratch.Clear();
            lastCombat = CombatLog.Collect(state, state.playerEmpireId, lastCombat, scratch);
            foreach (var line in scratch) Notify(line);
            scratch.Clear();
        }

        void Notify(string line)
        {
            if (app.Hud != null) app.Hud.ShowEvents(new List<string> { line });
        }
    }
}
