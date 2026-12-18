using System;
using System.Collections.Generic;

namespace GalacticTactics.Core
{
    /// <summary>Ce qu'une race cherche d'abord quand elle choisit une planète à attaquer.</summary>
    public enum AiTarget
    {
        Proche,       // grignote ses voisins
        Faible,       // la proie la moins bien défendue
        Riche,        // les mondes les plus peuplés, capitales comprises
        Imprevisible, // change d'avis toutes les quelques minutes
    }

    /// <summary>
    /// Doctrine d'une race jouée par l'IA : tous les réglages de son caractère au même endroit.
    /// La difficulté s'y ajoute (revenus, réactivité, vaisseaux colons, trêve avec le joueur) : voir DifficultyDef.
    /// Montants en €, durées en minutes de jeu, distances en unités de carte (272 x 152).
    /// </summary>
    public class AiDoctrine
    {
        public string RaceId;
        string style;
        public string Style { get => Loc.T(style); set => style = value; } // résumé du caractère, affiché en diplomatie

        // ---- Économie et expansion ----
        public int ColonShips;                  // vaisseaux colons en plus (ou en moins) de ceux de la difficulté
        public float Picky = 0.5f;              // choix des mondes à coloniser : 0 le plus proche, 1 surtout le plus prometteur
        public int Business = 2;                // centres d'affaires par planète
        public int MaxTax = 5;                  // palier d'impôt à ne pas dépasser (Population.TaxLevels)
        public float MoraleFloor = 50f;         // moral en dessous duquel les impôts baissent
        public double Reserve = 20000;          // argent gardé de côté

        // ---- Recherche ----
        public int Urban = 3, Space = 3, Ground = 1; // centres de recherche voulus dans chaque domaine
        public string[] Priorities = Array.Empty<string>(); // technologies visées d'abord (avec leurs prérequis)
        public string[] Modules = Array.Empty<string>();    // modules préférés des vaisseaux, du meilleur au moins bon

        // ---- Armée ----
        public float MilitaryShare = 0.4f;      // part de la flotte de guerre dans ce qui est dépensé (le reste : colonies)
        public double FleetPerColony = 200000;  // valeur maximale de la flotte, par colonie (davantage si l'argent s'accumule)
        public float Industry = 0.5f;           // part des revenus que les chantiers spatiaux doivent pouvoir dépenser
        public int TankFactories = 1;           // usines de blindés à la capitale
        public int Garrison = 4;                // blindés qui ne quittent jamais la capitale
        public int StationsCapital = 2, StationsColony = 1;
        public Dictionary<UnitType, float> Ships = new(); // composition voulue (part de la valeur de la flotte)
        public Dictionary<UnitType, float> Tanks = new();

        // ---- Guerre ----
        public float WarAfter = 20f;            // première offensive possible
        public float Odds = 1.3f;               // rapport de force exigé pour attaquer (moins de 1 : attaque même en infériorité)
        public int Raids = 1;                   // offensives en même temps
        public float Reach = 60f;               // distance maximale d'une cible à ses colonies
        public double StrikeMin = 250000;       // valeur minimale d'une flotte d'attaque
        public double StrikeMax = 1000000;      // au-delà, la flotte se divise en plusieurs groupes
        public float HomeGuard = 0.2f;          // part de la flotte qui reste défendre la capitale
        public AiTarget Target = AiTarget.Proche;

        // ---- Diplomatie avec le joueur (voir Diplomacy) ----
        public int Attitude;                    // opinion naturelle du joueur (-100 à 100)
        public float Greed = 1f;                // effet des cadeaux
        public float RespectsForce = 1f;        // poids du rapport de force pour accepter la paix
        public int TradeFrom = 20;              // opinion demandée pour un accord commercial
        public int BreakBelow = -30;            // opinion sous laquelle il rompt la paix

        // ---------------- Les 7 races ----------------

