using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Outils communs aux tests : créer une partie, faire avancer le temps, préparer une planète.
    /// Les tests lisent les réglages (prix, durées, débits) dans GameConfig au lieu de recopier des nombres :
    /// on peut rééquilibrer le jeu sans casser les tests, mais pas changer les règles.
    /// </summary>
    public static class TestGame
    {
        /// <summary>
        /// Partie solo de test. Les rivaux y sont en guerre avec le joueur (une nouvelle partie les fait neutres) :
        /// les tests de combat n'ont pas à déclarer la guerre d'abord. Voir DiplomacyTests pour la neutralité.
        /// </summary>
        public static GameState New(Difficulty d = Difficulty.Moyen, int seed = 12345, bool war = true)
        {
            var s = GalaxyGenerator.Create(new GameSetup { difficulty = d, seed = seed });
            Research.SyncBonuses(s);
            if (war)
                foreach (var e in s.empires)
                    if (!e.isPlayer) e.relation = Relation.Guerre;
            return s;
        }

        /// <summary>Fait avancer la partie de « seconds » secondes, par pas de « step » secondes.</summary>
        public static List<string> Run(GameState s, float seconds, float step = 0.5f)
        {
            var events = new List<string>();
            for (float t = 0; t < seconds - 1e-4f; t += step)
                GameRules.Tick(s, System.Math.Min(step, seconds - t), events);
            return events;
        }

        public static StarData Capital(GameState s) => s.Star(s.Player.capitalStarId);

        /// <summary>Capitale du joueur, vidée de ses commandes, avec un chantier spatial et une usine de blindés.</summary>
        public static StarData Factory(GameState s, int shipyards = 1, int tankFactories = 1)
        {
            var st = Capital(s);
            st.queue.Clear();
            st.buildings.RemoveAll(b => b == BuildingType.ChantierSpatial || b == BuildingType.UsineBlindes);
            for (int i = 0; i < shipyards; i++) st.buildings.Add(BuildingType.ChantierSpatial);
            for (int i = 0; i < tankFactories; i++) st.buildings.Add(BuildingType.UsineBlindes);
            return st;
        }

        /// <summary>Donne des technologies au joueur (et met à jour leurs bonus).</summary>
        public static void Learn(GameState s, params string[] ids)
        {
            foreach (var id in ids)
            {
                // avec ses prérequis, pour que le joueur soit dans un état possible
                foreach (var req in Research.Get(id).Requires) Learn(s, req);
                if (!s.Player.techs.Contains(id)) s.Player.techs.Add(id);
            }
            Research.SyncBonuses(s);
        }

        /// <summary>Retire les rivaux de la partie : leurs décisions ne doivent pas perturber un test précis.</summary>
        public static void Solo(GameState s)
        {
            foreach (var e in s.empires.Where(e => !e.isPlayer)) e.aiTimer = float.MaxValue;
        }

        public static StarData NearestFreeStar(GameState s, UnityEngine.Vector2 from) =>
            s.stars.Where(st => !st.IsOwned).OrderBy(st => (st.Position - from).sqrMagnitude).First();
    }
}
