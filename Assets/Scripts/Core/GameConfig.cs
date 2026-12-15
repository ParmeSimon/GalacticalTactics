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
        RechercheBatiments, RechercheVaisseaux, RechercheBlindes, Immeubles, FermeHydroponique, CentraleFusion, Stade,
    }
    // Valeurs fixes (sauvegardes) : 2 et 3 reprennent l'ancienne frégate et l'ancien croiseur.
    public enum UnitType
    {
        Blinde = 0, VaisseauColon = 1, Corvette = 2, Destroyer = 3,
        Chasseur = 4, SuperChasseur = 5, Intercepteur = 6, CorvetteLourde = 7, DestroyerLourd = 8, VaisseauAmiral = 9,
    }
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
        public bool IsFighter;     // petit vaisseau (chasseur, super chasseur, intercepteur)
        public int SpeedClass;     // vitesse 6, 8, 10 ou 12
        public int Attack, Hull;   // puissance de feu et solidité (combats)
        public string Icon;        // image UI/vaisseau_<Icon>
        public float BuildSeconds; // à fabrication 100 %

        /// <summary>Unités de carte par seconde (vitesse x1) : la classe de vitesse divisée par 10.</summary>
        public float Speed => SpeedClass * 0.1f;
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

            [BuildingType.Immeubles] = new BuildingDef
            {
                Type = BuildingType.Immeubles, Name = "Immeubles", Sprite = "immeubles", Size = 2, Unique = false, Infrastructure = true,
                Description = "Logement : 8 M hab.", Cost = 30000, UpkeepPerMin = 500, BuildSeconds = 60,
                Workers = 60_000, Energy = -3, Housing = 8_000_000,
            },
            [BuildingType.FermeHydroponique] = new BuildingDef
            {
                Type = BuildingType.FermeHydroponique, Name = "Ferme hydroponique", Sprite = "ferme", Size = 2, Unique = false, Infrastructure = true,
                Description = "Nourriture : 7 M hab.", Cost = 30000, UpkeepPerMin = 400, BuildSeconds = 60,
                Workers = 200_000, Energy = -4, Food = 7_000_000,
            },
            [BuildingType.Stade] = new BuildingDef
            {
                Type = BuildingType.Stade, Name = "Stade", Sprite = "stade", Size = 2, Unique = false, Infrastructure = true,
                Description = "Moral : +8", Cost = 35000, UpkeepPerMin = 600, BuildSeconds = 70,
                Workers = 80_000, Energy = -2, Morale = 8,
            },
            [BuildingType.CentraleFusion] = new BuildingDef
            {
                Type = BuildingType.CentraleFusion, Name = "Centrale à fusion", Sprite = "fusion", Size = 2, Unique = false, Infrastructure = true,
                Description = "Énergie : +70", Cost = 90000, UpkeepPerMin = 1200, BuildSeconds = 140,
                Workers = 300_000, Energy = 70,
            },

            // ---- Recherche ----
            // Chaque centre ajoute 1 au niveau technique de son domaine, dans tout l'empire.
            [BuildingType.RechercheBatiments] = new BuildingDef
            {
                Type = BuildingType.RechercheBatiments, Name = "Centre R&D bâtiments", Sprite = "labo_civil", Unique = false,
                Description = "Niveau technique bâtiments +1", Cost = 20000, UpkeepPerMin = 500, BuildSeconds = 45,
                Workers = 150_000, Energy = -3,
            },
            [BuildingType.RechercheVaisseaux] = new BuildingDef
            {
                Type = BuildingType.RechercheVaisseaux, Name = "Centre R&D vaisseaux", Sprite = "labo_vaisseaux", Unique = false,
                Description = "Niveau technique vaisseaux +1", Cost = 25000, UpkeepPerMin = 600, BuildSeconds = 50,
                Workers = 180_000, Energy = -4,
            },
            [BuildingType.RechercheBlindes] = new BuildingDef
            {
                Type = BuildingType.RechercheBlindes, Name = "Centre R&D blindés", Sprite = "labo_militaire", Unique = false,
                Description = "Niveau technique blindés +1", Cost = 20000, UpkeepPerMin = 500, BuildSeconds = 45,
                Workers = 150_000, Energy = -3,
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
            [UnitType.VaisseauColon] = Ship(UnitType.VaisseauColon, "Vaisseau colon", "colon", "Colonise une planète libre",
                40000, 800, 45, speed: 8, attack: 0, hull: 120),

            // Petits vaisseaux : vitesse 6 seuls, mais ils suivent la vitesse des navires principaux de leur flotte.
            [UnitType.Chasseur] = Ship(UnitType.Chasseur, "Chasseur", "chasseur", "Petit vaisseau d'escorte, rapide à produire",
                6000, 150, 12, speed: 6, attack: 4, hull: 20, fighter: true),
            [UnitType.SuperChasseur] = Ship(UnitType.SuperChasseur, "Super chasseur", "super_chasseur", "Chasseur lourdement armé",
                10000, 250, 18, speed: 6, attack: 7, hull: 35, fighter: true),
            [UnitType.Intercepteur] = Ship(UnitType.Intercepteur, "Intercepteur", "intercepteur", "Chasse les chasseurs ennemis",
                9000, 220, 15, speed: 6, attack: 6, hull: 25, fighter: true),

            // Navires principaux : la flotte avance à la vitesse du plus lent d'entre eux.
            [UnitType.Corvette] = Ship(UnitType.Corvette, "Corvette", "corvette", "Navire principal léger et très rapide",
                22000, 600, 30, speed: 12, attack: 18, hull: 150),
            [UnitType.CorvetteLourde] = Ship(UnitType.CorvetteLourde, "Corvette lourde", "corvette_lourde", "Corvette blindée, plus de canons",
                38000, 1000, 45, speed: 10, attack: 30, hull: 260),
            [UnitType.Destroyer] = Ship(UnitType.Destroyer, "Destroyer", "destroyer", "Navire de ligne, gros dégâts",
                60000, 1600, 70, speed: 10, attack: 55, hull: 500),
            [UnitType.DestroyerLourd] = Ship(UnitType.DestroyerLourd, "Destroyer lourd", "destroyer_lourd", "Cuirassé de ligne, très gros dégâts",
                95000, 2500, 100, speed: 8, attack: 90, hull: 850),
            [UnitType.VaisseauAmiral] = Ship(UnitType.VaisseauAmiral, "Vaisseau amiral", "amiral", "Le plus puissant navire de la flotte",
                220000, 5000, 180, speed: 6, attack: 200, hull: 2200),
        };

        static UnitDef Ship(UnitType t, string name, string icon, string description, long cost, long upkeep, float seconds,
            int speed, int attack, int hull, bool fighter = false) => new()
        {
            Type = t, Name = name, Icon = icon, Description = description, Cost = cost, UpkeepPerMin = upkeep, BuildSeconds = seconds,
            RequiredBuilding = BuildingType.ChantierSpatial, IsShip = true, IsFighter = fighter, SpeedClass = speed,
            Attack = attack, Hull = hull,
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
