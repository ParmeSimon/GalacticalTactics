using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Galaxie : sur une grande carte, toutes les races en jeu (le joueur contre les six autres) ; les plus petites
    /// cartes gardent moins de rivaux. Départs équitables et bien séparés.
    /// </summary>
    public class GalaxyTests
    {
        static readonly int[] Seeds = { 1, 42, 2026, 777 };

        [Test]
        public void ToutesLesRacesSontEnJeu([ValueSource(nameof(Seeds))] int seed)
        {
            var s = TestGame.New(seed: seed);
            Assert.AreEqual(RaceCatalog.All.Count, s.empires.Count);
            CollectionAssert.AreEquivalent(RaceCatalog.All.Select(r => r.Id), s.empires.Select(e => e.raceId));
            Assert.AreEqual(1, s.empires.Count(e => e.isPlayer));
        }

        [TestCase("solarien")]
        [TestCase("kraal")]
        [TestCase("ithari")]
        public void LeJoueurJoueSaRace(string race)
        {
            var s = GalaxyGenerator.Create(new GameSetup { playerRaceId = race, seed = 5 });
            Assert.AreEqual(race, s.Player.raceId);
            Assert.AreEqual(RaceCatalog.All.Count - 1, s.empires.Count(e => !e.isPlayer));
        }

        [Test]
        public void TailleDeCarte_DimensionsPlanetesEtRivaux([Values] MapSize size)
        {
            var def = MapSizeCatalog.Get(size);
            var s = GalaxyGenerator.Create(new GameSetup { playerRaceId = "kraal", mapSize = size, seed = 42 });
            Assert.AreEqual(size, s.mapSize);
            Assert.AreEqual(def.Dimensions.x, s.width);
            Assert.AreEqual(def.Dimensions.y, s.height);
            Assert.AreEqual(def.Stars, s.stars.Count);
            Assert.AreEqual(def.Empires, s.empires.Count);
            Assert.AreEqual("kraal", s.Player.raceId);
            Assert.AreEqual(s.empires.Count, s.empires.Select(e => e.raceId).Distinct().Count(), "une race par empire");
            Assert.AreEqual(s.empires.Count, s.empires.Select(e => e.capitalStarId).Distinct().Count(), "une capitale par empire");
        }

        [Test]
        public void CapitalesBienSepareesEtAucuneAuCentre([ValueSource(nameof(Seeds))] int seed)
        {
            var s = TestGame.New(seed: seed);
            var capitals = s.empires.Select(e => s.Star(e.capitalStarId)).ToList();
            Assert.AreEqual(capitals.Count, capitals.Distinct().Count(), "une capitale par race");
            float minGap = s.height * 0.25f;
            foreach (var a in capitals)
                foreach (var b in capitals.Where(b => b != a))
                    Assert.Greater((a.Position - b.Position).magnitude, minGap, $"{a.name} trop près de {b.name}");
            var middle = new UnityEngine.Vector2(s.width / 2, s.height / 2);
            foreach (var c in capitals)
                Assert.Greater((c.Position - middle).magnitude, s.height * 0.25f, $"{c.name} commence au centre");
        }

        [Test]
        public void AssezDePlanetesLibresPourSEtendre([ValueSource(nameof(Seeds))] int seed)
        {
            var s = TestGame.New(seed: seed);
            int free = s.stars.Count(st => !st.IsOwned);
            Assert.GreaterOrEqual(free, s.empires.Count * 10, "au moins une dizaine de planètes libres par race");
        }
    }
}
