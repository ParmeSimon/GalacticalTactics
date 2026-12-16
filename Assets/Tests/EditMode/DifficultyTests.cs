using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Départs selon la difficulté (façon Imperium Galactica 2), verrouillés :
    /// Facile 2 planètes, Moyen 1, Difficile 1 avec beaucoup moins de bâtiments, Cauchemar une planète vide et aucun vaisseau.
    /// Le reste du départ (argent, blindés, flotte) doit suivre exactement la fiche de la difficulté.
    /// </summary>
    public class DifficultyTests
    {
        static readonly Difficulty[] All = { Difficulty.Facile, Difficulty.Moyen, Difficulty.Difficile, Difficulty.Cauchemar };

        [TestCase(Difficulty.Facile, 2)]
        [TestCase(Difficulty.Moyen, 1)]
        [TestCase(Difficulty.Difficile, 1)]
        [TestCase(Difficulty.Cauchemar, 1)]
        public void NombreDePlanetesDeDepart(Difficulty d, int planets)
        {
            var s = TestGame.New(d);
            Assert.AreEqual(planets, GameRules.Colonies(s, s.Player.id).Count());
            Assert.AreEqual(planets, DifficultyCatalog.Get(d).StartPlanets);
        }

        [Test]
        public void Difficile_MoinsDeBatimentsQueMoyen()
        {
            int moyen = TestGame.Capital(TestGame.New(Difficulty.Moyen)).buildings.Count;
            int difficile = TestGame.Capital(TestGame.New(Difficulty.Difficile)).buildings.Count;
            Assert.Less(difficile, moyen);
        }

        [Test]
        public void Cauchemar_PlaneteVideEtAucunVaisseau()
        {
            var s = TestGame.New(Difficulty.Cauchemar);
            var capital = TestGame.Capital(s);
            CollectionAssert.AreEqual(new[] { BuildingType.CentreColonie }, capital.buildings);
            Assert.AreEqual(0, capital.armored);
            Assert.IsFalse(s.fleets.Any(f => f.ownerId == s.Player.id));
        }

        [Test]
        public void DepartConformeALaFicheDeDifficulte([ValueSource(nameof(All))] Difficulty d)
        {
            var s = TestGame.New(d);
            var def = DifficultyCatalog.Get(d);
            var p = s.Player;
            var ships = s.fleets.Where(f => f.ownerId == p.id).SelectMany(f => f.Ships).ToList();

            Assert.AreEqual(def.StartMoney, p.money, 0.01, "argent");
            Assert.AreEqual(def.StartArmored, TestGame.Capital(s).armored, "blindés");
            Assert.AreEqual(def.StartDestroyers, ships.Count(t => t == UnitType.Destroyer), "destroyers");
            Assert.AreEqual(def.StartFighters, ships.Count(t => t == UnitType.Chasseur), "chasseurs");
            Assert.AreEqual(def.StartColonShip ? 1 : 0, ships.Count(t => t == UnitType.VaisseauColon), "vaisseau colon");
        }

        [Test]
        public void LesRivauxCommencentAvecLeursColons([ValueSource(nameof(All))] Difficulty d)
        {
            var s = TestGame.New(d);
            var def = DifficultyCatalog.Get(d);
            foreach (var ai in s.empires.Where(e => !e.isPlayer))
                Assert.AreEqual(def.AiStartColonShips, s.fleets.Count(f => f.ownerId == ai.id && GameRules.IsLoneColonist(f)), ai.name);
        }

        [Test]
        public void ChaqueDifficulteAUnNomEtDesEffets([ValueSource(nameof(All))] Difficulty d)
        {
            var def = DifficultyCatalog.Get(d);
            Assert.IsFalse(string.IsNullOrEmpty(def.Name));
            Assert.IsNotEmpty(def.Effects);
        }

        /// <summary>Écran de création de partie sur téléphone : le texte doit tenir sans déborder sur le bouton.</summary>
        [Test]
        public void EffetsTiennentALEcran([ValueSource(nameof(All))] Difficulty d)
        {
            var effects = DifficultyCatalog.Get(d).Effects;
            Assert.LessOrEqual(effects.Length, DifficultyDef.EffectMaxLines, "nombre de lignes");
            foreach (var line in effects)
                Assert.LessOrEqual(line.Length, DifficultyDef.EffectMaxChars, $"ligne trop longue : « {line} »");
            Assert.LessOrEqual(DifficultyCatalog.Get(d).Tagline.Length, DifficultyDef.EffectMaxChars, "slogan");
        }
    }
}
