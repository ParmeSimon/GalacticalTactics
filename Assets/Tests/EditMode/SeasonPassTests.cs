using System;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>Pass de saison : paliers, récompenses, premium, changement de saison.</summary>
    public class SeasonPassTests
    {
        static readonly DateTime InSeason1 = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        static readonly DateTime InSeason2 = new(2027, 2, 1, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void Saisons_SeSuivent_EtOntTousLeursPaliers()
        {
            Assert.AreEqual(1, Seasons.Current(InSeason1).Number);
            Assert.AreEqual(2, Seasons.Current(InSeason2).Number);
            for (int i = 1; i < Seasons.All.Count; i++) Assert.AreEqual(Seasons.All[i - 1].End, Seasons.All[i].Start, "pas de trou entre deux saisons");
            foreach (var s in Seasons.All)
            {
                Assert.AreEqual(Seasons.TierCount, s.Tiers.Count);
                Assert.IsTrue(s.Tiers.All(t => t.Premium != null), "chaque palier premium donne quelque chose");
                Assert.IsTrue(s.Tiers.Select(t => t.Premium.Cosmetic).Concat(s.Tiers.Select(t => t.Free?.Cosmetic)).Where(c => c != null)
                    .All(c => c.Exclusive && c.Season == s.Number), "les cosmétiques du pass existent dans le catalogue");
                Assert.Less(s.PremiumCrystals, Seasons.PremiumPrice, "le premium ne se rembourse pas entièrement");
                Assert.Greater(s.PremiumCrystals, Seasons.PremiumPrice / 2, "mais il en rend une bonne partie");
                Assert.LessOrEqual(s.FreeCrystals, 250, "peu de Cristaux gratuits");
                Assert.IsNotNull(s.Showcase);
                Assert.AreEqual(Rarity.Legendaire, s.Showcase.Rarity);
            }
        }

        [Test]
        public void Exclusifs_JamaisDansLesOffresDuJour()
        {
            for (int day = 0; day < 120; day++)
                Assert.IsFalse(Cosmetics.Offers(InSeason1.AddDays(day)).Any(c => c.Exclusive));
            var p = new CosmeticProfile { crystals = 99999 };
            var exclusive = Seasons.Current(InSeason1).Showcase;
            Assert.IsFalse(p.Buy(exclusive, InSeason1), "un exclusif ne s'achète pas");
        }

        [Test]
        public void Paliers_ExperienceEtRecompenses()
        {
            var p = new CosmeticProfile();
            var s = Seasons.Current(InSeason1);
            Assert.AreEqual(1, Seasons.Level(p.Season(InSeason1).xp), "palier 1 dès le départ");
            Assert.IsTrue(p.CanClaim(s, s.Tier(1), premium: false) == (s.Tier(1).Free != null));
            Assert.IsFalse(p.CanClaim(s, s.Tier(1), premium: true), "premium pas acheté");
            Assert.IsFalse(p.CanClaim(s, s.Tier(2), premium: false), "palier 2 pas atteint");

            Assert.AreEqual(1, p.AddSeasonXp(Seasons.TierXp, InSeason1));
            Assert.AreEqual(2, Seasons.Level(p.season.xp));
            int before = p.crystals;
            Assert.IsTrue(p.Claim(s, s.Tier(2), premium: false));
            Assert.AreEqual(before + s.Tier(2).Free.Crystals, p.crystals);
            Assert.IsFalse(p.Claim(s, s.Tier(2), premium: false), "pas deux fois");

            p.AddSeasonXp(999999, InSeason1);
            Assert.AreEqual(Seasons.TierCount, Seasons.Level(p.season.xp), "plafonné au dernier palier");
            p.ClaimAll(s);
            Assert.IsTrue(s.FreeCosmetics.All(p.Owns));
            Assert.IsFalse(s.PremiumCosmetics.Any(p.Owns));
        }

        [Test]
        public void Premium_DonneLesPaliersDejaAtteints_EtLeSautDePalier()
        {
            var p = new CosmeticProfile { crystals = Seasons.PremiumPrice + Seasons.TierSkipPrice };
            var s = Seasons.Current(InSeason1);
            p.AddSeasonXp(Seasons.TierXp * 5, InSeason1);
            Assert.IsTrue(p.BuyPremium(InSeason1));
            Assert.IsFalse(p.BuyPremium(InSeason1), "une seule fois");
            Assert.AreEqual(Seasons.TierSkipPrice, p.crystals);
            int got = p.ClaimAll(s);
            Assert.AreEqual(s.Tiers.Count(t => t.Level <= 6 && t.Free != null) + 6, got);
            Assert.IsTrue(p.Owns(s.Tier(1).Premium.Cosmetic));

            Assert.IsTrue(p.BuyTier(InSeason1));
            Assert.AreEqual(7, Seasons.Level(p.season.xp));
            Assert.AreEqual(0, Seasons.XpInLevel(p.season.xp), "début du palier suivant");
        }

        [Test]
        public void NouvelleSaison_DonneCeQuiRestait_PuisRepartDeZero()
        {
            var p = new CosmeticProfile();
            var s1 = Seasons.Current(InSeason1);
            p.AddSeasonXp(Seasons.TierXp * 10, InSeason1);
            int expected = s1.Tiers.Where(t => t.Level <= 11 && t.Free != null).Sum(t => t.Free.Crystals);
            var p2 = p.Season(InSeason2);
            Assert.AreEqual("s2", p2.id);
            Assert.AreEqual(0, p2.xp);
            Assert.IsFalse(p2.premium);
            Assert.AreEqual(expected, p.crystals, "les récompenses gratuites non récupérées sont données");
            Assert.IsTrue(p.Owns(s1.Tier(5).Free.Cosmetic));
        }
    }
}
