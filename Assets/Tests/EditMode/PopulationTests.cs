using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>Peu de gestion : quelques bâtiments suffisent à une planète pleine d'habitants.</summary>
    public class PopulationTests
    {
        static void AssertAllMet(StarData st)
        {
            var missing = Population.Needs(st).Where(n => !n.Met).Select(n => $"{n.Name} ({n.Detail})");
            Assert.IsEmpty(string.Join(", ", missing));
        }

        [Test]
        public void Capitale_PleineDHabitants_NeManqueDeRien()
        {
            var s = TestGame.New(Difficulty.Moyen, seed: 777);
            var capital = s.Star(s.Player.capitalStarId);
            AssertAllMet(capital);
            capital.population = Population.Capacity(capital);
            AssertAllMet(capital);
        }

        [TestCase(100, BuildingType.Maisons, BuildingType.Restaurant)]
        [TestCase(150, BuildingType.GrandeMaison, BuildingType.CantinePublique)]
        [TestCase(210, BuildingType.Immeubles, BuildingType.FermeHydroponique)]
        public void Colonie_UnSeulBatimentParBesoin(int demography, BuildingType home, BuildingType food)
        {
            var st = new StarData { ownerId = 0, demography = demography };
            st.buildings.AddRange(new[]
            {
                BuildingType.CentreColonie, home, food, BuildingType.Hopital, BuildingType.PostePolice, BuildingType.CasernePompiers,
            });
            st.population = Population.Capacity(st);
            if (demography > 100) st.buildings.Add(BuildingType.CentraleSolaire);
            AssertAllMet(st);
        }

        [Test]
        public void Commerce_BaisseLeMoral_DePlusEnPlus()
        {
            var st = TestGame.Capital(TestGame.New());
            st.population = 1_000_000; // aucun besoin ne manque, seul le commerce change
            st.buildings.Clear();
            st.buildings.Add(BuildingType.CentreColonie);
            float last = Population.CommerceMorale(st), lastStep = 0;
            Assert.AreEqual(0, last);
            for (int i = 0; i < 6; i++)
            {
                float predicted = Population.CommerceMorale(st, BuildingType.CentreAffaires);
                st.buildings.Add(BuildingType.CentreAffaires);
                float now = Population.CommerceMorale(st), step = last - now;
                Assert.AreEqual(predicted, now, 1e-4f);
                Assert.Greater(step, lastStep, "chaque centre coûte plus de moral que le précédent");
                last = now;
                lastStep = step;
            }
            Assert.Less(Population.TargetMorale(st), Population.RiotMorale, "trop de commerce : émeutes, plus aucun revenu");
        }

        [TestCase(200, "< 0,1 M")]
        [TestCase(460_703, "0,4 M")]
        [TestCase(1_000_000, "1 M")]
        [TestCase(1_099_999, "1 M")]
        [TestCase(4_520_000, "4,5 M")]
        [TestCase(15_000_000, "15 M")]
        public void Habitants_AffichesEnMillions(double people, string expected) =>
            Assert.AreEqual(expected, GameConfig.Millions(people));

        [Test]
        public void Surplus_MainDOeuvreEtEnergie()
        {
            var st = new StarData { ownerId = 0, demography = 100, population = 1_000_000 };
            st.buildings.Add(BuildingType.CentreColonie);
            var before = Population.Stats(st);
            Assert.AreEqual(500_000, before.FreeWorkers, 0.01);
            st.buildings.Add(BuildingType.CentreAffaires);
            var def = GameConfig.Buildings[BuildingType.CentreAffaires];
            var after = Population.Stats(st);
            Assert.AreEqual(before.FreeWorkers - def.Workers, after.FreeWorkers, 0.01);
            Assert.AreEqual(before.FreeEnergy + def.Energy, after.FreeEnergy);
            st.buildings.Add(BuildingType.ChantierSpatial);
            Assert.Less(Population.Stats(st).FreeWorkers, 0, "pas assez d'habitants : valeur négative");
        }
    }
}
