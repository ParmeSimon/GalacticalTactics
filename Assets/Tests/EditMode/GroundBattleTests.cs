using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;
using UnityEngine;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Combats terrestres : blindés embarqués, attaque d'une planète ennemie, déroulement, conquête.
    /// </summary>
    public class GroundBattleTests
    {
        GameState s;
        StarData enemy;

        [SetUp]
        public void SetUp()
        {
            s = TestGame.New(Difficulty.Moyen, seed: 4242);
            TestGame.Solo(s);
            s.fleets.Clear();
            enemy = s.Star(s.empires.First(e => !e.isPlayer).capitalStarId);
            GameRules.ClearGround(enemy);
        }

        FleetData Fleet(StarData at, params UnitType[] ships)
        {
            var f = new FleetData
            {
                id = s.nextFleetId++, ownerId = s.playerEmpireId, type = ships[0], ships = new List<UnitType>(ships),
                Position = at.Position, starId = at.id,
            };
            s.fleets.Add(f);
            return f;
        }

        static List<UnitType> Many(UnitType t, int n) => Enumerable.Repeat(t, n).ToList();

        void AddStations(int n)
        {
            for (int i = 0; i < n; i++)
            {
                var spot = Surface.FindSpot(s, enemy, BuildingType.StationDefense);
                Assert.IsNotNull(spot, "place pour une station");
                Surface.AddBuilding(s, enemy, BuildingType.StationDefense, spot);
            }
        }

        // ---------------- Soutes ----------------

        [Test]
        public void Embarquer_PrendLaGarnisonDansLaLimiteDesSoutes()
        {
            var home = TestGame.Capital(s);
            GameRules.SetGround(home, Many(UnitType.Blinde, 5));
            var f = Fleet(home, UnitType.Destroyer, UnitType.Corvette); // 1 + 2 places
            Assert.AreEqual(3, GameRules.Embark(s, f));
            Assert.AreEqual(3, f.CargoCount);
            Assert.AreEqual(2, home.armored);
            Assert.AreEqual(0, GameRules.Embark(s, f), "soutes pleines");

            Assert.AreEqual(3, GameRules.Disembark(s, f));
            Assert.AreEqual(0, f.CargoCount);
            Assert.AreEqual(5, home.armored);
        }

        [Test]
        public void Embarquer_SeulementEnOrbiteDeSaPlanete()
        {
            GameRules.SetGround(enemy, Many(UnitType.Blinde, 2));
            var f = Fleet(enemy, UnitType.Corvette);
            Assert.AreEqual(0, GameRules.Embark(s, f));
            Assert.AreEqual(2, enemy.armored);
        }

        [Test]
        public void PertesSpatiales_LesBlindesEnTropSontPerdus()
        {
            var f = Fleet(TestGame.Capital(s), UnitType.Corvette, UnitType.Destroyer);
            f.cargo = Many(UnitType.Blinde, 3);
            f.ships.Remove(UnitType.Corvette);
            GameRules.TrimCargo(s, f);
            Assert.AreEqual(1, f.CargoCount);
        }

        // ---------------- Attaque ----------------

        [Test]
        public void Attaque_SeulementAvecDesBlindesABord()
        {
            var f = Fleet(enemy, UnitType.Corvette);
            Assert.IsNull(GameRules.FindAssault(s), "sans blindé, pas d'attaque au sol");
            f.cargo = Many(UnitType.Blinde, 1);
            Assert.AreSame(f, GameRules.FindAssault(s).Value.fleet);
            f.targetStarId = TestGame.Capital(s).id; // en route : elle ne s'arrête pas pour attaquer
            Assert.IsNull(GameRules.FindAssault(s));
        }

        [Test]
        public void PlaneteSansDefense_Conquise()
        {
            Assert.IsFalse(GameRules.HasDefenses(enemy));
            GameRules.Conquer(s, enemy, s.playerEmpireId, Many(UnitType.Blinde, 2));
            Assert.AreEqual(s.playerEmpireId, enemy.ownerId);
            Assert.AreEqual(2, enemy.armored);
        }

        [Test]
        public void Combat_ForteArmee_PrendLaPlanete()
        {
            GameRules.SetGround(enemy, Many(UnitType.Blinde, 2));
            AddStations(1);
            int buildings = enemy.buildings.Count;
            var f = Fleet(enemy, UnitType.VaisseauAmiral, UnitType.VaisseauAmiral);
            f.cargo = Many(UnitType.CharLourd, 8);

            var b = new GroundBattle(s, f, enemy);
            Assert.AreEqual(8, b.Tanks(0));
            Assert.AreEqual(2, b.Tanks(1));
            Assert.AreEqual(1, b.StationsLeft);
            b.Finish();
            var r = b.Apply(s);

            Assert.IsTrue(r.won);
            Assert.AreEqual(s.playerEmpireId, enemy.ownerId);
            Assert.AreEqual(8 - r.ours.Sum(x => x.lost), enemy.armored, "nos survivants tiennent la planète");
            Assert.IsFalse(enemy.Has(BuildingType.StationDefense), "station détruite, rasée");
            Assert.AreEqual(buildings - 1, enemy.buildings.Count);
            Assert.AreEqual(enemy.buildings.Count, enemy.buildingTiles.Count);
            Assert.AreEqual(0, f.CargoCount, "tous les blindés ont débarqué");
        }

        [Test]
        public void Combat_TropFaible_Repousse()
        {
            AddStations(3);
            var f = Fleet(enemy, UnitType.Destroyer);
            f.cargo = Many(UnitType.Blinde, 1);
            int owner = enemy.ownerId;

            var b = new GroundBattle(s, f, enemy);
            b.Finish();
            var r = b.Apply(s);

            Assert.IsFalse(r.won);
            Assert.AreEqual(owner, enemy.ownerId);
            Assert.AreEqual(3, r.stations);
            Assert.AreEqual(0, f.CargoCount);
            Assert.IsNull(GameRules.FindAssault(s), "plus de blindé : l'attaque s'arrête");
        }

        [Test]
        public void Combat_PersonneNeTraverseLesObstacles()
        {
            GameRules.SetGround(enemy, Many(UnitType.CharLourd, 4));
            AddStations(2);
            var f = Fleet(enemy, UnitType.VaisseauAmiral);
            f.cargo = Many(UnitType.Blinde, 6);
            var b = new GroundBattle(s, f, enemy);
            foreach (var u in b.units) Assert.IsFalse(!u.station && b.IsBlocked(u.pos), "déployé sur un obstacle");
            for (int i = 0; i < 4000 && !b.Over; i++)
            {
                b.Advance(GroundBattle.Step);
                foreach (var u in b.units)
                    if (!u.station && u.Alive) Assert.IsFalse(b.IsBlocked(u.pos), $"{u.type} sur un obstacle en {u.pos.x:0.0},{u.pos.y:0.0}");
            }
            Assert.IsTrue(b.Over, "le combat se termine");
        }

        [Test]
        public void Ordres_DeplacerPuisAttaquer()
        {
            AddStations(1);
            var f = Fleet(enemy, UnitType.Corvette);
            f.cargo = Many(UnitType.Artillerie, 1);
            var b = new GroundBattle(s, f, enemy);
            var tank = b.units.First(u => u.side == 0);
            var station = b.units.First(u => u.station);

            b.Advance(GroundBattle.LandingSeconds + 0.5f);
            Assert.IsTrue(tank.Landed);
            var start = tank.pos;
            b.Advance(3f);
            Assert.AreEqual(start, tank.pos, "sans ordre, il tient sa position");

            var dest = b.Reachable(start - (b.ColonyCentre - start).normalized * 2f); // en arrière, hors de portée de la station
            b.OrderMove(tank, dest);
            b.Advance(8f);
            Assert.Less((tank.pos - dest).magnitude, 0.6f, "il est allé où on l'envoyait");

            b.OrderAttack(tank, station);
            b.Advance(60f);
            Assert.IsFalse(station.Alive && tank.Alive && (station.pos - tank.pos).magnitude > tank.range + station.radius,
                "il s'est approché à portée de la station");
        }

        [Test]
        public void Station_TireSurLePremierEntreAPortee()
        {
            AddStations(1);
            var f = Fleet(enemy, UnitType.Corvette);
            f.cargo = Many(UnitType.Blinde, 2);
            var b = new GroundBattle(s, f, enemy);
            var station = b.units.First(u => u.station);
            var a = b.units.First(u => u.side == 0);
            var c = b.units.Last(u => u.side == 0);
            b.Advance(GroundBattle.LandingSeconds + 3f);

            // a entre à portée, puis c, plus près : la station garde a.
            a.pos = b.Reachable(station.pos + new Vector2(0, station.range - 0.5f));
            b.Advance(0.2f);
            Assert.AreSame(a, station.target);
            c.pos = b.Reachable(station.pos + new Vector2(station.range * 0.5f, 0));
            b.Advance(0.2f);
            Assert.AreSame(a, station.target);
        }
    }
}
