namespace GalacticTactics.Core
{
    public enum Difficulty { Facile, Moyen, Difficile, Cauchemar }

    public class DifficultyDef
    {
        public Difficulty Level;
        public string Name;
        public string Tagline;
        public string[] Effects;
    }

    /// <summary>
    /// Niveaux de difficulté. Textes provisoires : les effets ne sont pas encore appliqués en jeu.
    /// </summary>
    public static class DifficultyCatalog
    {
        public static readonly DifficultyDef[] All =
        {
            new DifficultyDef
            {
                Level = Difficulty.Facile, Name = "Facile", Tagline = "Pour découvrir la galaxie.",
                Effects = new[] { "Empires rivaux peu agressifs", "Revenus de vos colonies +25 %", "Expansion de l'IA ralentie" },
            },
            new DifficultyDef
            {
                Level = Difficulty.Moyen, Name = "Moyen", Tagline = "L'expérience équilibrée.",
                Effects = new[] { "Aucun bonus ni malus", "IA expansionniste" },
            },
            new DifficultyDef
            {
                Level = Difficulty.Difficile, Name = "Difficile", Tagline = "Pour les stratèges confirmés.",
                Effects = new[] { "IA agressive et organisée", "Revenus des rivaux +25 %", "Rivaux : +1 vaisseau colon" },
            },
            new DifficultyDef
            {
                Level = Difficulty.Cauchemar, Name = "Cauchemar", Tagline = "Toute la galaxie contre vous.",
                Effects = new[] { "IA impitoyable", "Revenus des rivaux +50 %", "Alliances contre vous" },
            },
        };

        public static DifficultyDef Get(Difficulty d) => All[(int)d];
    }
}