        public static readonly AiDoctrine[] All =
        {
            new()
            {
                RaceId = "solarien", Style = "Marchands : s'enrichissent, se défendent bien, n'attaquent qu'à coup sûr",
                Picky = 0.8f, Business = 5, MaxTax = 5, MoraleFloor = 58f, Reserve = 30000,
                Urban = 4, Space = 4, Ground = 2,
                Priorities = new[] { "medecine", "finance", "fission", "missiles", "genetique", "laser", "deflecteurs", "croiseur", "bourse" },
                Modules = new[] { "nano_reparateurs", "calculateur_tir", "propulseur_ionique" },
                MilitaryShare = 0.3f, FleetPerColony = 150000, Industry = 0.4f,
                Garrison = 6, StationsCapital = 3, StationsColony = 2,
                Ships = Mix((UnitType.Chasseur, 1), (UnitType.Intercepteur, 2), (UnitType.Destroyer, 3), (UnitType.DestroyerLourd, 3),
                            (UnitType.Corvette, 4), (UnitType.CorvetteLourde, 3), (UnitType.VaisseauAmiral, 2)),
                Tanks = Mix((UnitType.Blinde, 2), (UnitType.CharLourd, 3), (UnitType.Artillerie, 1)),
                WarAfter = 40, Odds = 1.8f, Raids = 1, Reach = 45, StrikeMin = 400000, StrikeMax = 1500000, HomeGuard = 0.4f,
                Target = AiTarget.Riche,
                Attitude = 20, Greed = 1.5f, RespectsForce = 0.5f, TradeFrom = 5, BreakBelow = -35,
            },
            new()
            {
                RaceId = "kraal", Style = "Clans guerriers : attaquent tôt et sans relâche, vagues de blindés",
                Picky = 0.2f, Business = 2, MaxTax = 6, MoraleFloor = 42f, Reserve = 10000,
                Urban = 3, Space = 4, Ground = 4,
                Priorities = new[] { "tourelle", "missiles", "medecine", "chars", "laser", "chaines", "reactif", "soute", "tourellelourde" },
                Modules = new[] { "soute_blindes", "calculateur_tir", "propulseur_ionique" },
                MilitaryShare = 0.6f, FleetPerColony = 300000, Industry = 0.8f,
                TankFactories = 3, Garrison = 4, StationsCapital = 1, StationsColony = 1,
                Ships = Mix((UnitType.Chasseur, 2), (UnitType.SuperChasseur, 1), (UnitType.Destroyer, 6), (UnitType.DestroyerLourd, 5),
                            (UnitType.Corvette, 4), (UnitType.CorvetteLourde, 2), (UnitType.VaisseauAmiral, 2)),
                Tanks = Mix((UnitType.Blinde, 1), (UnitType.CharLourd, 5), (UnitType.Artillerie, 2)),
                WarAfter = 10, Odds = 1.1f, Raids = 2, Reach = 70, StrikeMin = 170000, StrikeMax = 900000, HomeGuard = 0.1f,
                Target = AiTarget.Proche,
                Attitude = -25, Greed = 0.7f, RespectsForce = 2f, TradeFrom = 30, BreakBelow = -30,
            },
            new()
            {
                RaceId = "ithari", Style = "Pillards rapides : petites flottes véloces qui frappent loin les mondes mal gardés",
                ColonShips = 1, Picky = 0.6f, Business = 3, MaxTax = 4, MoraleFloor = 58f, Reserve = 20000,
                Urban = 3, Space = 5, Ground = 1,
                Priorities = new[] { "propulsion", "radar2", "medecine", "propaux", "missiles", "chasseurs", "laser", "propplasma", "croiseur", "hyperprop" },
                Modules = new[] { "hyperpropulseur", "propulseur_plasma", "propulseur_aux", "propulseur_ionique" },
                MilitaryShare = 0.4f, FleetPerColony = 170000, Industry = 0.5f,
                Garrison = 3, StationsCapital = 1, StationsColony = 1,
                Ships = Mix((UnitType.Chasseur, 2), (UnitType.Intercepteur, 4), (UnitType.Destroyer, 5), (UnitType.DestroyerLourd, 2),
                            (UnitType.Corvette, 4)),
                Tanks = Mix((UnitType.Blinde, 4), (UnitType.CharLourd, 1)),
                WarAfter = 18, Odds = 1.25f, Raids = 4, Reach = 120, StrikeMin = 100000, StrikeMax = 350000, HomeGuard = 0.2f,
                Target = AiTarget.Faible,
                Attitude = 5, Greed = 1f, RespectsForce = 1f, TradeFrom = 20, BreakBelow = -20,
            },
            new()
            {
                RaceId = "vex", Style = "Essaim : colonise partout, submerge l'ennemi sous des nuées de chasseurs, accepte les pertes",
                ColonShips = 2, Picky = 0f, Business = 2, MaxTax = 6, MoraleFloor = 45f, Reserve = 5000,
                Urban = 4, Space = 3, Ground = 1,
                Priorities = new[] { "medecine", "genetique", "missiles", "chaines", "chasseurs", "torpilles", "automatisation" },
                Modules = new[] { "soute_blindes", "propulseur_ionique" },
                MilitaryShare = 0.5f, FleetPerColony = 250000, Industry = 0.7f,
                TankFactories = 2, Garrison = 2, StationsCapital = 1, StationsColony = 1,
                Ships = Mix((UnitType.Chasseur, 4), (UnitType.SuperChasseur, 5), (UnitType.Intercepteur, 2), (UnitType.Destroyer, 4)),
                Tanks = Mix((UnitType.Blinde, 1)),
                WarAfter = 15, Odds = 0.9f, Raids = 3, Reach = 60, StrikeMin = 200000, StrikeMax = 700000, HomeGuard = 0f,
                Target = AiTarget.Proche,
                Attitude = -40, Greed = 0.6f, RespectsForce = 0.5f, TradeFrom = 35, BreakBelow = -25,
            },
            new()
            {
                RaceId = "orrhun", Style = "Forteresse : lents, mondes hérissés de stations, puis une armada écrasante",
                ColonShips = -1, Picky = 0.7f, Business = 3, MaxTax = 5, MoraleFloor = 50f, Reserve = 20000,
                Urban = 4, Space = 4, Ground = 3,
                Priorities = new[] { "medecine", "fission", "missiles", "deflecteurs", "laser", "champs", "propaux", "torpilles", "croiseur", "reactif" },
                Modules = new[] { "nano_reparateurs", "calculateur_tir" },
                MilitaryShare = 0.5f, FleetPerColony = 350000, Industry = 0.6f,
                Garrison = 8, StationsCapital = 5, StationsColony = 3,
                Ships = Mix((UnitType.Destroyer, 2), (UnitType.DestroyerLourd, 4), (UnitType.Corvette, 5), (UnitType.CorvetteLourde, 6),
                            (UnitType.VaisseauAmiral, 8)),
                Tanks = Mix((UnitType.CharLourd, 5), (UnitType.Artillerie, 3), (UnitType.Blinde, 0.5f)),
                WarAfter = 45, Odds = 1.5f, Raids = 1, Reach = 55, StrikeMin = 900000, StrikeMax = 4000000, HomeGuard = 0.25f,
                Target = AiTarget.Proche,
                Attitude = 10, Greed = 0.8f, RespectsForce = 0.5f, TradeFrom = 25, BreakBelow = -60,
            },
            new()
            {
                RaceId = "nysseen", Style = "Insaisissables : grands savants, flottes invisibles, cibles imprévisibles",
                Picky = 0.9f, Business = 3, MaxTax = 4, MoraleFloor = 58f, Reserve = 15000,
                Urban = 4, Space = 6, Ground = 1,
                Priorities = new[] { "medecine", "deflecteurs", "furtivite", "missiles", "laser", "torpilles", "champs", "croiseur", "antimatiere", "quantique" },
                Modules = new[] { "module_furtif", "calculateur_tir" },
                MilitaryShare = 0.35f, FleetPerColony = 180000, Industry = 0.4f,
                Garrison = 5, StationsCapital = 3, StationsColony = 2,
                Ships = Mix((UnitType.Destroyer, 3), (UnitType.DestroyerLourd, 4), (UnitType.Corvette, 5), (UnitType.CorvetteLourde, 4),
                            (UnitType.VaisseauAmiral, 2)),
                Tanks = Mix((UnitType.Blinde, 2), (UnitType.CharLourd, 2)),
                WarAfter = 30, Odds = 1.35f, Raids = 2, Reach = 100, StrikeMin = 250000, StrikeMax = 800000, HomeGuard = 0.3f,
                Target = AiTarget.Imprevisible,
                Attitude = 0, Greed = 0.8f, RespectsForce = 0.5f, TradeFrom = 20, BreakBelow = -5,
            },
            new()
            {
                RaceId = "synthari", Style = "Machines méthodiques : industrie d'abord, grandes flottes ensuite, visent les mondes les plus peuplés",
                Picky = 0.4f, Business = 3, MaxTax = 7, MoraleFloor = 38f, Reserve = 15000,
                Urban = 5, Space = 4, Ground = 2,
                Priorities = new[] { "chaines", "medecine", "missiles", "fission", "laser", "robotique", "automatisation", "deflecteurs", "propaux", "torpilles", "croiseur" },
                Modules = new[] { "calculateur_tir", "nano_reparateurs" },
                MilitaryShare = 0.55f, FleetPerColony = 350000, Industry = 0.9f,
                TankFactories = 2, Garrison = 4, StationsCapital = 2, StationsColony = 1,
                Ships = Mix((UnitType.Chasseur, 2), (UnitType.SuperChasseur, 2), (UnitType.Destroyer, 4), (UnitType.DestroyerLourd, 5),
                            (UnitType.Corvette, 5), (UnitType.CorvetteLourde, 5), (UnitType.VaisseauAmiral, 4)),
                Tanks = Mix((UnitType.Blinde, 1), (UnitType.CharLourd, 3), (UnitType.Artillerie, 3)),
                WarAfter = 25, Odds = 1.3f, Raids = 2, Reach = 80, StrikeMin = 500000, StrikeMax = 1800000, HomeGuard = 0.2f,
                Target = AiTarget.Riche,
                Attitude = -15, Greed = 0.5f, RespectsForce = 1.5f, TradeFrom = 15, BreakBelow = -30,
            },
        };

        static Dictionary<UnitType, float> Mix(params (UnitType type, float weight)[] parts)
        {
            var d = new Dictionary<UnitType, float>();
            foreach (var (t, w) in parts) d[t] = w;
            return d;
        }

        public static AiDoctrine Get(string raceId)
        {
            foreach (var d in All)
                if (d.RaceId == raceId) return d;
            return All[0];
        }
    }
}
