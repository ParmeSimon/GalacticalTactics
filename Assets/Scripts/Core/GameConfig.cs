using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GalacticTactics.Core
{
    public enum GalaxySize { Petite, Moyenne, Grande }
    public enum BuildingType
    {
        CentreColonie, Maisons, Restaurant, Hopital, PostePolice, CasernePompiers, Parc,
        CentraleSolaire, CentraleNucleaire, CentreAffaires, ChantierSpatial, UsineBlindes, BouclierPlanetaire,
    }
    public enum UnitType { Blinde, VaisseauColon, Fregate }
    public enum StarClass { Jaune, Orange, Rouge, Blanche, Bleue }

    public class BuildingDef
    {
        public BuildingType Type;
        public string Name;
        public string Description;
        public long Cost;
        public long IncomePerMin;
        public long UpkeepPerMin;
        public float BuildSeconds; // à fabrication 100 %
        /// <summary>Un seul exemplaire par planète (sinon on peut en construire plusieurs).</summary>
        public bool Unique = true;
        /// <summary>Infrastructure (besoins des habitants) plutôt qu'économie / défense.</summary>
        public bool Infrastructure;

        // ---- Fonctionnement : chaque bâtiment emploie des habitants et consomme (ou produit) de l'énergie ----
        public double Workers;     // habitants employés
        public int Energy;         // > 0 : produit, < 0 : consomme

        // ---- Ce que le bâtiment apporte aux habitants (en nombre d'habitants couverts) ----
        public double Housing, Food, Health, Security, Fire;
        public float Morale;       // bonus de moral

        // ---- Carte de la planète ----
        public int Size = 1;           // emprise : Size x Size cases
        public string Sprite;          // visuel (Resources/UI/bat_<Sprite>)
        public bool Buildable = true;  // false : posé automatiquement (centre de colonie)
    }

    public class RadarDef
    {
        public string Name;
        public float Range;        // rayon en unités de carte, identique pour toutes les planètes de l'empire
        public long Cost;
        public float UpgradeSeconds;
    }

    public class UnitDef
    {
        public UnitType Type;
        public string Name;
        public string Description;
        public long Cost;
        public long UpkeepPerMin;
        public BuildingType RequiredBuilding;
        public bool IsShip;
        public float Speed;        // unités de carte par seconde (vitesse x1)
        public float BuildSeconds; // à fabrication 100 %
    }

    /// <summary>
    /// Toutes les valeurs d'équilibrage du jeu, au même endroit.
    /// Le jeu est en temps réel : les revenus et l'entretien sont exprimés par minute de jeu,
    /// les durées en secondes de jeu (à vitesse x1).
    /// </summary>
    public static class GameConfig
    {
        public const long StartingMoney = 150000;
        public const int StartingArmored = 2;

        // ---- Radar ----
        /// <summary>
        /// Les 4 niveaux de radar. Le niveau est commun à tout l'empire : toutes ses planètes ont la même portée.
        /// Portée volontairement courte au début et plafonnée au dernier niveau.
        /// </summary>
        public static readonly RadarDef[] Radars =
        {
            new RadarDef { Name = "Radar", Range = 10f },
            new RadarDef { Name = "Super radar", Range = 13f, Cost = 60000, UpgradeSeconds = 90 },
            new RadarDef { Name = "Hyper radar", Range = 16f, Cost = 120000, UpgradeSeconds = 150 },
            new RadarDef { Name = "Radar quantique", Range = 20f, Cost = 250000, UpgradeSeconds = 240 },
        };

        /// <summary>Petit radar embarqué des vaisseaux (pour explorer).</summary>
        public const float RadarShip = 5f;

        /// <summary>Paliers possibles pour la fabrication et la démographie (en %).</summary>
        public static readonly int[] StatSteps = { 50, 75, 100, 150, 200, 210 };
        /// <summary>Probabilité relative de chaque palier (100 % le plus courant, 210 % rarissime).</summary>
        public static readonly int[] StatWeights = { 14, 24, 30, 18, 10, 4 };

        public static float Radar(GameState s, StarData st)
        {
            var e = s.Empire(st.ownerId);
            return e == null ? 0f : Radars[Mathf.Clamp(e.radarLevel, 0, Radars.Length - 1)].Range;
        }

        public static readonly Dictionary<BuildingType, BuildingDef> Buildings = new()
        {
            // ---- Cœur de la colonie (posé à la fondation, ne se construit pas) ----
            [BuildingType.CentreColonie] = new BuildingDef
            {
                Type = BuildingType.CentreColonie, Name = "Centre de colonie", Sprite = "centre_colonie", Size = 2,
                Buildable = false, Infrastructure = true,
                Description = "Cœur de la colonie : couvre les besoins de 1 M hab., énergie +6",
                Energy = 6, Housing = 1_000_000, Food = 1_000_000, Health = 1_000_000, Security = 1_000_000, Fire = 1_000_000,
            },

            // ---- Infrastructures : les besoins des habitants ----
            [BuildingType.Maisons] = new BuildingDef
            {
                Type = BuildingType.Maisons, Name = "Maisons", Sprite = "maisons", Unique = false, Infrastructure = true,
                Description = "Logement : 3 M hab.", Cost = 10000, UpkeepPerMin = 200, BuildSeconds = 30,
                Workers = 20_000, Energy = -1, Housing = 3_000_000,
            },
            [BuildingType.Restaurant] = new BuildingDef
            {
                Type = BuildingType.Restaurant, Name = "Restaurant", Sprite = "restaurant", Unique = false, Infrastructure = true,
                Description = "Nourriture : 2,5 M hab.", Cost = 12000, UpkeepPerMin = 200, BuildSeconds = 30,
                Workers = 150_000, Energy = -2, Food = 2_500_000,
            },
            [BuildingType.Hopital] = new BuildingDef
            {
                Type = BuildingType.Hopital, Name = "Hôpital", Sprite = "hopital", Size = 2, Unique = false, Infrastructure = true,
                Description = "Santé : 6 M hab.", Cost = 25000, UpkeepPerMin = 400, BuildSeconds = 50,
                Workers = 200_000, Energy = -3, Health = 6_000_000,
            },
            [BuildingType.PostePolice] = new BuildingDef
            {
                Type = BuildingType.PostePolice, Name = "Poste de police", Sprite = "police", Unique = false, Infrastructure = true,
                Description = "Sécurité : 5 M hab.", Cost = 12000, UpkeepPerMin = 300, BuildSeconds = 30,
                Workers = 100_000, Energy = -1, Security = 5_000_000,
            },
            [BuildingType.CasernePompiers] = new BuildingDef
            {
                Type = BuildingType.CasernePompiers, Name = "Caserne de pompiers", Sprite = "pompiers", Unique = false, Infrastructure = true,
                Description = "Secours : 5 M hab.", Cost = 12000, UpkeepPerMin = 300, BuildSeconds = 30,
                Workers = 100_000, Energy = -1, Fire = 5_000_000,
            },
            [BuildingType.Parc] = new BuildingDef
            {
                Type = BuildingType.Parc, Name = "Parc", Sprite = "parc", Unique = false, Infrastructure = true,
                Description = "Moral : +3", Cost = 6000, UpkeepPerMin = 100, BuildSeconds = 20,
                Workers = 10_000, Morale = 3,
            },
            [BuildingType.CentraleSolaire] = new BuildingDef
            {
                Type = BuildingType.CentraleSolaire, Name = "Centrale solaire", Sprite = "solaire", Unique = false, Infrastructure = true,
                Description = "Énergie : +8", Cost = 15000, UpkeepPerMin = 200, BuildSeconds = 40,
                Workers = 50_000, Energy = 8,
            },
            [BuildingType.CentraleNucleaire] = new BuildingDef
            {
                Type = BuildingType.CentraleNucleaire, Name = "Centrale nucléaire", Sprite = "nucleaire", Size = 2, Unique = false, Infrastructure = true,
                Description = "Énergie : +30", Cost = 45000, UpkeepPerMin = 700, BuildSeconds = 90,
                Workers = 250_000, Energy = 30,
            },

            // ---- Économie et défense ----
            [BuildingType.CentreAffaires] = new BuildingDef
            {
                Type = BuildingType.CentreAffaires, Name = "Centre d'affaires", Sprite = "affaires", Unique = false,
                Description = "Commerce : +6 000 € / min", Cost = 20000, IncomePerMin = 6000, BuildSeconds = 40,
                Workers = 400_000, Energy = -3,
            },
            [BuildingType.ChantierSpatial] = new BuildingDef
            {
                Type = BuildingType.ChantierSpatial, Name = "Chantier spatial", Sprite = "chantier_spatial", Size = 2,
                Description = "Construit des vaisseaux", Cost = 30000, UpkeepPerMin = 1000, BuildSeconds = 60,
                Workers = 500_000, Energy = -4,
            },
            [BuildingType.UsineBlindes] = new BuildingDef
            {
                Type = BuildingType.UsineBlindes, Name = "Usine de blindés", Sprite = "usine", Size = 2,
                Description = "Produit des blindés", Cost = 25000, UpkeepPerMin = 600, BuildSeconds = 50,
                Workers = 300_000, Energy = -3,
            },
            [BuildingType.BouclierPlanetaire] = new BuildingDef
            {
                Type = BuildingType.BouclierPlanetaire, Name = "Bouclier planétaire", Sprite = "bouclier",
                Description = "Défense (combats à venir)", Cost = 40000, UpkeepPerMin = 1000, BuildSeconds = 80,
                Workers = 100_000, Energy = -5,
            },
        };

        public static readonly Dictionary<UnitType, UnitDef> Units = new()
        {
            [UnitType.Blinde] = new UnitDef
            {
                Type = UnitType.Blinde, Name = "Blindé",
                Description = "Défend la planète au sol", Cost = 8000, UpkeepPerMin = 300, BuildSeconds = 15,
                RequiredBuilding = BuildingType.UsineBlindes, IsShip = false,
            },
            [UnitType.VaisseauColon] = new UnitDef
            {
                Type = UnitType.VaisseauColon, Name = "Vaisseau colon",
                Description = "Colonise une planète libre", Cost = 40000, UpkeepPerMin = 800, BuildSeconds = 45,
                RequiredBuilding = BuildingType.ChantierSpatial, IsShip = true, Speed = 0.8f,
            },
            [UnitType.Fregate] = new UnitDef
            {
                Type = UnitType.Fregate, Name = "Frégate",
                Description = "Vaisseau de guerre léger", Cost = 25000, UpkeepPerMin = 800, BuildSeconds = 30,
                RequiredBuilding = BuildingType.ChantierSpatial, IsShip = true, Speed = 1.2f,
            },
        };

        /// <summary>Carte deux fois plus grande qu'avant pour espacer les planètes.</summary>
        public static Vector2 GalaxyDimensions(GalaxySize size) => size switch
        {
            GalaxySize.Petite => new Vector2(128, 72),
            GalaxySize.Moyenne => new Vector2(192, 108),
            _ => new Vector2(272, 152),
        };

        public static (int min, int max, int def) StarCountRange(GalaxySize size) => size switch
        {
            GalaxySize.Petite => (20, 50, 35),
            GalaxySize.Moyenne => (40, 100, 65),
            _ => (80, 180, 120),
        };

        public static int EmpireCount(GalaxySize size) => size switch
        {
            GalaxySize.Petite => 2,
            GalaxySize.Moyenne => 3,
            _ => 4,
        };

        public static string SizeName(GalaxySize size) => size switch
        {
            GalaxySize.Petite => "Petite",
            GalaxySize.Moyenne => "Moyenne",
            _ => "Grande",
        };

        public static string StarClassName(StarClass c) => c switch
        {
            StarClass.Jaune => "jaune",
            StarClass.Orange => "orange",
            StarClass.Rouge => "naine rouge",
            StarClass.Blanche => "blanche",
            _ => "géante bleue",
        };

        static readonly NumberFormatInfo MoneyFormat = new() { NumberGroupSeparator = " ", NumberDecimalDigits = 0, NumberDecimalSeparator = "," };

        public static string Money(double v) => ((long)System.Math.Floor(v)).ToString("N0", MoneyFormat) + " €";
        public static string SignedMoney(double v) => (v >= 0 ? "+" : "-") + Money(System.Math.Abs(v));

        /// <summary>Nombre d'habitants lisible : « 850 000 » ou « 5,24 M ».</summary>
        public static string People(double v) =>
            v >= 1_000_000 ? (v / 1_000_000).ToString("0.00", MoneyFormat) + " M"
                           : ((long)v).ToString("N0", MoneyFormat);

        /// <summary>Durée de jeu au format 12:34 ou 1:02:03.</summary>
        public static string Duration(double seconds)
        {
            var t = System.TimeSpan.FromSeconds(System.Math.Max(0, seconds));
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
        }
    }
}
