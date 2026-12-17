using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Règles de production verrouillées :
    /// - un bâtiment est payé en entier à la pose, puis construit en un temps fixe, tous en même temps ;
    /// - une unité est payée au fil de la fabrication, au débit des chantiers / usines de la planète,
    ///   une à la fois par chaîne (vaisseaux, blindés), les deux chaînes en parallèle.
    /// </summary>
    public class ProductionTests
    {
        GameState s;
        EmpireData player;
        StarData planet;

        [SetUp]
        public void SetUp()
        {
            s = TestGame.New();
            TestGame.Solo(s);
            player = s.Player;
            planet = TestGame.Factory(s);
            player.money = 10_000_000;
            // Modèles utilisés par les tests : chasseur (astronautique, connue au départ), destroyer (astronautique), blindé.
            TestGame.Learn(s, Research.TechFor(UnitType.Chasseur).Id, Research.TechFor(UnitType.Destroyer).Id);
        }

        // ---------------- Bâtiments ----------------

        [Test]
        public void Batiment_EstPayeEnEntierALaPose()
        {
            double before = player.money;
            Assert.IsTrue(GameRules.Build(s, planet, BuildingType.Maisons));
            Assert.AreEqual(before - GameConfig.Buildings[BuildingType.Maisons].Cost, player.money, 0.01);
        }

        [Test]
        public void Batiments_PeuventSeColler()
        {
            // Deux bâtiments côte à côte, sans case libre entre eux : autorisé (pas de rue obligatoire).
            var m = Surface.Get(s, planet);
            var occ = new System.Collections.Generic.HashSet<UnityEngine.Vector2Int>();
            UnityEngine.Vector2Int? a = null;
            for (int y = 0; y < m.Size && a == null; y++)
            for (int x = 0; x + 1 < m.Size && a == null; x++)
                if (m.Buildable(x, y) && m.Buildable(x + 1, y)) a = new UnityEngine.Vector2Int(x, y);
            Assert.IsNotNull(a, "deux cases constructibles voisines");
            occ.Add(a.Value);
            Assert.IsTrue(Surface.Fits(m, occ, new UnityEngine.Vector2Int(a.Value.x + 1, a.Value.y), 1), "collé au voisin");
            Assert.IsFalse(Surface.Fits(m, occ, a.Value, 1), "pas par-dessus");
        }

        [Test]
        public void Batiment_RefuseSiPasAssezDArgent()
        {
            player.money = GameConfig.Buildings[BuildingType.Maisons].Cost - 1;
            Assert.IsFalse(GameRules.CanBuild(s, planet, BuildingType.Maisons, out var reason));
            StringAssert.Contains("Fonds", reason);
            Assert.IsFalse(GameRules.Build(s, planet, BuildingType.Maisons));
        }

        [Test]
        public void Batiment_SeConstruitEnTempsFixe()
        {
            int before = planet.CountOf(BuildingType.Maisons);
            GameRules.Build(s, planet, BuildingType.Maisons);
            TestGame.Run(s, GameConfig.BuildingSeconds - 1f);
            Assert.AreEqual(before, planet.CountOf(BuildingType.Maisons), "pas encore fini");
            TestGame.Run(s, 1.5f);
            Assert.AreEqual(before + 1, planet.CountOf(BuildingType.Maisons), "fini à l'heure");
        }

        [Test]
        public void Batiments_SeConstruisentTousEnMemeTemps()
        {
            GameRules.Build(s, planet, BuildingType.Maisons);
            GameRules.Build(s, planet, BuildingType.Parc);
            GameRules.Build(s, planet, BuildingType.CentreAffaires);
            Assert.IsTrue(planet.queue.All(q => GameRules.IsActive(planet, q)));
            TestGame.Run(s, GameConfig.BuildingSeconds + 0.5f);
            Assert.AreEqual(0, planet.queue.Count(q => q.isBuilding), "les trois sont finis ensemble");
        }

        [Test]
        public void Batiment_NeCouteRienPendantLaConstruction()
        {
            // Partie jumelle : même départ, on retire juste le prix sans poser le bâtiment.
            var twin = TestGame.New();
            TestGame.Solo(twin);
            TestGame.Factory(twin);
            twin.Player.money = player.money - GameConfig.Buildings[BuildingType.Parc].Cost;

            GameRules.Build(s, planet, BuildingType.Parc);
            TestGame.Run(s, GameConfig.BuildingSeconds / 2);
            TestGame.Run(twin, GameConfig.BuildingSeconds / 2);
            Assert.AreEqual(twin.Player.money, player.money, 1.0, "le chantier ne prélève rien de plus");
        }

        [Test]
        public void Batiment_AnnulationRembourseToutLePrix()
        {
            GameRules.Build(s, planet, BuildingType.CentreAffaires);
            var item = planet.queue.Last();
            TestGame.Run(s, 5f);
            double before = player.money;
            Assert.IsTrue(GameRules.CancelProduction(s, planet, item));
            Assert.AreEqual(before + GameConfig.Buildings[BuildingType.CentreAffaires].Cost, player.money, 0.01);
        }

        // ---------------- Unités ----------------

        [Test]
        public void Unite_RienNEstPayeALaCommande()
        {
            double before = player.money;
            Assert.IsTrue(GameRules.Recruit(s, planet, UnitType.Chasseur));
            Assert.AreEqual(before, player.money, 0.01);
        }

        [Test]
        public void Unite_PayeeAuDebitDuChantier()
        {
            GameRules.Recruit(s, planet, UnitType.Destroyer);
            var item = planet.queue.Last();
            double cap = GameRules.Capacity(planet, GameRules.Lane.Vaisseaux);
            TestGame.Run(s, 60f);
            Assert.AreEqual(cap, item.progress, cap * 0.01, "une minute = le débit d'une minute");
        }

        [Test]
        public void Unite_LArgentDepenseEstExactementLAvancement()
        {
            var twin = TestGame.New();
            TestGame.Solo(twin);
            TestGame.Factory(twin);
            twin.Player.money = player.money;

            GameRules.Recruit(s, planet, UnitType.Destroyer);
            var item = planet.queue.Last();
            TestGame.Run(s, 90f);
            TestGame.Run(twin, 90f);
            Assert.AreEqual(item.progress, twin.Player.money - player.money, 1.0);
        }

        [Test]
        public void Unite_DeuxChantiersVontDeuxFoisPlusVite()
        {
            double one = GameRules.Capacity(planet, GameRules.Lane.Vaisseaux);
            planet.buildings.Add(BuildingType.ChantierSpatial);
            Assert.AreEqual(2 * one, GameRules.Capacity(planet, GameRules.Lane.Vaisseaux), 0.01);
            planet.buildings.Add(BuildingType.UsineBlindes);
            Assert.AreEqual(2 * GameConfig.TankFactoryPerMin * planet.fabrication / 100.0,
                            GameRules.Capacity(planet, GameRules.Lane.Blindes), 0.01);
        }

        [Test]
        public void Unite_DureeEgalePrixSurDebit()
        {
            long cost = Equipment.UnitCost(player, UnitType.Chasseur);
            double cap = GameRules.Capacity(planet, GameRules.Lane.Vaisseaux);
            Assert.AreEqual(cost / cap * 60.0, GameRules.BuildSeconds(planet, cost, GameRules.Lane.Vaisseaux), 0.01);
        }

        [Test]
        public void Unite_FabricationDeLaPlaneteAccelere()
        {
            planet.fabrication = 100;
            double normal = GameRules.Capacity(planet, GameRules.Lane.Vaisseaux);
            planet.fabrication = 200;
            Assert.AreEqual(2 * normal, GameRules.Capacity(planet, GameRules.Lane.Vaisseaux), 0.01);
        }

        [TestCase("chaines", BuildingType.ChantierModulaire, 2)]
        [TestCase("automatisation", BuildingType.ChantierAutomatise, 4)]
        [TestCase("nanofabrication", BuildingType.ChantierNano, 8)]
        public void Unite_RechercheIndustrielleDebloqueUnChantier_SansAugmenterLesAutres(string tech, BuildingType yard, int factor)
        {
            planet.population = Population.Capacity(planet);
            double before = GameRules.Capacity(planet, GameRules.Lane.Vaisseaux);
            Assert.IsFalse(Research.IsUnlocked(player, yard));
            TestGame.Learn(s, tech);
            Assert.IsTrue(Research.IsUnlocked(player, yard));
            Assert.AreEqual(before, GameRules.Capacity(planet, GameRules.Lane.Vaisseaux), 0.01, "la recherche seule ne produit rien de plus");
            planet.buildings.Remove(BuildingType.ChantierSpatial);
            planet.buildings.Add(yard);
            Assert.AreEqual(factor * before, GameRules.Capacity(planet, GameRules.Lane.Vaisseaux), 0.01);
            Assert.IsTrue(GameRules.CanRecruit(s, planet, UnitType.Chasseur, out _), "un chantier amélioré suffit pour construire");
        }

        [Test]
        public void Unite_SansAssezDHabitantsLeChantierTourneAuRalenti()
        {
            double full = GameRules.Capacity(planet, GameRules.Lane.Vaisseaux);
            planet.population = Population.Stats(planet).WorkersNeeded / Population.WorkforceShare / 2;
            float eff = Population.Stats(planet).Efficiency;
            Assert.Less(eff, 0.6f);
            Assert.AreEqual(full * eff, GameRules.Capacity(planet, GameRules.Lane.Vaisseaux), 1);
        }

        [TestCase(0, "0 €")]
        [TestCase(42, "42 €")]
        [TestCase(500, "0,5K €")]
        [TestCase(14_346, "14,3K €")]
        [TestCase(30_000, "30K €")]
        [TestCase(400_900, "400K €")]
        [TestCase(999_999, "999K €")]
        [TestCase(1_500_000, "1,5M €")]
        [TestCase(-2_500, "-2,5K €")]
        public void Argent_AfficheEnAbrege(double euros, string expected) => Assert.AreEqual(expected, GameConfig.Money(euros));

        [Test]
        public void Commerce_PourcentageDesImpots()
        {
            planet.buildings.RemoveAll(b => GameConfig.Buildings[b].IncomePercent > 0);
            Assert.AreEqual(0, GameRules.BuildingIncomePerMin(planet));
            planet.buildings.Add(BuildingType.CentreAffaires);
            double bonus = RaceCatalog.Of(player).BusinessMultiplier * GameConfig.Buildings[BuildingType.CentreAffaires].IncomePercent / 100.0;
            Assert.AreEqual(Population.TaxIncomePerMin(planet) * bonus, GameRules.BuildingIncomePerMin(planet), 0.1);
            planet.taxLevel = 0;
            Assert.AreEqual(0, GameRules.BuildingIncomePerMin(planet), 1e-6, "pas d'impôts, pas de commerce");
        }

        [Test]
        public void Unite_UneSeuleALaFoisParChaine_VaisseauxEtBlindesEnParallele()
        {
            GameRules.Recruit(s, planet, UnitType.Chasseur);
            GameRules.Recruit(s, planet, UnitType.Chasseur);
            GameRules.Recruit(s, planet, UnitType.Blinde);
            var ships = planet.queue.Where(q => !q.isBuilding && GameConfig.Units[q.unit].IsShip).ToList();
            var tank = planet.queue.Single(q => !q.isBuilding && q.unit == UnitType.Blinde);
            TestGame.Run(s, 10f);
            Assert.Greater(ships[0].progress, 0f, "premier vaisseau en cours");
            Assert.AreEqual(0f, ships[1].progress, "second vaisseau en attente");
            Assert.Greater(tank.progress, 0f, "le blindé avance en même temps");
            Assert.IsTrue(GameRules.IsActive(planet, ships[0]));
            Assert.IsFalse(GameRules.IsActive(planet, ships[1]));
        }

        [Test]
        public void Unite_SansArgentLaProductionAttend()
        {
            GameRules.Recruit(s, planet, UnitType.Destroyer);
            var item = planet.queue.Last();
            TestGame.Run(s, 5f);
            float progress = item.progress;
            player.money = 0;
            GameRules.Tick(s, 1f, new System.Collections.Generic.List<string>());
            Assert.AreEqual(progress, item.progress, 0.001f);
        }

        [Test]
        public void Unite_AnnulationRembourseLArgentDejaDepense()
        {
            GameRules.Recruit(s, planet, UnitType.Destroyer);
            var item = planet.queue.Last();
            TestGame.Run(s, 30f);
            double before = player.money;
            Assert.IsTrue(GameRules.CancelProduction(s, planet, item));
            Assert.AreEqual(before + item.progress, player.money, 0.01);
        }

        [Test]
        public void Unite_NecessiteSonUsine()
        {
            planet.buildings.RemoveAll(b => b == BuildingType.ChantierSpatial || b == BuildingType.UsineBlindes);
            Assert.IsFalse(GameRules.CanRecruit(s, planet, UnitType.Chasseur, out var r1));
            StringAssert.Contains("Nécessite", r1);
            Assert.IsFalse(GameRules.CanRecruit(s, planet, UnitType.Blinde, out var r2));
            StringAssert.Contains("Nécessite", r2);
        }

        [Test]
        public void Unite_TermineeRejointLaGarnisonOuLaFlotte()
        {
            int tanks = planet.armored;
            GameRules.Recruit(s, planet, UnitType.Blinde);
            TestGame.Run(s, GameRules.BuildSeconds(planet, Equipment.UnitCost(player, UnitType.Blinde), GameRules.Lane.Blindes) + 2f, 1f);
            Assert.AreEqual(tanks + 1, planet.armored);

            int shipsHere = s.fleets.Where(f => f.ownerId == player.id && f.starId == planet.id).Sum(f => f.Count);
            GameRules.Recruit(s, planet, UnitType.Chasseur);
            TestGame.Run(s, GameRules.BuildSeconds(planet, Equipment.UnitCost(player, UnitType.Chasseur), GameRules.Lane.Vaisseaux) + 2f, 1f);
            Assert.AreEqual(shipsHere + UnitDef.FighterGroup, s.fleets.Where(f => f.ownerId == player.id && f.starId == planet.id).Sum(f => f.Count),
                "les chasseurs sortent par escadrilles de 5");
        }
    }
}
