using System;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>Offres spéciales : ensemble de la semaine, pack de bienvenue, premier achat doublé, récompenses du jour.</summary>
    public class ShopOffersTests
    {
        static readonly DateTime Monday = new(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);

        [Test]
        public void Ensemble_LeMemeToutLaSemaine_TroisObjetsAssortis_Reduit()
        {
            var b = ShopOffers.WeeklyBundle(Monday);
            Assert.AreEqual(b.Id, ShopOffers.WeeklyBundle(Monday.AddDays(6.5)).Id, "toute la semaine");
            Assert.AreEqual(Monday.Date.AddDays(7), ShopOffers.NextBundleRotation(Monday));
            Assert.AreEqual(3, b.Items.Count);
            Assert.AreEqual(1, b.Items.Select(i => i.PaletteName).Distinct().Count(), "même palette");
            Assert.IsTrue(b.Items.All(i => !i.Exclusive));
            var p = new CosmeticProfile();
            Assert.Less(ShopOffers.BundlePrice(b, p), b.FullPrice);
            Assert.AreEqual(Math.Round(b.FullPrice * 0.7 / 10) * 10, ShopOffers.BundlePrice(b, p));
            var weeks = Enumerable.Range(0, 12).Select(w => ShopOffers.WeeklyBundle(Monday.AddDays(7 * w)).Id).Distinct().Count();
            Assert.Greater(weeks, 4, "l'ensemble change d'une semaine à l'autre");
        }

        [Test]
        public void Ensemble_AchatEquipeTout_NePayeQueCeQuiManque()
        {
            var b = ShopOffers.WeeklyBundle(Monday);
            var p = new CosmeticProfile { crystals = 10000 };
            p.owned.Add(b.Items[0].Id);
            int price = ShopOffers.BundlePrice(b, p);
            Assert.AreEqual(Math.Round((b.Items[1].Price + b.Items[2].Price) * 0.7 / 10) * 10, price);
            Assert.IsTrue(p.BuyBundle(b, Monday));
            Assert.AreEqual(10000 - price, p.crystals);
            Assert.IsTrue(b.Items.All(i => p.Owns(i) && p.Equipped(i.Category) == i));
            Assert.IsFalse(p.BuyBundle(b, Monday), "déjà complet");
            Assert.IsFalse(new CosmeticProfile { crystals = 10000 }.BuyBundle(b, Monday.AddDays(7)), "plus en vente la semaine suivante");
        }

        [Test]
        public void Bienvenue_UneFois_Pendant72Heures()
        {
            var p = new CosmeticProfile();
            Assert.IsTrue(p.WelcomeAvailable(Monday));
            Assert.IsTrue(p.MarkWelcomeSeen(Monday));
            Assert.IsFalse(p.MarkWelcomeSeen(Monday.AddHours(1)), "le compte à rebours ne repart pas");
            Assert.IsTrue(p.WelcomeAvailable(Monday.AddHours(71)));
            Assert.IsFalse(p.WelcomeAvailable(Monday.AddHours(73)));

            var q = new CosmeticProfile();
            Assert.IsTrue(q.Credit(ShopOffers.WelcomeProductId, "tx-w"));
            Assert.AreEqual(ShopOffers.WelcomeCrystals, q.crystals);
            Assert.IsTrue(ShopOffers.Welcome.All(q.Owns));
            Assert.IsFalse(q.WelcomeAvailable(Monday), "acheté : plus proposé");
            Assert.IsFalse(q.Credit(ShopOffers.WelcomeProductId, "tx-w"));
            Assert.IsTrue(q.FirstPackDoubled, "le pack de bienvenue ne consomme pas le doublement");
        }

        [Test]
        public void Connexion_UnCadeauParJour_CycleDeSeptJours()
        {
            var p = new CosmeticProfile();
            int crystals = 0;
            for (int day = 0; day < 9; day++)
            {
                var now = Monday.AddDays(day * 1.5); // jours sautés : rien n'est perdu
                Assert.IsTrue(p.CanClaimLogin(now));
                Assert.AreEqual(day % 7, p.LoginSlot(now));
                Assert.IsTrue(p.ClaimLogin(now));
                Assert.IsFalse(p.ClaimLogin(now.AddMinutes(5)), "une fois par jour");
                Assert.AreEqual(day % 7, p.LoginSlot(now), "le jour qu'on vient de prendre");
                crystals += ShopOffers.Login[day % 7].crystals;
            }
            Assert.AreEqual(crystals, p.crystals);
        }

        [Test]
        public void Missions_TroisSortesDifferentes_AvancentPuisSeRecuperent()
        {
            var missions = ShopOffers.Missions(Monday);
            Assert.AreEqual(3, missions.Count);
            Assert.AreEqual(3, missions.Select(m => m.Kind).Distinct().Count());
            CollectionAssert.AreEqual(missions, ShopOffers.Missions(Monday.AddHours(10)), "les mêmes toute la journée");

            var p = new CosmeticProfile();
            var m = missions[0];
            Assert.IsFalse(p.Progress(m.Kind, m.Target - 1, Monday));
            Assert.IsFalse(p.CanClaimMission(0, Monday));
            Assert.IsTrue(p.Progress(m.Kind, 5, Monday), "accomplie");
            Assert.AreEqual(m.Target, p.Missions(Monday).progress[0], "plafonnée à l'objectif");
            Assert.AreEqual(1, p.DailyClaimable(Monday) - 1, "connexion + une mission");
            Assert.IsTrue(p.ClaimMission(0, Monday));
            Assert.IsFalse(p.ClaimMission(0, Monday));
            Assert.AreEqual(ShopOffers.MissionCrystals, p.crystals);
            Assert.AreEqual(0, p.Missions(Monday.AddDays(1)).progress.Sum(), "nouvelles missions le lendemain");
        }
    }
}
