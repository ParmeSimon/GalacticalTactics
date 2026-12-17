using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;
using UnityEngine;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Batailles spatiales : rencontre de deux flottes, déroulement, ordres du joueur et pertes.
    /// </summary>
    public class BattleTests
    {
        GameState s;

        [SetUp]
        public void SetUp()
        {
            s = TestGame.New(Difficulty.Moyen, seed: 777);
            TestGame.Solo(s);
            s.fleets.Clear();
        }

        FleetData Fleet(int owner, float x, params UnitType[] ships)
        {
            var f = new FleetData
            {
                id = s.nextFleetId++, ownerId = owner, type = ships[0], ships = new List<UnitType>(ships), Position = new Vector2(x, 10),
            };
            s.fleets.Add(f);
            return f;
        }

        static UnitType[] Many(UnitType t, int n) => Enumerable.Repeat(t, n).ToArray();

        (Battle battle, BattleReport report) Simulate(UnitType[] ours, UnitType[] theirs)
        {
            s.fleets.Clear();
            var b = new Battle(s, Fleet(0, 10, ours), Fleet(1, 10, theirs));
            b.Finish();
            return (b, b.Apply(s));
        }

        // ---------------- Rencontre ----------------

        [Test]
        public void Rencontre_FlottesEnnemiesProches()
        {
            var p = Fleet(0, 10, UnitType.Destroyer);
            var e = Fleet(1, 10 + Battle.EncounterRadius * 2, UnitType.Destroyer);
            Assert.IsNull(Battle.FindEncounter(s), "trop loin");
            e.Position = p.Position + new Vector2(Battle.EncounterRadius * 0.9f, 0);
            Assert.AreSame(p, Battle.FindEncounter(s).Value.player);
            Assert.AreSame(e, Battle.FindEncounter(s).Value.enemy);
        }

        [Test]
        public void Rencontre_NiEntreAmis_NiEntreRivaux_NiSansArmes()
        {
            Fleet(0, 10, UnitType.Destroyer);
            Fleet(0, 10, UnitType.Destroyer);
            Assert.IsNull(Battle.FindEncounter(s), "deux flottes du joueur");
            s.fleets.Clear();
            Fleet(1, 10, UnitType.Destroyer);
            Fleet(2, 10, UnitType.Destroyer);
            Assert.IsNull(Battle.FindEncounter(s), "deux rivaux");
            s.fleets.Clear();
            Fleet(0, 10, UnitType.VaisseauColon);
            Fleet(1, 10, UnitType.VaisseauColon);
            Assert.IsNull(Battle.FindEncounter(s), "deux colons sans arme");
            Fleet(0, 10, UnitType.Chasseur);
            Assert.IsNotNull(Battle.FindEncounter(s));
        }

        [Test]
        public void Rencontre_FlotteInvisibleEnRoutePasseSansCombat()
        {
            TestGame.Learn(s, "furtivite");
            Equipment.Design(s.Player, UnitType.Destroyer, create: true).Set(EquipSlot.Module, "module_furtif");
            var p = Fleet(0, 10, UnitType.Destroyer);
            Fleet(1, 10, UnitType.Destroyer);
            GameRules.OrderMoveTo(p, new Vector2(50, 10));
            Assert.IsNull(Battle.FindEncounter(s));
            p.moveToPoint = false;
            Assert.IsNotNull(Battle.FindEncounter(s), "à l'arrêt, elle se bat");
        }

        [Test]
        public void DebutDePartie_AucuneRencontre()
        {
            foreach (Difficulty d in System.Enum.GetValues(typeof(Difficulty)))
                Assert.IsNull(Battle.FindEncounter(TestGame.New(d, seed: 5)), d.ToString());
        }

        // ---------------- Simulation ----------------

        [TestCase(UnitType.Corvette, 2, UnitType.Destroyer, 2)]
        [TestCase(UnitType.VaisseauAmiral, 1, UnitType.Corvette, 1)]
        [TestCase(UnitType.Destroyer, 4, UnitType.Destroyer, 2)]
        [TestCase(UnitType.Chasseur, 40, UnitType.Destroyer, 1)]
        [TestCase(UnitType.Intercepteur, 10, UnitType.Chasseur, 10)]
        [TestCase(UnitType.VaisseauAmiral, 1, UnitType.Chasseur, 20)]
        public void LaFlotteLaPlusForteGagne(UnitType strong, int n, UnitType weak, int m)
        {
            Assert.IsTrue(Simulate(Many(strong, n), Many(weak, m)).report.won, "en attaque");
            var r = Simulate(Many(weak, m), Many(strong, n)).report;
            Assert.IsFalse(r.won || r.draw, "même résultat dans l'autre sens");
        }

        [Test]
        public void LeVainqueurGardeSesSurvivants_LePerdantDisparait()
        {
            var ours = Many(UnitType.Chasseur, 30).Concat(Many(UnitType.Destroyer, 3)).ToArray();
            var (b, r) = Simulate(ours, Many(UnitType.Destroyer, 6));
            Assert.IsTrue(b.Over);
            Assert.IsTrue(r.won);
            var left = s.fleets.Single();
            Assert.AreEqual(0, left.ownerId);
            int lost = r.ours.Sum(x => x.lost);
            TestContext.WriteLine($"{lost} perdus en {b.Time:0} s");
            Assert.Greater(lost, 0, "une vraie bataille coûte des vaisseaux");
            Assert.AreEqual(ours.Length - lost, left.Count);
            Assert.AreEqual(6, r.theirs.Single().lost);
        }

        [Test]
        public void DureeRaisonnable()
        {
            var fleet = Many(UnitType.Chasseur, 20).Concat(Many(UnitType.Destroyer, 3)).ToArray();
            var b = Simulate(fleet, fleet).battle;
            TestContext.WriteLine($"durée {b.Time:0} s");
            Assert.That(b.Time, Is.InRange(15f, 180f));
        }

        [Test]
        public void ColonSansDefense_EstDetruit()
        {
            Assert.IsTrue(Simulate(new[] { UnitType.Destroyer }, new[] { UnitType.VaisseauColon }).report.won);
            Assert.AreEqual(1, s.fleets.Count);
        }

        [Test]
        public void EquipementCompte()
        {
            TestGame.Learn(s, "missiles", "deflecteurs");
            GameRules.Equip(s, s.Player, UnitType.Destroyer, EquipSlot.Missile, "missile_fusion");
            GameRules.Equip(s, s.Player, UnitType.Destroyer, EquipSlot.Bouclier, "deflecteur");
            Assert.IsTrue(Simulate(Many(UnitType.Destroyer, 2), Many(UnitType.Destroyer, 2)).report.won);
        }

        [Test]
        public void GrandeBataille_SeTermineVite()
        {
            var fleet = Many(UnitType.Chasseur, 150).Concat(Many(UnitType.Destroyer, 10)).Concat(Many(UnitType.VaisseauAmiral, 2)).ToArray();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var b = Simulate(fleet, fleet).battle;
            TestContext.WriteLine($"{clock.ElapsedMilliseconds} ms pour {b.Time:0} s de bataille");
            Assert.IsTrue(b.Over);
            Assert.Less(clock.ElapsedMilliseconds, 5000);
            foreach (var x in b.ships) Assert.IsFalse(float.IsNaN(x.pos.x) || float.IsNaN(x.pos.y));
        }

        // ---------------- Groupes ----------------

        [Test]
        public void Groupes_SeulementDansLesGrossesFlottes()
        {
            var small = Battle.Stacks(Many(UnitType.Chasseur, Battle.MaxFighterGroups).Concat(Many(UnitType.Corvette, Battle.MaxShipGroups)));
            Assert.IsTrue(small.All(x => x.count == 1), "petite flotte : un vaisseau, une barre");

            foreach (int size in new[] { 2, 3, 4 })
            {
                var big = Battle.Stacks(Many(UnitType.Chasseur, Battle.MaxFighterGroups * size));
                Assert.AreEqual(Battle.MaxFighterGroups, big.Count);
                Assert.IsTrue(big.All(x => x.count == size), $"groupes de {size}");
            }

            var mixed = Battle.Stacks(Many(UnitType.Corvette, 21).Concat(Many(UnitType.Destroyer, 2)).Concat(Many(UnitType.SuperChasseur, 500)));
            Assert.AreEqual(21, mixed.Where(x => x.type == UnitType.Corvette).Sum(x => x.count));
            Assert.AreEqual(2, mixed.Where(x => x.type == UnitType.Destroyer).Sum(x => x.count));
            Assert.AreEqual(500, mixed.Where(x => x.type == UnitType.SuperChasseur).Sum(x => x.count));
            Assert.IsTrue(mixed.All(x => x.count >= 1 && x.count <= Battle.MaxStack));
        }

        [Test]
        public void Groupe_LesBarresSeVidentUneParUne()
        {
            var x = new BattleShip { count = 3, unitHull = 100, hull = 300, maxHull = 300 };
            Assert.AreEqual(3, x.Left);
            x.hull = 150;
            Assert.AreEqual(2, x.Left);
            Assert.AreEqual(1f, x.Health(0));
            Assert.AreEqual(0.5f, x.Health(1), 1e-4f);
            Assert.AreEqual(0f, x.Health(2));
            x.hull = -5;
            Assert.AreEqual(0, x.Left);
        }

        [Test]
        public void Groupes_LesPertesSontComptéesParVaisseau()
        {
            var ours = Many(UnitType.Corvette, 60);
            var (b, r) = Simulate(ours, Many(UnitType.Corvette, 40));
            Assert.IsTrue(r.won);
            Assert.AreEqual(60, r.ours.Single().count);
            Assert.AreEqual(40, r.theirs.Single().lost);
            Assert.Greater(r.ours.Single().lost, 0);
            Assert.AreEqual(60 - r.ours.Single().lost, s.fleets.Single().Count);
            Assert.AreEqual(b.Count(0), s.fleets.Single().Count);
        }

        /// <summary>Être regroupé ne doit ni avantager ni pénaliser : la flotte un peu plus forte gagne, groupée ou non.</summary>
        [TestCase(UnitType.Chasseur, 40, 52)]
        [TestCase(UnitType.Chasseur, 120, 156)]
        [TestCase(UnitType.Destroyer, 16, 20)]
        [TestCase(UnitType.Corvette, 48, 60)]
        public void Groupes_LePlusNombreuxGagne(UnitType t, int few, int many)
        {
            Assert.IsTrue(Simulate(Many(t, many), Many(t, few)).report.won);
            Assert.IsFalse(Simulate(Many(t, few), Many(t, many)).report.won);
        }

        // ---------------- Combat joué ----------------

        [Test]
        public void Ordres_SeulementPourNosGrosVaisseaux()
        {
            var b = new Battle(s, Fleet(0, 10, UnitType.Destroyer, UnitType.Chasseur), Fleet(1, 10, UnitType.Destroyer));
            foreach (var x in b.ships) b.OrderMove(x, new Vector2(-5, -10));
            Assert.AreEqual(1, b.ships.Count(x => x.moveOrder.HasValue));
            var ship = b.ships.Single(x => x.moveOrder.HasValue);
            Assert.AreEqual(UnitType.Destroyer, ship.type);
            Assert.AreEqual(0, ship.side);
            b.OrderMove(ship, new Vector2(999, -999));
            Assert.LessOrEqual(ship.moveOrder.Value.x, Battle.HalfWidth, "reste dans le champ de bataille");
        }

        [Test]
        public void OrdreDeDeplacement_LeVaisseauYVaEtYReste()
        {
            var b = new Battle(s, Fleet(0, 10, UnitType.VaisseauAmiral), Fleet(1, 10, UnitType.VaisseauAmiral));
            var ship = b.ships.Single(x => x.side == 0);
            var goal = new Vector2(-8, -8);
            b.OrderMove(ship, goal);
            for (int i = 0; i < 600; i++) b.Advance(1 / 30f);
            Assert.Less(Vector2.Distance(ship.pos, goal), 1f);
        }

        [Test]
        public void OrdreDAttaque_ViseCetEnnemi()
        {
            var b = new Battle(s, Fleet(0, 10, UnitType.VaisseauAmiral), Fleet(1, 10, UnitType.Destroyer, UnitType.Destroyer, UnitType.Destroyer));
            var ship = b.ships.Single(x => x.side == 0);
            var enemy = b.ships.Last();
            b.OrderAttack(ship, enemy);
            for (int i = 0; i < 6000 && enemy.Alive; i++)
            {
                b.Advance(1 / 30f);
                Assert.IsTrue(b.shots.Where(x => x.from == ship).All(x => x.to == enemy) || (enemy.pos - ship.pos).magnitude > ship.range * 0.9f);
            }
            Assert.IsFalse(enemy.Alive);
        }

        [Test]
        public void ChacunSaCategorie_TantQuIlResteDesAdversaires()
        {
            var fleet = Many(UnitType.Chasseur, 30).Concat(Many(UnitType.Destroyer, 6)).ToArray();
            var b = new Battle(s, Fleet(0, 10, fleet), Fleet(1, 10, fleet));
            int big = 0, small = 0;
            for (int i = 0; i < 30 * 300 && !b.Over; i++)
            {
                // Avant ce pas : qui a encore son adversaire naturel, et des chasseurs pour le couvrir ?
                bool full = Enumerable.Range(0, 2).All(side => b.ships.Any(x => x.side == side && x.Alive && x.fighter)
                                                            && b.ships.Any(x => x.side == side && x.Alive && !x.fighter));
                b.Advance(1 / 30f);
                if (!full) break;
                foreach (var (from, to) in b.shots)
                {
                    Assert.AreEqual(from.fighter, to.fighter, "chasseurs entre eux, gros vaisseaux entre eux");
                    if (from.fighter) small++; else big++;
                }
            }
            Assert.Greater(small, 0);
            Assert.Greater(big, 0);
        }

        [Test]
        public void SansChasseurs_LesGrosVaisseauxSeDefendent()
        {
            var b = new Battle(s, Fleet(0, 10, Many(UnitType.Destroyer, 4)),
                Fleet(1, 10, Many(UnitType.Chasseur, 30).Append(UnitType.Corvette).ToArray()));
            bool defended = false;
            for (int i = 0; i < 30 * 300 && !b.Over; i++)
            {
                b.Advance(1 / 30f);
                defended |= b.shots.Any(x => x.from.side == 0 && x.to.fighter);
            }
            Assert.IsTrue(defended);
            Assert.Less(b.ships.Where(x => x.side == 1 && x.fighter).Sum(x => x.Left), 30, "des chasseurs sont abattus");
            Assert.IsTrue(b.Over);
        }

        [Test]
        public void Chasseurs_AttaquentToutSeuls()
        {
            var b = new Battle(s, Fleet(0, 10, Many(UnitType.Chasseur, 40)), Fleet(1, 10, UnitType.Destroyer));
            for (int i = 0; i < 30 * 180 && !b.Over; i++) b.Advance(1 / 30f);
            Assert.IsTrue(b.Over);
            Assert.AreEqual(0, b.Count(1));
        }
    }
}
