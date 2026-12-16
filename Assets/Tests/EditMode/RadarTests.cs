using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;
using UnityEngine;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Radar des vaisseaux verrouillé : pleine portée près des radars des planètes de l'empire,
    /// puis de plus en plus courte à mesure qu'on s'en éloigne, jusqu'à un minimum.
    /// </summary>
    public class RadarTests
    {
        GameState s;
        EmpireData player;
        StarData capital;
        float planetRange;

        [SetUp]
        public void SetUp()
        {
            s = TestGame.New();
            TestGame.Solo(s);
            player = s.Player;
            capital = TestGame.Capital(s);
            planetRange = GameConfig.Radar(s, capital);
        }

        /// <summary>Point à « gap » unités au-delà du bord du radar de la capitale, en direction du centre de la carte
        /// (en Moyen, la capitale est la seule planète du joueur).</summary>
        Vector2 Beyond(float gap)
        {
            var away = (capital.Position - new Vector2(s.width / 2, s.height / 2)).normalized * -1f; // vers le centre de la carte
            if (away.sqrMagnitude < 0.01f) away = Vector2.right;
            return capital.Position + away * (planetRange + gap);
        }

        static float Range(GameState s, int owner, Vector2 p) => GameConfig.ShipRadar(s, owner, p);

        [Test]
        public void PleinePorteeDansLaZoneDesPlanetes()
        {
            Assert.AreEqual(GameConfig.RadarShip, Range(s, player.id, capital.Position), 1e-4f);
            Assert.AreEqual(GameConfig.RadarShip, Range(s, player.id, Beyond(-1f)), 1e-4f, "juste à l'intérieur du bord");
        }

        [Test]
        public void DiminueEnSEloignant()
        {
            float previous = float.MaxValue;
            for (float gap = 0f; gap <= GameConfig.RadarShipFalloff; gap += 5f)
            {
                float r = Range(s, player.id, Beyond(gap));
                Assert.LessOrEqual(r, previous + 1e-4f, $"à {gap} unités du bord");
                previous = r;
            }
            Assert.Less(Range(s, player.id, Beyond(GameConfig.RadarShipFalloff / 2)), GameConfig.RadarShip, "à mi-chemin, déjà réduit");
        }

        [Test]
        public void MinimumTresLoinDeChezSoi()
        {
            // Le joueur ne garde que sa capitale : rien d'autre ne peut servir de relais.
            foreach (var st in s.stars.Where(st => st.ownerId == player.id && st != capital)) st.ownerId = -1;
            Assert.AreEqual(GameConfig.RadarShipMin, Range(s, player.id, Beyond(GameConfig.RadarShipFalloff)), 1e-3f);
            Assert.AreEqual(GameConfig.RadarShipMin, Range(s, player.id, Beyond(GameConfig.RadarShipFalloff * 3)), 1e-3f, "jamais en dessous du minimum");
        }

        [Test]
        public void TresLoin_PlusAucunRadar()
        {
            Assert.AreEqual(0f, GameConfig.RadarShipMin, "au bout de la distance, le radar est éteint");
            foreach (var st in s.stars.Where(st => st.ownerId == player.id && st != capital)) st.ownerId = -1;
            var fleet = s.fleets.First(f => f.ownerId == player.id);
            var enemy = s.fleets.First(f => f.ownerId != player.id);
            fleet.Position = Beyond(GameConfig.RadarShipFalloff + 5f);
            enemy.Position = fleet.Position; // pile au même endroit
            var vis = new Visibility(s);
            Assert.IsFalse(vis.IsFleetVisible(enemy), "même un ennemi au même endroit n'est pas vu");
            Assert.IsFalse(vis.Sources.Any(src => src.pos == fleet.Position), "aucun cercle de radar");
        }

        [Test]
        public void LesRelaisSontLesPlanetesDeLEmpire()
        {
            // Une nouvelle colonie loin de la capitale rend la pleine portée autour d'elle.
            var far = s.stars.Where(st => !st.IsOwned).OrderByDescending(st => (st.Position - capital.Position).sqrMagnitude).First();
            float before = Range(s, player.id, far.Position);
            far.ownerId = player.id;
            Assert.Less(before, GameConfig.RadarShip);
            Assert.AreEqual(GameConfig.RadarShip, Range(s, player.id, far.Position), 1e-4f);
        }

        [Test]
        public void PasDeRadarAvantLaFinDuCentreDeColonie()
        {
            var far = s.stars.Where(st => !st.IsOwned).OrderByDescending(st => (st.Position - capital.Position).sqrMagnitude).First();
            far.ownerId = player.id;
            far.buildings.Clear();
            Assert.AreEqual(0f, GameConfig.Radar(s, far), "centre de colonie en construction : radar éteint");
            far.buildings.Add(BuildingType.CentreColonie);
            Assert.Greater(GameConfig.Radar(s, far), 0f, "centre terminé : le radar s'allume");
        }

        [Test]
        public void NomDeFlotte_ContenuVCB()
        {
            var f = new FleetData { type = UnitType.Destroyer, ships = new() { UnitType.Destroyer, UnitType.Corvette, UnitType.Chasseur, UnitType.Chasseur, UnitType.Chasseur } };
            Assert.AreEqual("Flotte (2V 3C)", GameRules.FleetName(f));
        }

        [Test]
        public void UnMeilleurRadarDePlaneteEtendLaPleinePortee()
        {
            var p = Beyond(5f);
            float before = Range(s, player.id, p);
            player.radarLevel = GameConfig.Radars.Length - 1;
            Assert.Greater(Range(s, player.id, p), before);
        }

        [Test]
        public void LeBrouillardSuitLaPorteeReduite()
        {
            // Un ennemi à 3 unités d'un vaisseau : vu près de chez soi, invisible loin de chez soi.
            var fleet = s.fleets.First(f => f.ownerId == player.id);
            var enemy = s.fleets.First(f => f.ownerId != player.id);
            foreach (var other in s.fleets.Where(f => f.ownerId != player.id && f != enemy)) other.Position = new Vector2(-999, -999);

            fleet.Position = Beyond(1f);
            enemy.Position = fleet.Position + Vector2.up * 3f;
            Assert.IsTrue(new Visibility(s).IsFleetVisible(enemy), "près de chez soi : radar à pleine portée");

            fleet.Position = Beyond(GameConfig.RadarShipFalloff);
            enemy.Position = fleet.Position + Vector2.up * 3f;
            Assert.IsFalse(new Visibility(s).IsFleetVisible(enemy), "loin de chez soi : radar trop court");
        }
    }
}
