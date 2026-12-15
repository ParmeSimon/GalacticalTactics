using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>Les trois domaines de recherche, chacun avec son type de centre de recherche.</summary>
    public enum TechCategory { Batiments, Vaisseaux, Blindes }

    /// <summary>Une technologie de l'arbre de recherche.</summary>
    public class TechDef
    {
        public string Id;
        public string Name;
        public string Description;
        public TechCategory Category;
        /// <summary>Niveau technique minimal : nombre de centres de recherche du domaine nécessaires (0 = connue au départ).</summary>
        public int Level;
        public int Row;             // ligne dans l'arbre
        public long Cost;           // prélevé petit à petit pendant la recherche
        public float Seconds;       // durée au niveau minimal
        public string[] Requires = Array.Empty<string>();
        public BuildingType[] Buildings = Array.Empty<BuildingType>();
        public UnitType[] Units = Array.Empty<UnitType>();
        public int RadarLevel = -1; // technologie de radar : niveau atteint (index de GameConfig.Radars)
        public bool StartsKnown => Level == 0;
    }

    /// <summary>
    /// Recherche de l'empire, sur le modèle des grands 4X des années 90 :
    /// trois domaines (bâtiments, vaisseaux, blindés), chacun avec son centre de recherche.
    /// Le niveau technique d'un domaine est le nombre de ses centres dans tout l'empire ;
    /// une technologie de niveau N demande N centres, et en avoir davantage l'accélère.
    /// Une seule recherche à la fois ; son prix est prélevé petit à petit, et une recherche
    /// arrêtée garde son avancement.
    /// </summary>
    public static class Research
    {
        public const float MaxSpeedup = 3f;

        public static readonly TechDef[] Techs =
        {
            // ================= BÂTIMENTS =================
            new() { Id = "urbanisme", Name = "Urbanisme", Category = TechCategory.Batiments, Level = 0, Row = 0,
                Description = "Maisons, restaurants, parcs, police et pompiers.",
                Buildings = new[] { BuildingType.Maisons, BuildingType.Restaurant, BuildingType.Parc, BuildingType.PostePolice, BuildingType.CasernePompiers } },
            new() { Id = "solaire", Name = "Énergie solaire", Category = TechCategory.Batiments, Level = 0, Row = 1,
                Description = "Centrale solaire.", Buildings = new[] { BuildingType.CentraleSolaire } },
            new() { Id = "commerce", Name = "Commerce", Category = TechCategory.Batiments, Level = 0, Row = 2,
                Description = "Centre d'affaires.", Buildings = new[] { BuildingType.CentreAffaires } },
            new() { Id = "sciences", Name = "Sciences", Category = TechCategory.Batiments, Level = 0, Row = 3,
                Description = "Les trois centres de recherche.",
                Buildings = new[] { BuildingType.RechercheBatiments, BuildingType.RechercheVaisseaux, BuildingType.RechercheBlindes } },

            new() { Id = "medecine", Name = "Médecine moderne", Category = TechCategory.Batiments, Level = 1, Row = 0,
                Description = "Débloque l'hôpital (santé de 6 M hab.).", Cost = 15000, Seconds = 50,
                Requires = new[] { "urbanisme" }, Buildings = new[] { BuildingType.Hopital } },
            new() { Id = "fission", Name = "Fission nucléaire", Category = TechCategory.Batiments, Level = 1, Row = 1,
                Description = "Débloque la centrale nucléaire (énergie +30).", Cost = 25000, Seconds = 70,
                Requires = new[] { "solaire" }, Buildings = new[] { BuildingType.CentraleNucleaire } },
            new() { Id = "hydroponie", Name = "Hydroponie", Category = TechCategory.Batiments, Level = 2, Row = 1,
                Description = "Débloque la ferme hydroponique (nourriture 7 M hab.).", Cost = 35000, Seconds = 90,
                Requires = new[] { "medecine" }, Buildings = new[] { BuildingType.FermeHydroponique } },
            new() { Id = "architecture", Name = "Architecture verticale", Category = TechCategory.Batiments, Level = 2, Row = 2,
                Description = "Débloque les immeubles (logement 8 M hab.).", Cost = 35000, Seconds = 90,
                Requires = new[] { "urbanisme", "commerce" }, Buildings = new[] { BuildingType.Immeubles } },
            new() { Id = "genetique", Name = "Génétique", Category = TechCategory.Batiments, Level = 2, Row = 0,
                Description = "Croissance de la population +30 % sur toutes vos planètes.", Cost = 40000, Seconds = 100,
                Requires = new[] { "medecine" } },
            new() { Id = "loisirs", Name = "Loisirs de masse", Category = TechCategory.Batiments, Level = 3, Row = 2,
                Description = "Débloque le stade (moral +8).", Cost = 45000, Seconds = 110,
                Requires = new[] { "architecture" }, Buildings = new[] { BuildingType.Stade } },
            new() { Id = "robotique", Name = "Robotique", Category = TechCategory.Batiments, Level = 3, Row = 3,
                Description = "Production (bâtiments et unités) +25 % sur toutes vos planètes.", Cost = 60000, Seconds = 140,
                Requires = new[] { "sciences", "fission" } },
            new() { Id = "fusion", Name = "Fusion nucléaire", Category = TechCategory.Batiments, Level = 4, Row = 1,
                Description = "Débloque la centrale à fusion (énergie +70).", Cost = 70000, Seconds = 150,
                Requires = new[] { "fission", "hydroponie" }, Buildings = new[] { BuildingType.CentraleFusion } },

            // ================= VAISSEAUX (armes, radars, boucliers, moteurs) =================
            new() { Id = "spatial", Name = "Astronautique", Category = TechCategory.Vaisseaux, Level = 0, Row = 4,
                Description = "Chantier spatial et vaisseau colon.",
                Buildings = new[] { BuildingType.ChantierSpatial }, Units = new[] { UnitType.VaisseauColon } },
            new() { Id = "radar2", Name = "Super radar", Category = TechCategory.Vaisseaux, Level = 1, Row = 5,
                Description = "Portée radar 13 sur toutes vos planètes.", Cost = 30000, Seconds = 60, RadarLevel = 1 },
            new() { Id = "propulsion", Name = "Propulsion ionique", Category = TechCategory.Vaisseaux, Level = 1, Row = 4,
                Description = "Vitesse de tous vos vaisseaux +30 %.", Cost = 25000, Seconds = 70,
                Requires = new[] { "spatial" } },
            new() { Id = "laser", Name = "Armes laser", Category = TechCategory.Vaisseaux, Level = 2, Row = 4,
                Description = "Débloque le chasseur et la corvette.", Cost = 30000, Seconds = 80,
                Requires = new[] { "spatial" }, Units = new[] { UnitType.Chasseur, UnitType.Corvette } },
            new() { Id = "chasseurs", Name = "Chasseurs lourds", Category = TechCategory.Vaisseaux, Level = 3, Row = 4,
                Description = "Débloque le super chasseur et l'intercepteur.", Cost = 40000, Seconds = 100,
                Requires = new[] { "laser" }, Units = new[] { UnitType.SuperChasseur, UnitType.Intercepteur } },
            new() { Id = "radar3", Name = "Hyper radar", Category = TechCategory.Vaisseaux, Level = 2, Row = 5,
                Description = "Portée radar 16 sur toutes vos planètes.", Cost = 60000, Seconds = 100,
                Requires = new[] { "radar2" }, RadarLevel = 2 },
            new() { Id = "champs", Name = "Champs de force", Category = TechCategory.Vaisseaux, Level = 3, Row = 6,
                Description = "Débloque le bouclier planétaire.", Cost = 45000, Seconds = 110,
                Requires = new[] { "laser" }, Buildings = new[] { BuildingType.BouclierPlanetaire } },
            new() { Id = "croiseur", Name = "Coques lourdes", Category = TechCategory.Vaisseaux, Level = 4, Row = 4,
                Description = "Débloque la corvette lourde et le destroyer.", Cost = 60000, Seconds = 140,
                Requires = new[] { "laser", "propulsion" }, Units = new[] { UnitType.CorvetteLourde, UnitType.Destroyer } },
            new() { Id = "particules", Name = "Canons à particules", Category = TechCategory.Vaisseaux, Level = 4, Row = 6,
                Description = "Débloque le destroyer lourd.", Cost = 90000, Seconds = 170,
                Requires = new[] { "croiseur", "champs" }, Units = new[] { UnitType.DestroyerLourd } },
            new() { Id = "amiral", Name = "Vaisseau amiral", Category = TechCategory.Vaisseaux, Level = 5, Row = 4,
                Description = "Débloque le vaisseau amiral, le plus puissant navire.", Cost = 160000, Seconds = 220,
                Requires = new[] { "particules" }, Units = new[] { UnitType.VaisseauAmiral } },
            new() { Id = "radar4", Name = "Radar quantique", Category = TechCategory.Vaisseaux, Level = 4, Row = 5,
                Description = "Portée radar 20 sur toutes vos planètes.", Cost = 120000, Seconds = 160,
                Requires = new[] { "radar3" }, RadarLevel = 3 },

            // ================= BLINDÉS =================
            new() { Id = "blindage", Name = "Blindage", Category = TechCategory.Blindes, Level = 0, Row = 7,
                Description = "Usine de blindés et blindés.",
                Buildings = new[] { BuildingType.UsineBlindes }, Units = new[] { UnitType.Blinde } },
            new() { Id = "composite", Name = "Blindage composite", Category = TechCategory.Blindes, Level = 1, Row = 7,
                Description = "Chaque blindé en garnison assure la sécurité de deux fois plus d'habitants.", Cost = 20000, Seconds = 60,
                Requires = new[] { "blindage" } },
            new() { Id = "plasma", Name = "Canons à plasma", Category = TechCategory.Blindes, Level = 2, Row = 7,
                Description = "Blindés plus puissants (combats au sol à venir).", Cost = 35000, Seconds = 90,
                Requires = new[] { "composite" } },
        };

        static readonly Dictionary<string, TechDef> byId = Techs.ToDictionary(t => t.Id);
        public static TechDef Get(string id) => id != null && byId.TryGetValue(id, out var t) ? t : null;

        public static IEnumerable<string> StartingTechs => Techs.Where(t => t.StartsKnown).Select(t => t.Id);

        public static bool Knows(EmpireData e, string id) => e != null && e.techs.Contains(id);

        public static string CategoryName(TechCategory c) => c switch
        {
            TechCategory.Batiments => "Bâtiments",
            TechCategory.Vaisseaux => "Vaisseaux",
            _ => "Blindés",
        };

        public static BuildingType CentreOf(TechCategory c) => c switch
        {
            TechCategory.Batiments => BuildingType.RechercheBatiments,
            TechCategory.Vaisseaux => BuildingType.RechercheVaisseaux,
            _ => BuildingType.RechercheBlindes,
        };

        /// <summary>Technologie qui débloque ce bâtiment (null si aucune).</summary>
        public static TechDef TechFor(BuildingType b) => Techs.FirstOrDefault(t => t.Buildings.Contains(b));
        public static TechDef TechFor(UnitType u) => Techs.FirstOrDefault(t => t.Units.Contains(u));

        public static bool IsUnlocked(EmpireData e, BuildingType b)
        {
            var t = TechFor(b);
            return t == null || Knows(e, t.Id);
        }

        public static bool IsUnlocked(EmpireData e, UnitType u)
        {
            var t = TechFor(u);
            return t == null || Knows(e, t.Id);
        }

        /// <summary>Niveau technique d'un domaine : nombre de centres de recherche de ce domaine dans l'empire.</summary>
        public static int Level(GameState s, EmpireData e, TechCategory c)
        {
            var centre = CentreOf(c);
            int n = 0;
            foreach (var st in s.stars)
                if (st.ownerId == e.id)
                    foreach (var b in st.buildings)
                        if (b == centre) n++;
            return n;
        }

        /// <summary>Vitesse : x1 au niveau minimal, plus rapide avec davantage de centres (jusqu'à x3).</summary>
        public static float Speed(GameState s, EmpireData e, TechDef t)
        {
            int level = Level(s, e, t.Category);
            if (level < t.Level) return 0f;
            return Mathf.Clamp(t.Level <= 0 ? 1f : (float)level / t.Level, 1f, MaxSpeedup);
        }

        public static bool CanResearch(GameState s, EmpireData e, TechDef t, out string reason)
        {
            if (Knows(e, t.Id)) { reason = "Déjà connue"; return false; }
            if (e.researching == t.Id) { reason = "En cours"; return false; }
            var missing = t.Requires.Where(r => !Knows(e, r)).Select(r => Get(r).Name).ToList();
            if (missing.Count > 0) { reason = "Nécessite : " + string.Join(", ", missing); return false; }
            int level = Level(s, e, t.Category);
            if (level < t.Level) { reason = $"Niveau {CategoryName(t.Category).ToLowerInvariant()} : {level}/{t.Level}"; return false; }
            if (!string.IsNullOrEmpty(e.researching)) { reason = "Une recherche est déjà en cours"; return false; }
            if (e.money <= 0) { reason = "Fonds insuffisants"; return false; }
            reason = null;
            return true;
        }

        /// <summary>Avancement déjà acquis sur une technologie (secondes au niveau minimal).</summary>
        public static float SavedProgress(EmpireData e, string id)
        {
            if (e.researching == id) return e.researchProgress;
            int i = e.pausedTechs.IndexOf(id);
            return i >= 0 && i < e.pausedProgress.Count ? e.pausedProgress[i] : 0f;
        }

        public static bool Start(GameState s, EmpireData e, TechDef t)
        {
            if (!CanResearch(s, e, t, out _)) return false;
            e.researchProgress = SavedProgress(e, t.Id);
            Forget(e, t.Id);
            e.researching = t.Id;
            return true;
        }

        /// <summary>Arrête la recherche en cours : son avancement est gardé pour plus tard.</summary>
        public static void Stop(EmpireData e)
        {
            if (string.IsNullOrEmpty(e.researching)) return;
            Forget(e, e.researching);
            e.pausedTechs.Add(e.researching);
            e.pausedProgress.Add(e.researchProgress);
            e.researching = null;
            e.researchProgress = 0;
        }

        static void Forget(EmpireData e, string id)
        {
            int i = e.pausedTechs.IndexOf(id);
            if (i < 0) return;
            e.pausedTechs.RemoveAt(i);
            if (i < e.pausedProgress.Count) e.pausedProgress.RemoveAt(i);
        }

        public static float Progress(EmpireData e) => Progress(e, Get(e.researching));

        public static float Progress(EmpireData e, TechDef t) =>
            t == null || t.Seconds <= 0 ? 0 : Mathf.Clamp01(SavedProgress(e, t.Id) / t.Seconds);

        /// <summary>Somme restant à payer pour terminer une technologie.</summary>
        public static long CostLeft(EmpireData e, TechDef t) => (long)Math.Ceiling(t.Cost * (1 - Progress(e, t)));

        public static float SecondsLeft(GameState s, EmpireData e)
        {
            var t = Get(e.researching);
            if (t == null) return 0;
            float speed = Speed(s, e, t);
            return speed <= 0 ? float.PositiveInfinity : (t.Seconds - e.researchProgress) / speed;
        }

        /// <summary>La recherche en cours est-elle bloquée (plus d'argent ou centres détruits) ?</summary>
        public static bool IsStalled(GameState s, EmpireData e)
        {
            var t = Get(e.researching);
            return t != null && (e.money <= 0 || Speed(s, e, t) <= 0);
        }

        public static void Tick(GameState s, float dt, List<string> events)
        {
            foreach (var e in s.empires)
            {
                var t = Get(e.researching);
                if (t == null) continue;
                float speed = Speed(s, e, t);
                if (speed <= 0 || e.money <= 0) continue; // en attente : centres ou argent manquants
                float step = Mathf.Min(dt * speed, t.Seconds - e.researchProgress);
                e.researchProgress += step;
                e.money -= t.Cost * step / t.Seconds;
                if (e.researchProgress < t.Seconds - 1e-4f) continue;
                e.techs.Add(t.Id);
                e.researching = null;
                e.researchProgress = 0;
                if (t.RadarLevel > e.radarLevel) e.radarLevel = t.RadarLevel;
                if (e.isPlayer) events.Add($"Recherche terminée : {t.Name}. {t.Description}");
            }
            SyncBonuses(s);
        }

        // ---- Bonus des technologies (lus par les règles qui n'ont pas accès à l'empire) ----

        static readonly Dictionary<int, (float growth, float speed, float production, float armor)> bonuses = new();

        public static void SyncBonuses(GameState s)
        {
            bonuses.Clear();
            foreach (var e in s.empires)
                bonuses[e.id] = (Knows(e, "genetique") ? 1.3f : 1f, Knows(e, "propulsion") ? 1.3f : 1f,
                                 Knows(e, "robotique") ? 1.25f : 1f, Knows(e, "composite") ? 2f : 1f);
        }

        public static float GrowthMultiplier(int empireId) => bonuses.TryGetValue(empireId, out var b) ? b.growth : 1f;
        public static float SpeedMultiplier(int empireId) => bonuses.TryGetValue(empireId, out var b) ? b.speed : 1f;
        public static float ProductionMultiplier(int empireId) => bonuses.TryGetValue(empireId, out var b) ? b.production : 1f;
        public static float ArmorMultiplier(int empireId) => bonuses.TryGetValue(empireId, out var b) ? b.armor : 1f;
    }
}
