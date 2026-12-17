using System.Collections.Generic;
using GalacticTactics.Core;
using NUnit.Framework;
using UnityEngine;

namespace GalacticTactics.Tests
{
    /// <summary>Fiche de la flotte sélectionnée : nom, compteurs, statut et temps restant.</summary>
    public class FleetSummaryTests
    {
        const float NoTime = -1f;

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

        FleetData InOrbit(StarData st, params UnitType[] ships)
        {
            var f = Fleet(st.x, st.y, ships);
            f.starId = st.id;
            return f;
        }

        void AssertStatus(FleetData f, FleetState state, string status, float seconds)
        {
            var sum = FleetSummary.Of(s, f);
            Assert.AreEqual(state, sum.State);
            Assert.AreEqual(status, sum.Status);
            Assert.AreEqual(seconds, sum.Seconds, 0.01f);
        }

        // ---------------- Nom et compteurs ----------------

        [Test]
        public void FlotteMixte_CompteNaviresEtChasseursSeparement()
        {
            var f = Fleet(10, 10, UnitType.Corvette, UnitType.Chasseur, UnitType.VaisseauColon, UnitType.SuperChasseur,
                UnitType.Destroyer, UnitType.Intercepteur, UnitType.Chasseur);
            var sum = FleetSummary.Of(s, f);
            Assert.AreEqual("Flotte", sum.Title);
            Assert.AreEqual(3, sum.Ships, "corvette, colon et destroyer");
            Assert.AreEqual(4, sum.Fighters);
            Assert.AreEqual(0, sum.Tanks);
        }

