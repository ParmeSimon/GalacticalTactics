using System.Globalization;
using System.Text;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Noms de commandant des parties en ligne, vérifiés de la même façon par le jeu (avant l'envoi) et par le serveur
    /// (qui décide). De 3 à 16 caractères : lettres (accents compris), chiffres, espace, tiret, point, tiret bas.
    /// Deux noms qui ne diffèrent que par la casse, les accents ou la ponctuation sont le même nom (voir Key).
    /// </summary>
    public static class Names
    {
        /// <summary>Mots refusés dans un nom (comparés sur la clé, sans accents ni ponctuation).</summary>
        static readonly string[] Banned =
        {
            "admin", "moderat", "modo", "support", "staff", "galactical", "officiel", "official", "systeme", "system",
            "connard", "salope", "encule", "pute", "merde", "nique", "batard", "pd", "fdp", "ntm",
            "fuck", "shit", "bitch", "nazi", "hitler", "nigg", "fag", "cunt", "whore",
        };

        /// <summary>Le nom tel qu'il sera affiché : espaces en trop retirés.</summary>
        public static string Clean(string name)
        {
            if (name == null) return "";
            var sb = new StringBuilder();
            bool space = false;
            foreach (var c in name.Trim())
            {
                if (char.IsWhiteSpace(c)) { space = true; continue; }
                if (space && sb.Length > 0) sb.Append(' ');
                space = false;
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Clé d'unicité : minuscules, sans accents ni séparateurs (« Nova-Rider » = « nova rider » = « NovaRider »).</summary>
        public static string Key(string name)
        {
            var d = Clean(name).Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>Le problème du nom (texte à traduire), ou null s'il est acceptable.</summary>
        public static string Problem(string name)
        {
            var n = Clean(name);
            if (n.Length < Protocol.NameMin) return "Le nom doit faire au moins 3 caractères.";
            if (n.Length > Protocol.NameLength) return "Le nom doit faire au plus 16 caractères.";
            int letters = 0;
            foreach (var c in n)
            {
                if (char.IsLetter(c)) letters++;
                else if (!char.IsDigit(c) && c != ' ' && c != '-' && c != '_' && c != '.')
                    return "Lettres, chiffres, espaces, tirets et points seulement.";
            }
            if (letters < 2) return "Le nom doit contenir au moins 2 lettres.";
            var key = Key(n);
            foreach (var word in Banned)
                if (word.Length <= 3 ? key == word : key.Contains(word)) return "Ce nom n'est pas autorisé.";
            return null;
        }
    }
}
