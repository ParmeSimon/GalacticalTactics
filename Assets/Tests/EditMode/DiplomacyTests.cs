using System;
using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Diplomatie : seulement avec les rivaux découverts ; la paix arrête vraiment les combats,
    /// le commerce rapporte, l'alliance partage les radars.
    /// </summary>
    public class DiplomacyTests
    {
        GameState s;
        EmpireData player, rival;
        StarData home, target;

        [SetUp]
        public void SetUp()
        {
            s = TestGame.New();
            TestGame.Solo(s);
            s.fleets.Clear();
            player = s.Player;
            rival = s.empires.First(e => !e.isPlayer);
            home = TestGame.Capital(s);
            target = s.Star(rival.capitalStarId);
        }

        FleetData Fleet(EmpireData e, StarData at, int cargo = 0)
        {
            var f = new FleetData
            {
                id = s.nextFleetId++, ownerId = e.id, type = UnitType.Corvette, ships = new List<UnitType> { UnitType.Corvette },
                Position = at.Position, starId = at.id,
            };
            for (int i = 0; i < cargo; i++) f.cargo.Add(UnitType.Blinde);
            s.fleets.Add(f);
            return f;
        }

        void MakePeace()
        {
            Diplomacy.Meet(s, rival, null);
            rival.opinion = 50;
            Assert.IsTrue(Diplomacy.Propose(s, rival, Treaty.Paix));
        }

        // ---------------- Neutralité ----------------

        [Test]
        public void NouvellePartie_LesPeuplesSontDecouvertsNeutres()
        {
            var fresh = TestGame.New(war: false);
            foreach (var e in fresh.empires.Where(e => !e.isPlayer))
            {
                Assert.AreEqual(Relation.Neutre, e.relation);
                Assert.IsFalse(Diplomacy.AtWar(fresh, fresh.playerEmpireId, e.id));
            }
            var others = fresh.empires.Where(e => !e.isPlayer).ToList();
            Assert.IsTrue(Diplomacy.AtWar(fresh, others[0].id, others[1].id), "les rivaux de l'IA restent en guerre entre eux");
        }

        [Test]
        public void Neutre_PasDeCommerceAvantLaPaix()
        {
            rival.relation = Relation.Neutre;
            Diplomacy.Meet(s, rival, null);
            rival.opinion = 100;
            Assert.IsFalse(Diplomacy.CanPropose(s, rival, Treaty.Commerce, out var reason));
            Assert.AreEqual("Faites d'abord la paix", reason);
            Assert.IsTrue(Diplomacy.Propose(s, rival, Treaty.Paix));
            Assert.IsTrue(Diplomacy.Propose(s, rival, Treaty.Commerce));
        }

        [Test]
        public void Neutre_DeclarerLaGuerre_NEstPasUneTrahison()
        {
            rival.relation = Relation.Neutre;
            Diplomacy.Meet(s, rival, null);
            float before = rival.opinion;
            Assert.IsTrue(Diplomacy.DeclareWar(s, rival));
            Assert.AreEqual(Relation.Guerre, rival.relation);
            Assert.AreEqual(0, rival.betrayals);
            Assert.AreEqual(0f, rival.distrust);
            Assert.Less(rival.opinion, before, "il le prend mal");
            Assert.IsTrue(Diplomacy.AtWar(s, player.id, rival.id));
        }

        [Test]
        public void Neutre_UnVoisinHostile_DeclareLaGuerre()
        {
            rival.relation = Relation.Neutre;
            Diplomacy.Meet(s, rival, null);
            var events = new List<string>();
            for (int i = 0; i < 5 && rival.relation == Relation.Neutre; i++)
            {
                rival.opinion = -100;
                events.AddRange(TestGame.Run(s, 60f, 1f));
            }
            Assert.AreEqual(Relation.Guerre, rival.relation);
            Assert.IsTrue(events.Any(x => x.Contains("vous déclarent la guerre")));
        }

        [Test]
        public void Neutre_UnVoisinAmical_ResteEnPaixSansSigner()
        {
            rival.relation = Relation.Neutre;
            Diplomacy.Meet(s, rival, null);
            for (int i = 0; i < 30; i++)
            {
                rival.opinion = 40;
                rival.offer = Treaty.Aucun;
                TestGame.Run(s, 60f, 2f);
                Assert.AreNotEqual(Relation.Guerre, rival.relation);
            }
        }

        // ---------------- Découverte ----------------

        [Test]
        public void SeulementLesRivauxDecouverts()
        {
            rival.opinion = 100;
            CollectionAssert.DoesNotContain(Diplomacy.Known(s), rival);
            Assert.IsFalse(Diplomacy.Propose(s, rival, Treaty.Paix));
            Assert.IsFalse(Diplomacy.Give(s, rival, 25000));

            Diplomacy.Meet(s, rival, null);
            CollectionAssert.AreEqual(new[] { rival }, Diplomacy.Known(s));
            Assert.IsTrue(Diplomacy.Give(s, rival, 25000));
        }

        [Test]
        public void RepererUnePlanete_OuvreLeContact_UneSeuleFois()
        {
            var vis = new Visibility(s);
            Assert.IsFalse(rival.met);
            Fleet(player, target); // sans planète proche, le vaisseau ne voit rien : la planète est repérée directement
            s.knownStars.Add(target.id);
            var events = new List<string>();
            vis = new Visibility(s);
            Assert.IsTrue(rival.met);
            rival.met = false;
            vis.Update(events);
            vis.Update(events);
            Assert.AreEqual(1, events.Count(x => x.Contains("Premier contact")));
        }

        [Test]
        public void RepererUneFlotte_OuvreLeContact()
        {
            Fleet(rival, home);
            new Visibility(s);
            Assert.IsTrue(rival.met);
            Assert.AreEqual(1, Diplomacy.Known(s).Count());
        }

        // ---------------- Paix et guerre ----------------

        [Test]
        public void LaPaix_ArreteLesCombats_EtLaGuerreLesReprend()
        {
            var mine = Fleet(player, target, cargo: 1);
            var theirs = Fleet(rival, target);
            var invader = Fleet(rival, home, cargo: 1);
            Assert.IsNotNull(Battle.FindEncounter(s));
            Assert.IsNotNull(GameRules.FindAssault(s));
            Assert.IsNotNull(GameRules.FindInvasion(s));

            MakePeace();
            Assert.AreEqual(target.id, invader.targetStarId, "la flotte d'invasion rentre chez elle");
            Assert.IsNull(Battle.FindEncounter(s));
            Assert.IsNull(GameRules.FindAssault(s));
            Assert.IsNull(GameRules.FindInvasion(s));

            Assert.IsTrue(Diplomacy.DeclareWar(s, rival));
            Assert.AreEqual(mine, Battle.FindEncounter(s)?.player);
            Assert.AreEqual(theirs, Battle.FindEncounter(s)?.enemy);
            Assert.IsNotNull(GameRules.FindAssault(s));
        }

        [Test]
        public void DeclarerLaGuerre_RompLesAccords_EtInquieteLesAutres()
        {
            var other = s.empires.Last(e => !e.isPlayer);
            Diplomacy.Meet(s, other, null);
            MakePeace();
            rival.trade = true;
            float theirs = rival.opinion, others = other.opinion;
            Diplomacy.DeclareWar(s, rival);
            Assert.AreEqual(Relation.Guerre, rival.relation);
            Assert.IsFalse(rival.trade);
            Assert.Less(rival.opinion, theirs);
            Assert.Less(other.opinion, others);
        }

        [Test]
        public void UnPeupleTrahi_RefuseToutPendantLongtemps()
        {
            MakePeace();
            rival.opinion = 100;
            Diplomacy.DeclareWar(s, rival);
            Assert.LessOrEqual(rival.opinion, -50);
            for (int i = 0; i < Diplomacy.DistrustMinutes - 1; i++)
            {
                rival.opinion = 100; // même s'il nous adorait, il ne nous croit plus
                TestGame.Run(s, 60f, 1f);
                Assert.IsFalse(Diplomacy.Propose(s, rival, Treaty.Paix));
                Assert.AreEqual(Treaty.Aucun, rival.offer);
            }
            var events = TestGame.Run(s, 120f, 1f);
            Assert.AreEqual(1, events.Count(x => x.Contains("trahison")));
            rival.opinion = 100;
            Assert.IsTrue(rival.relation == Relation.Paix || Diplomacy.Propose(s, rival, Treaty.Paix));

            float first = Diplomacy.DistrustMinutes;
            Diplomacy.DeclareWar(s, rival);
            Assert.AreEqual(2 * first, rival.distrust, 0.01f, "une deuxième trahison se paie plus cher");
        }

        [Test]
        public void TrahirUnAllie_EstPire()
        {
            MakePeace();
            rival.relation = Relation.Alliance;
            Diplomacy.DeclareWar(s, rival);
            Assert.Greater(rival.distrust, Diplomacy.DistrustMinutes);
        }

        [Test]
        public void LArgent_RacheteUneTrahison()
        {
            MakePeace();
            Diplomacy.DeclareWar(s, rival);
            player.money = 10000000;
            Assert.IsTrue(Diplomacy.Give(s, rival, 100000));
            Assert.AreEqual(Diplomacy.DistrustMinutes - Diplomacy.Forgiveness(rival, 100000), rival.distrust, 0.01f);
            Assert.IsFalse(Diplomacy.CanPropose(s, rival, Treaty.Paix, out _), "un seul cadeau ne suffit pas");
            int gifts = 1;
            while (!Diplomacy.CanPropose(s, rival, Treaty.Paix, out _) && gifts < 50)
            {
                Assert.IsTrue(Diplomacy.Give(s, rival, 100000));
                gifts++;
            }
            TestContext.WriteLine($"{gifts * 100}K pour racheter les {rival.name}");
            Assert.That(gifts, Is.InRange(2, 15));
        }

        [Test]
        public void EnPaix_LIaNAttaquePasLeJoueur()
        {
            // Tous les rivaux en paix et affectueux pendant une longue partie : aucune flotte d'invasion.
            foreach (var e in s.empires.Where(e => !e.isPlayer))
            {
                e.aiTimer = 0;
                e.met = true;
                e.relation = Relation.Paix;
            }
            for (int i = 0; i < 70 * 60; i++)
            {
                foreach (var e in s.empires) e.opinion = 50;
                TestGame.Run(s, 1f, 1f);
                Assert.IsFalse(s.fleets.Any(f => f.ownerId != player.id && f.CargoCount > 0 && s.Star(f.targetStarId)?.ownerId == player.id));
            }
        }

        [Test]
        public void UnRivalQuiNousDeteste_RompLaPaix_MaisPasToutDeSuite()
        {
            MakePeace();
            rival.opinion = -100;
            TestGame.Run(s, (Diplomacy.MinPeaceMinutes - 1) * 60, 1f);
            Assert.AreEqual(Relation.Paix, rival.relation);
            rival.opinion = -100;
            var events = TestGame.Run(s, 130, 1f);
            Assert.AreEqual(Relation.Guerre, rival.relation);
            Assert.IsTrue(events.Any(x => x.Contains("déclarent la guerre")));
        }

        // ---------------- Accords ----------------

        [Test]
        public void IlFautUneOpinionSuffisante_EtLaPaixDAbord()
        {
            Diplomacy.Meet(s, rival, null);
            rival.opinion = Diplomacy.Required(s, rival, Treaty.Paix) - 5;
            Assert.IsFalse(Diplomacy.Propose(s, rival, Treaty.Paix));
            rival.opinion = 100;
            Assert.IsFalse(Diplomacy.Propose(s, rival, Treaty.Commerce), "en guerre");
            Assert.IsFalse(Diplomacy.Propose(s, rival, Treaty.Alliance), "en guerre");
            Assert.IsTrue(Diplomacy.Propose(s, rival, Treaty.Paix));
            Assert.IsFalse(Diplomacy.Propose(s, rival, Treaty.Paix), "déjà signée");
            Assert.IsTrue(Diplomacy.Propose(s, rival, Treaty.Commerce));
            Assert.IsTrue(Diplomacy.Propose(s, rival, Treaty.Alliance));
            Assert.AreEqual(Relation.Alliance, rival.relation);
            Assert.IsTrue(rival.trade, "l'alliance garde le commerce");
        }

        [Test]
        public void LeCommerce_AugmenteLesRevenusDesDeux()
        {
            double mine = GameRules.NetPerMin(s, player), theirs = GameRules.NetPerMin(s, rival);
            MakePeace();
            Diplomacy.Propose(s, rival, Treaty.Commerce);
            Assert.AreEqual(mine * (1 + Diplomacy.TradeIncome), GameRules.NetPerMin(s, player), 0.1);
            Assert.AreEqual(theirs * (1 + Diplomacy.TradeIncome), GameRules.NetPerMin(s, rival), 0.1);
        }

        [Test]
        public void LAlliance_PartageLesRadars()
        {
            MakePeace();
            rival.opinion = 100;
            var vis = new Visibility(s);
            Assert.IsFalse(vis.IsKnown(target.id), "la paix ne suffit pas");
            Diplomacy.Propose(s, rival, Treaty.Alliance);
            vis.Update(null);
            Assert.IsTrue(vis.IsKnown(target.id));
        }

        [Test]
        public void UnCadeau_CouteEtPlait()
        {
            Diplomacy.Meet(s, rival, null);
            player.money = 30000;
            double theirs = rival.money;
            float before = rival.opinion;
            Assert.IsTrue(Diplomacy.Give(s, rival, 25000));
            Assert.AreEqual(5000, player.money);
            Assert.AreEqual(theirs + 25000, rival.money);
            Assert.AreEqual(before + Diplomacy.GiftEffect(rival, 25000), rival.opinion, 1e-3f);
            Assert.IsFalse(Diplomacy.Give(s, rival, 25000), "pas assez d'argent");
        }

        [Test]
        public void UnRivalAmical_FaitUnePropositon_QueLeJoueurAccepteOuRefuse()
        {
            Diplomacy.Meet(s, rival, null);
            var events = new List<string>();
            for (int i = 0; i < 60 && rival.offer == Treaty.Aucun; i++)
            {
                rival.opinion = 90;
                events.AddRange(TestGame.Run(s, 60f, 1f));
            }
            Assert.AreEqual(Treaty.Paix, rival.offer);
            Assert.IsTrue(events.Any(x => x.Contains("proposent la paix")));
            Assert.AreEqual(Relation.Guerre, rival.relation, "rien n'est signé sans réponse");
            Assert.IsTrue(Diplomacy.Answer(s, rival, true));
            Assert.AreEqual(Relation.Paix, rival.relation);

            rival.offer = Treaty.Commerce;
            Assert.IsTrue(Diplomacy.Answer(s, rival, false));
            Assert.IsFalse(rival.trade);
            Assert.AreEqual(Treaty.Aucun, rival.offer);
        }

        [Test]
        public void UnEmpireVaincu_NeNegociePlus()
        {
            MakePeace();
            Diplomacy.Propose(s, rival, Treaty.Commerce);
            foreach (var st in s.stars.Where(st => st.ownerId == rival.id)) st.ownerId = -1;
            TestGame.Run(s, 61f, 1f);
            Assert.IsFalse(rival.trade);
            Assert.IsFalse(Diplomacy.CanGive(s, rival, 25000));
        }

        [Test]
        public void PrendreUnePlanete_FacheSonProprietaire()
        {
            Diplomacy.Meet(s, rival, null);
            float before = rival.opinion;
            GameRules.Conquer(s, target, player.id, new List<UnitType> { UnitType.Blinde });
            Assert.Less(rival.opinion, before);
        }

        [Test]
        public void NumerosDesSauvegardes()
        {
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, new[] { Relation.Guerre, Relation.Paix, Relation.Alliance }.Select(r => Convert.ToInt32(r)));
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, new[] { Treaty.Aucun, Treaty.Paix, Treaty.Commerce, Treaty.Alliance }.Select(t => Convert.ToInt32(t)));
        }
    }
}
