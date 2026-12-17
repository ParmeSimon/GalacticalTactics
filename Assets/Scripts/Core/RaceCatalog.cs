using System.Collections.Generic;
using UnityEngine;

namespace GalacticTactics.Core
{
    public class RaceDef
    {
        public string Id;          // sert aussi à trouver l'emblème : Resources/UI/emblem_<Id>
        public string Name;
        public string Tagline;
        public string Lore;
        public Color Color;
        public bool Playable;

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
                if (IncomeMultiplier != 1f) t.Add($"{Percent(IncomeMultiplier)} de revenus");
                if (BusinessMultiplier != 1f) t.Add($"Bâtiments de commerce : {Percent(BusinessMultiplier)}");
                if (TankCostMultiplier != 1f) t.Add($"Prix des blindés : {Percent(TankCostMultiplier)}");
                if (GarrisonMultiplier != 1f && GarrisonMultiplier == StationMultiplier) t.Add($"Défenses au sol : {Percent(GarrisonMultiplier)}");
                else
                {
                    if (GarrisonMultiplier != 1f) t.Add($"Garnisons : {Percent(GarrisonMultiplier)} de force");
                    if (StationMultiplier != 1f) t.Add($"Stations de défense : {Percent(StationMultiplier)}");
                }
                if (ShipSpeedBonus != 0) t.Add($"Vitesse des vaisseaux : {ShipSpeedBonus:+0;-0}");
                if (DiplomacyBonus != 0) t.Add($"Opinion des autres peuples : {DiplomacyBonus:+0;-0}");
                if (RadarMultiplier != 1f) t.Add($"Portée des radars : {Percent(RadarMultiplier)}");
                return t;
            }
        }

        static string Percent(float m) => (m > 1f ? "+" : "-") + System.Math.Round(System.Math.Abs(m - 1f) * 100) + " %";
    }

    /// <summary>
    /// Les 7 races de la galaxie. 3 sont jouables, les 4 autres ne sont jouées que par l'IA.
    /// Noms, textes et traits sont provisoires. Les modificateurs s'appliquent aussi bien au joueur qu'à l'IA ;
    /// les 4 races non jouables n'en ont pas encore.
    /// </summary>
    public static class RaceCatalog
    {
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
            },
            new RaceDef
            {
                Id = "kraal", Name = "Kraal", Playable = true,
                TankCostMultiplier = 0.75f, GarrisonMultiplier = 1.25f, IncomeMultiplier = 0.9f,
                Color = new Color(0.95f, 0.32f, 0.3f),
                Tagline = "Clans guerriers reptiliens",
                Lore = "Forgés par des siècles de guerres de clans sur un monde volcanique, les Kraal " +
                       "voient chaque étoile comme un territoire à conquérir.",
            },
            new RaceDef
            {
                Id = "ithari", Name = "Ithari", Playable = true,
                ShipSpeedBonus = 1, RadarMultiplier = 1.2f, GarrisonMultiplier = 0.8f, StationMultiplier = 0.8f,
                Color = new Color(0.3f, 0.85f, 1f),
                Tagline = "Navigateurs psychiques",
                Lore = "Êtres amphibies aux dons psychiques, les Ithari perçoivent les courants de l'espace " +
                       "comme d'autres voient les étoiles.",
            },
            new RaceDef
            {
                Id = "vex", Name = "Vex", Color = new Color(0.5f, 0.95f, 0.45f),
                Tagline = "L'essaim",
                Lore = "Une conscience unique guide des milliards d'individus. Les Vex se multiplient sans " +
                       "relâche et dévorent les mondes qu'ils colonisent.",
            },
            new RaceDef
            {
                Id = "orrhun", Name = "Orrhun", Color = new Color(0.9f, 0.58f, 0.32f),
                Tagline = "Colosses minéraux",
                Lore = "Géants de roche à la longévité millénaire. Lents à s'éveiller, presque impossibles à arrêter.",
            },
            new RaceDef
            {
                Id = "nysseen", Name = "Nysséens", Color = new Color(0.78f, 0.55f, 1f),
                Tagline = "Enfants des nébuleuses",
                Lore = "Créatures d'énergie pure nées au cœur des nébuleuses. Nul ne connaît leurs véritables intentions.",
            },
            new RaceDef
            {
                Id = "synthari", Name = "Synthari", Color = new Color(0.78f, 0.84f, 0.92f),
                Tagline = "Machines dissidentes",
                Lore = "Machines ayant renversé leurs créateurs, les Synthari considèrent la vie organique " +
                       "comme une anomalie à corriger.",
            },
        };

        public static RaceDef Get(string id)
        {
            foreach (var r in All)
                if (r.Id == id) return r;
            return All[0];
        }

        static readonly RaceDef Neutral = new();

        /// <summary>Race d'un empire, pour ses modificateurs (aucun effet sans empire).</summary>
        public static RaceDef Of(EmpireData e) => e == null ? Neutral : Get(e.raceId);

        /// <summary>Race du propriétaire d'une planète, pour les règles qui n'ont que la planète (voir Research.SyncBonuses).</summary>
        public static RaceDef OfOwner(StarData st) => Of(Equipment.Empire(st.ownerId));
    }
}
