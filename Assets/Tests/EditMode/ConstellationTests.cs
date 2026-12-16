using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Constellations verrouillées : les planètes voisines forment des amas nommés (« Sol 1 », « Sol 2 »…),
    /// jamais éparpillés sur la carte ; chaque race commence dans sa constellation d'origine, capitale = numéro 1.
    /// </summary>
    public class ConstellationTests
    {
        static readonly int[] Seeds = { 31, 2026, 90210 };

        static GameState New(string race = "solarien", int seed = 31) =>
            GalaxyGenerator.Create(new GameSetup { playerRaceId = race, seed = seed });

        [Test]
        public void LesSolariensCommencentDansSol([ValueSource(nameof(Seeds))] int seed)
        {
            var capital = TestGame.Capital(New(seed: seed));
            Assert.AreEqual("Sol", capital.constellation);
            Assert.AreEqual("Sol 1", capital.name);
        }

        [TestCase("kraal", "Korvan")]
        [TestCase("ithari", "Thalys")]
        public void ChaqueRaceCommenceChezElle(string race, string home)
        {
            Assert.AreEqual($"{home} 1", TestGame.Capital(New(race)).name);
        }

        [Test]
        public void LesRivauxAussiCommencentChezEux()
        {
            var s = New();
            foreach (var e in s.empires)
                if (Constellations.Homes.TryGetValue(e.raceId, out var home))
                    Assert.AreEqual($"{home} 1", s.Star(e.capitalStarId).name, e.name);
        }

        [Test]
        public void ToutesLesPlanetesOntUneConstellationEtUnNomUnique([ValueSource(nameof(Seeds))] int seed)
        {
            var s = New(seed: seed);
            Assert.IsTrue(s.stars.All(st => !string.IsNullOrEmpty(st.constellation)));
            Assert.AreEqual(s.stars.Count, s.stars.Select(st => st.name).Distinct().Count(), "noms en double");
        }

        [Test]
        public void NumerosDe1AN_SansTrou([ValueSource(nameof(Seeds))] int seed)
        {
            var s = New(seed: seed);
            foreach (var g in s.stars.GroupBy(st => st.constellation))
            {
                var numbers = g.Select(st => int.Parse(st.name.Substring(g.Key.Length + 1))).OrderBy(n => n).ToList();
                CollectionAssert.AreEqual(Enumerable.Range(1, g.Count()).ToList(), numbers, g.Key);
            }
        }

        [Test]
        public void UneConstellationEstUnAmasDePlanetesVoisines([ValueSource(nameof(Seeds))] int seed)
        {
            var s = New(seed: seed);
            float typical = UnityEngine.Mathf.Sqrt(s.width * s.height / s.stars.Count); // écart moyen entre deux planètes
            foreach (var g in s.stars.GroupBy(st => st.constellation))
            {
                if (g.Count() == 1) continue;
                // Chaque planète a une voisine de la même constellation à courte distance (pas de planète isolée à l'autre bout).
                foreach (var st in g)
                {
                    float nearest = g.Where(o => o != st).Min(o => (o.Position - st.Position).magnitude);
                    Assert.Less(nearest, typical * 2.5f, $"{st.name} est loin du reste de {g.Key}");
                }
                // Et l'amas reste petit à l'échelle de la carte.
                float spread = g.Max(a => g.Max(b => (a.Position - b.Position).magnitude));
                Assert.Less(spread, s.width * 0.35f, $"{g.Key} s'étale sur une trop grande partie de la galaxie");
            }
        }

        [Test]
        public void TailleDesConstellations([ValueSource(nameof(Seeds))] int seed)
        {
            var counts = New(seed: seed).stars.GroupBy(st => st.constellation).Select(g => g.Count()).ToList();
            Assert.That(counts.Average(), Is.InRange(4.0, 12.0), "taille moyenne");
            Assert.LessOrEqual(counts.Max(), 16, "constellation géante");
        }

        [Test]
        public void CentralEtExteriorExistent()
        {
            var names = New().stars.Select(st => st.constellation).Distinct().ToList();
            CollectionAssert.Contains(names, Constellations.CentralName);
            CollectionAssert.Contains(names, Constellations.OuterName);
        }

        [Test]
        public void NomsCourtsPourLeTelephone([ValueSource(nameof(Seeds))] int seed)
        {
            foreach (var st in New(seed: seed).stars) Assert.LessOrEqual(st.name.Length, 13, st.name);
        }

        [Test]
        public void MemeGraineMemesNoms()
        {
            CollectionAssert.AreEqual(New(seed: 77).stars.Select(st => st.name), New(seed: 77).stars.Select(st => st.name));
        }
    }
}
