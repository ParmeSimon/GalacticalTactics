using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Colonisation verrouillée :
    /// - un vaisseau colon peut voyager dans une flotte de guerre, qui ne colonise jamais ;
    /// - COLONISER détache le colon de sa flotte et l'envoie seul ; s'il est déjà en orbite, la colonie est fondée tout de suite ;
    /// - le centre de colonie se construit en un temps fixe, gratuitement, sans annulation possible ;
    ///   rien d'autre ne se construit pendant ce temps et les colons s'installent à la fin.
    /// </summary>
    public class ColonyTests
    {
        GameState s;
        EmpireData player;

        [SetUp]
        public void SetUp()
        {
            s = TestGame.New(Difficulty.Moyen, seed: 777);
            TestGame.Solo(s);
            player = s.Player;
        }

        FleetData WarFleetWithColonist() =>
            s.fleets.Single(f => f.ownerId == player.id && f.Ships.Contains(UnitType.VaisseauColon));

        static void Arrive(GameState s, FleetData f)
        {
            var events = new System.Collections.Generic.List<string>();
            for (int i = 0; i < 20000 && f.IsMoving && s.fleets.Contains(f); i++) GameRules.Tick(s, 0.5f, events);
        }

        /// <summary>Fonde une colonie du joueur sur la planète libre la plus proche et renvoie cette planète.</summary>
        StarData Found()
        {
            var war = WarFleetWithColonist();
            var target = TestGame.NearestFreeStar(s, war.Position);
            var colon = GameRules.SendColonist(s, war, target);
            Arrive(s, colon);
            Assert.AreEqual(player.id, target.ownerId, "colonie fondée");
            return target;
        }

        [Test]
        public void Depart_LeColonDuJoueurVoyageDansSaFlotteDeGuerre()
        {
            var war = WarFleetWithColonist();
            Assert.Greater(war.Count, 1);
            Assert.IsFalse(GameRules.IsLoneColonist(war));
            Assert.AreNotEqual(UnitType.VaisseauColon, GameRules.Lead(war), "un colon ne mène jamais une flotte de guerre");
        }

        [Test]
        public void FlotteDeGuerre_NeColonisePas()
        {
            var war = WarFleetWithColonist();
            var target = TestGame.NearestFreeStar(s, war.Position);
            GameRules.OrderMove(war, target);
            Arrive(s, war);
            Assert.AreNotEqual(player.id, target.ownerId);
            Assert.IsTrue(s.fleets.Contains(war), "la flotte existe toujours");
            Assert.IsTrue(war.Ships.Contains(UnitType.VaisseauColon), "le colon est toujours à bord");
        }

        [Test]
        public void Coloniser_DetacheLeColonEtLaFlotteResteIntacte()
        {
            var war = WarFleetWithColonist();
            int before = war.Count;
            var target = TestGame.NearestFreeStar(s, war.Position);
            var colon = GameRules.SendColonist(s, war, target);
            Assert.AreNotSame(war, colon);
            Assert.IsTrue(GameRules.IsLoneColonist(colon));
            Assert.AreEqual(target.id, colon.targetStarId);
            Assert.AreEqual(before - 1, war.Count);
            Assert.IsFalse(war.Ships.Contains(UnitType.VaisseauColon));
        }

        [Test]
        public void Coloniser_EnOrbite_FondeLaColonieTouteDeSuite()
        {
            var war = WarFleetWithColonist();
            var target = TestGame.NearestFreeStar(s, war.Position);
            GameRules.OrderMove(war, target);
            Arrive(s, war);
            GameRules.SendColonist(s, war, target);
            Assert.AreEqual(player.id, target.ownerId);
        }

        [Test]
        public void CentreDeColonie_EnChantierALaFondation()
        {
            var planet = Found();
            Assert.AreEqual(0, planet.buildings.Count, "aucun bâtiment avant la fin du centre");
            var site = planet.queue.Single();
            Assert.IsTrue(GameRules.IsColonyCentre(site));
            Assert.AreEqual(GameConfig.ColonyCentreSeconds, site.total, 0.01f);
        }

        [Test]
        public void CentreDeColonie_TempsFixeEtColonsALaFin()
        {
            var planet = Found();
            TestGame.Run(s, GameConfig.ColonyCentreSeconds - 2f, 1f);
            Assert.IsFalse(planet.Has(BuildingType.CentreColonie), "pas fini avant l'heure");
            TestGame.Run(s, 3f, 1f);
            Assert.IsTrue(planet.Has(BuildingType.CentreColonie), "fini à l'heure");
            Assert.AreEqual(Population.Colonists, planet.population, Population.Colonists * 0.05, "colons installés");
        }

        [Test]
        public void CentreDeColonie_GratuitEtAvanceMemeSansArgent()
        {
            var planet = Found();
            player.money = 0;
            var site = planet.queue.Single();
            TestGame.Run(s, 10f, 1f);
            Assert.AreEqual(10f, site.progress, 0.01f);
        }

        [Test]
        public void CentreDeColonie_BloqueLesAutresConstructions()
        {
            var planet = Found();
            player.money = 10_000_000;
            Assert.IsFalse(GameRules.CanBuild(s, planet, BuildingType.Maisons, out var reason));
            StringAssert.Contains("Centre de colonie", reason);
        }

        [Test]
        public void CentreDeColonie_NeSAnnulePas()
        {
            var planet = Found();
            var site = planet.queue.Single();
            Assert.IsFalse(GameRules.CancelProduction(s, planet, site));
            Assert.AreEqual(1, planet.queue.Count);
        }

        [Test]
        public void PlanetesDeDepart_OntDejaLeurCentre()
        {
            foreach (var st in GameRules.Colonies(s, player.id))
            {
                Assert.IsTrue(st.Has(BuildingType.CentreColonie), st.name);
                Assert.IsFalse(st.queue.Exists(GameRules.IsColonyCentre), st.name);
            }
        }
    }
}
