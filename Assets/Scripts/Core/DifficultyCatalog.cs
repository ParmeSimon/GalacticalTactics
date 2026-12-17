using System.Collections.Generic;

namespace GalacticTactics.Core
{
    public enum Difficulty { Facile, Moyen, Difficile, Cauchemar }

    /// <summary>Ville de départ de la capitale du joueur.</summary>
    public enum StartTown
    {
        Complete,   // ville équilibrée : couvre largement les besoins
        Reduite,    // le strict minimum : beaucoup moins de bâtiments
        Vide,       // un centre de colonie et quelques colons, rien d'autre
    }

    public class DifficultyDef
    {
        public Difficulty Level;
        public string Name;
        public string Tagline;

        // ---- Départ du joueur ----
        public int StartPlanets = 1;                // 2 : une colonie déjà fondée près de la capitale
        public StartTown Town = StartTown.Complete;
        public long StartMoney = GameConfig.StartingMoney;
        public int StartArmored = GameConfig.StartingArmored;
        public bool StartColonShip = true;
        public int StartDestroyers = 1;             // flotte de guerre de départ, en orbite de la capitale
        public int StartFighters = 5;   // chasseurs : par escadrilles de 5
        public float PlayerIncome = 1f;             // multiplicateur des revenus du joueur

        // ---- Empires rivaux (IA) ----
        public float AiIncome = 1f;                 // multiplicateur des revenus des rivaux
        public long AiStartMoney = GameConfig.StartingMoney;
        public int AiStartColonShips = 1;
        public int AiStartDestroyers = 1;
        public int AiStartFighters = 5;
        public int AiMaxColonShips = 2;             // vaisseaux colons en service à la fois
        public float AiThinkSeconds = 5f;           // délai entre deux décisions (plus court = plus réactive)
        public float AiPeaceMinutes = 25f;          // trêve : aucun rival n'attaque les planètes du joueur avant (minutes de jeu)

        /// <summary>Longueur maximale d'une ligne d'effet : une seule ligne sur l'écran d'un téléphone.</summary>
        public const int EffectMaxChars = 36;
        /// <summary>Nombre maximal de lignes d'effets : la place entre le slogan et le bouton LANCER LA PARTIE.</summary>
        public const int EffectMaxLines = 4;

        /// <summary>
        /// Texte affiché à la création de partie, tiré des valeurs ci-dessus (toujours à jour).
        /// Quatre lignes courtes au plus : planètes, ressources, flotte, rivaux.
        /// </summary>
        public string[] Effects
        {
            get
            {
                string planets = Town switch
                {
                    StartTown.Complete => StartPlanets > 1 ? $"{StartPlanets} planètes, villes complètes" : "1 planète, ville complète",
                    StartTown.Reduite => "1 planète, peu de bâtiments",
                    _ => "1 planète vide",
                };
                string resources = GameConfig.Money(StartMoney) +
                                   (StartArmored > 0 ? $", {StartArmored} blindé{(StartArmored > 1 ? "s" : "")}" : ", aucun blindé") +
                                   (PlayerIncome != 1f ? $", revenus {Percent(PlayerIncome)}" : "");
                string fleet = StartDestroyers + StartFighters == 0
                    ? (StartColonShip ? "Un vaisseau colon, aucune flotte" : "Aucun vaisseau")
                    : $"{Count(StartDestroyers, "destroyer")}{(StartDestroyers > 0 && StartFighters > 0 ? " + " : "")}{Count(StartFighters, "chasseur")}" +
                      (StartColonShip ? " + colon" : "");
                string rivals = AiIncome == 1f && AiThinkSeconds == 5f && AiMaxColonShips <= 2
                    ? "Rivaux équilibrés"
                    : "Rivaux" + (AiIncome != 1f ? $" : revenus {Percent(AiIncome)}" : "") +
                      (AiThinkSeconds > 5f ? ", lents" : AiThinkSeconds < 5f ? ", réactifs" : AiMaxColonShips > 2 ? $", {AiMaxColonShips} colons" : "");
                return new[] { planets, resources, fleet, rivals };
            }
        }

        static string Count(int n, string name) => n <= 0 ? "" : $"{n} {name}{(n > 1 ? "s" : "")}";

        static string Percent(float m) => (m > 1f ? "+" : "-") + System.Math.Round(System.Math.Abs(m - 1f) * 100) + " %";
    }

    /// <summary>
    /// Niveaux de difficulté : conditions de départ du joueur (planètes, ville, argent, unités)
    /// et modificateurs des empires rivaux (revenus, réactivité, expansion).
    /// </summary>
    public static class DifficultyCatalog
    {
        public static readonly DifficultyDef[] All =
        {
            new DifficultyDef
            {
                Level = Difficulty.Facile, Name = "Facile", Tagline = "Pour découvrir la galaxie.",
                StartPlanets = 2, StartMoney = 250000, StartArmored = 4, StartDestroyers = 2, StartFighters = 10, PlayerIncome = 1.25f,
                AiIncome = 0.8f, AiMaxColonShips = 1, AiThinkSeconds = 10f, AiPeaceMinutes = 45f,
            },
            new DifficultyDef
            {
                Level = Difficulty.Moyen, Name = "Moyen", Tagline = "L'expérience équilibrée.",
            },
            new DifficultyDef
            {
                Level = Difficulty.Difficile, Name = "Difficile", Tagline = "Pour les stratèges confirmés.",
                Town = StartTown.Reduite, StartMoney = 100000, StartArmored = 1, StartDestroyers = 0, StartFighters = 5,
                AiIncome = 1.25f, AiStartMoney = 200000, AiStartColonShips = 2, AiMaxColonShips = 3, AiStartFighters = 10, AiPeaceMinutes = 15f,
            },
            new DifficultyDef
            {
                Level = Difficulty.Cauchemar, Name = "Cauchemar", Tagline = "Toute la galaxie contre vous.",
                Town = StartTown.Vide, StartMoney = 80000, StartArmored = 0, StartColonShip = false, StartDestroyers = 0, StartFighters = 0,
                AiIncome = 1.5f, AiStartMoney = 250000, AiStartColonShips = 2, AiMaxColonShips = 3, AiThinkSeconds = 3f, AiPeaceMinutes = 10f,
                AiStartDestroyers = 2, AiStartFighters = 10,
            },
        };

        public static DifficultyDef Get(Difficulty d) => All[(int)d];
    }
}
