using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;
using UnityEngine;

namespace GalacticTactics.Tests
{
    /// <summary>Envoyer une flotte sur une autre : elle la rejoint, même en mouvement, et s'y intègre en arrivant.</summary>
    public class FleetMergeTests
    {
        GameState s;

        [SetUp]
        public void SetUp()
        {
            s = TestGame.New(Difficulty.Moyen, seed: 777);
            TestGame.Solo(s);
            s.fleets.Clear();
        }

        FleetData Fleet(float x, float y, params UnitType[] ships)
        {
            var f = new FleetData
            {
                id = s.nextFleetId++, ownerId = s.playerEmpireId, type = ships[0], ships = new List<UnitType>(ships), Position = new Vector2(x, y),
            };
            s.fleets.Add(f);
            return f;
        }

        [Test]
        public void Rejoindre_FusionneSeulementALArrivee()
        {
            var a = Fleet(10, 10, UnitType.Corvette, UnitType.Chasseur);
            var b = Fleet(14, 10, UnitType.Destroyer);
            Assert.IsTrue(GameRules.OrderJoin(s, a, b));
            Assert.IsTrue(a.IsMoving);
            float eta = GameRules.TravelSeconds(a, b.Position);
            TestGame.Run(s, eta - 2f);
            Assert.AreEqual(2, s.fleets.Count, "pas encore arrivée");
            TestGame.Run(s, 4f);
            Assert.AreSame(b, s.fleets.Single());
            CollectionAssert.AreEquivalent(new[] { UnitType.Corvette, UnitType.Chasseur, UnitType.Destroyer }, b.ships);
            Assert.AreEqual(UnitType.Corvette, b.type, "le plus gros navire mène la flotte");
            Assert.IsFalse(b.IsMoving);
        }

        [Test]
        public void CibleEnMouvement_EstSuivieEtGardeSaDestination()
        {
            var a = Fleet(10, 10, UnitType.Destroyer);
            var b = Fleet(14, 10, UnitType.Destroyer);
            GameRules.OrderMoveTo(b, new Vector2(14, 16));
            GameRules.OrderJoin(s, a, b);
            TestGame.Run(s, 120f);
            Assert.AreSame(b, s.fleets.Single());
            Assert.AreEqual(2, b.Count);
            Assert.AreEqual(16f, b.y, 0.01f);
        }

        [Test]
        public void OrdresCroises_UneSeuleFlotteALaFin()
        {
            var a = Fleet(10, 10, UnitType.Destroyer);
            var b = Fleet(14, 10, UnitType.Destroyer);
            var c = Fleet(12, 14, UnitType.Destroyer);
            GameRules.OrderJoin(s, a, b);
            GameRules.OrderJoin(s, b, c);
            GameRules.OrderJoin(s, c, a);
            TestGame.Run(s, 120f);
            Assert.AreEqual(3, s.fleets.Single().Count);
            Assert.IsFalse(s.fleets.Single().IsMoving);
        }

        [Test]
        public void MemeOrbite_FusionneEtResteEnOrbite()
        {
            var cap = TestGame.Capital(s);
            var a = Fleet(cap.x, cap.y, UnitType.Destroyer);
            var b = Fleet(cap.x, cap.y, UnitType.Corvette);
            a.starId = b.starId = cap.id;
            GameRules.OrderJoin(s, a, b);
            TestGame.Run(s, 1f);
            Assert.AreEqual(2, s.fleets.Single().Count);
            Assert.AreEqual(cap.id, s.fleets.Single().starId);
        }

        [TestCase(UnitType.Corvette, UnitType.Destroyer)]
        [TestCase(UnitType.Corvette, UnitType.Chasseur)]
        [TestCase(UnitType.Corvette, UnitType.VaisseauColon)]
        [TestCase(UnitType.VaisseauColon, UnitType.Destroyer)]
        [TestCase(UnitType.VaisseauColon, UnitType.VaisseauColon)]
        public void Production_RejointLaFlotteEnOrbite(UnitType stationed, UnitType built)
        {
            var cap = TestGame.Factory(s);
            var fleet = Fleet(cap.x, cap.y, stationed);
            fleet.starId = cap.id;
            s.Player.money = 10_000_000;
            cap.queue.Add(new ProductionItem { unit = built, total = 100f });
            TestGame.Run(s, 60f);
            Assert.AreSame(fleet, s.fleets.Single());
            Assert.AreEqual(1 + GameConfig.Units[built].Group, fleet.Count);
        }

        [Test]
        public void NouvelOrdre_AnnuleLaFusion()
        {
            var a = Fleet(10, 10, UnitType.Destroyer);
            var b = Fleet(14, 10, UnitType.Destroyer);
            GameRules.OrderJoin(s, a, b);
            GameRules.OrderMoveTo(a, new Vector2(10, 12));
            TestGame.Run(s, 120f);
            Assert.AreEqual(2, s.fleets.Count);
            Assert.AreEqual(12f, a.y, 0.01f);
        }

        [Test]
        public void ColonEnMission_OuFlotteEnnemie_NeSeRejoignentPas()
        {
            var a = Fleet(10, 10, UnitType.Destroyer);
            var colon = Fleet(14, 10, UnitType.VaisseauColon);
            GameRules.OrderJoin(s, a, colon); // accepté : il ne part pas encore coloniser
            Assert.IsTrue(a.IsMoving);
            GameRules.OrderMove(colon, TestGame.NearestFreeStar(s, colon.Position));
            Assert.IsFalse(GameRules.OrderJoin(s, a, colon));
            TestGame.Run(s, 1f);
            Assert.IsFalse(a.IsMoving, "la flotte abandonne la poursuite");
            var enemy = Fleet(12, 10, UnitType.Destroyer);
            enemy.ownerId = 1;
            Assert.IsFalse(GameRules.OrderJoin(s, a, enemy));
            Assert.IsFalse(GameRules.OrderJoin(s, a, a));
        }
    }
}