        [TestCase(UnitType.Destroyer, 1, 0)]
        [TestCase(UnitType.VaisseauColon, 1, 0)]
        [TestCase(UnitType.Chasseur, 0, 1)]
        public void VaisseauSeul_PorteSonNom(UnitType type, int ships, int fighters)
        {
            var sum = FleetSummary.Of(s, Fleet(10, 10, type));
            Assert.AreEqual(GameConfig.Units[type].Name, sum.Title);
            Assert.AreEqual(ships, sum.Ships);
            Assert.AreEqual(fighters, sum.Fighters);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AncienneSauvegarde_SansComposition_CompteUnVaisseau(bool nullLists)
        {
            var f = Fleet(10, 10, UnitType.Corvette);
            f.ships = nullLists ? null : new List<UnitType>();
            f.cargo = nullLists ? null : new List<UnitType>();
            var sum = FleetSummary.Of(s, f);
            Assert.AreEqual(GameConfig.Units[UnitType.Corvette].Name, sum.Title);
            Assert.AreEqual(1, sum.Ships);
            Assert.AreEqual(0, sum.Fighters);
            Assert.AreEqual(0, sum.Tanks);
            Assert.AreEqual(GameConfig.Units[UnitType.Corvette].Carry, sum.TankCapacity);
        }

        // ---------------- Blindés ----------------

        [Test]
        public void Blindes_EmbarquesEtCapacite()
        {
            var f = Fleet(10, 10, UnitType.Corvette, UnitType.Destroyer, UnitType.Chasseur);
            f.cargo.Add(UnitType.Blinde);
            f.cargo.Add(UnitType.CharLourd);
            var sum = FleetSummary.Of(s, f);
            Assert.AreEqual(2, sum.Tanks);
            Assert.AreEqual(GameConfig.Units[UnitType.Corvette].Carry + GameConfig.Units[UnitType.Destroyer].Carry, sum.TankCapacity);
            Assert.AreEqual(2, sum.Ships, "les blindés embarqués ne sont pas des navires");
            Assert.AreEqual(1, sum.Fighters);
        }

        [Test]
        public void Capacite_CompteLesSoutesMontees()
        {
            var corvette = GameConfig.Units[UnitType.Corvette];
            var f = Fleet(10, 10, UnitType.Corvette);
            Equipment.Design(s.Player, UnitType.Corvette, create: true).Set(EquipSlot.Module, "soute_blindes");
            int extra = Equipment.Get("soute_blindes").Cargo * Equipment.Slots(corvette, EquipSlot.Module);
            Assert.Greater(extra, 0);
            Assert.AreEqual(corvette.Carry + extra, FleetSummary.Of(s, f).TankCapacity);
        }

        [Test]
        public void Chasseurs_SansSoute()
        {
            Assert.AreEqual(0, FleetSummary.Of(s, Fleet(10, 10, UnitType.Chasseur, UnitType.Chasseur)).TankCapacity);
        }

        // ---------------- Statut ----------------

        [Test]
        public void EnOrbite_NommeLaPlanete()
        {
            var cap = TestGame.Capital(s);
            AssertStatus(InOrbit(cap, UnitType.Destroyer), FleetState.Orbite, "En orbite de " + cap.name, NoTime);
        }

        [Test]
        public void ALArret_DansLEspace()
        {
            AssertStatus(Fleet(10, 10, UnitType.Destroyer), FleetState.Arret, "À l'arrêt dans l'espace", NoTime);
        }

        [Test]
        public void EnRouteVersUnePlanete_DonneLeTempsRestant()
        {
            var cap = TestGame.Capital(s);
            var dest = TestGame.NearestFreeStar(s, cap.Position);
            var f = InOrbit(cap, UnitType.Destroyer);
            GameRules.OrderMove(f, dest);
            float eta = GameRules.TravelSeconds(f, dest);
            Assert.Greater(eta, 0f);
            AssertStatus(f, FleetState.Route, "En route vers " + dest.name, eta); // dès l'ordre, avant même de quitter l'orbite
        }

        [Test]
        public void EnRouteVersUnPoint_DonneLeTempsRestant()
        {
            var f = Fleet(10, 10, UnitType.Destroyer);
            var point = new Vector2(14, 13);
            GameRules.OrderMoveTo(f, point);
            AssertStatus(f, FleetState.Route, "En route", GameRules.TravelSeconds(f, point));
        }

        [Test]
        public void Jonction_TempsRestantSeulementSiLaCibleNeBougePas()
        {
            var a = Fleet(10, 10, UnitType.Destroyer);
            var b = Fleet(14, 10, UnitType.Corvette, UnitType.Chasseur, UnitType.Chasseur);
            Assert.IsTrue(GameRules.OrderJoin(s, a, b));
            string status = "Rejoint " + GameRules.FleetName(b);
            AssertStatus(a, FleetState.Jonction, status, GameRules.TravelSeconds(a, b.Position));
            GameRules.OrderMoveTo(b, new Vector2(14, 16));
            AssertStatus(a, FleetState.Jonction, status, NoTime);
        }

        [Test]
        public void Jonction_CibleDisparue_RevientALOrbiteOuALArret()
        {
            var cap = TestGame.Capital(s);
            var a = InOrbit(cap, UnitType.Destroyer);
            var b = Fleet(cap.x + 4, cap.y, UnitType.Destroyer);
            Assert.IsTrue(GameRules.OrderJoin(s, a, b));
            s.fleets.Remove(b);
            AssertStatus(a, FleetState.Orbite, "En orbite de " + cap.name, NoTime);
            a.starId = -1;
            AssertStatus(a, FleetState.Arret, "À l'arrêt dans l'espace", NoTime);
        }

        [Test]
        public void Priorite_PlanetePuisFlottePuisPointPuisOrbite()
        {
            var cap = TestGame.Capital(s);
            var dest = TestGame.NearestFreeStar(s, cap.Position);
            var other = Fleet(cap.x + 4, cap.y, UnitType.Destroyer);
            var point = new Vector2(cap.x, cap.y + 7);

            // Tous les ordres à la fois (les règles ne le permettent pas), puis on les retire un par un.
            var f = InOrbit(cap, UnitType.Destroyer);
            f.targetStarId = dest.id;
            f.targetFleetId = other.id;
            f.moveToPoint = true;
            f.tx = point.x;
            f.ty = point.y;

            AssertStatus(f, FleetState.Route, "En route vers " + dest.name, GameRules.TravelSeconds(f, dest));
            f.targetStarId = -1;
            AssertStatus(f, FleetState.Jonction, "Rejoint " + GameRules.FleetName(other), GameRules.TravelSeconds(f, other.Position));
            f.targetFleetId = 0;
            AssertStatus(f, FleetState.Route, "En route", GameRules.TravelSeconds(f, point));
            f.moveToPoint = false;
            AssertStatus(f, FleetState.Orbite, "En orbite de " + cap.name, NoTime);
            f.starId = -1;
            AssertStatus(f, FleetState.Arret, "À l'arrêt dans l'espace", NoTime);
        }
    }
}
