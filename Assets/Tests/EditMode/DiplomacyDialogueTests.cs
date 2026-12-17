using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Répliques des dirigeants : toujours un texte, assez court pour le téléphone, stable quand l'écran se redessine,
    /// et fidèle à la situation.
    /// </summary>
    public class DiplomacyDialogueTests
    {
        const int MaxLength = 110;
        const int Seeds = 32; // assez de parties différentes pour rencontrer les deux variantes

        GameState s;
        EmpireData rival;

        [SetUp]
        public void SetUp()
        {
            s = TestGame.New();
            rival = s.empires.First(e => !e.isPlayer);
            rival.met = true;
        }

        static IEnumerable<string> Races => RaceCatalog.All.Select(r => r.Id);
        static IEnumerable<DiploEvent> Events => Enum.GetValues(typeof(DiploEvent)).Cast<DiploEvent>();

        /// <summary>Toutes les situations d'accueil. « vaincu » retire ses planètes au rival : toujours en dernier.</summary>
        static readonly string[] Situations =
            { "offre paix", "offre commerce", "offre alliance", "allié", "paix et commerce", "paix", "trahi", "haine", "guerre froide", "vaincu" };

        void Put(string situation)
        {
            rival.relation = Relation.Guerre;
            rival.trade = false;
            rival.offer = Treaty.Aucun;
            rival.opinion = 0;
            rival.distrust = 0;
            switch (situation)
            {
                case "offre paix": rival.offer = Treaty.Paix; break;
                case "offre commerce": rival.relation = Relation.Paix; rival.offer = Treaty.Commerce; break;
                case "offre alliance": rival.relation = Relation.Paix; rival.offer = Treaty.Alliance; break;
                case "allié": rival.relation = Relation.Alliance; break;
                case "paix et commerce": rival.relation = Relation.Paix; rival.trade = true; break;
                case "paix": rival.relation = Relation.Paix; break;
                case "trahi": rival.distrust = 60; rival.opinion = -60; break;
                case "haine": rival.opinion = -80; break;
                case "vaincu":
                    foreach (var st in s.stars.Where(st => st.ownerId == rival.id)) st.ownerId = s.playerEmpireId;
                    break;
            }
        }

        string Line(string race, DiploEvent ev = DiploEvent.Accueil)
        {
            rival.raceId = race;
            return DiplomacyDialogue.Line(s, rival, ev);
        }

        /// <summary>Variantes de l'accueil rencontrées sur plusieurs parties.</summary>
        HashSet<string> Greetings(string race)
        {
            int seed = s.seed;
            var lines = new HashSet<string>();
            for (int i = 0; i < Seeds; i++)
            {
                s.seed = i;
                lines.Add(Line(race));
            }
            s.seed = seed;
            return lines;
        }

        static void CheckText(string text, string where)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(text), where);
            Assert.LessOrEqual(text.Length, MaxLength, $"{where} : {text}");
            StringAssert.IsMatch(@"^[ -~àâäçéèêëîïôöùûüÿÀÂÄÇÉÈÊËÎÏÔÖÙÛÜ«»]+$", text, where);
        }

        [Test]
        public void ChaqueRace_ChaqueEvenement_ChaqueSituation_TexteCourtEtStable()
        {
            foreach (var situation in Situations)
            {
                Put(situation);
                foreach (var race in Races.Concat(new[] { "inconnue", "", null }))
                    foreach (var ev in Events)
                        for (int seed = 0; seed < Seeds; seed++)
                        {
                            s.seed = seed;
                            string text = Line(race, ev);
                            CheckText(text, $"{race}, {situation}, {ev}");
                            Assert.AreEqual(text, Line(race, ev));
                        }
            }
        }

        [Test]
        public void Accueil_DeuxVariantes_PropresAChaqueRaceEtSituation()
        {
            var seen = new HashSet<string>();
            foreach (var situation in Situations)
            {
                Put(situation);
                foreach (var race in Races)
                {
                    var lines = Greetings(race);
                    Assert.AreEqual(2, lines.Count, $"{race}, {situation}");
                    foreach (var text in lines)
                        Assert.IsTrue(seen.Add(text), $"{race}, {situation} : déjà dit ailleurs ({text})");
                }
            }
        }

        [Test]
        public void Evenements_ReponsesDifferentesSelonLaRace()
        {
            Put("paix");
            CollectionAssert.AllItemsAreUnique(Races.SelectMany(r => Events.Select(ev => Line(r, ev))).ToList());
        }

        [TestCase("offre paix", "paix")]
        [TestCase("offre commerce", "commerc")]
        [TestCase("offre alliance", "alliance")]
        public void LesOffresNommentLAccord(string situation, string word)
        {
            Put(situation);
            foreach (var race in Races.Append("inconnue"))
                foreach (var text in Greetings(race))
                    StringAssert.Contains(word, text.ToLowerInvariant(), race);
        }

        [Test]
        public void LEssaimNeDitJamaisJe()
        {
            foreach (var situation in Situations)
            {
                Put(situation);
                foreach (var text in Greetings("vex").Concat(Events.Select(ev => Line("vex", ev))))
                    Assert.IsFalse(Regex.IsMatch(text, @"\b(je|j'|moi|mon|ma|mes)\b", RegexOptions.IgnoreCase), text);
            }
        }

        [Test]
        public void Dirigeants_NomEtTitreUniques()
        {
            foreach (var race in Races.Append("inconnue").Append(null))
            {
                CheckText(DiplomacyDialogue.LeaderName(race), $"nom {race}");
                CheckText(DiplomacyDialogue.LeaderTitle(race), $"titre {race}");
            }
            // Le repli est compté avec les autres : une race du catalogue sans texte serait détectée
            CollectionAssert.AllItemsAreUnique(Races.Append("inconnue").Select(DiplomacyDialogue.LeaderName).ToList());
            CollectionAssert.AllItemsAreUnique(Races.Append("inconnue").Select(DiplomacyDialogue.LeaderTitle).ToList());
        }
    }
}
