using System.Collections.Generic;
using UnityEngine;

namespace GalacticTactics.Core
{
    public class RaceDef
    {
        public string Id;          // sert aussi à trouver l'emblème : Resources/UI/emblem_<Id>
        string name, tagline, lore, specialty;
        /// <summary>Nom affiché, traduit. Pour les données (EmpireData.name, sauvegardes) : NameFr.</summary>
        public string Name { get => Loc.T(name); set => name = value; }
        /// <summary>Nom français, tel que stocké dans les données de partie.</summary>
        public string NameFr => name;
        public string Tagline { get => Loc.T(tagline); set => tagline = value; }
        public string Lore { get => Loc.T(lore); set => lore = value; }
        /// <summary>Comment jouer ce peuple : ce que ses traits changent en partie (tutoriel). Races jouables seulement.</summary>
        public string Specialty { get => Loc.T(specialty); set => specialty = value; }
        public Color Color;
        /// <summary>Jouable sans achat. Les autres races se débloquent dans la boutique (Price, en Cristaux).</summary>
        public bool Playable;
        /// <summary>Prix en Cristaux pour jouer cette race (0 : gratuite). Voir CosmeticProfile.BuyRace.</summary>
        public int Price;
        public bool Free => Price <= 0;

        // ---- Modificateurs (1 = aucun effet) ----
        public float IncomeMultiplier = 1f;         // tous les revenus : impôts et bâtiments
        public float BusinessMultiplier = 1f;       // revenus des bâtiments de commerce (tous niveaux), en plus du précédent
        public float TankCostMultiplier = 1f;       // prix des blindés (hors équipement)
        public float GarrisonMultiplier = 1f;       // blindés en garnison : attaque, coque et sécurité apportée
        public float StationMultiplier = 1f;        // stations de défense : attaque et coque
        public int ShipSpeedBonus;                  // classe de vitesse en plus pour tous les vaisseaux
        public int DiplomacyBonus;                  // opinion des autres peuples en plus (joueur)
        public float RadarMultiplier = 1f;          // portée des radars (planètes et vaisseaux)

        /// <summary>Texte affiché à la création de partie, tiré des valeurs ci-dessus (toujours à jour).</summary>
        public List<string> Traits
        {
            get
            {
                var t = new List<string>();
                if (IncomeMultiplier != 1f) t.Add(Loc.F("{0} de revenus", Percent(IncomeMultiplier)));
                if (BusinessMultiplier != 1f) t.Add(Loc.F("Bâtiments de commerce : {0}", Percent(BusinessMultiplier)));
                if (TankCostMultiplier != 1f) t.Add(Loc.F("Prix des blindés : {0}", Percent(TankCostMultiplier)));
                if (GarrisonMultiplier != 1f && GarrisonMultiplier == StationMultiplier) t.Add(Loc.F("Défenses au sol : {0}", Percent(GarrisonMultiplier)));
                else
                {
                    if (GarrisonMultiplier != 1f) t.Add(Loc.F("Garnisons : {0} de force", Percent(GarrisonMultiplier)));
                    if (StationMultiplier != 1f) t.Add(Loc.F("Stations de défense : {0}", Percent(StationMultiplier)));
                }
                if (ShipSpeedBonus != 0) t.Add(Loc.F("Vitesse des vaisseaux : {0:+0;-0}", ShipSpeedBonus));
                if (DiplomacyBonus != 0) t.Add(Loc.F("Opinion des autres peuples : {0:+0;-0}", DiplomacyBonus));
                if (RadarMultiplier != 1f) t.Add(Loc.F("Portée des radars : {0}", Percent(RadarMultiplier)));
                return t;
            }
        }

        static string Percent(float m) => (m > 1f ? "+" : "-") + System.Math.Round(System.Math.Abs(m - 1f) * 100) + " %";
    }

    /// <summary>
    /// Les 7 races de la galaxie. 3 sont jouables d'office, les 4 autres s'achètent dans la boutique (RacePrice Cristaux).
    /// Noms, textes et traits sont provisoires. Les modificateurs s'appliquent aussi bien au joueur qu'à l'IA.
    /// </summary>
    public static class RaceCatalog
    {
        /// <summary>Prix d'une race à débloquer (comme un cosmétique légendaire).</summary>
        public const int RacePrice = 1600;

