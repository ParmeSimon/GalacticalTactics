using System;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Compatibilité des sauvegardes. JsonUtility enregistre les énumérations par leur numéro :
    /// changer l'ordre ou le numéro d'une valeur transforme les bâtiments / vaisseaux des parties existantes
    /// (une mise à jour sur l'App Store casserait les parties des joueurs). On peut seulement AJOUTER des valeurs à la fin.
    /// </summary>
    public class SaveCompatibilityTests
    {
        static void Pinned<T>(params (T value, int number)[] expected) where T : Enum
        {
            foreach (var (value, number) in expected)
                Assert.AreEqual(number, Convert.ToInt32(value), $"{typeof(T).Name}.{value} a changé de numéro");
        }

        [Test]
        public void NumerosDesBatiments()
        {
            Pinned(
                (BuildingType.CentreColonie, 0), (BuildingType.Maisons, 1), (BuildingType.Restaurant, 2), (BuildingType.Hopital, 3),
                (BuildingType.PostePolice, 4), (BuildingType.CasernePompiers, 5), (BuildingType.Parc, 6), (BuildingType.CentraleSolaire, 7),
                (BuildingType.CentraleNucleaire, 8), (BuildingType.CentreAffaires, 9), (BuildingType.ChantierSpatial, 10),
                (BuildingType.UsineBlindes, 11), (BuildingType.BouclierPlanetaire, 12), (BuildingType.RechercheBatiments, 13),
                (BuildingType.RechercheVaisseaux, 14), (BuildingType.RechercheBlindes, 15), (BuildingType.Immeubles, 16),
                (BuildingType.FermeHydroponique, 17), (BuildingType.CentraleFusion, 18), (BuildingType.Stade, 19),
                (BuildingType.GrandeMaison, 20), (BuildingType.CantinePublique, 21),
                (BuildingType.StationDefense, 22), (BuildingType.QuartierAffaires, 23), (BuildingType.PlaceBoursiere, 24),
                (BuildingType.ChantierModulaire, 25), (BuildingType.ChantierAutomatise, 26), (BuildingType.ChantierNano, 27),
                (BuildingType.UsineMontage, 28), (BuildingType.UsineRobotisee, 29), (BuildingType.UsineNano, 30));
        }

        [Test]
        public void NumerosDesUnites()
        {
            Pinned(
                (UnitType.Blinde, 0), (UnitType.VaisseauColon, 1), (UnitType.Corvette, 2), (UnitType.Destroyer, 3),
                (UnitType.Chasseur, 4), (UnitType.SuperChasseur, 5), (UnitType.Intercepteur, 6), (UnitType.CorvetteLourde, 7),
                (UnitType.DestroyerLourd, 8), (UnitType.VaisseauAmiral, 9), (UnitType.CharLourd, 10), (UnitType.Artillerie, 11));
        }

        [Test]
        public void NumerosDesAutresEnumerations()
        {
            Pinned((Difficulty.Facile, 0), (Difficulty.Moyen, 1), (Difficulty.Difficile, 2), (Difficulty.Cauchemar, 3));
            Pinned((StarClass.Jaune, 0), (StarClass.Orange, 1), (StarClass.Rouge, 2), (StarClass.Blanche, 3), (StarClass.Bleue, 4));
            Pinned((TechCategory.Urbain, 0), (TechCategory.Spatial, 1), (TechCategory.Terrestre, 2));
            Pinned((EquipSlot.Missile, 0), (EquipSlot.Bouclier, 1), (EquipSlot.Module, 2));
        }

        [Test]
        public void ToutesLesValeursOntUneFiche()
        {
            foreach (BuildingType b in Enum.GetValues(typeof(BuildingType)))
                Assert.IsTrue(GameConfig.Buildings.ContainsKey(b), b.ToString());
            foreach (UnitType u in Enum.GetValues(typeof(UnitType)))
                Assert.IsTrue(GameConfig.Units.ContainsKey(u), u.ToString());
        }

        [Test]
        public void AnciensBlindesSansModele_SontDesBlindesLegers()
        {
            // Sauvegardes d'avant les modèles de blindés : seulement un nombre, pas de liste.
            var st = new StarData { armored = 3, garrison = new System.Collections.Generic.List<UnitType>() };
            Assert.IsTrue(GameRules.GroundUnits(st).All(t => t == UnitType.Blinde));
            Assert.AreEqual(3, GameRules.GroundUnits(st).Count());
        }

        [Test]
        public void AnciennesFlottesSansComposition_UnSeulVaisseau()
        {
            var f = new FleetData { type = UnitType.Corvette, ships = new System.Collections.Generic.List<UnitType>() };
            Assert.AreEqual(1, f.Count);
            CollectionAssert.AreEqual(new[] { UnitType.Corvette }, f.Ships.ToList());
        }

#if UNITY_5_3_OR_NEWER
        // ---- Avec le vrai JsonUtility (dans Unity seulement) ----

        [Test]
        public void SauvegardePuisChargement_RienNeSePerd()
        {
            var s = TestGame.New(Difficulty.Facile);
            TestGame.Learn(s, "missiles");
            var design = Equipment.Design(s.Player, UnitType.Destroyer, create: true);
            design.Set(EquipSlot.Missile, "missile_fusion");
            var cap = TestGame.Factory(s);
            s.Player.money = 1_000_000;
            GameRules.Build(s, cap, BuildingType.Parc);
            GameRules.Recruit(s, cap, UnitType.Chasseur);
            TestGame.Run(s, 120f);
            // JsonUtility peut perdre le dernier chiffre (le 17e) d'un double : valeurs rondes pour comparer les textes.
            foreach (var e in s.empires) e.money = Math.Round(e.money, 2);
            foreach (var st in s.stars) st.population = Math.Round(st.population);

            // Montants entiers : JsonUtility peut changer la dernière décimale d'un double (sans effet en jeu),
            // ce qui fausserait la comparaison exacte des textes plus bas.
            foreach (var e in s.empires) e.money = System.Math.Floor(e.money);
            foreach (var st in s.stars) st.population = System.Math.Floor(st.population);

            string json = UnityEngine.JsonUtility.ToJson(s);
            var back = UnityEngine.JsonUtility.FromJson<GameState>(json);

            Assert.AreEqual(s.version, back.version);
            Assert.AreEqual(s.gameTime, back.gameTime, 1e-6);
            Assert.AreEqual(s.difficulty, back.difficulty);
            Assert.AreEqual(s.Player.money, back.Player.money, 1e-6);
            CollectionAssert.AreEqual(s.Player.techs, back.Player.techs);
            Assert.AreEqual("missile_fusion", Equipment.Design(back.Player, UnitType.Destroyer).Get(EquipSlot.Missile));
            Assert.AreEqual(s.stars.Count, back.stars.Count);
            var cap2 = back.Star(cap.id);
            CollectionAssert.AreEqual(cap.buildings, cap2.buildings);
            Assert.AreEqual(cap.queue.Count, cap2.queue.Count);
            for (int i = 0; i < cap.queue.Count; i++)
            {
                Assert.AreEqual(cap.queue[i].progress, cap2.queue[i].progress, 1e-4f);
                Assert.AreEqual(cap.queue[i].total, cap2.queue[i].total, 1e-4f);
            }
            Assert.AreEqual(s.fleets.Count, back.fleets.Count);
            Assert.AreEqual(json, UnityEngine.JsonUtility.ToJson(back), "relire puis réécrire donne exactement la même sauvegarde");
        }
#endif
    }
}
