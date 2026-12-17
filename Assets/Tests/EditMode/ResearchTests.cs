using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Recherche verrouillée : trois domaines (Urbain, Spatial, Terrestre), un arbre cohérent,
    /// une seule recherche à la fois, payée petit à petit, et une recherche arrêtée garde son avancement.
    /// </summary>
    public class ResearchTests
    {
        /// <summary>
        /// Identifiants enregistrés dans les sauvegardes (technologies connues, recherches en cours) :
        /// on peut en ajouter, jamais en supprimer ni en renommer, sinon les parties des joueurs perdent leurs recherches.
        /// </summary>
        static readonly string[] SavedIds =
        {
            "urbanisme", "habitat", "architecture", "loisirs", "restauration", "hydroponie", "medecine", "genetique",
            "solaire", "fission", "fusion", "commerce", "sciences", "robotique", "chaines", "automatisation",
            "nanofabrication", "spatial", "laser", "croiseur", "particules", "amiral", "propulsion", "chasseurs",
            "missiles", "torpilles", "antimatiere", "deflecteurs", "champs", "quantique", "visee", "propaux", "nanorep",
            "blindage", "chars", "artillerie", "roquettes", "guidage", "plasma", "reactif", "bouclierperso", "composite",
            "optiques", "autorep", "radar2", "radar3", "radar4",
        };

        [Test]
        public void IdentifiantsDesSauvegardesToujoursPresents()
        {
            var missing = SavedIds.Where(id => Research.Get(id) == null).ToList();
            Assert.IsEmpty(missing, "technologies disparues : " + string.Join(", ", missing));
        }

        [Test]
        public void IdentifiantsUniques()
        {
            var dup = Research.Techs.GroupBy(t => t.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.IsEmpty(dup);
        }

        [Test]
        public void TroisDomaines_UrbainSpatialTerrestre()
        {
            Assert.AreEqual(0, (int)TechCategory.Urbain);
            Assert.AreEqual(1, (int)TechCategory.Spatial);
            Assert.AreEqual(2, (int)TechCategory.Terrestre);
            Assert.AreEqual("Urbain", Research.CategoryName(TechCategory.Urbain));
            Assert.AreEqual("Spatial", Research.CategoryName(TechCategory.Spatial));
            Assert.AreEqual("Terrestre", Research.CategoryName(TechCategory.Terrestre));
            foreach (TechCategory c in System.Enum.GetValues(typeof(TechCategory)))
                Assert.IsTrue(Research.Techs.Any(t => t.Category == c), c.ToString());
        }

        [Test]
        public void Arbre_PrerequisExistentEtSontPlusBas()
        {
            foreach (var t in Research.Techs)
                foreach (var r in t.Requires)
                {
                    var req = Research.Get(r);
                    Assert.IsNotNull(req, $"{t.Id} : prérequis inconnu {r}");
                    Assert.Less(req.Level, t.Level, $"{t.Id} dépend de {r}");
                }
        }

        [Test]
        public void Arbre_AucuneCarteSuperposee()
        {
            var overlaps = Research.Techs.GroupBy(t => (t.Category, t.Level, t.Row)).Where(g => g.Count() > 1)
                .Select(g => string.Join("+", g.Select(t => t.Id))).ToList();
            Assert.IsEmpty(overlaps);
        }

        [Test]
        public void Arbre_EquipementsDebloquesExistent()
        {
            foreach (var t in Research.Techs)
                foreach (var eq in t.Equipment)
                    Assert.IsNotNull(Equipment.Get(eq), $"{t.Id} : équipement inconnu {eq}");
        }

        [Test]
        public void UsinesX2X3X4_DansLUrbain()
        {
            foreach (var id in new[] { "chaines", "automatisation", "nanofabrication" })
                Assert.AreEqual(TechCategory.Urbain, Research.Get(id).Category, id);
        }

        [Test]
        public void GrandeMaisonEtCantine_DebloqueesParLUrbain()
        {
            Assert.AreEqual(TechCategory.Urbain, Research.TechFor(BuildingType.GrandeMaison).Category);
            Assert.AreEqual(TechCategory.Urbain, Research.TechFor(BuildingType.CantinePublique).Category);
        }

        [Test]
        public void Blindes_DebloquesParLeTerrestre_Vaisseaux_ParLeSpatial()
        {
            foreach (var u in GameConfig.Units.Values)
            {
                var t = Research.TechFor(u.Type);
                if (t == null) continue; // connu dès le départ
                Assert.AreEqual(u.IsShip ? TechCategory.Spatial : TechCategory.Terrestre, t.Category, u.Name);
            }
        }

        /// <summary>Équipements (par identifiant) qu'il faut avoir découverts, directement ou non, avant ce modèle.</summary>
        static HashSet<string> EquipmentBefore(UnitType u)
        {
            var seen = new HashSet<string>();
            var eq = new HashSet<string>();
            var stack = new Stack<string>(Research.TechFor(u).Requires);
            while (stack.Count > 0)
            {
                var t = Research.Get(stack.Pop());
                if (!seen.Add(t.Id)) continue;
                foreach (var e in t.Equipment) eq.Add(e);
                foreach (var r in t.Requires) stack.Push(r);
            }
            return eq;
        }

        static bool Has(HashSet<string> eq, System.Func<EquipDef, bool> what) => eq.Any(id => what(Equipment.Get(id)));

        [Test]
        public void DestroyerLourd_PasAuDepart_DemandeDeNouvellesArmes()
        {
            Assert.IsFalse(Research.TechFor(UnitType.DestroyerLourd).StartsKnown);
            Assert.IsTrue(Has(EquipmentBefore(UnitType.DestroyerLourd), d => d.Attack > 0 && d.Slot == EquipSlot.Missile));
        }

        [Test]
        public void Corvette_DemandeDefensePropulseursEtArmes()
        {
            var eq = EquipmentBefore(UnitType.Corvette);
            Assert.IsTrue(Has(eq, d => d.Slot == EquipSlot.Bouclier), "défense");
            Assert.IsTrue(Has(eq, d => d.Speed > 0), "propulseurs");
            Assert.IsTrue(Has(eq, d => d.Slot == EquipSlot.Missile && d.Attack >= 14), "nouvelles armes");
            CollectionAssert.Contains(Research.TechFor(UnitType.Corvette).Requires, Research.TechFor(UnitType.DestroyerLourd).Id);
        }

        [Test]
        public void CorvetteLourde_DemandeInvisibiliteEtSoute()
        {
            var eq = EquipmentBefore(UnitType.CorvetteLourde);
            Assert.IsTrue(Has(eq, d => d.Stealth), "invisibilité");
            Assert.IsTrue(Has(eq, d => d.Cargo > 0), "soute à blindés");
        }

        [Test]
        public void Amiral_DemandeLesMeilleuresArmesDefensesEtLeDernierPropulseur()
        {
            var eq = EquipmentBefore(UnitType.VaisseauAmiral);
            var ships = Equipment.All.Where(d => !d.Ground).ToList();
            Assert.IsTrue(eq.Contains(ships.Where(d => d.Slot == EquipSlot.Missile).OrderBy(d => d.Attack).Last().Id), "meilleure arme");
            Assert.IsTrue(eq.Contains(ships.Where(d => d.Slot == EquipSlot.Bouclier).OrderBy(d => d.Hull).Last().Id), "meilleure défense");
            Assert.IsTrue(eq.Contains(ships.OrderBy(d => d.Speed).Last().Id), "dernier propulseur");
        }

        [Test]
        public void Blindes_DemandentTourellesEtModulesDePortee()
        {
            Assert.IsTrue(Has(EquipmentBefore(UnitType.CharLourd), d => d.Id.StartsWith("tourelle")), "char lourd : tourelle");
            var arty = EquipmentBefore(UnitType.Artillerie);
            Assert.IsTrue(Has(arty, d => d.Id.StartsWith("tourelle") && d.Attack >= 18), "artillerie : tourelle lourde");
            Assert.IsTrue(Has(arty, d => d.Range > 0), "artillerie : module de portée");
        }

        // ---------------- Déroulement ----------------

        static (GameState s, EmpireData p, TechDef t) Ready()
        {
            var s = TestGame.New();
            TestGame.Solo(s);
            var p = s.Player;
            p.money = 10_000_000;
            var t = Research.Techs.Where(x => Research.CanResearch(s, p, x, out _)).OrderBy(x => x.Seconds).First();
            return (s, p, t);
        }

        [Test]
        public void UneSeuleRechercheALaFois()
        {
            var (s, p, t) = Ready();
            Assert.IsTrue(Research.Start(s, p, t));
            var other = Research.Techs.FirstOrDefault(x => x != t && !Research.Knows(p, x.Id) && x.Requires.All(r => Research.Knows(p, r))
                                                         && Research.Level(s, p, x.Category) >= x.Level);
            if (other == null) Assert.Ignore("aucune deuxième technologie disponible");
            Assert.IsFalse(Research.CanResearch(s, p, other, out var reason));
            StringAssert.Contains("déjà en cours", reason);
        }

        [Test]
        public void RecherchePayeePetitAPetit()
        {
            var (s, p, t) = Ready();
            var twin = TestGame.New();
            TestGame.Solo(twin);
            twin.Player.money = p.money;

            Research.Start(s, p, t);
            float half = t.Seconds / Research.Speed(s, p, t) / 2f;
            TestGame.Run(s, half);
            TestGame.Run(twin, half);
            double spent = twin.Player.money - p.money;
            Assert.AreEqual(t.Cost / 2.0, spent, t.Cost * 0.02, "la moitié du prix à mi-parcours");
        }

        [Test]
        public void RechercheTermineeEstConnue()
        {
            var (s, p, t) = Ready();
            Research.Start(s, p, t);
            TestGame.Run(s, t.Seconds / Research.Speed(s, p, t) + 2f, 1f);
            Assert.IsTrue(Research.Knows(p, t.Id));
            Assert.IsTrue(string.IsNullOrEmpty(p.researching));
        }

        [Test]
        public void RechercheArreteeGardeSonAvancement()
        {
            var (s, p, t) = Ready();
            Research.Start(s, p, t);
            TestGame.Run(s, 10f);
            float progress = Research.Progress(p, t);
            Assert.Greater(progress, 0f);
            Research.Stop(p);
            Assert.AreEqual(progress, Research.Progress(p, t), 1e-5f, "gardé à l'arrêt");
            Research.Start(s, p, t);
            Assert.AreEqual(progress, Research.Progress(p, t), 1e-5f, "repris au même point");
        }

        [Test]
        public void SansArgentLaRechercheAttend()
        {
            var (s, p, t) = Ready();
            Research.Start(s, p, t);
            TestGame.Run(s, 5f);
            float progress = p.researchProgress;
            p.money = 0;
            Research.Tick(s, 5f, new List<string>());
            Assert.AreEqual(progress, p.researchProgress, 1e-5f);
            Assert.IsTrue(Research.IsStalled(s, p));
        }
    }
}