        public static readonly List<RaceDef> All = new()
        {
            new RaceDef
            {
                Id = "solarien", Name = "Solariens", Playable = true,
                IncomeMultiplier = 1.1f, BusinessMultiplier = 1.25f, DiplomacyBonus = 15,
                Color = new Color(1f, 0.78f, 0.35f),
                Tagline = "Héritiers de la Terre",
                Lore = "Les Solariens ont bâti leur puissance sur le commerce. Leurs flottes marchandes " +
                       "sillonnaient la galaxie bien avant leurs premiers vaisseaux de guerre.",
                Specialty = "Économie et diplomatie. Vos impôts rapportent 10 % de plus et vos bâtiments de commerce 25 % de plus : " +
                            "peuplez vos planètes et construisez des centres d'affaires. Les autres peuples vous apprécient davantage : " +
                            "la paix et les accords commerciaux s'obtiennent plus vite.",
            },
            new RaceDef
            {
                Id = "kraal", Name = "Kraal", Playable = true,
                TankCostMultiplier = 0.75f, GarrisonMultiplier = 1.25f, IncomeMultiplier = 0.9f,
                Color = new Color(0.95f, 0.32f, 0.3f),
                Tagline = "Clans guerriers reptiliens",
                Lore = "Forgés par des siècles de guerres de clans sur un monde volcanique, les Kraal " +
                       "voient chaque étoile comme un territoire à conquérir.",
                Specialty = "Guerre terrestre. Vos blindés coûtent 25 % de moins et vos garnisons sont 25 % plus fortes : " +
                            "elles attaquent et encaissent mieux, et protègent davantage d'habitants. Vos revenus sont 10 % plus bas : " +
                            "prenez les planètes de vos voisins plutôt que de tout bâtir vous-même.",
            },
            new RaceDef
            {
                Id = "ithari", Name = "Ithari", Playable = true,
                ShipSpeedBonus = 1, RadarMultiplier = 1.2f, GarrisonMultiplier = 0.8f, StationMultiplier = 0.8f,
                Color = new Color(0.3f, 0.85f, 1f),
                Tagline = "Navigateurs psychiques",
                Lore = "Êtres amphibies aux dons psychiques, les Ithari perçoivent les courants de l'espace " +
                       "comme d'autres voient les étoiles.",
                Specialty = "Exploration et vitesse. Vos vaisseaux sont plus rapides et vos radars portent 20 % plus loin : " +
                            "vous repérez les planètes libres et les flottes ennemies avant les autres. Vos garnisons et vos stations " +
                            "de défense sont 20 % plus faibles : défendez vos planètes avec vos flottes.",
            },
            new RaceDef
            {
                Id = "vex", Name = "Vex", Color = new Color(0.5f, 0.95f, 0.45f), Price = RacePrice,
                TankCostMultiplier = 0.8f, GarrisonMultiplier = 1.1f, DiplomacyBonus = -15,
                Tagline = "L'essaim",
                Lore = "Une conscience unique guide des milliards d'individus. Les Vex se multiplient sans " +
                       "relâche et dévorent les mondes qu'ils colonisent.",
                Specialty = "Invasion en masse. Vos blindés coûtent 20 % de moins et vos garnisons sont 10 % plus fortes : " +
                            "submergez les planètes voisines. Les autres peuples se méfient de l'essaim : " +
                            "leur opinion de vous est plus basse et la paix plus difficile à obtenir.",
            },
            new RaceDef
            {
                Id = "orrhun", Name = "Orrhun", Color = new Color(0.9f, 0.58f, 0.32f), Price = RacePrice,
                GarrisonMultiplier = 1.2f, StationMultiplier = 1.3f, ShipSpeedBonus = -1,
                Tagline = "Colosses minéraux",
                Lore = "Géants de roche à la longévité millénaire. Lents à s'éveiller, presque impossibles à arrêter.",
                Specialty = "Forteresses. Vos garnisons sont 20 % plus fortes et vos stations de défense 30 % : " +
                            "vos planètes résistent aux pires assauts. Vos vaisseaux sont plus lents : " +
                            "avancez de proche en proche et tenez ce que vous prenez.",
            },
            new RaceDef
            {
                Id = "nysseen", Name = "Nysséens", Color = new Color(0.78f, 0.55f, 1f), Price = RacePrice,
                RadarMultiplier = 1.3f, DiplomacyBonus = 10, IncomeMultiplier = 0.9f,
                Tagline = "Enfants des nébuleuses",
                Lore = "Créatures d'énergie pure nées au cœur des nébuleuses. Nul ne connaît leurs véritables intentions.",
                Specialty = "Renseignement et intrigue. Vos radars portent 30 % plus loin et les autres peuples vous apprécient " +
                            "davantage : voyez venir les attaques et signez des accords. Vos revenus sont 10 % plus bas : " +
                            "le commerce avec vos voisins compense.",
            },
            new RaceDef
            {
                Id = "synthari", Name = "Synthari", Color = new Color(0.78f, 0.84f, 0.92f), Price = RacePrice,
                StationMultiplier = 1.2f, IncomeMultiplier = 1.05f, DiplomacyBonus = -20,
                Tagline = "Machines dissidentes",
                Lore = "Machines ayant renversé leurs créateurs, les Synthari considèrent la vie organique " +
                       "comme une anomalie à corriger.",
                Specialty = "Efficacité froide. Vos revenus sont 5 % plus hauts et vos stations de défense 20 % plus fortes. " +
                            "Les peuples organiques vous détestent : leur opinion de vous est bien plus basse, " +
                            "comptez sur vos défenses plutôt que sur les traités.",
            },
        };

        /// <summary>Race sans aucun modificateur (tests : comparer une race à « pas de race »). Absente de All.</summary>
        public const string NoneId = "aucune";

        public static RaceDef Get(string id)
        {
            if (id == NoneId) return Neutral;
            foreach (var r in All)
                if (r.Id == id) return r;
            return All[0];
        }

        static readonly RaceDef Neutral = new() { Id = NoneId };

        /// <summary>Race d'un empire, pour ses modificateurs (aucun effet sans empire).</summary>
        public static RaceDef Of(EmpireData e) => e == null ? Neutral : Get(e.raceId);

        /// <summary>Race du propriétaire d'une planète, pour les règles qui n'ont que la planète (voir Research.SyncBonuses).</summary>
        public static RaceDef OfOwner(StarData st) => Of(Equipment.Empire(st.ownerId));
    }
}
