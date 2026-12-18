using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>Un besoin des habitants d'une planète : ce qui est fourni face à ce qui est demandé.</summary>
    public struct Need
    {
        public string Name;
        public string Detail;          // ce qui est fourni / demandé, lisible
        public bool Met;
        public float Penalty;          // moral perdu à cause de ce besoin
        public BuildingType Fix;       // bâtiment qui règle le problème
    }

    /// <summary>État de fonctionnement d'une planète, recalculé à la demande.</summary>
    public struct PlanetStats
    {
        public double WorkersAvailable, WorkersNeeded;
        public int EnergyProduced, EnergyNeeded;
        public float WorkerRatio;      // part des emplois pourvus (0..1)
        public float EnergyRatio;      // part de l'énergie fournie (0..1)
        public float Efficiency;       // rendement des bâtiments qui consomment de l'énergie (0..1)
        public double Housing, Food, Health, Security, Fire;
        public float MoraleBonus;

        /// <summary>Habitants sans emploi, disponibles pour de nouveaux bâtiments (négatif : il en manque).</summary>
        public double FreeWorkers => WorkersAvailable - WorkersNeeded;
        /// <summary>Énergie en trop (négatif : il en manque).</summary>
        public int FreeEnergy => EnergyProduced - EnergyNeeded;
    }

    /// <summary>Palier d'impôt : nom, taux et effet sur le moral.</summary>
    public readonly struct TaxLevel
    {
        readonly string name;
        public string Name => Loc.T(name);
        public readonly int Rate;      // % prélevé
        public readonly float Morale;  // effet sur le moral
        public TaxLevel(string name, int rate, float morale) { this.name = name; Rate = rate; Morale = morale; }
    }

    /// <summary>
    /// Habitants, moral, besoins et impôts des planètes.
    /// L'argent vient surtout des impôts : plus il y a d'habitants et plus les impôts sont hauts, plus la planète rapporte.
    /// Les habitants ont des besoins (logement, nourriture, santé, sécurité, secours) couverts par des bâtiments ;
    /// ces bâtiments emploient des habitants et consomment de l'énergie. Un besoin non couvert, ou des impôts
    /// trop lourds, font baisser le moral ; un moral bas réduit les impôts perçus, fait fuir la population,
    /// et sous le seuil d'émeute plus aucun impôt n'est perçu.
    /// </summary>
    public static class Population
    {
        // ---- Équilibrage ----
        public const double CapitalStart = 5_000_000;     // habitants de la capitale au départ
        public const double Colonists = 200_000;          // habitants apportés par un vaisseau colon
        public const double CapacityBase = 10_000_000;    // taille maximale à démographie 100 %
        public const double CapitalCapacityBonus = 1.5;
        public const double GrowthPerMin = 0.10;          // croissance max. par minute (démographie 100 %, moral 100)
        public const double TaxIncomePerMillion = 140;    // € / min pour 1 M d'habitants et 1 % d'impôt
        public const double WorkforceShare = 0.5;         // part des habitants qui peuvent travailler
        public const double ArmoredSecurity = 500_000;    // un blindé en garnison assure la sécurité de 500 000 hab.
        public const float MoraleBase = 65f;
        public const float MoraleStart = 65f;
        public const float MoraleSpeedPerMin = 8f;        // vitesse à laquelle le moral rejoint sa valeur cible
        public const float NeedPenaltyMax = 15f;          // pénurie grave de logement, nourriture, santé, sécurité
        public const float SupportPenaltyMax = 8f;        // manque d'énergie ou de main-d'œuvre
        public const float CommercePenalty = 2f;          // moral perdu : 2 x (poids total des commerces)² — 2, 8, 18, 32 points pour 1 à 4 centres
        public const float RiotMorale = 20f;              // en dessous : émeutes, plus aucun impôt perçu
        public const float GrowthMorale = 35f;            // en dessous : la population diminue

        public static readonly TaxLevel[] TaxLevels =
        {
            new("Aucun", 0, 20),
            new("Très bas", 5, 14),
            new("Bas", 10, 9),
            new("Léger", 15, 4),
            new("Modéré", 20, 0),
            new("Élevé", 25, -6),
            new("Très élevé", 30, -13),
            new("Écrasant", 40, -24),
            new("Exploitation", 50, -38),
        };
        public const int TaxDefault = 4;

        public static TaxLevel Tax(StarData st) => TaxLevels[Mathf.Clamp(st.taxLevel, 0, TaxLevels.Length - 1)];

        /// <summary>Taille maximale de la population (selon la démographie).</summary>
        public static double Capacity(StarData st) =>
            CapacityBase * st.demography / 100.0 * (st.isCapital ? CapitalCapacityBonus : 1.0);

        public static PlanetStats Stats(StarData st)
        {
            var p = new PlanetStats { WorkersAvailable = st.population * WorkforceShare };
            foreach (var b in st.buildings)
            {
                var d = GameConfig.Buildings[b];
                p.WorkersNeeded += d.Workers;
                if (d.Energy < 0) p.EnergyNeeded -= d.Energy;
            }
            p.WorkerRatio = p.WorkersNeeded <= 0 ? 1f : (float)Math.Min(1.0, p.WorkersAvailable / p.WorkersNeeded);

            float produced = 0;
            foreach (var b in st.buildings)
            {
                var d = GameConfig.Buildings[b];
                if (d.Energy > 0) produced += d.Energy * p.WorkerRatio;
            }
            p.EnergyProduced = Mathf.FloorToInt(produced + 0.001f);
            p.EnergyRatio = p.EnergyNeeded <= 0 ? 1f : Mathf.Min(1f, produced / p.EnergyNeeded);
            p.Efficiency = p.WorkerRatio * p.EnergyRatio;

            p.Security = st.armored * ArmoredSecurity * Research.ArmorMultiplier(st.ownerId) * RaceCatalog.OfOwner(st).GarrisonMultiplier;
            foreach (var b in st.buildings)
            {
                var d = GameConfig.Buildings[b];
                // Rendement : les bâtiments qui consomment de l'énergie dépendent de l'énergie et des employés,
                // les autres seulement de leurs employés.
                float f = d.Energy < 0 ? p.Efficiency : d.Workers > 0 ? p.WorkerRatio : 1f;
                p.Housing += d.Housing * f;
                p.Food += d.Food * f;
                p.Health += d.Health * f;
                p.Security += d.Security * f;
                p.Fire += d.Fire * f;
                p.MoraleBonus += d.Morale * f;
            }
            return p;
        }

        /// <summary>Pénalité de moral selon l'ampleur de la pénurie (0 si le besoin est couvert).</summary>
        static float Shortage(double supply, double demand, float max)
        {
            if (demand <= 0 || supply >= demand) return 0f;
            double missing = (demand - supply) / demand;
            return Mathf.Lerp(max * 0.35f, max, Mathf.Clamp01((float)missing * 2.5f));
        }

        public static List<Need> Needs(StarData st) => Needs(st, Stats(st));

        public static List<Need> Needs(StarData st, PlanetStats p)
        {
            double pop = st.population;
            Need Cover(string name, double supply, BuildingType fix) => new Need
            {
                Name = Loc.T(name),
                Detail = Loc.F("{0} / {1} hab.", GameConfig.People(supply), GameConfig.People(pop)),
                Met = supply >= pop,
                Penalty = Shortage(supply, pop, NeedPenaltyMax),
                Fix = fix,
            };
            return new List<Need>
            {
                Cover("Logement", p.Housing, BuildingType.Maisons),
                Cover("Faim", p.Food, BuildingType.Restaurant),
                Cover("Santé", p.Health, BuildingType.Hopital),
                Cover("Sécurité", p.Security, BuildingType.PostePolice),
                Cover("Incendie", p.Fire, BuildingType.CasernePompiers),
                new Need
                {
                    Name = Loc.T("Énergie"),
                    Detail = Loc.F("{0} produite / {1} utilisée", p.EnergyProduced, p.EnergyNeeded),
                    Met = p.EnergyRatio >= 1f,
                    Penalty = Shortage(p.EnergyProduced, p.EnergyNeeded, SupportPenaltyMax),
                    Fix = BuildingType.CentraleSolaire,
                },
                new Need
                {
                    Name = Loc.T("Main-d'œuvre"),
                    Detail = Loc.F("{0} actifs / {1} emplois", GameConfig.People(p.WorkersAvailable), GameConfig.People(p.WorkersNeeded)),
                    Met = p.WorkerRatio >= 1f,
                    Penalty = Shortage(p.WorkersAvailable, p.WorkersNeeded, SupportPenaltyMax),
                    Fix = BuildingType.Maisons,
                },
            };
        }

        /// <summary>
        /// Contrepartie du commerce : inégalités et surmenage font baisser le moral, de plus en plus vite à chaque centre
        /// (au carré, pour que des parcs en série ne suffisent pas à compenser). Valeur négative ou nulle.
        /// « extra » : avec ce bâtiment en plus, pour prévoir son effet.
        /// </summary>
        public static float CommerceMorale(StarData st, BuildingType? extra = null)
        {
            float w = extra.HasValue ? GameConfig.Buildings[extra.Value].CommerceWeight : 0f;
            foreach (var b in st.buildings) w += GameConfig.Buildings[b].CommerceWeight;
            return -CommercePenalty * w * w;
        }

        /// <summary>Moral vers lequel la planète tend : base + impôts + loisirs − commerce − pénuries.</summary>
        public static float TargetMorale(StarData st)
        {
            var p = Stats(st);
            float m = MoraleBase + Tax(st).Morale + p.MoraleBonus + CommerceMorale(st);
            foreach (var n in Needs(st, p)) m -= n.Penalty;
            return Mathf.Clamp(m, 0f, 100f);
        }

        public static bool IsRioting(StarData st) => st.morale < RiotMorale;

        /// <summary>Part des impôts réellement perçue : rien pendant les émeutes, puis 50 % à 100 % selon le moral.</summary>
        public static double Collection(StarData st) => IsRioting(st) ? 0 : 0.5 + 0.5 * st.morale / 100.0;

        public static double TaxIncomePerMin(StarData st) =>
            st.population / 1_000_000 * Tax(st).Rate * TaxIncomePerMillion * Collection(st) * RaceCatalog.OfOwner(st).IncomeMultiplier;

        /// <summary>Variation de population par minute (négative si le moral est trop bas).</summary>
        public static double GrowthPerMinute(StarData st)
        {
            double cap = Capacity(st);
            double moraleFactor = Mathf.Clamp((st.morale - GrowthMorale) / (100f - GrowthMorale), -0.5f, 1f);
            double room = moraleFactor >= 0 ? 1 - st.population / cap : 1;
            double bonus = moraleFactor > 0 ? Research.GrowthMultiplier(st.ownerId) : 1.0;
            return st.population * GrowthPerMin * st.demography / 100.0 * moraleFactor * room * bonus;
        }

        public static void Tick(GameState s, float dt, List<string> events)
        {
            float minutes = dt / 60f;
            foreach (var st in s.stars)
            {
                if (!st.IsOwned || st.queue.Exists(GameRules.IsColonyCentre)) continue; // colons pas encore installés
                bool wasRioting = IsRioting(st);
                st.morale = Mathf.MoveTowards(st.morale, TargetMorale(st), MoraleSpeedPerMin * minutes);
                st.population = Math.Max(1000, st.population + GrowthPerMinute(st) * minutes);
                if (st.ownerId == s.playerEmpireId && events != null)
                {
                    if (!wasRioting && IsRioting(st)) events.Add(Loc.F("Émeutes sur {0} : plus aucun impôt n'y est perçu !", st.name));
                    else if (wasRioting && !IsRioting(st)) events.Add(Loc.F("Le calme est revenu sur {0}.", st.name));
                }
            }
        }

        public static void SetTax(StarData st, int level) =>
            st.taxLevel = Mathf.Clamp(level, 0, TaxLevels.Length - 1);

        /// <summary>Installe une population de départ (capitale ou nouvelle colonie).</summary>
        public static void Settle(StarData st, double people)
        {
            st.population = people;
            st.morale = MoraleStart;
            st.taxLevel = TaxDefault;
        }
    }
}
