using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>Récompense d'un palier du pass : des Cristaux, ou un cosmétique exclusif de la saison.</summary>
    public class SeasonReward
    {
        public int Crystals;
        public string CosmeticId;
        public CosmeticDef Cosmetic => Cosmetics.Get(CosmeticId);
    }

    /// <summary>Un palier : une récompense pour tous (Free, parfois rien) et une pour le pass premium.</summary>
    public class SeasonTier
    {
        public int Level;
        public SeasonReward Free, Premium;
    }

    /// <summary>
    /// Une saison du pass : un thème, des dates (UTC) et ses 40 paliers. Ses cosmétiques n'existent que dans ce pass :
    /// ils ne reviennent jamais dans les offres du jour.
    /// </summary>
    public class SeasonDef
    {
        public int Number;
        public string Id => "s" + Number;
        internal string name;
        public string Name => Loc.T(name);
        public DateTime Start, End;
        public Color Primary, Secondary;
        public List<SeasonTier> Tiers;
        /// <summary>Palettes du thème (rare, épique, légendaire) et titres (rare, épique, légendaire), en français.</summary>
        internal (string name, Color primary, Color secondary)[] palettes;
        internal string[] titles;

        public SeasonTier Tier(int level) => Tiers.FirstOrDefault(t => t.Level == level);
        public int FreeCrystals => Tiers.Sum(t => t.Free?.Crystals ?? 0);
        public int PremiumCrystals => Tiers.Sum(t => t.Premium?.Crystals ?? 0);
        public IEnumerable<CosmeticDef> FreeCosmetics => Tiers.Select(t => t.Free?.Cosmetic).Where(c => c != null);
        public IEnumerable<CosmeticDef> PremiumCosmetics => Tiers.Select(t => t.Premium?.Cosmetic).Where(c => c != null);
        public CosmeticDef Showcase => Tier(Seasons.TierCount).Premium.Cosmetic; // la récompense finale, mise en avant
    }

    /// <summary>
    /// Pass de saison : on gagne de l'expérience en jouant (solo et en ligne), chaque palier débloque une récompense.
    /// Voie gratuite pour tous ; voie premium achetée en Cristaux, qui en rend une partie (les deux tiers) si on la finit.
    /// Les saisons se suivent (dates fixes, les mêmes pour tous les joueurs).
    /// </summary>
    public static class Seasons
    {
        public const int TierCount = 40;
        public const int TierXp = 800;
        public const int PremiumPrice = 950;
        public const int TierSkipPrice = 150;

        // Expérience gagnée. Durées en temps réel de jeu (pas en pause).
        public const int XpPerMinute = 10;
        public const int XpColony = 100;          // nouvelle planète (record de la partie battu)
        public const int XpResearch = 75;         // technologie terminée
        public const int XpSoloVictory = 800;     // plus aucun empire rival
        public const int XpOnlineGame = 300;      // partie en ligne terminée
        public const int XpOnlineVictory = 700;   // en plus, pour le dernier debout

        /// <summary>Paliers des cosmétiques : (palier, catégorie, rang de la palette 0 rare / 1 épique / 2 légendaire). Titre : clé « title ».</summary>
        static readonly (int tier, string key, int rank)[] FreeCosmetics =
        {
            (5, "fleet", 0), (12, "trail", 0), (20, "title", 0), (28, "nebula", 0), (36, "building", 0),
        };

        static readonly (int tier, string key, int rank)[] PremiumCosmetics =
        {
            (1, "ship", 0), (3, "explosion", 0), (6, "trail", 1), (9, "fleet", 1), (11, "title", 1), (14, "nebula", 1),
            (17, "explosion", 1), (19, "building", 1), (22, "ship", 1), (25, "trail", 2), (29, "nebula", 2), (32, "fleet", 2),
            (35, "explosion", 2), (38, "title", 2), (40, "ship", 2),
        };

        static readonly int[] FreeCrystalTiers = { 2, 8, 15, 23, 31, 38 };
        // Voie gratuite : 200 Cristaux par saison. Premium : 625, il rend les deux tiers de son prix (pas plus).
        const int FreeCrystals = 25, FreeFinalCrystals = 50, PremiumCrystals = 25;
        static readonly string[] RankKeys = { "r", "e", "l" }; // avant All : les champs statiques s'initialisent dans l'ordre

        public static readonly IReadOnlyList<SeasonDef> All = new List<SeasonDef>
        {
            Make(1, "Éclipse", new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 1, 26, 0, 0, 0, DateTimeKind.Utc),
                new Color(1f, 0.72f, 0.28f), new Color(0.16f, 0.1f, 0.28f),
                new[]
                {
                    ("Pénombre", new Color(0.62f, 0.55f, 0.85f), new Color(0.18f, 0.14f, 0.32f)),
                    ("Couronne solaire", new Color(1f, 0.72f, 0.25f), new Color(0.35f, 0.12f, 0.05f)),
                    ("Éclipse totale", new Color(1f, 0.9f, 0.62f), new Color(0.12f, 0.05f, 0.22f)),
                },
                new[] { "Veilleur de l'ombre", "Chasseur d'éclipses", "Seigneur de l'Éclipse" }),
            Make(2, "Givre astral", new DateTime(2027, 1, 26, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 3, 9, 0, 0, 0, DateTimeKind.Utc),
                new Color(0.6f, 0.92f, 1f), new Color(0.12f, 0.22f, 0.5f),
                new[]
                {
                    ("Givre", new Color(0.72f, 0.9f, 1f), new Color(0.3f, 0.5f, 0.8f)),
                    ("Cristal de glace", new Color(0.5f, 1f, 1f), new Color(0.2f, 0.3f, 0.9f)),
                    ("Zéro absolu", new Color(0.95f, 1f, 1f), new Color(0.25f, 0.55f, 1f)),
                },
                new[] { "Marcheur du givre", "Briseur de glaces", "Souverain du zéro absolu" }),
        };

        /// <summary>La saison en cours, ou null entre deux saisons.</summary>
        public static SeasonDef Current(DateTime utcNow) => All.FirstOrDefault(s => utcNow >= s.Start && utcNow < s.End);

        public static SeasonDef Get(string id) => All.FirstOrDefault(s => s.Id == id);

        /// <summary>Palier atteint avec cette expérience (1 dès le départ, TierCount au plus).</summary>
        public static int Level(int xp) => Math.Min(TierCount, 1 + Math.Max(0, xp) / TierXp);

        /// <summary>Expérience dans le palier en cours (0..TierXp), TierXp au dernier palier.</summary>
        public static int XpInLevel(int xp) => Level(xp) >= TierCount ? TierXp : Math.Max(0, xp) % TierXp;

        static SeasonDef Make(int number, string name, DateTime start, DateTime end, Color primary, Color secondary,
            (string, Color, Color)[] palettes, string[] titles)
        {
            var s = new SeasonDef
            {
                Number = number, name = name, Start = start, End = end, Primary = primary, Secondary = secondary,
                palettes = palettes, titles = titles, Tiers = new List<SeasonTier>(),
            };
            for (int level = 1; level <= TierCount; level++)
            {
                var tier = new SeasonTier { Level = level };
                var free = FreeCosmetics.Where(c => c.tier == level).Select(c => CosmeticId(s, c.key, c.rank)).FirstOrDefault();
                if (free != null) tier.Free = new SeasonReward { CosmeticId = free };
                else if (level == TierCount) tier.Free = new SeasonReward { Crystals = FreeFinalCrystals };
                else if (FreeCrystalTiers.Contains(level)) tier.Free = new SeasonReward { Crystals = FreeCrystals };
                var paid = PremiumCosmetics.Where(c => c.tier == level).Select(c => CosmeticId(s, c.key, c.rank)).FirstOrDefault();
                tier.Premium = paid != null ? new SeasonReward { CosmeticId = paid } : new SeasonReward { Crystals = PremiumCrystals };
                s.Tiers.Add(tier);
            }
            return s;
        }

        static string CosmeticId(SeasonDef s, string key, int rank) => $"{s.Id}_{key}_{RankKeys[rank]}";

        static Rarity RankRarity(int rank) => rank switch { 0 => Rarity.Rare, 1 => Rarity.Epique, _ => Rarity.Legendaire };

        /// <summary>Les cosmétiques de toutes les saisons (ajoutés au catalogue par Cosmetics, hors offres du jour).</summary>
        internal static IEnumerable<CosmeticDef> CatalogItems(IReadOnlyList<(CosmeticCategory category, string key, string prefix)> categories)
        {
            foreach (var s in All)
            {
                var used = FreeCosmetics.Concat(PremiumCosmetics).Select(c => (c.key, c.rank)).Distinct();
                foreach (var (key, rank) in used)
                {
                    var rarity = RankRarity(rank);
                    if (key == "title")
                    {
                        yield return new CosmeticDef
                        {
                            Id = CosmeticId(s, key, rank), Name = s.titles[rank], Category = CosmeticCategory.Title, Rarity = rarity,
                            Primary = s.palettes[rank].primary, Secondary = s.palettes[rank].secondary, Season = s.Number,
                        };
                        continue;
                    }
                    var cat = categories.First(c => c.key == key);
                    var pal = s.palettes[rank];
                    yield return new CosmeticDef
                    {
                        Id = CosmeticId(s, key, rank), Name = cat.prefix, Palette = pal.name, Category = cat.category, Rarity = rarity,
                        Primary = pal.primary, Secondary = pal.secondary, Season = s.Number,
                    };
                }
            }
        }
    }
}
