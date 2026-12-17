using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>Les trois domaines de recherche, chacun avec son type de centre de recherche (valeurs fixes : sauvegardes).</summary>
    public enum TechCategory { Urbain = 0, Spatial = 1, Terrestre = 2 }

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
        public string[] Equipment = Array.Empty<string>(); // équipements débloqués (voir Equipment)
        public int RadarLevel = -1; // technologie de radar : niveau atteint (index de GameConfig.Radars)
        public bool StartsKnown => Level == 0;
    }

    /// <summary>
    /// Recherche de l'empire, sur le modèle des grands 4X des années 90 :
    /// trois domaines (urbain, spatial, terrestre), chacun avec son centre de recherche.
    /// Le niveau technique d'un domaine est le nombre de ses centres dans tout l'empire ;
    /// une technologie de niveau N demande N centres, et en avoir davantage l'accélère.
    /// Une seule recherche à la fois ; son prix est prélevé petit à petit, et une recherche
    /// arrêtée garde son avancement.
    /// </summary>
    public static class Research
    {
        public const float MaxSpeedup = 3f;

        static Research()
        {
            // Rythme de la partie (GameConfig) : les valeurs du tableau ci-dessous sont les valeurs de base.
            foreach (var t in Techs)
            {
                t.Cost = (long)(t.Cost * GameConfig.ResearchCostScale);
                t.Seconds *= GameConfig.ResearchTimeScale;
            }
        }

        public static readonly TechDef[] Techs =
        {
            // ================= URBAIN : bâtiments, énergie, industrie =================
            // Habitat
            new() { Id = "urbanisme", Name = "Urbanisme", Category = TechCategory.Urbain, Level = 0, Row = 0,
                Description = "Maisons, restaurants, parcs, police et pompiers.",
                Buildings = new[] { BuildingType.Maisons, BuildingType.Restaurant, BuildingType.Parc, BuildingType.PostePolice, BuildingType.CasernePompiers } },
            new() { Id = "habitat", Name = "Habitat collectif", Category = TechCategory.Urbain, Level = 1, Row = 0,
                Description = "Débloque la grande maison (logement 14 M hab.).", Cost = 15000, Seconds = 50,
                Requires = new[] { "urbanisme" }, Buildings = new[] { BuildingType.GrandeMaison } },
            new() { Id = "architecture", Name = "Architecture verticale", Category = TechCategory.Urbain, Level = 2, Row = 0,
                Description = "Débloque les immeubles (logement 25 M hab.).", Cost = 35000, Seconds = 90,
                Requires = new[] { "habitat", "commerce" }, Buildings = new[] { BuildingType.Immeubles } },
            new() { Id = "loisirs", Name = "Loisirs de masse", Category = TechCategory.Urbain, Level = 3, Row = 0,
                Description = "Débloque le stade (moral +8).", Cost = 45000, Seconds = 110,
                Requires = new[] { "architecture" }, Buildings = new[] { BuildingType.Stade } },
            // Alimentation
            new() { Id = "restauration", Name = "Restauration collective", Category = TechCategory.Urbain, Level = 1, Row = 1,
                Description = "Débloque la cantine publique (nourriture 14 M hab.).", Cost = 15000, Seconds = 50,
                Requires = new[] { "urbanisme" }, Buildings = new[] { BuildingType.CantinePublique } },
            new() { Id = "hydroponie", Name = "Hydroponie", Category = TechCategory.Urbain, Level = 2, Row = 1,
                Description = "Débloque la ferme hydroponique (nourriture 25 M hab.).", Cost = 35000, Seconds = 90,
                Requires = new[] { "restauration" }, Buildings = new[] { BuildingType.FermeHydroponique } },
            // Santé
            new() { Id = "medecine", Name = "Médecine moderne", Category = TechCategory.Urbain, Level = 1, Row = 2,
                Description = "Débloque l'hôpital (santé de 20 M hab.).", Cost = 15000, Seconds = 50,
                Requires = new[] { "urbanisme" }, Buildings = new[] { BuildingType.Hopital } },
            new() { Id = "genetique", Name = "Génétique", Category = TechCategory.Urbain, Level = 2, Row = 2,
                Description = "Croissance de la population +30 % sur toutes vos planètes.", Cost = 40000, Seconds = 100,
                Requires = new[] { "medecine" } },
            // Énergie
            new() { Id = "solaire", Name = "Énergie solaire", Category = TechCategory.Urbain, Level = 0, Row = 3,
                Description = "Centrale solaire.", Buildings = new[] { BuildingType.CentraleSolaire } },
            new() { Id = "fission", Name = "Fission nucléaire", Category = TechCategory.Urbain, Level = 1, Row = 3,
                Description = "Débloque la centrale nucléaire (énergie +60).", Cost = 25000, Seconds = 70,
                Requires = new[] { "solaire" }, Buildings = new[] { BuildingType.CentraleNucleaire } },
            new() { Id = "fusion", Name = "Fusion nucléaire", Category = TechCategory.Urbain, Level = 4, Row = 3,
                Description = "Débloque la centrale à fusion (énergie +150).", Cost = 70000, Seconds = 150,
                Requires = new[] { "fission", "hydroponie" }, Buildings = new[] { BuildingType.CentraleFusion } },
            // Économie et sciences
            new() { Id = "commerce", Name = "Commerce", Category = TechCategory.Urbain, Level = 0, Row = 4,
                Description = "Centre d'affaires.", Buildings = new[] { BuildingType.CentreAffaires } },
            new() { Id = "sciences", Name = "Sciences", Category = TechCategory.Urbain, Level = 0, Row = 5,
                Description = "Les trois centres de recherche.",
                Buildings = new[] { BuildingType.RechercheBatiments, BuildingType.RechercheVaisseaux, BuildingType.RechercheBlindes } },
            new() { Id = "robotique", Name = "Robotique", Category = TechCategory.Urbain, Level = 3, Row = 5,
                Description = "Production (bâtiments et unités) +25 % sur toutes vos planètes.", Cost = 60000, Seconds = 140,
                Requires = new[] { "sciences", "fission" } },
            // Industrie : chantiers spatiaux et usines de blindés plus rapides
            new() { Id = "chaines", Name = "Chaînes de montage", Category = TechCategory.Urbain, Level = 2, Row = 6,
                Description = "Chantiers spatiaux et usines de blindés : production x2.", Cost = 40000, Seconds = 100,
                Requires = new[] { "sciences" } },
            new() { Id = "automatisation", Name = "Usines automatisées", Category = TechCategory.Urbain, Level = 4, Row = 6,
                Description = "Chantiers spatiaux et usines de blindés : production x3.", Cost = 90000, Seconds = 170,
                Requires = new[] { "chaines", "robotique" } },
            new() { Id = "nanofabrication", Name = "Nanofabrication", Category = TechCategory.Urbain, Level = 5, Row = 6,
                Description = "Chantiers spatiaux et usines de blindés : production x4.", Cost = 160000, Seconds = 230,
                Requires = new[] { "automatisation" } },

            // ================= SPATIAL : vaisseaux, missiles, boucliers, modules, radars =================
            // Vaisseaux : chaque nouveau modèle demande d'abord les équipements qu'il emporte.
            // (Identifiants gardés pour les sauvegardes : « laser » = destroyer lourd, « croiseur » = corvette,
            //  « particules » = corvette lourde.)
            new() { Id = "spatial", Name = "Astronautique", Category = TechCategory.Spatial, Level = 0, Row = 0,
                Description = "Chantier spatial, vaisseau colon, chasseur et destroyer.",
                Buildings = new[] { BuildingType.ChantierSpatial }, Units = new[] { UnitType.VaisseauColon, UnitType.Chasseur, UnitType.Destroyer } },
            new() { Id = "laser", Name = "Destroyer lourd", Category = TechCategory.Spatial, Level = 2, Row = 0,
                Description = "Débloque le destroyer lourd. Demande de nouvelles armes.", Cost = 35000, Seconds = 90,
                Requires = new[] { "missiles" }, Units = new[] { UnitType.DestroyerLourd } },
            new() { Id = "croiseur", Name = "Corvette", Category = TechCategory.Spatial, Level = 4, Row = 0,
                Description = "Débloque la corvette. Demande défense, propulseurs et armes nouvelles.", Cost = 70000, Seconds = 150,
                Requires = new[] { "laser", "deflecteurs", "propaux", "torpilles" }, Units = new[] { UnitType.Corvette } },
            new() { Id = "particules", Name = "Corvette lourde", Category = TechCategory.Spatial, Level = 5, Row = 0,
                Description = "Débloque la corvette lourde. Demande les modules d'invisibilité et de soute.", Cost = 110000, Seconds = 190,
                Requires = new[] { "croiseur", "furtivite", "soute" }, Units = new[] { UnitType.CorvetteLourde } },
            new() { Id = "amiral", Name = "Vaisseau amiral", Category = TechCategory.Spatial, Level = 6, Row = 0,
                Description = "Débloque le vaisseau amiral. Demande les meilleures armes, défenses et le dernier propulseur.", Cost = 200000, Seconds = 260,
                Requires = new[] { "particules", "antimatiere", "quantique", "hyperprop" }, Units = new[] { UnitType.VaisseauAmiral } },
            // Propulseurs (vitesse de base 6 pour tous les vaisseaux)
            new() { Id = "propulsion", Name = "Propulsion ionique", Category = TechCategory.Spatial, Level = 1, Row = 1,
                Description = "Module : vitesse +2.", Cost = 25000, Seconds = 70,
                Requires = new[] { "spatial" }, Equipment = new[] { "propulseur_ionique" } },
            new() { Id = "chasseurs", Name = "Chasseurs lourds", Category = TechCategory.Spatial, Level = 2, Row = 1,
                Description = "Débloque le super chasseur et l'intercepteur.", Cost = 40000, Seconds = 100,
                Requires = new[] { "missiles" }, Units = new[] { UnitType.SuperChasseur, UnitType.Intercepteur } },
            new() { Id = "propaux", Name = "Propulseur auxiliaire", Category = TechCategory.Spatial, Level = 3, Row = 1,
                Description = "Module : vitesse +4.", Cost = 45000, Seconds = 110,
                Requires = new[] { "propulsion" }, Equipment = new[] { "propulseur_aux" } },
            new() { Id = "propplasma", Name = "Propulsion à plasma", Category = TechCategory.Spatial, Level = 4, Row = 1,
                Description = "Module : vitesse +6.", Cost = 80000, Seconds = 160,
                Requires = new[] { "propaux" }, Equipment = new[] { "propulseur_plasma" } },
            new() { Id = "hyperprop", Name = "Hyperpropulsion", Category = TechCategory.Spatial, Level = 5, Row = 1,
                Description = "Module : vitesse +8.", Cost = 140000, Seconds = 210,
                Requires = new[] { "propplasma" }, Equipment = new[] { "hyperpropulseur" } },
            // Missiles
            new() { Id = "missiles", Name = "Missiles à fusion", Category = TechCategory.Spatial, Level = 1, Row = 2,
                Description = "Équipement missile : attaque +6 par emplacement.", Cost = 20000, Seconds = 60,
                Requires = new[] { "spatial" }, Equipment = new[] { "missile_fusion" } },
            new() { Id = "torpilles", Name = "Torpilles à protons", Category = TechCategory.Spatial, Level = 3, Row = 2,
                Description = "Équipement missile : attaque +14 par emplacement.", Cost = 55000, Seconds = 130,
                Requires = new[] { "missiles" }, Equipment = new[] { "torpille_proton" } },
            new() { Id = "antimatiere", Name = "Missiles antimatière", Category = TechCategory.Spatial, Level = 5, Row = 2,
                Description = "Équipement missile : attaque +30 par emplacement.", Cost = 140000, Seconds = 210,
                Requires = new[] { "torpilles" }, Equipment = new[] { "missile_antimatiere" } },
            // Boucliers
            new() { Id = "deflecteurs", Name = "Déflecteurs", Category = TechCategory.Spatial, Level = 2, Row = 3,
                Description = "Équipement bouclier : coque +40 par emplacement.", Cost = 30000, Seconds = 80,
                Requires = new[] { "spatial" }, Equipment = new[] { "deflecteur" } },
            new() { Id = "champs", Name = "Champs de force", Category = TechCategory.Spatial, Level = 3, Row = 3,
                Description = "Bouclier à phase (coque +100 par emplacement) et bouclier planétaire.", Cost = 45000, Seconds = 110,
                Requires = new[] { "deflecteurs" }, Buildings = new[] { BuildingType.BouclierPlanetaire }, Equipment = new[] { "bouclier_phase" } },
            new() { Id = "quantique", Name = "Boucliers quantiques", Category = TechCategory.Spatial, Level = 5, Row = 3,
                Description = "Équipement bouclier : coque +220 par emplacement.", Cost = 150000, Seconds = 220,
                Requires = new[] { "champs" }, Equipment = new[] { "bouclier_quantique" } },
            // Modules
            new() { Id = "visee", Name = "Calculateur de tir", Category = TechCategory.Spatial, Level = 2, Row = 4,
                Description = "Module : attaque +8 par emplacement.", Cost = 30000, Seconds = 80,
                Requires = new[] { "missiles" }, Equipment = new[] { "calculateur_tir" } },
            new() { Id = "furtivite", Name = "Furtivité", Category = TechCategory.Spatial, Level = 3, Row = 4,
                Description = "Module d'invisibilité : vaisseau indétectable par les radars ennemis.", Cost = 55000, Seconds = 130,
                Requires = new[] { "deflecteurs" }, Equipment = new[] { "module_furtif" } },
            new() { Id = "soute", Name = "Soutes à blindés", Category = TechCategory.Spatial, Level = 4, Row = 6,
                Description = "Module cargo : chaque vaisseau emporte plus de blindés.", Cost = 60000, Seconds = 140,
                Requires = new[] { "propaux" }, Equipment = new[] { "soute_blindes" } },
            new() { Id = "nanorep", Name = "Nano-réparateurs", Category = TechCategory.Spatial, Level = 4, Row = 4,
                Description = "Module : coque +60 par emplacement.", Cost = 80000, Seconds = 160,
                Requires = new[] { "champs" }, Equipment = new[] { "nano_reparateurs" } },
            // Radars
            new() { Id = "radar2", Name = "Super radar", Category = TechCategory.Spatial, Level = 1, Row = 5,
                Description = "Portée radar 13 sur toutes vos planètes.", Cost = 30000, Seconds = 60, RadarLevel = 1 },
            new() { Id = "radar3", Name = "Hyper radar", Category = TechCategory.Spatial, Level = 2, Row = 5,
                Description = "Portée radar 16 sur toutes vos planètes.", Cost = 60000, Seconds = 100,
                Requires = new[] { "radar2" }, RadarLevel = 2 },
            new() { Id = "radar4", Name = "Radar quantique", Category = TechCategory.Spatial, Level = 4, Row = 5,
                Description = "Portée radar 20 sur toutes vos planètes.", Cost = 120000, Seconds = 160,
                Requires = new[] { "radar3" }, RadarLevel = 3 },

            // ================= TERRESTRE : blindés, missiles, boucliers, modules =================
            // Blindés
            new() { Id = "blindage", Name = "Blindage", Category = TechCategory.Terrestre, Level = 0, Row = 0,
                Description = "Usine de blindés et blindé léger.",
                Buildings = new[] { BuildingType.UsineBlindes }, Units = new[] { UnitType.Blinde } },
            // Comme les vaisseaux : chaque blindé demande d'abord ses tourelles et ses modules de portée.
            new() { Id = "chars", Name = "Chars lourds", Category = TechCategory.Terrestre, Level = 2, Row = 0,
                Description = "Débloque le char lourd. Demande la tourelle à canon.", Cost = 35000, Seconds = 90,
                Requires = new[] { "tourelle" }, Units = new[] { UnitType.CharLourd } },
            new() { Id = "artillerie", Name = "Artillerie mobile", Category = TechCategory.Terrestre, Level = 4, Row = 0,
                Description = "Débloque l'artillerie mobile. Demande la tourelle lourde et le télémètre.", Cost = 55000, Seconds = 130,
                Requires = new[] { "chars", "tourellelourde", "telemetre" }, Units = new[] { UnitType.Artillerie } },
            // Tourelles
            new() { Id = "tourelle", Name = "Tourelle à canon", Category = TechCategory.Terrestre, Level = 1, Row = 4,
                Description = "Arme : attaque +8 par emplacement.", Cost = 18000, Seconds = 55,
                Requires = new[] { "blindage" }, Equipment = new[] { "tourelle_canon" } },
            new() { Id = "tourellelourde", Name = "Tourelle lourde", Category = TechCategory.Terrestre, Level = 3, Row = 4,
                Description = "Arme : attaque +18 par emplacement.", Cost = 40000, Seconds = 100,
                Requires = new[] { "tourelle" }, Equipment = new[] { "tourelle_lourde" } },
            new() { Id = "tourelledouble", Name = "Tourelle double", Category = TechCategory.Terrestre, Level = 5, Row = 4,
                Description = "Arme : attaque +30 par emplacement.", Cost = 80000, Seconds = 170,
                Requires = new[] { "tourellelourde" }, Equipment = new[] { "tourelle_double" } },
            // Modules de portée
            new() { Id = "telemetre", Name = "Télémètre laser", Category = TechCategory.Terrestre, Level = 2, Row = 5,
                Description = "Module : portée de tir +2.", Cost = 25000, Seconds = 70,
                Requires = new[] { "blindage" }, Equipment = new[] { "telemetre" } },
            new() { Id = "radartir", Name = "Radar de tir", Category = TechCategory.Terrestre, Level = 3, Row = 5,
                Description = "Module : portée de tir +4.", Cost = 45000, Seconds = 110,
                Requires = new[] { "telemetre" }, Equipment = new[] { "radar_tir" } },
            new() { Id = "guidagesat", Name = "Guidage satellite", Category = TechCategory.Terrestre, Level = 5, Row = 5,
                Description = "Module : portée de tir +7.", Cost = 85000, Seconds = 180,
                Requires = new[] { "radartir" }, Equipment = new[] { "guidage_satellite" } },
            // Missiles
            new() { Id = "roquettes", Name = "Lance-roquettes", Category = TechCategory.Terrestre, Level = 1, Row = 1,
                Description = "Équipement missile : attaque +5 par emplacement.", Cost = 15000, Seconds = 50,
                Requires = new[] { "blindage" }, Equipment = new[] { "lance_roquettes" } },
            new() { Id = "guidage", Name = "Missiles guidés", Category = TechCategory.Terrestre, Level = 2, Row = 1,
                Description = "Équipement missile : attaque +12 par emplacement.", Cost = 30000, Seconds = 80,
                Requires = new[] { "roquettes" }, Equipment = new[] { "missile_guide" } },
            new() { Id = "plasma", Name = "Canons à plasma", Category = TechCategory.Terrestre, Level = 4, Row = 1,
                Description = "Équipement missile : attaque +22 par emplacement.", Cost = 60000, Seconds = 140,
                Requires = new[] { "guidage" }, Equipment = new[] { "canon_plasma" } },
            // Boucliers
            new() { Id = "reactif", Name = "Blindage réactif", Category = TechCategory.Terrestre, Level = 1, Row = 2,
                Description = "Équipement bouclier : coque +30 par emplacement.", Cost = 15000, Seconds = 50,
                Requires = new[] { "blindage" }, Equipment = new[] { "blindage_reactif" } },
            new() { Id = "bouclierperso", Name = "Bouclier personnel", Category = TechCategory.Terrestre, Level = 3, Row = 2,
                Description = "Équipement bouclier : coque +80 par emplacement.", Cost = 45000, Seconds = 110,
                Requires = new[] { "reactif" }, Equipment = new[] { "bouclier_personnel" } },
            // Modules
            new() { Id = "composite", Name = "Blindage composite", Category = TechCategory.Terrestre, Level = 1, Row = 3,
                Description = "Chaque blindé en garnison assure la sécurité de deux fois plus d'habitants.", Cost = 20000, Seconds = 60,
                Requires = new[] { "blindage" } },
            new() { Id = "optiques", Name = "Optiques de visée", Category = TechCategory.Terrestre, Level = 2, Row = 3,
                Description = "Module : attaque +6 par emplacement.", Cost = 25000, Seconds = 70,
                Requires = new[] { "roquettes" }, Equipment = new[] { "optiques_visee" } },
            new() { Id = "autorep", Name = "Autoréparation", Category = TechCategory.Terrestre, Level = 3, Row = 3,
                Description = "Module : coque +40 par emplacement.", Cost = 40000, Seconds = 100,
                Requires = new[] { "reactif" }, Equipment = new[] { "auto_reparation" } },
        };

        static readonly Dictionary<string, TechDef> byId = Techs.ToDictionary(t => t.Id);
        public static TechDef Get(string id) => id != null && byId.TryGetValue(id, out var t) ? t : null;

        public static IEnumerable<string> StartingTechs => Techs.Where(t => t.StartsKnown).Select(t => t.Id);

        public static bool Knows(EmpireData e, string id) => e != null && e.techs.Contains(id);

        public static string CategoryName(TechCategory c) => c switch
        {
            TechCategory.Urbain => "Urbain",
            TechCategory.Spatial => "Spatial",
            _ => "Terrestre",
        };

        public static BuildingType CentreOf(TechCategory c) => c switch
        {
            TechCategory.Urbain => BuildingType.RechercheBatiments,
            TechCategory.Spatial => BuildingType.RechercheVaisseaux,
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

        static readonly Dictionary<int, (float growth, float production, float armor, float factory)> bonuses = new();

        public static void SyncBonuses(GameState s)
        {
            Equipment.Sync(s);
            bonuses.Clear();
            foreach (var e in s.empires)
                bonuses[e.id] = (Knows(e, "genetique") ? 1.3f : 1f,
                                 Knows(e, "robotique") ? 1.25f : 1f, Knows(e, "composite") ? 2f : 1f,
                                 Knows(e, "nanofabrication") ? 4f : Knows(e, "automatisation") ? 3f : Knows(e, "chaines") ? 2f : 1f);
        }

        public static float GrowthMultiplier(int empireId) => bonuses.TryGetValue(empireId, out var b) ? b.growth : 1f;
        public static float ProductionMultiplier(int empireId) => bonuses.TryGetValue(empireId, out var b) ? b.production : 1f;
        public static float ArmorMultiplier(int empireId) => bonuses.TryGetValue(empireId, out var b) ? b.armor : 1f;
        /// <summary>Chantiers spatiaux et usines de blindés : x2, x3 puis x4 avec la recherche urbaine (industrie).</summary>
        public static float FactoryMultiplier(int empireId) => bonuses.TryGetValue(empireId, out var b) ? b.factory : 1f;
    }
}
