using System;
using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using UnityEngine;

namespace GalacticTactics
{
    /// <summary>
    /// Missions du jour et expérience du pass de saison gagnées en jouant (solo et en ligne, pas le tutoriel) : temps de jeu, nouvelles planètes,
    /// recherches terminées, victoire. Regarde la partie toutes les quelques secondes (GameApp.Update) ; un palier gagné
    /// est annoncé dans les notifications de la partie.
    /// </summary>
    public static class SeasonTracker
    {
        const float CheckSeconds = 5f;
        const int KeptGames = 20;

        static float timer, played;
        static string sampledGame;
        static int sampledBuildings, sampledShips, sampledColonies, sampledTechs;

        /// <summary>Appelé à chaque image pendant une partie. paused : le temps ne compte pas.</summary>
        public static void Update(GameState s, bool paused, List<string> events)
        {
            if (s == null || s.tutorial) return;
            if (!paused) played += Time.unscaledDeltaTime;
            timer -= Time.unscaledDeltaTime;
            if (timer > 0) return;
            timer = CheckSeconds;

            var now = DateTime.UtcNow;
            var me = s.Player;
            if (me == null) return;
            var profile = Profile.Data;
            bool missionDone = false;

            // Missions du jour : ce qui monte d'un relevé à l'autre (bâtiments, vaisseaux, planètes, recherches).
            int colonies = s.stars.Count(st => st.ownerId == me.id);
            int techs = me.techs.Count;
            int buildings = s.stars.Where(st => st.ownerId == me.id).Sum(st => st.buildings.Count);
            int ships = s.fleets.Where(f => f.ownerId == me.id).Sum(f => f.Count);
            if (sampledGame == s.gameId)
            {
                missionDone |= profile.Progress(MissionKind.Buildings, buildings - sampledBuildings, now);
                missionDone |= profile.Progress(MissionKind.Ships, ships - sampledShips, now);
                missionDone |= profile.Progress(MissionKind.Colonies, colonies - sampledColonies, now);
                missionDone |= profile.Progress(MissionKind.Research, techs - sampledTechs, now);
            }
            sampledGame = s.gameId;
            sampledBuildings = buildings;
            sampledShips = ships;
            sampledColonies = colonies;
            sampledTechs = techs;

            var p = profile.Season(now);

            int xp = 0;
            int minutes = (int)(played / 60f);
            if (minutes > 0)
            {
                played -= minutes * 60f;
                xp += minutes * Seasons.XpPerMinute;
                missionDone |= profile.Progress(MissionKind.PlayMinutes, minutes, now);
            }

            var game = p != null ? Game(p, s) : null;
            if (p == null) { }
            else if (game == null)
            {
                // Première fois qu'on voit cette partie : ce qu'elle a déjà ne rapporte rien.
                p.games.Add(new SeasonGame { id = s.gameId, colonies = colonies, techs = techs });
                if (p.games.Count > KeptGames) p.games.RemoveAt(0);
            }
            else
            {
                if (colonies > game.colonies)
                {
                    xp += (colonies - game.colonies) * Seasons.XpColony;
                    game.colonies = colonies;
                }
                if (techs > game.techs)
                {
                    xp += (techs - game.techs) * Seasons.XpResearch;
                    game.techs = techs;
                }
                bool rivalsLeft = s.empires.Any(e => e.id != me.id && s.stars.Exists(st => st.ownerId == e.id));
                if (!s.multiplayer && !game.won && !rivalsLeft && colonies > 0)
                {
                    game.won = true;
                    xp += Seasons.XpSoloVictory;
                }
            }
            if (missionDone) events?.Add(Loc.T("Mission du jour accomplie ! Récompense à récupérer dans la boutique."));
            if (xp > 0) Give(xp, events);
            else if (missionDone || minutes > 0) Profile.Save();
        }

        /// <summary>Fin d'une partie en ligne (message du serveur).</summary>
        public static void OnlineEnded(GameState s, GameResult r, List<string> events)
        {
            if (r == null) return;
            var p = Profile.Data.Season(DateTime.UtcNow);
            if (p == null) return;
            var game = s != null ? Game(p, s) : null;
            if (game != null && game.won) return; // déjà compté
            if (game != null) game.won = true;
            Give(Seasons.XpOnlineGame + (r.placement == 1 ? Seasons.XpOnlineVictory : 0), events);
        }

        static SeasonGame Game(SeasonProgress p, GameState s) =>
            string.IsNullOrEmpty(s.gameId) ? null : p.games.Find(g => g.id == s.gameId);

        static void Give(int xp, List<string> events)
        {
            if (xp <= 0) return;
            int levels = Profile.Data.AddSeasonXp(xp, DateTime.UtcNow);
            Profile.Save();
            if (levels > 0 && events != null)
                events.Add(Loc.F("Pass de saison : palier {0} atteint ! Récompense à récupérer dans la boutique.",
                    Seasons.Level(Profile.Data.season.xp)));
        }
    }
}
