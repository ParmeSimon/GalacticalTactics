using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GalacticTactics.Core
{
    public enum BuildingType
    {
        CentreColonie, Maisons, Restaurant, Hopital, PostePolice, CasernePompiers, Parc,
        CentraleSolaire, CentraleNucleaire, CentreAffaires, ChantierSpatial, UsineBlindes, BouclierPlanetaire,
        RechercheBatiments, RechercheVaisseaux, RechercheBlindes, Immeubles, FermeHydroponique, CentraleFusion, Stade,
        GrandeMaison, CantinePublique, StationDefense,
        QuartierAffaires, PlaceBoursiere, ChantierModulaire, ChantierAutomatise, ChantierNano,
        UsineMontage, UsineRobotisee, UsineNano,
    }
    // Valeurs fixes (sauvegardes) : 2 et 3 reprennent l'ancienne frégate et l'ancien croiseur.
    public enum UnitType
    {
        Blinde = 0, VaisseauColon = 1, Corvette = 2, Destroyer = 3,
        Chasseur = 4, SuperChasseur = 5, Intercepteur = 6, CorvetteLourde = 7, DestroyerLourd = 8, VaisseauAmiral = 9,
        CharLourd = 10, Artillerie = 11,
    }
    public enum StarClass { Jaune, Orange, Rouge, Blanche, Bleue }

    public class BuildingDef
    {
        public BuildingType Type;
        string name, description;
        public string Name { get => Loc.T(name); set => name = value; }
        public string Description { get => Loc.T(description); set => description = value; }
        public long Cost;
        /// <summary>Commerce : revenu en % des impôts perçus sur la planète (les bâtiments s'additionnent).</summary>
        public float IncomePercent;
        /// <summary>Commerce : poids dans la baisse de moral de la planète, qui s'aggrave à chaque centre (voir Population.CommerceMorale).</summary>
        public float CommerceWeight;
        /// <summary>Usines : € par minute de production de vaisseaux ou de blindés (à fabrication 100 %).</summary>
        public double ShipsPerMin, TanksPerMin;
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
        public int Size = 1;           // taille du bâtiment lui-même : Size x Size cases
        /// <summary>Emprise sur la carte : le bâtiment et sa dalle, une demi-case de parvis tout autour.
        /// Deux bâtiments collés laissent ainsi une voie d'une case entre eux (passage des blindés).</summary>
        public int Tiles => Size + 1;
        public string Sprite;          // visuel (Resources/UI/bat_<Sprite>)
        public bool Buildable = true;  // false : posé automatiquement (centre de colonie)
    }

    public class RadarDef
    {
        string name;
        public string Name { get => Loc.T(name); set => name = value; }
        public float Range;        // rayon en unités de carte, identique pour toutes les planètes de l'empire
        public long Cost;
        public float UpgradeSeconds;
    }

    public class UnitDef
    {
        public UnitType Type;
        string name, description;
        public string Name { get => Loc.T(name); set => name = value; }
        public string Description { get => Loc.T(description); set => description = value; }
        /// <summary>Nom français d'origine (clé de traduction), pour les textes construits à partir du nom.</summary>
        public string FrenchName => name;
        /// <summary>Nom en minuscules, traduit : « corvette lourde ».</summary>
        public string LowerName => Loc.T(name.ToLowerInvariant());
        /// <summary>Nom au pluriel en minuscules, traduit : « corvettes lourdes », « vaisseaux amiraux ».</summary>
        public string PluralName => Loc.T(Type switch
        {
            UnitType.VaisseauAmiral => "vaisseaux amiraux",
            UnitType.VaisseauColon => "vaisseaux colons",
            _ => name.ToLowerInvariant().Replace(" ", "s ") + "s",
        });
        public long Cost;
        public BuildingType RequiredBuilding;
        public bool IsShip;
        public bool IsFighter;     // petit vaisseau (chasseur, super chasseur, intercepteur)
        public int SpeedClass;     // vitesse de base : 6 pour tous les vaisseaux, les propulseurs l'augmentent
        public int Attack, Hull;   // puissance de feu et solidité (combats), sans équipement
        public int MissileSlots, ShieldSlots, ModuleSlots; // emplacements d'équipement (voir Equipment)
        public int Carry;          // blindés transportés (navires principaux), davantage avec une soute (module cargo)

        /// <summary>Chasseurs : fabriqués par escadrilles de 5 (prix et durée de fabrication pour toute l'escadrille).</summary>
        public const int FighterGroup = 5;
        /// <summary>Unités livrées par une commande : 5 pour les chasseurs, 1 sinon.</summary>
        public int Group => IsFighter ? FighterGroup : 1;
        public string Icon;        // image UI/vaisseau_<Icon>
        public float BuildSeconds; // à fabrication 100 %

        /// <summary>Unités de carte par seconde (vitesse x1) : la classe de vitesse divisée par 10.</summary>
        public float Speed => SpeedClass * 0.1f;
    }

    /// <summary>
    /// Toutes les valeurs d'équilibrage du jeu, au même endroit.
    /// Le jeu est en temps réel : les revenus sont exprimés par minute de jeu (aucun entretien : on ne paie que la construction),
    /// les durées en secondes de jeu (à vitesse x1).
    /// </summary>
    public static class GameConfig
    {
        public const long StartingMoney = 150000;
        public const int StartingArmored = 2;

        // ---- Rythme de la partie : tous les réglages de vitesse au même endroit ----
        /// <summary>Secondes de jeu par seconde réelle en vitesse x1 (x1 vaut l'ancienne vitesse x2).</summary>
        public const float TimeScale = 2f;
        /// <summary>En ligne, la vitesse est fixe : x2, pour des parties plus courtes (le serveur tient l'horloge).</summary>
        public const float OnlineSpeed = 2f;
        /// <summary>Multiplicateur des prix des bâtiments, blindés et équipements (prix de base dans les tableaux). Les vaisseaux sont déjà au prix réel.</summary>
        public const float CostScale = 2f;
        /// <summary>Durée des recherches (x3 = trois fois plus long) et leur prix.</summary>
        public const float ResearchTimeScale = 3f, ResearchCostScale = 2f;
        /// <summary>Vitesse des vaisseaux sur la carte (0,4 = 2,5 fois plus lents).</summary>
        public const float FleetSpeedScale = 0.4f;

        // Production des unités façon Imperium Galactica 2 : une capacité en € par minute (à fabrication 100 %).
        // Une commande d'unité avance au rythme de l'argent qu'on y dépense : un vaisseau de 120 000 € dans un
        // chantier à 5 000 €/min prend 24 min et coûte 5 000 €/min pendant ce temps. Deux chantiers sur la
        // planète : deux fois plus vite, mais deux fois plus de dépense par minute. Sans argent, tout s'arrête.
        /// <summary>Bâtiments : payés en entier à la pose, puis construits en ce temps fixe, tous en même temps.</summary>
        public const float BuildingSeconds = 30f;
        /// <summary>Centre d'une nouvelle colonie : 5 minutes, gratuit ; les colons s'installent à la fin.</summary>
        public const float ColonyCentreSeconds = 300f;
        // Versions améliorées (recherche) : chacune produit 2 fois plus que la précédente pour 1,5 fois plus d'employés.
        /// <summary>Par chantier spatial de base (vaisseaux).</summary>
        public const double ShipyardPerMin = 5000;
        /// <summary>Par usine de blindés de base.</summary>
        public const double TankFactoryPerMin = 3000;

        static GameConfig()
        {
            foreach (var b in Buildings.Values) b.Cost = (long)(b.Cost * CostScale);
            foreach (var u in Units.Values) if (!u.IsShip) u.Cost = (long)(u.Cost * CostScale);
        }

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

        /// <summary>
        /// Radar embarqué des vaisseaux : pleine portée près des radars des planètes de l'empire, puis de plus en plus
        /// court à mesure que le vaisseau s'en éloigne (plus de relais), jusqu'à ne plus rien détecter du tout.
        /// </summary>
        public const float RadarShip = 5f;
        /// <summary>Portée d'un radar de vaisseau très loin de chez lui : 0, plus aucun radar.</summary>
        public const float RadarShipMin = 0f;
        /// <summary>Distance (au-delà du bord des radars des planètes) où le radar d'un vaisseau s'éteint.</summary>
        public const float RadarShipFalloff = 15f;

        /// <summary>
        /// Portée du radar d'un vaisseau de cet empire à cette position : RadarShip tant qu'il est dans (ou au bord de)
        /// la zone couverte par les radars de ses planètes, puis baisse en ligne droite jusqu'à RadarShipMin
        /// à RadarShipFalloff unités de cette zone. Un empire sans planète n'a pas de relais : pas de radar.
        /// </summary>
        public static float ShipRadar(GameState s, int ownerId, Vector2 pos)
        {
            float gap = float.MaxValue; // distance au bord du radar de planète le plus proche (0 à l'intérieur)
            foreach (var st in s.stars)
            {
                if (st.ownerId != ownerId) continue;
                float d = (st.Position - pos).magnitude - Radar(s, st);
                if (d < gap) gap = d;
                if (gap <= 0) break;
            }
            if (gap == float.MaxValue) return RadarShipMin;
            return Mathf.Lerp(RadarShip, RadarShipMin, Mathf.Max(0f, gap) / RadarShipFalloff) * RaceCatalog.Of(s.Empire(ownerId)).RadarMultiplier;
        }

        public static float ShipRadar(GameState s, FleetData f) => ShipRadar(s, f.ownerId, f.Position);

        /// <summary>Paliers possibles pour la fabrication et la démographie (en %).</summary>
        public static readonly int[] StatSteps = { 50, 75, 100, 150, 200, 210 };
        /// <summary>Probabilité relative de chaque palier (100 % le plus courant, 210 % rarissime).</summary>
        public static readonly int[] StatWeights = { 14, 24, 30, 18, 10, 4 };

        public static float Radar(GameState s, StarData st)
        {
            var e = s.Empire(st.ownerId);
            // Pas de radar tant que le centre de colonie n'est pas terminé.
            return e == null || !st.Has(BuildingType.CentreColonie) ? 0f : Radars[Mathf.Clamp(e.radarLevel, 0, Radars.Length - 1)].Range * RaceCatalog.Of(e).RadarMultiplier;
        }

        public static readonly Dictionary<BuildingType, BuildingDef> Buildings = new()
        {
            // ---- Cœur de la colonie (posé à la fondation, ne se construit pas) ----
            [BuildingType.CentreColonie] = new BuildingDef
            {
                Type = BuildingType.CentreColonie, Name = "Centre de colonie", Sprite = "centre_colonie", Size = 2,
                Buildable = false, Infrastructure = true,
                Description = "Cœur de la colonie : couvre les besoins de 2 M hab., énergie +10",
                Energy = 10, Housing = 2_000_000, Food = 2_000_000, Health = 2_000_000, Security = 2_000_000, Fire = 2_000_000,
            },

            // ---- Infrastructures : les besoins des habitants ----
            // Peu de gestion : avec le centre (2 M), un seul bâtiment de chaque besoin suffit à une planète normale (10 M).
            // Les versions débloquées par la recherche couvrent les plus grandes (jusqu'à 21 M) avec un seul bâtiment aussi :
            // chacune produit 2 fois plus que la précédente, pour 1,5 fois plus d'employés.
            [BuildingType.Maisons] = new BuildingDef
            {
                Type = BuildingType.Maisons, Name = "Maisons", Sprite = "maisons", Unique = false, Infrastructure = true,
                Description = "Logement : 8 M hab.", Cost = 10000, BuildSeconds = 30,
                Workers = 10_000, Energy = -1, Housing = 8_000_000,
            },
            [BuildingType.Restaurant] = new BuildingDef
            {
                Type = BuildingType.Restaurant, Name = "Restaurant", Sprite = "restaurant", Unique = false, Infrastructure = true,
                Description = "Nourriture : 8 M hab.", Cost = 12000, BuildSeconds = 30,
                Workers = 40_000, Energy = -2, Food = 8_000_000,
            },
            [BuildingType.Hopital] = new BuildingDef
            {
                Type = BuildingType.Hopital, Name = "Hôpital", Sprite = "hopital", Size = 2, Unique = false, Infrastructure = true,
                Description = "Santé : 20 M hab.", Cost = 25000, BuildSeconds = 50,
                Workers = 50_000, Energy = -3, Health = 20_000_000,
            },
            [BuildingType.PostePolice] = new BuildingDef
            {
                Type = BuildingType.PostePolice, Name = "Poste de police", Sprite = "police", Unique = false, Infrastructure = true,
                Description = "Sécurité : 20 M hab.", Cost = 12000, BuildSeconds = 30,
                Workers = 25_000, Energy = -1, Security = 20_000_000,
            },
            [BuildingType.CasernePompiers] = new BuildingDef
            {
                Type = BuildingType.CasernePompiers, Name = "Caserne de pompiers", Sprite = "pompiers", Unique = false, Infrastructure = true,
                Description = "Incendie : 20 M hab.", Cost = 12000, BuildSeconds = 30,
                Workers = 25_000, Energy = -1, Fire = 20_000_000,
            },
            [BuildingType.Parc] = new BuildingDef
            {
                Type = BuildingType.Parc, Name = "Parc", Sprite = "parc", Unique = false, Infrastructure = true,
                Description = "Moral : +3", Cost = 6000, BuildSeconds = 20,
                Workers = 10_000, Morale = 3,
            },
            [BuildingType.CentraleSolaire] = new BuildingDef
            {
                Type = BuildingType.CentraleSolaire, Name = "Centrale solaire", Sprite = "solaire", Unique = false, Infrastructure = true,
                Description = "Énergie : +30", Cost = 15000, BuildSeconds = 40,
                Workers = 40_000, Energy = 30,
            },
            [BuildingType.CentraleNucleaire] = new BuildingDef
            {
                Type = BuildingType.CentraleNucleaire, Name = "Centrale nucléaire", Sprite = "nucleaire", Size = 2, Unique = false, Infrastructure = true,
                Description = "Énergie : +60", Cost = 45000, BuildSeconds = 90,
                Workers = 60_000, Energy = 60,
            },

            // Visuels provisoires : ceux des maisons et du restaurant.
            [BuildingType.GrandeMaison] = new BuildingDef
            {
                Type = BuildingType.GrandeMaison, Name = "Grande maison", Sprite = "maisons", Unique = false, Infrastructure = true,
                Description = "Logement : 16 M hab.", Cost = 18000, BuildSeconds = 40,
                Workers = 15_000, Energy = -2, Housing = 16_000_000,
            },
            [BuildingType.CantinePublique] = new BuildingDef
            {
                Type = BuildingType.CantinePublique, Name = "Cantine publique", Sprite = "restaurant", Unique = false, Infrastructure = true,
                Description = "Nourriture : 16 M hab.", Cost = 20000, BuildSeconds = 40,
                Workers = 60_000, Energy = -3, Food = 16_000_000,
            },
            [BuildingType.Immeubles] = new BuildingDef
            {
                Type = BuildingType.Immeubles, Name = "Immeubles", Sprite = "immeubles", Size = 2, Unique = false, Infrastructure = true,
                Description = "Logement : 32 M hab.", Cost = 30000, BuildSeconds = 60,
                Workers = 22_500, Energy = -3, Housing = 32_000_000,
            },
            [BuildingType.FermeHydroponique] = new BuildingDef
            {
                Type = BuildingType.FermeHydroponique, Name = "Ferme hydroponique", Sprite = "ferme", Size = 2, Unique = false, Infrastructure = true,
                Description = "Nourriture : 32 M hab.", Cost = 30000, BuildSeconds = 60,
                Workers = 90_000, Energy = -4, Food = 32_000_000,
            },
            [BuildingType.Stade] = new BuildingDef
            {
                Type = BuildingType.Stade, Name = "Stade", Sprite = "stade", Size = 2, Unique = false, Infrastructure = true,
                Description = "Moral : +8", Cost = 35000, BuildSeconds = 70,
                Workers = 30_000, Energy = -2, Morale = 8,
            },
            [BuildingType.CentraleFusion] = new BuildingDef
            {
                Type = BuildingType.CentraleFusion, Name = "Centrale à fusion", Sprite = "fusion", Size = 2, Unique = false, Infrastructure = true,
                Description = "Énergie : +120", Cost = 90000, BuildSeconds = 140,
                Workers = 90_000, Energy = 120,
            },

            // ---- Recherche ----
            // Chaque centre ajoute 1 au niveau technique de son domaine, dans tout l'empire.
            [BuildingType.RechercheBatiments] = new BuildingDef
            {
                Type = BuildingType.RechercheBatiments, Name = "Centre R&D urbain", Sprite = "labo_civil", Unique = false,
                Description = "Niveau technique urbain +1", Cost = 20000, BuildSeconds = 45,
                Workers = 80_000, Energy = -3,
            },
            [BuildingType.RechercheVaisseaux] = new BuildingDef
            {
                Type = BuildingType.RechercheVaisseaux, Name = "Centre R&D spatial", Sprite = "labo_vaisseaux", Unique = false,
                Description = "Niveau technique spatial +1", Cost = 25000, BuildSeconds = 50,
                Workers = 90_000, Energy = -4,
            },
            [BuildingType.RechercheBlindes] = new BuildingDef
            {
                Type = BuildingType.RechercheBlindes, Name = "Centre R&D terrestre", Sprite = "labo_militaire", Unique = false,
                Description = "Niveau technique terrestre +1", Cost = 20000, BuildSeconds = 45,
                Workers = 80_000, Energy = -3,
            },

            // ---- Économie et défense ----
            [BuildingType.CentreAffaires] = new BuildingDef
            {
                Type = BuildingType.CentreAffaires, Name = "Centre d'affaires", Sprite = "affaires", Unique = false,
                Description = "Commerce : +10 % des impôts, mais baisse le moral", Cost = 20000, BuildSeconds = 40,
                Workers = 400_000, Energy = -3, IncomePercent = 10, CommerceWeight = 1,
            },
            [BuildingType.QuartierAffaires] = new BuildingDef
            {
                Type = BuildingType.QuartierAffaires, Name = "Quartier d'affaires", Sprite = "affaires", Unique = false,
                Description = "Commerce : +20 % des impôts, mais baisse le moral", Cost = 35000, BuildSeconds = 60,
                Workers = 600_000, Energy = -4, IncomePercent = 20, CommerceWeight = 1.5f,
            },
            [BuildingType.PlaceBoursiere] = new BuildingDef
            {
                Type = BuildingType.PlaceBoursiere, Name = "Place boursière", Sprite = "affaires", Unique = false,
                Description = "Commerce : +40 % des impôts, mais baisse le moral", Cost = 60000, BuildSeconds = 90,
                Workers = 900_000, Energy = -6, IncomePercent = 40, CommerceWeight = 2.25f,
            },
            [BuildingType.ChantierSpatial] = new BuildingDef
            {
                Type = BuildingType.ChantierSpatial, Name = "Chantier spatial", Sprite = "chantier_spatial", Size = 2, Unique = false,
                Description = "Vaisseaux : +5K € / min de production", Cost = 30000, BuildSeconds = 60,
                Workers = 500_000, Energy = -4, ShipsPerMin = ShipyardPerMin,
            },
            [BuildingType.ChantierModulaire] = new BuildingDef
            {
                Type = BuildingType.ChantierModulaire, Name = "Chantier modulaire", Sprite = "chantier_spatial", Size = 2, Unique = false,
                Description = "Vaisseaux : +10K € / min de production", Cost = 50000, BuildSeconds = 80,
                Workers = 750_000, Energy = -6, ShipsPerMin = 2 * ShipyardPerMin,
            },
            [BuildingType.ChantierAutomatise] = new BuildingDef
            {
                Type = BuildingType.ChantierAutomatise, Name = "Chantier automatisé", Sprite = "chantier_spatial", Size = 2, Unique = false,
                Description = "Vaisseaux : +20K € / min de production", Cost = 85000, BuildSeconds = 110,
                Workers = 1_125_000, Energy = -9, ShipsPerMin = 4 * ShipyardPerMin,
            },
            [BuildingType.ChantierNano] = new BuildingDef
            {
                Type = BuildingType.ChantierNano, Name = "Chantier nanotechnique", Sprite = "chantier_spatial", Size = 2, Unique = false,
                Description = "Vaisseaux : +40K € / min de production", Cost = 140000, BuildSeconds = 150,
                Workers = 1_687_500, Energy = -13, ShipsPerMin = 8 * ShipyardPerMin,
            },
            [BuildingType.UsineBlindes] = new BuildingDef
            {
                Type = BuildingType.UsineBlindes, Name = "Usine de blindés", Sprite = "usine", Size = 2, Unique = false,
                Description = "Blindés : +3K € / min de production", Cost = 25000, BuildSeconds = 50,
                Workers = 300_000, Energy = -3, TanksPerMin = TankFactoryPerMin,
            },
            [BuildingType.UsineMontage] = new BuildingDef
            {
                Type = BuildingType.UsineMontage, Name = "Usine de montage", Sprite = "usine", Size = 2, Unique = false,
                Description = "Blindés : +6K € / min de production", Cost = 42000, BuildSeconds = 70,
                Workers = 450_000, Energy = -4, TanksPerMin = 2 * TankFactoryPerMin,
            },
            [BuildingType.UsineRobotisee] = new BuildingDef
            {
                Type = BuildingType.UsineRobotisee, Name = "Usine robotisée", Sprite = "usine", Size = 2, Unique = false,
                Description = "Blindés : +12K € / min de production", Cost = 70000, BuildSeconds = 100,
                Workers = 675_000, Energy = -6, TanksPerMin = 4 * TankFactoryPerMin,
            },
            [BuildingType.UsineNano] = new BuildingDef
            {
                Type = BuildingType.UsineNano, Name = "Usine nanotechnique", Sprite = "usine", Size = 2, Unique = false,
                Description = "Blindés : +24K € / min de production", Cost = 115000, BuildSeconds = 140,
                Workers = 1_012_500, Energy = -9, TanksPerMin = 8 * TankFactoryPerMin,
            },
            [BuildingType.BouclierPlanetaire] = new BuildingDef
            {
                Type = BuildingType.BouclierPlanetaire, Name = "Bouclier planétaire", Sprite = "bouclier",
                Description = "Défense (combats à venir)", Cost = 40000, BuildSeconds = 80,
                Workers = 50_000, Energy = -5,
            },
            [BuildingType.StationDefense] = new BuildingDef
            {
                Type = BuildingType.StationDefense, Name = "Station de défense", Sprite = "defense", Unique = false,
                Description = "Tourelle : tire sur les blindés ennemis qui débarquent", Cost = 15000, BuildSeconds = 40,
                Workers = 20_000, Energy = -2,
            },
        };

        public static readonly Dictionary<UnitType, UnitDef> Units = new()
        {
            // ---- Blindés (garnison au sol) ----
            [UnitType.Blinde] = new UnitDef
            {
                Type = UnitType.Blinde, Name = "Blindé léger",
                Description = "Défend la planète au sol", Cost = 8000, BuildSeconds = 15,
                RequiredBuilding = BuildingType.UsineBlindes, IsShip = false,
                Attack = 4, Hull = 40, MissileSlots = 1, ShieldSlots = 1, ModuleSlots = 1,
            },
            [UnitType.CharLourd] = new UnitDef
            {
                Type = UnitType.CharLourd, Name = "Char lourd",
                Description = "Blindage épais, canon lourd", Cost = 20000, BuildSeconds = 30,
                RequiredBuilding = BuildingType.UsineBlindes, IsShip = false,
                Attack = 10, Hull = 120, MissileSlots = 2, ShieldSlots = 2, ModuleSlots = 1,
            },
            [UnitType.Artillerie] = new UnitDef
            {
                Type = UnitType.Artillerie, Name = "Artillerie mobile",
                Description = "Frappe de loin, peu protégée", Cost = 24000, BuildSeconds = 35,
                RequiredBuilding = BuildingType.UsineBlindes, IsShip = false,
                Attack = 18, Hull = 50, MissileSlots = 3, ShieldSlots = 0, ModuleSlots = 1,
            },
            [UnitType.VaisseauColon] = Ship(UnitType.VaisseauColon, "Vaisseau colon", "colon", "Colonise une planète libre",
                120000, 45, speed: 6, attack: 0, hull: 120, slots: (0, 1, 1)),

            // Tous les vaisseaux vont à la vitesse 6 : seuls les propulseurs (modules) les rendent plus rapides.
            // Petits vaisseaux : ils suivent la vitesse des navires principaux de leur flotte.
            // Chasseurs : par escadrilles de 5 (prix pour l'escadrille, forces par chasseur), sans emplacement de module.
            [UnitType.Chasseur] = Ship(UnitType.Chasseur, "Chasseur", "chasseur", "Petit vaisseau d'escorte, en escadrille de 5",
                20000, 30, speed: 6, attack: 3, hull: 15, fighter: true, slots: (1, 0, 0)),
            [UnitType.SuperChasseur] = Ship(UnitType.SuperChasseur, "Super chasseur", "super_chasseur", "Chasseur lourdement armé, en escadrille de 5",
                35000, 45, speed: 6, attack: 5, hull: 28, fighter: true, slots: (2, 0, 0)),
            [UnitType.Intercepteur] = Ship(UnitType.Intercepteur, "Intercepteur", "intercepteur", "Chasse les chasseurs ennemis, en escadrille de 5",
                60000, 55, speed: 6, attack: 7, hull: 34, fighter: true, slots: (2, 1, 0)), // le meilleur chasseur

            // Navires principaux : la flotte avance à la vitesse du plus lent d'entre eux.
            // Du plus faible au plus fort : destroyer, destroyer lourd, corvette, corvette lourde, vaisseau amiral.
            [UnitType.Destroyer] = Ship(UnitType.Destroyer, "Destroyer", "destroyer", "Navire principal de base, le plus léger",
                85000, 30, speed: 6, attack: 18, hull: 150, slots: (2, 1, 1), carry: 1),
            [UnitType.DestroyerLourd] = Ship(UnitType.DestroyerLourd, "Destroyer lourd", "destroyer_lourd", "Destroyer blindé, plus de canons",
                105000, 45, speed: 6, attack: 30, hull: 260, slots: (3, 1, 2), carry: 1),
            [UnitType.Corvette] = Ship(UnitType.Corvette, "Corvette", "corvette", "Navire de ligne, gros dégâts",
                150000, 70, speed: 6, attack: 55, hull: 500, slots: (4, 2, 2), carry: 2),
            [UnitType.CorvetteLourde] = Ship(UnitType.CorvetteLourde, "Corvette lourde", "corvette_lourde", "Cuirassé de ligne, très gros dégâts",
                200000, 100, speed: 6, attack: 90, hull: 850, slots: (6, 3, 2), carry: 2),
            [UnitType.VaisseauAmiral] = Ship(UnitType.VaisseauAmiral, "Vaisseau amiral", "amiral", "Le plus puissant navire de la flotte",
                300000, 180, speed: 6, attack: 200, hull: 2200, slots: (10, 4, 3), carry: 4),
        };

        static UnitDef Ship(UnitType t, string name, string icon, string description, long cost, float seconds,
            int speed, int attack, int hull, bool fighter = false, (int m, int s, int mod) slots = default, int carry = 0) => new()
        {
            Type = t, Name = name, Icon = icon, Description = description, Cost = cost, BuildSeconds = seconds,
            RequiredBuilding = BuildingType.ChantierSpatial, IsShip = true, IsFighter = fighter, SpeedClass = speed,
            Attack = attack, Hull = hull, MissileSlots = slots.m, ShieldSlots = slots.s, ModuleSlots = slots.mod, Carry = carry,
        };

        public static string StarClassName(StarClass c) => Loc.T(c switch
        {
            StarClass.Jaune => "jaune",
            StarClass.Orange => "orange",
            StarClass.Rouge => "naine rouge",
            StarClass.Blanche => "blanche",
            _ => "géante bleue",
        });

        static readonly NumberFormatInfo MoneyFormat = new() { NumberGroupSeparator = " ", NumberDecimalDigits = 0, NumberDecimalSeparator = "," };

        /// <summary>
        /// Argent en abrégé, pour que les montants ne bougent pas sans arrêt : « 0,5K € », « 30K € », « 400K € », « 1,5M € ».
        /// Une décimale au plus, aucune à partir de 100K. Arrondi vers le bas : on n'affiche jamais plus que ce qu'on possède.
        /// </summary>
        public static string Money(double v)
        {
            double a = System.Math.Abs(v);
            string n = a >= 1_000_000 ? Tenths(a / 1_000_000) + "M"
                     : a >= 100_000 ? System.Math.Floor(a / 1000).ToString("0", MoneyFormat) + "K"
                     : a >= 100 ? Tenths(a / 1000) + "K"
                     : System.Math.Floor(a).ToString("0", MoneyFormat);
            return (v <= -1 ? "-" : "") + n + " €";
        }

        static string Tenths(double v) => (System.Math.Floor(v * 10 + 1e-6) / 10).ToString("0.#", MoneyFormat);

        public static string SignedMoney(double v) => (v >= 0 ? "+" : "-") + Money(System.Math.Abs(v));

        /// <summary>Nombre d'habitants lisible : « 850 000 » ou « 5,24 M ».</summary>
        public static string People(double v) =>
            v >= 1_000_000 ? (v / 1_000_000).ToString("0.00", MoneyFormat) + " M"
                           : ((long)v).ToString("N0", MoneyFormat);

        /// <summary>Population affichée en continu : en millions, une décimale au plus (« 0,4 M », « 1 M », « 4,5 M »), pour que le texte ne bouge pas sans arrêt.</summary>
        public static string Millions(double v) =>
            v > 0 && v < 100_000 ? "< 0,1 M" : Tenths(v / 1_000_000) + " M";

        /// <summary>Durée de jeu au format 12:34 ou 1:02:03.</summary>
        public static string Duration(double seconds)
        {
            if (double.IsInfinity(seconds) || double.IsNaN(seconds) || seconds > 359999) return "--:--";
            var t = System.TimeSpan.FromSeconds(System.Math.Max(0, seconds));
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
        }
    }
}
