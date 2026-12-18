using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Modificateurs de race : chaque trait affiché à la création de partie a un effet réel,
    /// pour le joueur comme pour l'IA. Les valeurs sont lues dans RaceCatalog.
    /// </summary>
    public class RaceTests
    {
        static GameState New(string race)
        {
            var s = GalaxyGenerator.Create(new GameSetup { playerRaceId = race, seed = 77 });
            Research.SyncBonuses(s);
            TestGame.Solo(s);
            return s;
        }

        /// <summary>Même partie, mais la race du joueur n'a aucun modificateur (les Vex n'en ont pas).</summary>
        static GameState Neutral(string race)
        {
            var s = New(race);
            s.Player.raceId = RaceCatalog.NoneId; // aucun modificateur
            return s;
        }

        [TestCase("solarien")]
        [TestCase("kraal")]
        [TestCase("ithari")]
        public void RaceJouable_AfficheSesTraits(string race)
        {
            var traits = RaceCatalog.Get(race).Traits;
            Assert.That(traits.Count, Is.InRange(2, 3), "la place à l'écran est limitée");
        }

        [TestCase("solarien")]
        [TestCase("kraal")]
        [TestCase("ithari")]
        public void Revenus(string race)
        {
            var r = RaceCatalog.Get(race);
            var s = Neutral(race);
            var st = TestGame.Capital(s);
            double tax = Population.TaxIncomePerMin(st), trade = GameRules.BuildingIncomePerMin(st);
            Assert.Greater(tax, 0);
            Assert.Greater(trade, 0, "la capitale a un centre d'affaires");

            s.Player.raceId = race;
            double expectedTax = tax * r.IncomeMultiplier, expectedTrade = trade * r.IncomeMultiplier * r.BusinessMultiplier;
            Assert.AreEqual(expectedTax, Population.TaxIncomePerMin(st), 0.1);
            Assert.AreEqual(expectedTrade, GameRules.BuildingIncomePerMin(st), 0.1);
            // Appliqué une seule fois dans le total de l'empire (Moyen : aucun bonus de difficulté).
            Assert.AreEqual(expectedTax + expectedTrade, GameRules.NetPerMin(s, s.Player), 0.1);
        }

        [Test]
        public void Kraal_BlindesMoinsChers_PasLesVaisseauxNiLEquipement()
        {
            var r = RaceCatalog.Get("kraal");
            var s = New("kraal");
            var u = GameConfig.Units[UnitType.Blinde];
            long price = (long)System.Math.Round(u.Cost * r.TankCostMultiplier);
            Assert.Less(price, u.Cost);
            Assert.AreEqual(price, Equipment.UnitCost(s.Player, u.Type));
            Assert.AreEqual(GameConfig.Units[UnitType.Destroyer].Cost, Equipment.UnitCost(s.Player, UnitType.Destroyer));

            // Le prix réduit est bien celui de la commande.
            var st = TestGame.Factory(s);
            Assert.IsTrue(GameRules.Recruit(s, st, u.Type));
            Assert.AreEqual(price, st.queue.Last().total, 0.5f);

            TestGame.Learn(s, Equipment.TechFor("lance_roquettes").Id);
            Equipment.Design(s.Player, u.Type, create: true).Set(EquipSlot.Missile, "lance_roquettes");
            Assert.AreEqual(price + Equipment.Get("lance_roquettes").Cost * u.MissileSlots, Equipment.UnitCost(s.Player, u.Type));
        }

        [Test]
        public void Ithari_VaisseauxPlusRapides()
        {
            var r = RaceCatalog.Get("ithari");
            Assert.Greater(r.ShipSpeedBonus, 0);
            var s = New("ithari");
            var f = s.fleets.First(x => x.ownerId == s.playerEmpireId);
            float fast = GameRules.FleetSpeed(f);
            int cls = GameRules.SpeedClass(f);
            s.Player.raceId = RaceCatalog.NoneId;
            Assert.AreEqual(GameRules.SpeedClass(f) + r.ShipSpeedBonus, cls);
            Assert.Greater(fast, GameRules.FleetSpeed(f));
        }

        [Test]
        public void Ithari_RadarsPlusLongs()
        {
            var r = RaceCatalog.Get("ithari");
            Assert.Greater(r.RadarMultiplier, 1f);
            var s = New("ithari");
            var st = TestGame.Capital(s);
            Assert.AreEqual(GameConfig.Radars[0].Range * r.RadarMultiplier, GameConfig.Radar(s, st), 1e-3f);
            Assert.AreEqual(GameConfig.RadarShip * r.RadarMultiplier, GameConfig.ShipRadar(s, s.playerEmpireId, st.Position), 1e-3f);
        }

        [TestCase("kraal")]
        [TestCase("ithari")]
        [TestCase("vex")]
        public void DefensesAuSol(string defender)
        {
            var r = RaceCatalog.Get(defender);
            var s = New("solarien");
            var target = s.Star(s.empires.First(e => e.raceId == defender).capitalStarId);
            GameRules.SetGround(target, new List<UnitType> { UnitType.CharLourd });
            Surface.AddBuilding(s, target, BuildingType.StationDefense, Surface.FindSpot(s, target, BuildingType.StationDefense));
            var fleet = new FleetData
            {
                id = s.nextFleetId++, ownerId = s.playerEmpireId, type = UnitType.Destroyer,
                ships = new List<UnitType> { UnitType.Destroyer }, cargo = new List<UnitType> { UnitType.CharLourd },
                Position = target.Position, starId = target.id,
            };
            s.fleets.Add(fleet);
            var b = new GroundBattle(s, fleet, target);
            var u = GameConfig.Units[UnitType.CharLourd];

            var tank = b.units.Single(x => x.side == 1 && !x.station);
            Assert.AreEqual(u.Hull * r.GarrisonMultiplier, tank.hull, 1e-2f);
            Assert.AreEqual(tank.maxHull, tank.hull);
            Assert.AreEqual(u.Attack * r.GarrisonMultiplier, tank.attack, 1e-2f);
            var station = b.units.Single(x => x.station);
            Assert.AreEqual(GroundBattle.StationHull * r.StationMultiplier, station.hull, 1e-2f);
            Assert.AreEqual(GroundBattle.StationAttack * r.StationMultiplier, station.attack, 1e-2f);
            Assert.AreEqual(u.Hull, b.units.Single(x => x.side == 0).hull, 1e-2f, "l'attaquant n'a pas le bonus de garnison");
        }

        [TestCase("kraal")]
        [TestCase("ithari")]
        public void Garnison_Securite(string race)
        {
            var s = Neutral(race);
            var st = TestGame.Capital(s);
            double Garrison()
            {
                double all = Population.Stats(st).Security;
                int n = st.armored;
                st.armored = 0;
                double without = Population.Stats(st).Security;
                st.armored = n;
                return all - without;
            }
            double neutral = Garrison();
            Assert.Greater(neutral, 0);
            s.Player.raceId = race;
            Assert.AreEqual(neutral * RaceCatalog.Get(race).GarrisonMultiplier, Garrison(), 1);
        }
    }
}
