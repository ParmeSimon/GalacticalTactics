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
