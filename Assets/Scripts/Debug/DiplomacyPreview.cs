using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.UI;
using UnityEngine;

namespace GalacticTactics.DebugTools
{
    /// <summary>
    /// Aperçu de l'écran de diplomatie avec tous les peuples étrangers, chacun dans une situation différente
    /// (menu « Galactical Tactics/Debug/Voir la diplomatie »). La galaxie est fabriquée pour l'occasion et jetée à la
    /// fermeture : ni la partie en cours ni les sauvegardes ne sont touchées. Les boutons de l'écran fonctionnent.
    /// </summary>
    public static class DiplomacyPreview
    {
        static GameObject canvas;

        public static DiplomacyScreen Open()
        {
            Close();
            var root = UIKit.CreateCanvas();
            canvas = root.GetComponentInParent<Canvas>().gameObject;
            canvas.name = "DiplomacyPreview";
            canvas.GetComponent<Canvas>().sortingOrder = 30000; // par-dessus l'écran en cours
            return DiplomacyScreen.Create(root, DemoState(), Close);
        }

        static void Close()
        {
            if (canvas != null) Object.Destroy(canvas);
            canvas = null;
        }

        /// <summary>Une situation par peuple : guerre, propositions, paix, alliance, vaincu.</summary>
        public static GameState DemoState()
        {
            var s = GalaxyGenerator.Create(new GameSetup { playerRaceId = "solarien", seed = 1234 });
            s.Player.money = 1000000;
            s.knownStars = s.stars.Select(st => st.id).ToList();

            Set(s, "kraal", Relation.Guerre, -60);
            Set(s, "orrhun", Relation.Guerre, 40, offer: Treaty.Paix);
            Set(s, "ithari", Relation.Paix, 5);
            Set(s, "synthari", Relation.Paix, 72, trade: true, offer: Treaty.Alliance);
            Set(s, "nysseen", Relation.Alliance, 85, trade: true);
            Set(s, "vex", Relation.Guerre, -20);
            var defeated = s.empires.First(e => e.raceId == "vex");
            foreach (var st in s.stars.Where(st => st.ownerId == defeated.id)) st.ownerId = -1;

            // Des flottes de tailles différentes, pour voir les trois comparaisons de puissance.
            AddFleet(s, "solarien", 4);
            AddFleet(s, "kraal", 12);
            AddFleet(s, "orrhun", 4);
            AddFleet(s, "synthari", 8);
            return s;
        }

        static void Set(GameState s, string race, Relation relation, float opinion, bool trade = false, Treaty offer = Treaty.Aucun)
        {
            var e = s.empires.First(x => x.raceId == race);
            e.met = true;
            e.relation = relation;
            e.opinion = opinion;
            e.trade = trade;
            e.offer = offer;
            e.offerUntil = s.gameTime + 600;
        }

        static void AddFleet(GameState s, string race, int destroyers)
        {
            var e = s.empires.First(x => x.raceId == race);
            s.fleets.Add(new FleetData
            {
                id = s.nextFleetId++, ownerId = e.id, type = UnitType.Destroyer,
                ships = Enumerable.Repeat(UnitType.Destroyer, destroyers).ToList(),
                Position = s.Star(e.capitalStarId).Position, starId = e.capitalStarId,
            });
        }
    }
}
