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
            "optiques", "autorep", "radar2", "radar3", "radar4", "finance", "bourse",
            "tourelle", "tourellelourde", "tourelledouble", "telemetre", "radartir", "guidagesat", "furtivite", "soute",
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
        public void Industrie_DebloqueDesBatiments_DansLUrbain()
        {
            foreach (var id in new[] { "chaines", "robotique", "automatisation", "nanofabrication", "finance", "bourse" })
            {
                Assert.AreEqual(TechCategory.Urbain, Research.Get(id).Category, id);
                Assert.IsNotEmpty(Research.Get(id).Buildings, id);
            }
        }

        /// <summary>Chaque nouvelle version d'un bâtiment produit 2 fois plus, pour seulement 1,5 fois plus d'employés.</summary>
        [Test]
        public void NouvellesVersions_DeuxFoisPlusPourUneFoisEtDemieDEmployes()
        {
            void Chain(System.Func<BuildingDef, double> output, params BuildingType[] tiers)
            {
                for (int i = 1; i < tiers.Length; i++)
                {
                    var a = GameConfig.Buildings[tiers[i - 1]];
                    var b = GameConfig.Buildings[tiers[i]];
                    Assert.AreEqual(2.0, output(b) / output(a), 1e-6, b.Name);
                    Assert.AreEqual(1.5, b.Workers / a.Workers, 1e-6, b.Name);
                    Assert.Greater(Research.TechFor(b.Type).Level, Research.TechFor(a.Type).Level, b.Name);
                }
            }
            Chain(d => d.ShipsPerMin, BuildingType.ChantierSpatial, BuildingType.ChantierModulaire, BuildingType.ChantierAutomatise, BuildingType.ChantierNano);
            Chain(d => d.TanksPerMin, BuildingType.UsineBlindes, BuildingType.UsineMontage, BuildingType.UsineRobotisee, BuildingType.UsineNano);
            Chain(d => d.IncomePercent, BuildingType.CentreAffaires, BuildingType.QuartierAffaires, BuildingType.PlaceBoursiere);
            Chain(d => d.Housing, BuildingType.Maisons, BuildingType.GrandeMaison, BuildingType.Immeubles);
            Chain(d => d.Food, BuildingType.Restaurant, BuildingType.CantinePublique, BuildingType.FermeHydroponique);
            Chain(d => d.Energy, BuildingType.CentraleSolaire, BuildingType.CentraleNucleaire, BuildingType.CentraleFusion);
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

        // ---------------- Le chemin ----------------

        static readonly TechCategory[] Domains = { TechCategory.Urbain, TechCategory.Spatial, TechCategory.Terrestre };

        static int MaxLevel(TechCategory c) => Research.Techs.Where(t => t.Category == c).Max(t => t.Level);

        /// <summary>Tous les prérequis d'une technologie, directs ou non.</summary>
        static HashSet<string> Ancestors(TechDef t)
        {
            var seen = new HashSet<string>();
            var stack = new Stack<string>(t.Requires);
            while (stack.Count > 0)
            {
                var id = stack.Pop();
                if (!seen.Add(id)) continue;
                foreach (var r in Research.Get(id).Requires) stack.Push(r);
            }
            return seen;
        }

        [Test]
        public void Chemin_PasDePrerequisRedondant()
        {
            foreach (var t in Research.Techs)
                foreach (var r in t.Requires)
                    foreach (var other in t.Requires.Where(x => x != r))
                        Assert.IsFalse(Ancestors(Research.Get(other)).Contains(r), $"{t.Id} : {r} est déjà demandé par {other}");
        }

        /// <summary>Un prérequis d'un autre domaine laisserait un domaine vide malgré assez de centres.</summary>
        [Test]
        public void Chemin_PrerequisDuMemeDomaine_EtToutPartDuDepart()
        {
            foreach (var t in Research.Techs.Where(t => !t.StartsKnown))
            {
                Assert.IsNotEmpty(t.Requires, $"{t.Id} : aucun prérequis");
                foreach (var r in t.Requires) Assert.AreEqual(t.Category, Research.Get(r).Category, $"{t.Id} demande {r}");
            }
        }

        /// <summary>Prix et durée montent le long des prérequis, sans plus que multiplier par 2,5 d'un palier au suivant.</summary>
        [Test]
        public void Chemin_CoutsEtDureesCroissants_SansSautAbsurde()
        {
            foreach (var t in Research.Techs)
            {
                foreach (var r in t.Requires.Select(Research.Get))
                {
                    Assert.Greater(t.Cost, r.Cost, $"prix : {r.Id} -> {t.Id}");
                    Assert.Greater(t.Seconds, r.Seconds, $"durée : {r.Id} -> {t.Id}");
                }
                long dearest = t.Requires.Select(r => Research.Get(r).Cost).DefaultIfEmpty(0).Max();
                if (dearest > 0) Assert.LessOrEqual(t.Cost, dearest * 2.5, $"{t.Id} : saut de prix");
            }
        }

        /// <summary>Une rangée est une famille : aucun niveau sauté entre son premier et son dernier palier.</summary>
        [Test]
        public void Chemin_AucunNiveauSauteDansUneFamille()
        {
            foreach (var family in Research.Techs.Where(t => !t.StartsKnown).GroupBy(t => (t.Category, t.Row)))
            {
                var levels = family.Select(t => t.Level).OrderBy(l => l).ToList();
                CollectionAssert.AreEqual(Enumerable.Range(levels[0], levels.Count), levels,
                    string.Join(", ", family.OrderBy(t => t.Level).Select(t => $"{t.Id} {t.Level}")));
            }
        }

        /// <summary>Partie du joueur avec ce nombre de centres dans un domaine et seulement les technologies de départ.</summary>
        static (GameState s, EmpireData p) WithCentres(TechCategory c, int centres)
        {
            var s = TestGame.New();
            TestGame.Solo(s);
            SetCentres(s, c, centres);
            s.Player.techs.Clear();
            s.Player.techs.AddRange(Research.StartingTechs);
            s.Player.researching = null;
            return (s, s.Player);
        }

        static void SetCentres(GameState s, TechCategory c, int centres)
        {
            foreach (var st in s.stars.Where(st => st.ownerId == s.playerEmpireId)) st.buildings.RemoveAll(b => b == Research.CentreOf(c));
            TestGame.Capital(s).buildings.AddRange(Enumerable.Repeat(Research.CentreOf(c), centres));
        }

        [Test]
        public void Chemin_PremierCentre_AuMoinsTroisChoix()
        {
            foreach (var c in Domains)
            {
                var (s, p) = WithCentres(c, 1);
                Assert.GreaterOrEqual(Research.Available(s, p, c).Count(), 3, c.ToString());
            }
        }

        /// <summary>
        /// Parcours complet : chaque centre de plus ouvre quelque chose, et le domaine n'est jamais vide
        /// tant qu'il reste une technologie de ce niveau, quel que soit l'ordre choisi (ici les deux extrêmes).
        /// </summary>
        [Test]
        public void Chemin_ChaqueNiveauOuvreQuelqueChose_EtToutEstAtteignable([Values(false, true)] bool dearestFirst)
        {
            foreach (var c in Domains)
            {
                var (s, p) = WithCentres(c, 0);
                Assert.IsEmpty(Research.Available(s, p, c), $"{c} : rien sans centre");
                for (int level = 1; level <= MaxLevel(c); level++)
                {
                    SetCentres(s, c, level);
                    Assert.IsNotEmpty(Research.Available(s, p, c), $"{c} : le centre n° {level} n'ouvre rien");
                    while (Research.Techs.Any(t => t.Category == c && t.Level <= level && !Research.Knows(p, t.Id)))
                    {
                        var open = Research.Available(s, p, c).OrderBy(t => dearestFirst ? -t.Cost : t.Cost).ToList();
                        Assert.IsNotEmpty(open, $"{c} niveau {level} : plus rien à chercher");
                        p.techs.Add(open[0].Id);
                    }
                }
                Assert.IsEmpty(Research.Techs.Where(t => t.Category == c && !Research.Knows(p, t.Id)).Select(t => t.Id), c.ToString());
            }
        }

        /// <summary>Les technologies visées par une race demandent au plus les centres qu'elle construit.</summary>
        [Test]
        public void Chemin_LesPrioritesDesRivauxSontAtteignables()
        {
            foreach (var d in AiDoctrine.All)
                foreach (var t in d.Priorities.Select(Research.Get))
                {
                    int centres = t.Category == TechCategory.Urbain ? d.Urban : t.Category == TechCategory.Spatial ? d.Space : d.Ground;
                    Assert.LessOrEqual(t.Level, centres, $"{d.RaceId} : {t.Id}");
                }
        }

        // ---------------- Ce que voit le joueur ----------------

        [Test]
        public void Available_SeulementCeQuOnPeutDebloquer_MemeSansArgentOuRechercheEnCours()
        {
            var (s, p) = WithCentres(TechCategory.Spatial, 2);
            p.money = 10_000_000;
            List<string> Open() => Research.Available(s, p, TechCategory.Spatial).Select(t => t.Id).ToList();

            foreach (var t in Research.Available(s, p, TechCategory.Spatial)) Assert.IsTrue(Research.CanResearch(s, p, t, out var why), $"{t.Id} : {why}");
            CollectionAssert.Contains(Open(), "missiles");
            CollectionAssert.DoesNotContain(Open(), "spatial", "déjà connue");
            CollectionAssert.DoesNotContain(Open(), "visee", "prérequis manquant");

            var before = Open();
            Research.Start(s, p, Research.Get("missiles"));
            p.money = 0;
            CollectionAssert.AreEquivalent(before, Open(), "la recherche en cours reste, l'argent ne cache rien");

            Research.Stop(p);
            p.techs.Add("missiles");
            CollectionAssert.DoesNotContain(Open(), "missiles");
            CollectionAssert.Contains(Open(), "visee");
        }

        [Test]
        public void WaitingForCentres_PrerequisConnusMaisCentresManquants()
        {
            var (s, p) = WithCentres(TechCategory.Spatial, 1);
            List<string> Waiting() => Research.WaitingForCentres(s, p, TechCategory.Spatial).Select(t => t.Id).ToList();
            CollectionAssert.Contains(Waiting(), "deflecteurs", "demande un deuxième centre");
            CollectionAssert.DoesNotContain(Waiting(), "visee", "prérequis manquant");
            CollectionAssert.DoesNotContain(Waiting(), "missiles", "déjà accessible");
            Assert.IsEmpty(Research.WaitingForCentres(s, p, TechCategory.Spatial).Intersect(Research.Available(s, p, TechCategory.Spatial)));

            SetCentres(s, TechCategory.Spatial, 2);
            CollectionAssert.DoesNotContain(Waiting(), "deflecteurs");
        }

        [Test]
        public void LeadsTo_EstLInverseDesPrerequis()
        {
            foreach (var t in Research.Techs)
                CollectionAssert.AreEquivalent(Research.Techs.Where(x => x.Requires.Contains(t.Id)).Select(x => x.Id),
                                               Research.LeadsTo(t).Select(x => x.Id), t.Id);
            CollectionAssert.Contains(Research.LeadsTo(Research.Get("tourelle")).Select(t => t.Id), "chars");
            Assert.IsEmpty(Research.LeadsTo(Research.Get("amiral")), "fin du chemin");
        }

        // ---------------- Anciennes sauvegardes ----------------

        /// <summary>
        /// Une ancienne partie peut connaître une technologie sans ses nouveaux prérequis :
        /// elle la garde, la suite reste ouverte, et tout reste atteignable.
        /// </summary>
        [Test]
        public void AncienneSauvegarde_TechnologieSansSonNouveauPrerequis_ResteJouable()
        {
            // Chaque technologie tour à tour connue sans aucun de ses prérequis, et l'ancien arbre connu à moitié.
            var saves = Research.Techs.Where(t => !t.StartsKnown).Select(t => new[] { t.Id }).ToList();
            saves.Add(new[] { "missiles", "torpilles", "antimatiere", "deflecteurs", "champs", "quantique", "furtivite", "fission", "robotique", "telemetre", "autorep" });
            var (s, p) = WithCentres(TechCategory.Urbain, 6);
            SetCentres(s, TechCategory.Spatial, 6);
            SetCentres(s, TechCategory.Terrestre, 6);
            foreach (var known in saves)
            {
                p.techs.Clear();
                p.techs.AddRange(Research.StartingTechs.Concat(known));
                Research.SyncBonuses(s);
                foreach (var t in Research.Techs) Research.CanResearch(s, p, t, out _);
                while (p.techs.Count < Research.Techs.Length)
                {
                    var next = Domains.SelectMany(c => Research.Available(s, p, c)).FirstOrDefault();
                    Assert.IsNotNull(next, $"bloqué en connaissant {string.Join(", ", known)}");
                    p.techs.Add(next.Id);
                }
                CollectionAssert.AllItemsAreUnique(p.techs);
            }
        }

        [Test]
        public void AncienneSauvegarde_RechercheEnCoursDontLeNiveauAMonte()
        {
            var (s, p) = WithCentres(TechCategory.Spatial, 1);
            p.money = 10_000_000;
            // Joueur : la recherche attend un centre de plus, sans rien coûter, et peut être arrêtée.
            p.researching = "deflecteurs";
            p.researchProgress = 5f;
            Research.Tick(s, 5f, new List<string>());
            Assert.AreEqual("deflecteurs", p.researching);
            Assert.AreEqual(5f, p.researchProgress, 1e-5f);
            Assert.AreEqual(10_000_000, p.money, 1e-6);
            CollectionAssert.Contains(Research.Available(s, p, TechCategory.Spatial).Select(t => t.Id), "deflecteurs", "toujours visible");
            Research.Stop(p);
            Assert.IsTrue(Research.Start(s, p, Research.Get("missiles")));

            // Rival : il n'attend pas indéfiniment, il passe à autre chose et garde son avancement.
            var rival = s.empires.First(e => !e.isPlayer);
            foreach (var st in s.stars.Where(st => st.ownerId == rival.id)) st.buildings.RemoveAll(b => b == BuildingType.RechercheBlindes);
            rival.researching = "composite";
            rival.researchProgress = 12f;
            Research.Tick(s, 5f, new List<string>());
            Assert.IsTrue(string.IsNullOrEmpty(rival.researching));
            Assert.AreEqual(12f, Research.SavedProgress(rival, "composite"), 1e-5f);
        }

        [Test]
        public void AncienneSauvegarde_AvancementAuDelaDeLaDuree_SeTermineSansRembourser()
        {
            var (s, p) = WithCentres(TechCategory.Spatial, 1);
            p.money = 1000;
            p.researching = "radar2";
            p.researchProgress = Research.Get("radar2").Seconds + 30f;
            Assert.AreEqual(0f, Research.SecondsLeft(s, p));
            Assert.AreEqual(0, Research.CostLeft(p, Research.Get("radar2")));
            Research.Tick(s, 1f, new List<string>());
            Assert.IsTrue(Research.Knows(p, "radar2"));
            Assert.AreEqual(1000, p.money, 1e-6);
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
