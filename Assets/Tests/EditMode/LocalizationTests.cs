using GalacticTactics.Core;
using NUnit.Framework;
#if !UNITY_5_3_OR_NEWER
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
#endif

namespace GalacticTactics.Tests
{
    /// <summary>Traductions : le texte français sert de clé, chaque langue retombe sur le français s'il manque une traduction.</summary>
    public class LocalizationTests
    {
        [TearDown]
        public void BackToFrench() => Loc.SetLanguage(Language.Francais);

        [Test]
        public void Traduit_EtRetombeSurLeFrancais()
        {
            Loc.Add(Language.English, "Test : {0} vaisseaux", "Test: {0} ships");
            Assert.AreEqual("Test : 3 vaisseaux", Loc.F("Test : {0} vaisseaux", 3), "le français est la langue par défaut");
            Loc.SetLanguage(Language.English);
            Assert.AreEqual("Test: 3 ships", Loc.F("Test : {0} vaisseaux", 3));
            Assert.AreEqual("Texte sans traduction", Loc.T("Texte sans traduction"));
            Loc.SetLanguage(Language.Korean);
            Assert.AreEqual("Test : 3 vaisseaux", Loc.F("Test : {0} vaisseaux", 3), "pas de coréen : le français");
        }

#if !UNITY_5_3_OR_NEWER
        /// <summary>
        /// Chaque fichier de Resources/Localization est lisible, chaque entrée a son anglais et son coréen, avec les mêmes
        /// valeurs {0}, {1}… que le français : sinon string.Format échoue à l'affichage.
        /// </summary>
        [Test]
        public void Tables_CompletesEtMemesValeursDansToutesLesLangues()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets"))) dir = dir.Parent;
            Assert.IsNotNull(dir, "dossier du projet");
            var files = Directory.GetFiles(Path.Combine(dir.FullName, "Assets", "Resources", "Localization"), "*.json");
            Assert.IsNotEmpty(files);

            static string Slots(string s) => string.Join(",", Regex.Matches(s, @"\{(\d+)[^}]*\}").Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x));
            foreach (var file in files)
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                foreach (var e in doc.RootElement.GetProperty("entries").EnumerateArray())
                {
                    string fr = e.GetProperty("fr").GetString(), en = e.GetProperty("en").GetString(), ko = e.GetProperty("ko").GetString();
                    string where = $"{Path.GetFileName(file)} : « {fr} »";
                    Assert.IsFalse(string.IsNullOrEmpty(en) || string.IsNullOrEmpty(ko), where);
                    Assert.AreEqual(Slots(fr), Slots(en), where);
                    Assert.AreEqual(Slots(fr), Slots(ko), where);
                }
            }
        }
#endif
    }
}
