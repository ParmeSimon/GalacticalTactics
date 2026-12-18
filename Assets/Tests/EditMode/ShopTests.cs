using System;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>Boutique : catalogue de cosmétiques, offres du jour, achats en Cristaux et packs payés.</summary>
    public class ShopTests
    {
        static readonly DateTime Day = new(2026, 12, 17, 15, 0, 0, DateTimeKind.Utc);

        [Test]
        public void Catalogue_CentCosmetiques_IdentifiantsUniques_ToutesCategories()
        {
            Assert.AreEqual(100, Cosmetics.All.Count(x => !x.Exclusive), "boutique");
            Assert.AreEqual(20 * Seasons.All.Count, Cosmetics.All.Count(x => x.Season > 0), "pass de saison : 20 exclusifs par saison");
            Assert.AreEqual(3, Cosmetics.All.Count(x => x.Pack), "pack de bienvenue");
            Assert.AreEqual(Cosmetics.All.Count, Cosmetics.All.Select(x => x.Id).Distinct().Count());
            foreach (CosmeticCategory c in Enum.GetValues(typeof(CosmeticCategory)))
                Assert.Greater(Cosmetics.All.Count(x => x.Category == c), Cosmetics.MaxDailyOffers, c.ToString());
        }

        [Test]
        public void OffresDuJour_QuatreOuCinqCategoriesDifferentes_MemesToutLeJour()
        {
            var offers = Cosmetics.Offers(Day);
            Assert.That(offers.Count, Is.InRange(Cosmetics.MinDailyOffers, Cosmetics.MaxDailyOffers));
            Assert.AreEqual(offers.Count, offers.Select(x => x.Category).Distinct().Count());
            CollectionAssert.AreEqual(offers, Cosmetics.Offers(Day.Date));
            CollectionAssert.AreEqual(offers, Cosmetics.Offers(Day.Date.AddDays(1).AddTicks(-1)));
        }

        [Test]
        public void OffresDuJour_ChangentChaqueJour_EtFinissentParToutMontrer()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            var counts = new System.Collections.Generic.HashSet<int>();
            int changes = 0;
            var previous = Cosmetics.Offers(Day);
            for (int d = 1; d <= 365; d++)
            {
                var offers = Cosmetics.Offers(Day.AddDays(d));
                if (!offers.SequenceEqual(previous)) changes++;
                foreach (var o in offers) seen.Add(o.Id);
                counts.Add(offers.Count);
                previous = offers;
            }
            Assert.Greater(changes, 360);
            CollectionAssert.AreEquivalent(new[] { Cosmetics.MinDailyOffers, Cosmetics.MaxDailyOffers }, counts);
            Assert.Greater(seen.Count, 90, "presque tout le catalogue passe en boutique en un an");
            Assert.AreEqual(Day.Date.AddDays(1), Cosmetics.NextRotation(Day));
        }

        [Test]
        public void Achat_SeulementDansLaBoutiqueDuJour_UneFois_EtEquipe()
        {
            var offer = Cosmetics.Offers(Day)[0];
            var notOffered = Cosmetics.All.First(x => !Cosmetics.Offers(Day).Contains(x));
            var p = new CosmeticProfile { crystals = offer.Price + notOffered.Price };

            Assert.IsFalse(p.Buy(notOffered, Day), "pas en boutique aujourd'hui");
            Assert.IsTrue(p.Buy(offer, Day));
            Assert.AreEqual(notOffered.Price, p.crystals);
            Assert.AreSame(offer, p.Equipped(offer.Category));
            Assert.IsFalse(p.Buy(offer, Day), "déjà possédé");
            Assert.AreEqual(notOffered.Price, p.crystals);
        }

        [Test]
        public void Achat_SansAssezDeCristaux_Refuse()
        {
            var offer = Cosmetics.Offers(Day)[0];
            var p = new CosmeticProfile { crystals = offer.Price - 1 };
            Assert.IsFalse(p.Buy(offer, Day));
            Assert.AreEqual(offer.Price - 1, p.crystals);
            Assert.IsFalse(p.Owns(offer));
        }

        [Test]
        public void Equiper_UnSeulParCategorie_EtRetourParDefaut()
        {
            var two = Cosmetics.All.Where(x => x.Category == CosmeticCategory.Trail).Take(2).ToList();
            var p = new CosmeticProfile();
            p.owned.AddRange(two.Select(x => x.Id));
            p.Equip(two[0]);
            p.Equip(two[1]);
            Assert.AreSame(two[1], p.Equipped(CosmeticCategory.Trail));
            Assert.AreEqual(1, p.equipped.Count);
            p.Unequip(CosmeticCategory.Trail);
            Assert.IsNull(p.Equipped(CosmeticCategory.Trail));

            var notOwned = Cosmetics.All.First(x => x.Category == CosmeticCategory.Title);
            p.Equip(notOwned);
            Assert.IsNull(p.Equipped(CosmeticCategory.Title), "on n'équipe que ce qu'on possède");
        }

        [Test]
        public void PackDeCristaux_CrediteUneSeuleFoisParAchat()
        {
            var pack = Cosmetics.Packs[1];
            var p = new CosmeticProfile();
            Assert.IsTrue(p.Credit(pack.ProductId, "tx-1"));
            Assert.IsFalse(p.Credit(pack.ProductId, "tx-1"), "achat redélivré par la boutique");
            Assert.IsTrue(p.Credit(pack.ProductId, "tx-2"));
            Assert.IsFalse(p.Credit("produit_inconnu", "tx-3"));
            Assert.AreEqual(pack.Crystals * 3, p.crystals, "le tout premier pack est doublé");
        }
    }
}
