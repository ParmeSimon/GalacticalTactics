using System.Collections.Generic;
using System.Linq;

namespace GalacticTactics.Core
{
    /// <summary>IA simple des empires rivaux : économie puis expansion. Appelée toutes les quelques secondes.</summary>
    public static class AiController
    {
        public static void Play(GameState s, EmpireData e)
        {
            var colonies = GameRules.Colonies(s, e.id).ToList();
            if (colonies.Count == 0) return;

            var capital = s.Star(e.capitalStarId);
            if (capital == null || capital.ownerId != e.id) capital = colonies[0];

            // Envoyer les vaisseaux colons inactifs vers l'étoile libre la plus proche.
            var targeted = new HashSet<int>(s.fleets.Where(f => f.ownerId == e.id && f.IsMoving).Select(f => f.targetStarId));
            foreach (var f in s.fleets.Where(f => f.ownerId == e.id && f.type == UnitType.VaisseauColon && !f.IsMoving))
            {
                var target = s.stars
                    .Where(st => !st.IsOwned && !targeted.Contains(st.id))
                    .OrderBy(st => (st.Position - f.Position).sqrMagnitude)
                    .FirstOrDefault();
                if (target == null) break;
                GameRules.OrderMove(f, target);
                targeted.Add(target.id);
            }

            // Besoins des habitants : construire ce qui manque (un chantier à la fois par planète).
            foreach (var col in colonies)
            {
                if (col.queue.Exists(q => q.isBuilding && GameConfig.Buildings[q.building].Infrastructure)) continue;
                foreach (var need in Population.Needs(col))
                {
                    if (need.Met) continue;
                    var fix = need.Name == "Énergie" && e.money > 80000 ? BuildingType.CentraleNucleaire : need.Fix;
                    if (e.money >= GameConfig.Buildings[fix].Cost + 10000) GameRules.Build(s, col, fix);
                    break;
                }
                // Impôts : allégés quand le moral s'effondre, relevés quand tout va bien.
                if (col.morale < 35 && col.taxLevel > 2) Population.SetTax(col, col.taxLevel - 1);
                else if (col.morale > 70 && col.taxLevel < Population.TaxDefault + 1) Population.SetTax(col, col.taxLevel + 1);
            }

            // Économie : un centre d'affaires dans chaque colonie.
            foreach (var col in colonies)
            {
                if (col.Has(BuildingType.CentreAffaires) || col.IsQueued(BuildingType.CentreAffaires)) continue;
                var cost = GameConfig.Buildings[BuildingType.CentreAffaires].Cost;
                if (e.money >= cost + 30000) GameRules.Build(s, col, BuildingType.CentreAffaires);
            }

            // Expansion : garder jusqu'à N vaisseaux colons en service (selon la difficulté).
            int maxColons = DifficultyCatalog.Get(s.difficulty).AiMaxColonShips;
            int colonShips = s.fleets.Count(f => f.ownerId == e.id && f.type == UnitType.VaisseauColon)
                             + colonies.Sum(c => c.queue.Count(q => !q.isBuilding && q.unit == UnitType.VaisseauColon));
            bool freeStars = s.stars.Any(st => !st.IsOwned && !targeted.Contains(st.id));
            var colonCost = GameConfig.Units[UnitType.VaisseauColon].Cost;
            if (colonShips < maxColons && freeStars && e.money >= colonCost + 10000)
            {
                var yard = colonies.FirstOrDefault(c => c.Has(BuildingType.ChantierSpatial));
                if (yard != null) GameRules.Recruit(s, yard, UnitType.VaisseauColon);
            }

            // Recherche : la technologie disponible la moins chère, et des laboratoires pour avancer.
            if (string.IsNullOrEmpty(e.researching))
            {
                var tech = Research.Techs
                    .Where(t => Research.CanResearch(s, e, t, out _) && e.money >= Research.CostLeft(e, t) + 30000)
                    .OrderBy(t => t.Cost).FirstOrDefault();
                if (tech != null) Research.Start(s, e, tech);
            }
            foreach (var (cat, wanted, margin) in new[] { (TechCategory.Urbain, 3, 70000), (TechCategory.Spatial, 3, 80000), (TechCategory.Terrestre, 1, 90000) })
            {
                var centre = Research.CentreOf(cat);
                if (Research.Level(s, e, cat) < wanted && e.money > margin && !capital.IsQueued(centre))
                    GameRules.Build(s, capital, centre);
            }

            // Radar : amélioré quand il reste une bonne marge.
            // (les radars s'améliorent par la recherche)

            // Défense : usine puis blindés à la capitale quand il y a de la marge.
            // (les commandes se paient au fil de la fabrication : on compte aussi ce qui est déjà en file)
            if (e.money > 90000 && !capital.Has(BuildingType.UsineBlindes) && !capital.IsQueued(BuildingType.UsineBlindes))
                GameRules.Build(s, capital, BuildingType.UsineBlindes);
            if (e.money > 70000 && capital.armored + capital.queue.Count(q => !q.isBuilding && !GameConfig.Units[q.unit].IsShip) < 6)
                GameRules.Recruit(s, capital, UnitType.Blinde);
        }
    }
}
