using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>Partie du tutoriel : chaque étape du guide doit pouvoir être remplie, quelle que soit la race choisie.</summary>
    public class TutorialTests
    {
        static GameState New(string race = "solarien")
        {
            var s = GalaxyGenerator.Create(new GameSetup { playerRaceId = race, tutorial = true, seed = 7 });
            Research.SyncBonuses(s);
            return s;
        }

        [Test]
        public void Galaxie_CiblesAPorteeEtBesoinsAConstruire([Values("solarien", "kraal", "ithari")] string race)
        {
            var s = New(race);
            var capital = TutorialGalaxy.Capital(s);
            float radar = GameConfig.Radar(s, capital);

            Assert.AreEqual(4, s.stars.Count);
            Assert.AreEqual(race, s.Player.raceId);
            foreach (var free in new[] { TutorialGalaxy.RichPlanet(s), TutorialGalaxy.IndustrialPlanet(s) })
            {
                Assert.IsFalse(free.IsOwned);
                Assert.LessOrEqual((free.Position - capital.Position).magnitude, radar, $"{free.name} visible au départ");
            }

            var target = TutorialGalaxy.RivalPlanet(s);
            Assert.AreNotEqual(race, TutorialGalaxy.Rival(s).raceId);
            Assert.IsFalse(GameRules.HasDefenses(target), "conquise avec un seul blindé");
            Assert.Greater((target.Position - capital.Position).magnitude, radar, "à explorer");
            CollectionAssert.Contains(s.knownStars, target.id, "visible dès le départ");

            var missing = Population.Needs(capital).Where(n => !n.Met).Select(n => n.Fix);
            CollectionAssert.AreEquivalent(new[] { BuildingType.Hopital, BuildingType.CasernePompiers }, missing);
        }

        [Test]
        public void Rival_NeJouePasEtNeProposeRien()
        {
            var s = New();
            var rival = TutorialGalaxy.Rival(s);
            int fleets = s.fleets.Count;
            TestGame.Run(s, 600, step: 2f);
            Assert.AreEqual(fleets, s.fleets.Count);
            Assert.IsNull(rival.researching);
            Assert.AreEqual(Treaty.Aucun, rival.offer);
            Assert.AreEqual(Relation.Guerre, rival.relation);
        }

        [Test]
        public void Scenario_BesoinsColonieEtConquete()
        {
            var s = New();
            var capital = TutorialGalaxy.Capital(s);
            var player = s.Player;

            Assert.IsTrue(GameRules.Build(s, capital, BuildingType.CasernePompiers));
            Assert.IsTrue(GameRules.Build(s, capital, BuildingType.RechercheBatiments));
            TestGame.Run(s, GameConfig.BuildingSeconds + 1);
            var medicine = Research.Get("medecine");
            Assert.IsTrue(Research.Start(s, player, medicine));
            TestGame.Run(s, medicine.Seconds + 1);
            Assert.IsTrue(Research.Knows(player, "medecine"));
            Assert.IsTrue(GameRules.Build(s, capital, BuildingType.Hopital));
            TestGame.Run(s, GameConfig.BuildingSeconds + 1);
            Assert.IsEmpty(Population.Needs(capital).Where(n => !n.Met).Select(n => n.Name), "tous les besoins couverts");
            Assert.Greater(player.money, 0);

            var fleet = s.fleets.Single(f => f.ownerId == player.id);
            var colony = TutorialGalaxy.RichPlanet(s);
            GameRules.SendColonist(s, fleet, colony);
            TestGame.Run(s, 1200, step: 1f);
            Assert.AreEqual(player.id, colony.ownerId);
            Assert.IsTrue(colony.Has(BuildingType.CentreColonie), "colonie fondée");

            Assert.AreEqual(1, GameRules.Embark(s, fleet));
            var target = TutorialGalaxy.RivalPlanet(s);
            GameRules.OrderMove(fleet, target);
            TestGame.Run(s, 600, step: 1f);
            var assault = GameRules.FindAssault(s);
            Assert.IsNotNull(assault, "la flotte débarque à l'arrivée");
            Assert.AreSame(target, assault.Value.star);
        }
    }
}
