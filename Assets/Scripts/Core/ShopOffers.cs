using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>Ensemble de la semaine : traînée, coque et explosion d'une même palette, moins chers ensemble.</summary>
    public class BundleDef
    {
        public string Id;
        public string PaletteName;
        public List<CosmeticDef> Items;
        public string Name => Loc.F("Ensemble {0}", Loc.T(PaletteName));
        public int FullPrice => Items.Sum(i => i.Price);
    }

    public enum MissionKind { PlayMinutes, Colonies, Research, Buildings, Ships }

    /// <summary>Mission du jour : un objectif à atteindre en partie (solo ou en ligne).</summary>
    public class MissionDef
    {
        public MissionKind Kind;
        public int Target;
        internal string text;
        public string Text => Loc.F(text, Target);
    }

    /// <summary>
    /// Offres en plus des offres du jour : pack de bienvenue (argent réel, une fois, pendant 72 h), ensemble de la semaine
    /// (en Cristaux, -30 %), récompense de connexion (7 jours qui se suivent sans se perdre) et 3 missions du jour.
    /// Tout est tiré de la date : les mêmes offres pour tous les joueurs, sans serveur.
    /// </summary>
    public static class ShopOffers
    {
        // ---------------- Pack de bienvenue ----------------

        public const string WelcomeProductId = "com.galacticaltactics.game.pack_bienvenue";
        public const int WelcomeCrystals = 1500;
        public const int WelcomeHours = 72;
        /// <summary>Valeur affichée (prix en Cristaux de ce qu'il contient, pour le bandeau de réduction).</summary>
        public const int WelcomeDiscount = 80;

        static readonly Color PioneerPrimary = new(0.25f, 0.95f, 0.85f), PioneerSecondary = new(1f, 0.72f, 0.28f);

        internal static IEnumerable<CosmeticDef> WelcomeItems()
        {
            yield return new CosmeticDef
            {
                Id = "pack_ship_pionnier", Name = "Coque {0}", Palette = "Pionnier", Category = CosmeticCategory.ShipSkin,
                Rarity = Rarity.Legendaire, Primary = PioneerPrimary, Secondary = PioneerSecondary, Pack = true,
            };
            yield return new CosmeticDef
            {
                Id = "pack_trail_pionnier", Name = "Traînée {0}", Palette = "Pionnier", Category = CosmeticCategory.Trail,
                Rarity = Rarity.Epique, Primary = PioneerPrimary, Secondary = PioneerSecondary, Pack = true,
            };
            yield return new CosmeticDef
            {
                Id = "pack_title_pionnier", Name = "Pionnier de la galaxie", Category = CosmeticCategory.Title,
                Rarity = Rarity.Legendaire, Primary = PioneerSecondary, Secondary = PioneerPrimary, Pack = true,
            };
        }

        public static IEnumerable<CosmeticDef> Welcome => Cosmetics.All.Where(c => c.Pack);

        // ---------------- Ensemble de la semaine ----------------

        public const float BundleDiscount = 0.3f;
        static readonly DateTime MondayEpoch = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc); // un lundi
        static readonly string[] BundleKeys = { "trail", "ship", "explosion" };

        public static int Week(DateTime utcNow) => (int)Math.Floor((utcNow - MondayEpoch).TotalDays / 7);

        public static DateTime NextBundleRotation(DateTime utcNow) => MondayEpoch.AddDays(7 * (Week(utcNow) + 1));

        public static BundleDef WeeklyBundle(DateTime utcNow)
        {
            var palettes = Cosmetics.All.Where(c => !c.Exclusive && c.PaletteName != null)
                .GroupBy(c => c.Id.Substring(c.Id.IndexOf('_') + 1))
                .Where(g => BundleKeys.All(k => g.Any(c => c.Id == k + "_" + g.Key)))
                .OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
            uint rng = (uint)Week(utcNow) * 2246822519u ^ 0x85EBCA6Bu;
            rng ^= rng >> 15;
            rng *= 2654435761u;
            rng ^= rng >> 13;
            var group = palettes[(int)(rng % (uint)palettes.Count)];
            return new BundleDef
            {
                Id = "bundle_" + group.Key,
                PaletteName = group.First().PaletteName,
                Items = BundleKeys.Select(k => group.First(c => c.Id == k + "_" + group.Key)).ToList(),
            };
        }

        /// <summary>Prix pour ce joueur : ce qui lui manque encore, avec la réduction (arrondi à 10).</summary>
        public static int BundlePrice(BundleDef b, CosmeticProfile p)
        {
            int missing = b.Items.Where(i => !p.Owns(i)).Sum(i => i.Price);
            return (int)(Math.Round(missing * (1f - BundleDiscount) / 10f) * 10);
        }

        // ---------------- Connexion quotidienne ----------------

        // Cristaux gratuits volontairement rares (≈ 95 par semaine) : surtout de l'expérience de saison, un peu de Cristaux.
        public static readonly (int crystals, int xp)[] Login =
        {
            (10, 0), (0, 150), (15, 0), (0, 250), (20, 0), (0, 400), (50, 250),
        };

        public static string Day(DateTime utcNow) => utcNow.ToString("yyyy-MM-dd");

        public static DateTime NextDay(DateTime utcNow) => utcNow.Date.AddDays(1);

        // ---------------- Missions du jour ----------------

        public const int MissionCount = 3;
        public const int MissionCrystals = 5, MissionXp = 300; // les missions font surtout avancer le pass

        static readonly MissionDef[] Pool =
        {
            new() { Kind = MissionKind.PlayMinutes, Target = 15, text = "Jouer {0} minutes" },
            new() { Kind = MissionKind.PlayMinutes, Target = 30, text = "Jouer {0} minutes" },
            new() { Kind = MissionKind.Colonies, Target = 1, text = "Gagner {0} planète (colonie ou conquête)" },
            new() { Kind = MissionKind.Colonies, Target = 2, text = "Gagner {0} planètes (colonies ou conquêtes)" },
            new() { Kind = MissionKind.Research, Target = 1, text = "Terminer {0} recherche" },
            new() { Kind = MissionKind.Research, Target = 2, text = "Terminer {0} recherches" },
            new() { Kind = MissionKind.Buildings, Target = 4, text = "Construire {0} bâtiments" },
            new() { Kind = MissionKind.Buildings, Target = 8, text = "Construire {0} bâtiments" },
            new() { Kind = MissionKind.Ships, Target = 5, text = "Produire {0} vaisseaux" },
            new() { Kind = MissionKind.Ships, Target = 10, text = "Produire {0} vaisseaux" },
        };

        /// <summary>Les 3 missions du jour (UTC) : trois sortes d'objectifs différentes.</summary>
        public static List<MissionDef> Missions(DateTime utcNow)
        {
            int day = (int)Math.Floor((utcNow - MondayEpoch).TotalDays);
            uint rng = (uint)day * 2654435761u ^ 0x27D4EB2Fu;
            if (rng == 0) rng = 1;
            var kinds = ((MissionKind[])Enum.GetValues(typeof(MissionKind))).ToList();
            for (int i = kinds.Count - 1; i > 0; i--)
            {
                int j = (int)(Next(ref rng) % (uint)(i + 1));
                (kinds[i], kinds[j]) = (kinds[j], kinds[i]);
            }
            return kinds.Take(MissionCount).Select(k =>
            {
                var options = Pool.Where(m => m.Kind == k).ToList();
                return options[(int)(Next(ref rng) % (uint)options.Count)];
            }).ToList();
        }

        static uint Next(ref uint s)
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            return s;
        }
    }

    /// <summary>Connexion et missions du jour (dans le profil du joueur).</summary>
    [Serializable]
    public class DailyProgress
    {
        /// <summary>Dernier jour (UTC) où la récompense de connexion a été prise, et combien en tout.</summary>
        public string loginDay;
        public int logins;
        /// <summary>Jour des missions en cours, avancement et missions déjà récompensées.</summary>
        public string missionDay;
        public List<int> progress = new();
        public List<bool> claimed = new();
    }

    public partial class CosmeticProfile
    {
        public bool firstPackDone, welcomeBought;
        /// <summary>Première fois que le pack de bienvenue a été montré (début de ses 72 h).</summary>
        public string welcomeSeen;
        public DailyProgress daily = new();

        public bool FirstPackDoubled => !firstPackDone;

        // ---------------- Pack de bienvenue ----------------

        /// <summary>Fin de l'offre de bienvenue (null si jamais montrée). La montrer lance le compte à rebours.</summary>
        public DateTime? WelcomeEnds => DateTime.TryParse(welcomeSeen, null, System.Globalization.DateTimeStyles.RoundtripKind, out var seen)
            ? seen.AddHours(ShopOffers.WelcomeHours) : null;

        public bool WelcomeAvailable(DateTime utcNow) => !welcomeBought && (WelcomeEnds == null || utcNow < WelcomeEnds.Value);

        /// <summary>Vrai si c'est la première fois (le profil est à enregistrer).</summary>
        public bool MarkWelcomeSeen(DateTime utcNow)
        {
            if (!string.IsNullOrEmpty(welcomeSeen) || welcomeBought) return false;
            welcomeSeen = utcNow.ToString("o");
            return true;
        }

        void GrantWelcome()
        {
            crystals += ShopOffers.WelcomeCrystals;
            welcomeBought = true;
            foreach (var d in ShopOffers.Welcome)
                if (!Owns(d))
                {
                    owned.Add(d.Id);
                    Equip(d);
                }
        }

        // ---------------- Ensemble de la semaine ----------------

        public bool BuyBundle(BundleDef b, DateTime utcNow)
        {
            if (b == null || b.Id != ShopOffers.WeeklyBundle(utcNow).Id) return false;
            int price = ShopOffers.BundlePrice(b, this);
            if (b.Items.All(Owns) || crystals < price) return false;
            crystals -= price;
            foreach (var d in b.Items)
            {
                if (!Owns(d)) owned.Add(d.Id);
                Equip(d);
            }
            return true;
        }

        // ---------------- Connexion quotidienne ----------------

        DailyProgress Daily => daily ??= new DailyProgress();

        public bool CanClaimLogin(DateTime utcNow) => Daily.loginDay != ShopOffers.Day(utcNow);

        /// <summary>Jour du cycle de 7 qui sera donné (ou vient de l'être aujourd'hui), de 0 à 6.</summary>
        public int LoginSlot(DateTime utcNow) => (CanClaimLogin(utcNow) ? Daily.logins : Daily.logins - 1 + 7) % 7;

        public bool ClaimLogin(DateTime utcNow)
        {
            if (!CanClaimLogin(utcNow)) return false;
            var (c, xp) = ShopOffers.Login[Daily.logins % 7];
            crystals += c;
            AddSeasonXp(xp, utcNow);
            Daily.loginDay = ShopOffers.Day(utcNow);
            Daily.logins++;
            return true;
        }

        // ---------------- Missions du jour ----------------

        /// <summary>Avancement des missions du jour (remis à zéro chaque jour).</summary>
        public DailyProgress Missions(DateTime utcNow)
        {
            var d = Daily;
            string today = ShopOffers.Day(utcNow);
            if (d.missionDay != today || d.progress.Count != ShopOffers.MissionCount || d.claimed.Count != ShopOffers.MissionCount)
            {
                d.missionDay = today;
                d.progress = Enumerable.Repeat(0, ShopOffers.MissionCount).ToList();
                d.claimed = Enumerable.Repeat(false, ShopOffers.MissionCount).ToList();
            }
            return d;
        }

        /// <summary>Fait avancer les missions de cette sorte ; vrai si l'une vient d'être accomplie.</summary>
        public bool Progress(MissionKind kind, int amount, DateTime utcNow)
        {
            if (amount <= 0) return false;
            var d = Missions(utcNow);
            var list = ShopOffers.Missions(utcNow);
            bool done = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Kind != kind || d.progress[i] >= list[i].Target) continue;
                d.progress[i] = Math.Min(list[i].Target, d.progress[i] + amount);
                done |= d.progress[i] >= list[i].Target;
            }
            return done;
        }

        public bool CanClaimMission(int i, DateTime utcNow)
        {
            var d = Missions(utcNow);
            var list = ShopOffers.Missions(utcNow);
            return i >= 0 && i < list.Count && !d.claimed[i] && d.progress[i] >= list[i].Target;
        }

        public bool ClaimMission(int i, DateTime utcNow)
        {
            if (!CanClaimMission(i, utcNow)) return false;
            daily.claimed[i] = true;
            crystals += ShopOffers.MissionCrystals;
            AddSeasonXp(ShopOffers.MissionXp, utcNow);
            return true;
        }

        /// <summary>Récompenses quotidiennes à prendre (connexion + missions accomplies).</summary>
        public int DailyClaimable(DateTime utcNow) =>
            (CanClaimLogin(utcNow) ? 1 : 0) + Enumerable.Range(0, ShopOffers.MissionCount).Count(i => CanClaimMission(i, utcNow));
    }
}
