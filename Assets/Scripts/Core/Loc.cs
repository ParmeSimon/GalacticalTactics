using System;
using System.Collections.Generic;

namespace GalacticTactics.Core
{
    public enum Language { Francais, English, Korean }

    /// <summary>
    /// Traductions. Le texte français du code sert de clé : Loc.T("Boutique du jour") donne sa traduction dans la langue
    /// choisie, ou le français s'il n'y en a pas. Les tables viennent de Resources/Localization (chargées par le jeu).
    /// Les textes avec des valeurs passent par Loc.F("{0} cristaux", n) : la traduction garde les mêmes {0}, {1}…
    /// </summary>
    public static class Loc
    {
        public static Language Current { get; private set; } = Language.Francais;

        /// <summary>Après un changement de langue : l'interface se reconstruit.</summary>
        public static event Action Changed;

        static readonly Dictionary<Language, Dictionary<string, string>> tables = new();

        /// <summary>Ajoute des traductions (français → texte) pour une langue.</summary>
        public static void Add(Language language, string french, string text)
        {
            if (string.IsNullOrEmpty(french) || string.IsNullOrEmpty(text)) return;
            if (!tables.TryGetValue(language, out var table)) tables[language] = table = new Dictionary<string, string>();
            table[french] = text;
        }

        public static void Clear() => tables.Clear();

        public static void SetLanguage(Language language)
        {
            if (language == Current) return;
            Current = language;
            Changed?.Invoke();
        }

        public static string T(string french)
        {
            if (string.IsNullOrEmpty(french) || Current == Language.Francais) return french;
            return tables.TryGetValue(Current, out var table) && table.TryGetValue(french, out var text) ? text : french;
        }

        public static string F(string frenchFormat, params object[] args) => string.Format(T(frenchFormat), args);

        /// <summary>Nom d'une langue, écrit dans cette langue (liste des paramètres).</summary>
        public static string NativeName(Language language) => language switch
        {
            Language.English => "English",
            Language.Korean => "한국어",
            _ => "Français",
        };
    }
}
