using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    public enum CosmeticCategory { Trail, FleetTint, Explosion, Nebula, Title, ShipSkin, BuildingSkin }

    public enum Rarity { Commun, Rare, Epique, Legendaire }

    /// <summary>Un cosmétique de la boutique : purement visuel, il ne change aucune règle du jeu.</summary>
    public class CosmeticDef
    {
        public string Id;
        string name, palette;
        /// <summary>Nom affiché, traduit. Cosmétiques de couleur : préfixe « Traînée {0} » et nom de la palette, traduits à part.</summary>
        public string Name { get => palette == null ? Loc.T(name) : Loc.F(name, Loc.T(palette)); set => name = value; }
        /// <summary>Nom de la palette (en français) qui remplit le {0} du nom.</summary>
        internal string Palette { set => palette = value; }
        /// <summary>Nom de la palette (en français), null pour un titre.</summary>
        public string PaletteName => palette;
        public CosmeticCategory Category;
        public Rarity Rarity;
        public Color Primary, Secondary;
        /// <summary>Numéro de la saison du pass qui le donne (0 : cosmétique de la boutique). Un exclusif ne se vend pas.</summary>
        public int Season;
        /// <summary>Donné par le pack de bienvenue : exclusif lui aussi.</summary>
        public bool Pack;
        public bool Exclusive => Season > 0 || Pack;
        public int Price => Exclusive ? 0 : Cosmetics.PriceOf(Rarity);
    }

    /// <summary>Pack de Cristaux vendu en argent réel (produit consommable de l'App Store).</summary>
    public class CrystalPack
    {
        public string ProductId;
        public int Crystals;
    }

    /// <summary>
    /// Catalogue des cosmétiques et boutique du jour : chaque jour (minuit UTC), 4 ou 5 offres de catégories différentes,
    /// les mêmes pour tous les joueurs (tirées de la date, sans serveur).
    /// </summary>
    public static class Cosmetics
    {
        public const int MinDailyOffers = 4, MaxDailyOffers = 5;

        public static readonly CrystalPack[] Packs =
        {
            new() { ProductId = "com.galacticaltactics.game.cristaux_500", Crystals = 500 },
            new() { ProductId = "com.galacticaltactics.game.cristaux_1200", Crystals = 1200 },
            new() { ProductId = "com.galacticaltactics.game.cristaux_2800", Crystals = 2800 },
            new() { ProductId = "com.galacticaltactics.game.cristaux_6500", Crystals = 6500 },
        };

        public static int PriceOf(Rarity r) => r switch
        {
            Rarity.Commun => 200,
            Rarity.Rare => 450,
            Rarity.Epique => 900,
            _ => 1600,
        };

        public static string RarityName(Rarity r) => Loc.T(r switch
        {
            Rarity.Commun => "Commun",
            Rarity.Rare => "Rare",
            Rarity.Epique => "Épique",
            _ => "Légendaire",
        });

        public static Color RarityColor(Rarity r) => r switch
        {
            Rarity.Commun => new Color(0.78f, 0.82f, 0.88f),
            Rarity.Rare => new Color(0.35f, 0.65f, 1f),
            Rarity.Epique => new Color(0.75f, 0.45f, 1f),
            _ => new Color(1f, 0.78f, 0.3f),
        };

        public static string CategoryName(CosmeticCategory c) => Loc.T(c switch
        {
            CosmeticCategory.Trail => "Traînée",
            CosmeticCategory.FleetTint => "Teinte de flotte",
            CosmeticCategory.Explosion => "Explosion",
            CosmeticCategory.Nebula => "Nébuleuse du hub",
            CosmeticCategory.Title => "Titre",
            CosmeticCategory.ShipSkin => "Skin de vaisseau",
            _ => "Skin de bâtiment",
        });

        // ---------------- Catalogue ----------------

        static readonly (string key, string name, Rarity rarity, Color primary, Color secondary)[] Palettes =
        {
            ("azur", "Azur", Rarity.Commun, new Color(0.35f, 0.7f, 1f), new Color(0.15f, 0.35f, 0.9f)),
            ("rubis", "Rubis", Rarity.Commun, new Color(1f, 0.25f, 0.3f), new Color(0.6f, 0.05f, 0.12f)),
            ("emeraude", "Émeraude", Rarity.Commun, new Color(0.2f, 0.95f, 0.55f), new Color(0.05f, 0.5f, 0.3f)),
            ("ambre", "Ambre", Rarity.Commun, new Color(1f, 0.7f, 0.2f), new Color(0.8f, 0.35f, 0.05f)),
            ("ivoire", "Ivoire", Rarity.Commun, new Color(0.95f, 0.92f, 0.82f), new Color(0.7f, 0.65f, 0.55f)),
            ("amethyste", "Améthyste", Rarity.Rare, new Color(0.7f, 0.4f, 1f), new Color(0.35f, 0.1f, 0.6f)),
            ("glace", "Glace", Rarity.Rare, new Color(0.75f, 0.95f, 1f), new Color(0.4f, 0.7f, 0.95f)),
            ("corail", "Corail", Rarity.Rare, new Color(1f, 0.5f, 0.45f), new Color(0.95f, 0.3f, 0.5f)),
            ("toxique", "Toxique", Rarity.Rare, new Color(0.65f, 1f, 0.1f), new Color(0.2f, 0.55f, 0.05f)),
            ("chrome", "Chrome", Rarity.Rare, new Color(0.85f, 0.88f, 0.92f), new Color(0.45f, 0.5f, 0.58f)),
            ("nuit", "Camouflage nocturne", Rarity.Epique, new Color(0.22f, 0.24f, 0.32f), new Color(0.35f, 0.9f, 0.6f)),
            ("neon", "Néon", Rarity.Epique, new Color(1f, 0.2f, 0.85f), new Color(0.1f, 0.95f, 1f)),
            ("aurore", "Aurore boréale", Rarity.Epique, new Color(0.3f, 1f, 0.7f), new Color(0.55f, 0.3f, 1f)),
            ("solaire", "Éruption solaire", Rarity.Epique, new Color(1f, 0.85f, 0.3f), new Color(1f, 0.3f, 0.05f)),
            ("or", "Or impérial", Rarity.Legendaire, new Color(1f, 0.8f, 0.3f), new Color(0.55f, 0.35f, 0.05f)),
            ("abysse", "Abysse", Rarity.Legendaire, new Color(0.1f, 0.25f, 0.6f), new Color(0.6f, 0.9f, 1f)),
            ("nova", "Supernova", Rarity.Legendaire, new Color(1f, 0.95f, 0.9f), new Color(1f, 0.45f, 0.9f)),
        };

        /// <summary>Catégories déclinées sur les palettes : clé de l'identifiant, format du nom ({0} : la palette).</summary>
        static readonly (CosmeticCategory category, string key, string prefix)[] ColorCategories =
        {
            (CosmeticCategory.Trail, "trail", "Traînée {0}"),
            (CosmeticCategory.FleetTint, "fleet", "Flotte {0}"),
            (CosmeticCategory.Explosion, "explosion", "Explosion {0}"),
            (CosmeticCategory.Nebula, "nebula", "Nébuleuse {0}"),
            (CosmeticCategory.ShipSkin, "ship", "Coque {0}"),
            (CosmeticCategory.BuildingSkin, "building", "Façades {0}"),
        };

        /// <summary>Chaque catégorie de couleur reprend 14 des 17 palettes (3 écartées, différentes d'une catégorie à l'autre).</summary>
        const int PalettesPerCategory = 14;

        static readonly (string key, string name, Rarity rarity)[] Titles =
        {
            ("cadet", "Cadet de l'espace", Rarity.Commun),
            ("pilote", "Pilote d'escadrille", Rarity.Commun),
            ("explorateur", "Explorateur", Rarity.Commun),
            ("capitaine", "Capitaine de frégate", Rarity.Commun),
            ("chasseur", "Chasseur d'astéroïdes", Rarity.Rare),
            ("briseur", "Briseur de blocus", Rarity.Rare),
            ("cartographe", "Cartographe stellaire", Rarity.Rare),
            ("commodore", "Commodore", Rarity.Rare),
            ("fleau", "Fléau des pirates", Rarity.Epique),
            ("amiral", "Amiral de la flotte", Rarity.Epique),
            ("stratege", "Stratège galactique", Rarity.Epique),
            ("conquerant", "Conquérant des nébuleuses", Rarity.Epique),
            ("empereur", "Empereur des étoiles", Rarity.Legendaire),
            ("legende", "Légende vivante", Rarity.Legendaire),
            ("devoreur", "Dévoreur de soleils", Rarity.Legendaire),
            ("maitre", "Maître de la galaxie", Rarity.Legendaire),
        };

        public static readonly IReadOnlyList<CosmeticDef> All = Build();
        static readonly Dictionary<string, CosmeticDef> byId = All.ToDictionary(x => x.Id);

        static List<CosmeticDef> Build()
        {
            var list = new List<CosmeticDef>();
            for (int c = 0; c < ColorCategories.Length; c++)
            {
                var (category, key, prefix) = ColorCategories[c];
                for (int p = 0; p < Palettes.Length; p++)
                {
                    if ((p + c * 3) % Palettes.Length >= PalettesPerCategory) continue;
                    var pal = Palettes[p];
                    list.Add(new CosmeticDef
                    {
                        Id = key + "_" + pal.key, Name = prefix, Palette = pal.name, Category = category, Rarity = pal.rarity,
                        Primary = pal.primary, Secondary = pal.secondary,
                    });
                }
            }
            foreach (var (key, name, rarity) in Titles)
                list.Add(new CosmeticDef
                {
                    Id = "title_" + key, Name = name, Category = CosmeticCategory.Title, Rarity = rarity,
                    Primary = RarityColor(rarity), Secondary = RarityColor(rarity),
                });
            list.AddRange(Seasons.CatalogItems(ColorCategories));
            list.AddRange(ShopOffers.WelcomeItems());
            return list;
        }

        public static CosmeticDef Get(string id) => id != null && byId.TryGetValue(id, out var d) ? d : null;

        public static CrystalPack Pack(string productId) => Packs.FirstOrDefault(p => p.ProductId == productId);

        // ---------------- Boutique du jour ----------------

        static readonly DateTime Epoch = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>Les offres du jour (UTC) : 4 ou 5 catégories différentes, un cosmétique tiré dans chacune.</summary>
        public static List<CosmeticDef> Offers(DateTime utcNow)
        {
            int day = (int)Math.Floor((utcNow - Epoch).TotalDays);
            uint rng = (uint)day * 2654435761u ^ 0x9E3779B9u;
            if (rng == 0) rng = 1;
            int count = MinDailyOffers + (int)(Next(ref rng) % (uint)(MaxDailyOffers - MinDailyOffers + 1));
            var categories = ((CosmeticCategory[])Enum.GetValues(typeof(CosmeticCategory))).ToList();
            // Mélange de Fisher-Yates, puis les premières catégories.
            for (int i = categories.Count - 1; i > 0; i--)
            {
                int j = (int)(Next(ref rng) % (uint)(i + 1));
                (categories[i], categories[j]) = (categories[j], categories[i]);
            }
            var offers = new List<CosmeticDef>();
            foreach (var c in categories.Take(count))
            {
                var pool = All.Where(x => x.Category == c && !x.Exclusive).ToList();
                offers.Add(pool[(int)(Next(ref rng) % (uint)pool.Count)]);
            }
            return offers;
        }

        /// <summary>Prochain changement des offres : minuit UTC suivant.</summary>
        public static DateTime NextRotation(DateTime utcNow) => utcNow.Date.AddDays(1);

        static uint Next(ref uint s)
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            return s;
        }
    }

    /// <summary>Progression du pass de saison (dans le profil du joueur).</summary>
    [Serializable]
    public class SeasonProgress
    {
        public string id;
        public int xp;
        public bool premium;
        /// <summary>Paliers dont la récompense gratuite / premium a été récupérée.</summary>
        public List<int> free = new(), paid = new();
        /// <summary>Ce qui a déjà rapporté de l'expérience dans chaque partie récente (on ne gagne pas deux fois la même planète).</summary>
        public List<SeasonGame> games = new();
    }

    [Serializable]
    public class SeasonGame
    {
        public string id;
        public int colonies, techs;
        public bool won;
    }

    /// <summary>Profil du joueur hors partie : Cristaux, cosmétiques possédés et équipés.</summary>
    [Serializable]
    public partial class CosmeticProfile
    {
        public int crystals;
        public List<string> owned = new();
        public List<string> equipped = new();
        /// <summary>Achats App Store déjà crédités : un achat redélivré par la boutique n'est pas compté deux fois.</summary>
        public List<string> transactions = new();

        public bool Owns(CosmeticDef d) => d != null && owned.Contains(d.Id);

        /// <summary>Races débloquées (les races gratuites n'y sont pas : on les a toujours).</summary>
        public List<string> races = new();

        public bool OwnsRace(RaceDef r) => r != null && (r.Free || races.Contains(r.Id));

        /// <summary>Débloque une race payante, pour toutes les parties (solo et en ligne).</summary>
        public bool BuyRace(RaceDef r)
        {
            if (r == null || OwnsRace(r) || crystals < r.Price) return false;
            crystals -= r.Price;
            races.Add(r.Id);
            return true;
        }

        /// <summary>Progression dans le pass de saison en cours (remise à zéro à chaque nouvelle saison).</summary>
        public SeasonProgress season = new();

        /// <summary>
        /// La progression de la saison en cours, null entre deux saisons. Nouvelle saison : les récompenses débloquées mais
        /// pas encore récupérées de la précédente sont données, puis on repart de zéro.
        /// </summary>
        public SeasonProgress Season(DateTime utcNow)
        {
            var current = Seasons.Current(utcNow);
            season ??= new SeasonProgress();
            if (current == null) return null;
            if (season.id != current.Id)
            {
                if (Seasons.Get(season.id) is { } old) ClaimAll(old);
                season = new SeasonProgress { id = current.Id };
            }
            return season;
        }

        public bool Claimed(SeasonTier t, bool premium) => (premium ? season.paid : season.free).Contains(t.Level);

        /// <summary>Vrai si la récompense peut être récupérée maintenant (palier atteint, voie premium achetée).</summary>
        public bool CanClaim(SeasonDef s, SeasonTier t, bool premium)
        {
            if (s == null || t == null || season.id != s.Id || Seasons.Level(season.xp) < t.Level || Claimed(t, premium)) return false;
            var reward = premium ? t.Premium : t.Free;
            return reward != null && (!premium || season.premium);
        }

        public bool Claim(SeasonDef s, SeasonTier t, bool premium)
        {
            if (!CanClaim(s, t, premium)) return false;
            Grant(premium ? t.Premium : t.Free);
            (premium ? season.paid : season.free).Add(t.Level);
            return true;
        }

        /// <summary>Tout ce qui est récupérable d'un coup ; le nombre de récompenses données.</summary>
        public int ClaimAll(SeasonDef s)
        {
            int n = 0;
            foreach (var t in s.Tiers)
            {
                if (Claim(s, t, false)) n++;
                if (Claim(s, t, true)) n++;
            }
            return n;
        }

        public int Claimable(SeasonDef s) => s == null ? 0 : s.Tiers.Count(t => CanClaim(s, t, false)) + s.Tiers.Count(t => CanClaim(s, t, true));

        void Grant(SeasonReward r)
        {
            crystals += r.Crystals;
            var d = r.Cosmetic;
            if (d != null && !Owns(d))
            {
                owned.Add(d.Id);
                if (Equipped(d.Category) == null) Equip(d); // rien d'équipé dans cette catégorie : on le montre tout de suite
            }
        }

        /// <summary>Débloque la voie premium de la saison en cours.</summary>
        public bool BuyPremium(DateTime utcNow)
        {
            var p = Season(utcNow);
            if (p == null || p.premium || crystals < Seasons.PremiumPrice) return false;
            crystals -= Seasons.PremiumPrice;
            p.premium = true;
            return true;
        }

        /// <summary>Passe directement au palier suivant.</summary>
        public bool BuyTier(DateTime utcNow)
        {
            var p = Season(utcNow);
            if (p == null || Seasons.Level(p.xp) >= Seasons.TierCount || crystals < Seasons.TierSkipPrice) return false;
            crystals -= Seasons.TierSkipPrice;
            p.xp = Seasons.Level(p.xp) * Seasons.TierXp;
            return true;
        }

        /// <summary>Ajoute de l'expérience de saison ; le nombre de paliers gagnés.</summary>
        public int AddSeasonXp(int xp, DateTime utcNow)
        {
            var p = Season(utcNow);
            if (p == null || xp <= 0) return 0;
            int before = Seasons.Level(p.xp);
            p.xp = Math.Min(p.xp + xp, (Seasons.TierCount - 1) * Seasons.TierXp);
            return Seasons.Level(p.xp) - before;
        }

        public CosmeticDef Equipped(CosmeticCategory c) =>
            equipped.Select(Cosmetics.Get).FirstOrDefault(d => d != null && d.Category == c);

        /// <summary>Achète un cosmétique de la boutique du jour, et l'équipe aussitôt.</summary>
        public bool Buy(CosmeticDef d, DateTime utcNow)
        {
            if (d == null || Owns(d) || crystals < d.Price || !Cosmetics.Offers(utcNow).Contains(d)) return false;
            crystals -= d.Price;
            owned.Add(d.Id);
            Equip(d);
            return true;
        }

        public void Equip(CosmeticDef d)
        {
            if (!Owns(d)) return;
            Unequip(d.Category);
            equipped.Add(d.Id);
        }

        /// <summary>Retour à l'apparence par défaut pour cette catégorie.</summary>
        public void Unequip(CosmeticCategory c) => equipped.RemoveAll(id => Cosmetics.Get(id)?.Category == c);

        /// <summary>
        /// Crédite un achat App Store (pack de Cristaux, pack de bienvenue) ; false si le produit est inconnu ou l'achat
        /// déjà crédité. Le tout premier pack de Cristaux est doublé.
        /// </summary>
        public bool Credit(string productId, string transactionId)
        {
            if (!string.IsNullOrEmpty(transactionId) && transactions.Contains(transactionId)) return false;
            var pack = Cosmetics.Pack(productId);
            if (pack != null)
            {
                crystals += FirstPackDoubled ? pack.Crystals * 2 : pack.Crystals;
                firstPackDone = true;
            }
            else if (productId == ShopOffers.WelcomeProductId) GrantWelcome();
            else return false;
            if (!string.IsNullOrEmpty(transactionId)) transactions.Add(transactionId);
            return true;
        }
    }
}
