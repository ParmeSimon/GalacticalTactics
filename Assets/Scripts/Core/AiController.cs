using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>
    /// IA des empires rivaux : elle joue avec les mêmes règles et les mêmes prix que le joueur, qu'on la voie ou non.
    /// Le caractère de chaque race (expansion, recherche, taille et composition des flottes, agressivité) est dans AiDoctrine.
    /// Appelée toutes les quelques secondes ; aucune mémoire : tout se déduit de l'état de la partie.
    /// Économie ici ; flottes et offensives dans AiWar.
    /// </summary>
    public static class AiController
    {
        /// <summary>
        /// Vaisseaux en service par empire, au plus : même toute la flotte réunie tient dans les groupes d'une bataille (Battle.Stacks), qui reste fluide sur un téléphone.
        /// Au plafond, un empire riche remplace ses petits navires par de plus gros.
        /// </summary>
        public const int MaxFighters = 160, MaxCapitalShips = 64;
        const double ResearchSavings = 50000; // argent mis de côté tant qu'il manque un centre de recherche

        public static void Play(GameState s, EmpireData e)
        {
            var doc = AiDoctrine.Get(e.raceId);
            var colonies = GameRules.Colonies(s, e.id).ToList();
            SendColonists(s, e, doc); // même sans planète : un dernier vaisseau colon peut refonder l'empire
            if (colonies.Count == 0)
            {
                // Empire vaincu : ses flottes sans mission se dispersent.
                s.fleets.RemoveAll(f => f.ownerId == e.id && !f.IsMoving && f.CargoCount == 0 && !GameRules.IsLoneColonist(f));
                return;
            }
            var capital = Capital(s, e, colonies);

            foreach (var col in colonies)
            {
                CoverNeeds(s, e, col);
                SetTaxes(doc, col);
            }
            double reserve = doc.Reserve + (DoResearch(s, e, doc, colonies) || colonies.Count < 4 ? 0 : ResearchSavings); // un petit empire s'étend d'abord
            Develop(s, e, doc, colonies, capital, reserve);
            Equip(s, e, doc);
            ProduceShips(s, e, doc, colonies, reserve);
            ProduceTanks(s, e, doc, capital);
            AiWar.Command(s, e, doc, colonies, capital);
        }

        /// <summary>Capitale de l'empire, ou sa planète la plus peuplée s'il l'a perdue.</summary>
        public static StarData Capital(GameState s, EmpireData e, List<StarData> colonies)
        {
            var capital = s.Star(e.capitalStarId);
            return capital != null && capital.ownerId == e.id ? capital : colonies.OrderByDescending(c => c.population).First();
        }

        // ---------------- Colonies ----------------

        static void SendColonists(GameState s, EmpireData e, AiDoctrine doc)
        {
            var idle = s.fleets.Where(f => f.ownerId == e.id && GameRules.IsLoneColonist(f) && !f.IsMoving).ToList();
            if (idle.Count == 0) return;
            var targeted = new HashSet<int>(s.fleets.Where(f => f.ownerId == e.id && f.IsMoving).Select(f => f.targetStarId));
            foreach (var f in idle)
            {
                var target = s.stars
                    .Where(st => !st.IsOwned && !targeted.Contains(st.id))
                    .OrderBy(st => ((st.Position - f.Position).magnitude + 5f) / Mathf.Lerp(1f, (st.demography + st.fabrication) / 200f, doc.Picky))
                    .FirstOrDefault();
                if (target == null) break;
                GameRules.OrderMove(f, target);
                targeted.Add(target.id);
            }
        }

        /// <summary>Besoins des habitants : construire ce qui manque (un chantier à la fois par planète).</summary>
        static void CoverNeeds(GameState s, EmpireData e, StarData col)
        {
            if (col.queue.Exists(q => q.isBuilding && GameConfig.Buildings[q.building].Infrastructure)) return;
            foreach (var need in Population.Needs(col))
            {
                if (need.Met || need.Name == Loc.T("Main-d'œuvre")) continue; // les emplois se remplissent avec la population
                var fix = need.Fix;
                if (fix == BuildingType.CentraleSolaire && e.money > 110000 && Research.IsUnlocked(e, BuildingType.CentraleNucleaire))
                    fix = BuildingType.CentraleNucleaire;
                if (!Research.IsUnlocked(e, fix)) continue; // pas encore découvert : on s'occupe des autres besoins
                if (e.money >= GameConfig.Buildings[fix].Cost + 5000) GameRules.Build(s, col, fix);
                return;
            }
        }

        /// <summary>
        /// Impôts : le palier le plus lourd que le moral supporte selon la doctrine. Une jeune colonie paie peu, pour grandir vite.
        /// </summary>
        static void SetTaxes(AiDoctrine doc, StarData col)
        {
            float withoutTax = Population.TargetMorale(col) - Population.Tax(col).Morale;
            float floor = col.population < Population.Capacity(col) * 0.4 ? Mathf.Max(60f, doc.MoraleFloor) : doc.MoraleFloor;
            int level = doc.MaxTax;
            while (level > 0 && withoutTax + Population.TaxLevels[level].Morale < floor) level--;
            Population.SetTax(col, level);
        }

        /// <summary>Construit si l'empire garde cette marge et si la planète a assez d'habitants sans emploi.</summary>
        static bool TryBuild(GameState s, EmpireData e, StarData col, BuildingType b, double margin)
        {
            var def = GameConfig.Buildings[b];
            if (e.money < def.Cost + margin) return false;
            double free = Population.Stats(col).FreeWorkers;
            foreach (var q in col.queue)
                if (q.isBuilding) free -= GameConfig.Buildings[q.building].Workers;
            return free >= def.Workers && GameRules.Build(s, col, b);
        }

        static int Total(StarData c, BuildingType b) => c.CountOf(b) + c.QueuedCount(b);

        /// <summary>Bâtiments de cette fonction (toutes versions), chantiers en cours compris.</summary>
        static int Total(StarData c, Func<BuildingDef, double> output) =>
            c.buildings.Count(b => output(GameConfig.Buildings[b]) > 0) + c.queue.Count(q => q.isBuilding && output(GameConfig.Buildings[q.building]) > 0);

        static double Output(StarData c, Func<BuildingDef, double> output) =>
            c.buildings.Sum(b => output(GameConfig.Buildings[b])) + c.queue.Where(q => q.isBuilding).Sum(q => output(GameConfig.Buildings[q.building]));

        /// <summary>Construit la meilleure version débloquée que la planète peut faire tourner et que l'empire peut payer.</summary>
        static bool TryBuildBest(GameState s, EmpireData e, StarData col, Func<BuildingDef, double> output, double margin,
                                 Func<BuildingDef, bool> allowed = null)
        {
            foreach (var d in GameConfig.Buildings.Values.Where(d => output(d) > 0).OrderByDescending(output))
                if (Research.IsUnlocked(e, d.Type) && (allowed == null || allowed(d)) && TryBuild(s, e, col, d.Type, margin)) return true;
            return false;
        }

        static void Develop(GameState s, EmpireData e, AiDoctrine doc, List<StarData> colonies, StarData capital, double reserve)
        {
            // Commerce : un pourcentage des impôts, donc seulement là où il se rembourse en une heure environ,
            // et tant que le moral le supporte (un chantier à la fois : la baisse de moral se juge sur l'existant).
            foreach (var col in colonies)
            {
                if (Total(col, d => d.IncomePercent) >= doc.Business + (col == capital ? 1 : 0) || Population.TaxIncomePerMin(col) < 6000) continue;
                if (col.queue.Exists(q => q.isBuilding && GameConfig.Buildings[q.building].IncomePercent > 0)) continue;
                float morale = Population.TargetMorale(col) - Population.Tax(col).Morale - Population.CommerceMorale(col);
                TryBuildBest(s, e, col, d => d.IncomePercent, doc.Reserve,
                             d => morale + Population.CommerceMorale(col, d.Type) >= doc.MoraleFloor);
            }

            // Usines de blindés à la capitale.
            if (Total(capital, d => d.TanksPerMin) < (colonies.Count >= 3 ? doc.TankFactories : 1))
                TryBuildBest(s, e, capital, d => d.TanksPerMin, reserve);

            // Chantiers spatiaux : de quoi dépenser la part des revenus voulue, et davantage quand l'argent s'accumule.
            double yards = colonies.Sum(c => Output(c, d => d.ShipsPerMin));
            double wanted = GameConfig.ShipyardPerMin + GameRules.NetPerMin(s, e) * doc.Industry + Math.Max(0, e.money - doc.Reserve) / 40;
            if (yards < wanted)
                foreach (var col in colonies.OrderBy(c => Total(c, d => d.ShipsPerMin)).ThenByDescending(c => c.fabrication * c.population))
                    if (TryBuildBest(s, e, col, d => d.ShipsPerMin, reserve)) break;

            // Stations de défense : la capitale d'abord, puis les colonies les plus peuplées.
            foreach (var col in colonies.OrderByDescending(c => c == capital).ThenByDescending(c => c.population))
            {
                if (Total(col, BuildingType.StationDefense) >= (col == capital ? doc.StationsCapital : doc.StationsColony)) continue;
                if (TryBuild(s, e, col, BuildingType.StationDefense, doc.Reserve + 20000)) break;
            }
        }

        // ---------------- Recherche et équipement ----------------

        /// <summary>Recherche. Faux tant qu'il manque un centre que l'empire ne peut pas encore payer : il faut économiser.</summary>
        static bool DoResearch(GameState s, EmpireData e, AiDoctrine doc, List<StarData> colonies)
        {
            if (string.IsNullOrEmpty(e.researching) && e.money > doc.Reserve)
            {
                var open = Research.Techs.Where(t => Research.CanResearch(s, e, t, out _)).ToList();
                var next = NextPriority(e, doc, open)
                           ?? open.OrderBy(t => t.Cost / (double)Wanted(doc, t.Category)).FirstOrDefault();
                if (next != null) Research.Start(s, e, next);
            }

            // Les chantiers spatiaux passent avant : sans vaisseaux, pas d'expansion. (Les premiers centres, eux, viennent tout de suite.)
            if (e.techs.Count > 12 && colonies.Sum(c => Output(c, d => d.ShipsPerMin)) < GameRules.NetPerMin(s, e) * doc.Industry * 0.6) return true;

            // Un centre de recherche à la fois, dans le domaine le plus en retard sur la doctrine.
            foreach (var c in new[] { TechCategory.Urbain, TechCategory.Spatial, TechCategory.Terrestre }
                         .OrderBy(c => Research.Level(s, e, c) / (float)Wanted(doc, c)))
            {
                var centre = Research.CentreOf(c);
                if (colonies.Any(col => col.IsQueued(centre))) return true;
                if (Research.Level(s, e, c) >= Wanted(doc, c)) continue;
                foreach (var col in colonies.OrderByDescending(x => x.population).Take(5))
                    if (TryBuild(s, e, col, centre, doc.Reserve)) return true;
                return e.money > doc.Reserve + ResearchSavings; // ni argent ni place : inutile d'économiser si c'est la place qui manque
            }
            return true;
        }

        static int Wanted(AiDoctrine doc, TechCategory c) =>
            c == TechCategory.Urbain ? doc.Urban : c == TechCategory.Spatial ? doc.Space : doc.Ground;

        /// <summary>Première technologie visée par la doctrine que l'on peut chercher maintenant, elle ou l'un de ses prérequis.</summary>
        static TechDef NextPriority(EmpireData e, AiDoctrine doc, List<TechDef> open)
        {
            foreach (var id in doc.Priorities)
                if (Toward(e, id, open) is { } t) return t;
            return null;
        }

        static TechDef Toward(EmpireData e, string id, List<TechDef> open)
        {
            if (Research.Knows(e, id)) return null;
            var t = open.Find(x => x.Id == id);
            if (t != null) return t;
            foreach (var r in Research.Get(id).Requires)
                if (Toward(e, r, open) is { } step) return step;
            return null;
        }

        /// <summary>Monte le meilleur équipement découvert sur les modèles employés (un changement à la fois : il est payé comptant).</summary>
        static void Equip(GameState s, EmpireData e, AiDoctrine doc)
        {
            foreach (var t in doc.Ships.Keys.Concat(doc.Tanks.Keys))
            {
                if (!Research.IsUnlocked(e, t)) continue;
                var u = GameConfig.Units[t];
                foreach (var slot in new[] { EquipSlot.Missile, EquipSlot.Bouclier, EquipSlot.Module })
                {
                    if (Equipment.Slots(u, slot) == 0) continue;
                    var options = Equipment.Available(e, u, slot).ToList();
                    if (options.Count == 0) continue;
                    EquipDef best = null;
                    if (slot == EquipSlot.Module && u.IsShip)
                        best = doc.Modules.Select(id => options.Find(o => o.Id == id)).FirstOrDefault(o => o != null);
                    best ??= options.OrderByDescending(o => Worth(u, slot, o)).First();

                    string current = Equipment.Design(e, t)?.Get(slot);
                    if (current == best.Id || e.money < GameRules.RefitCost(s, e, t, slot, best.Id) + doc.Reserve) continue;
                    if (GameRules.Equip(s, e, t, slot, best.Id)) return;
                }
            }
        }

        /// <summary>Force gagnée pour le prix : une torpille hors de prix ne vaut rien sur un petit chasseur.</summary>
        static double Worth(UnitDef u, EquipSlot slot, EquipDef o)
        {
            int n = Equipment.Slots(u, slot);
            double strength = Math.Sqrt((u.Attack + o.Attack * n) * (double)(u.Hull + o.Hull * n)) * (1 + o.Range * 0.08);
            return strength / (u.Cost + o.Cost * n * u.Group);
        }

        // ---------------- Production militaire et colons ----------------

        static void ProduceShips(GameState s, EmpireData e, AiDoctrine doc, List<StarData> colonies, double reserve)
        {
            // Vaisseaux en service et déjà commandés.
            var mine = s.fleets.Where(f => f.ownerId == e.id).SelectMany(f => f.Ships)
                        .Concat(colonies.SelectMany(c => c.queue).Where(q => !q.isBuilding && GameConfig.Units[q.unit].IsShip)
                                        .SelectMany(q => Enumerable.Repeat(q.unit, GameConfig.Units[q.unit].Group))).ToList();
            int colons = mine.Count(t => t == UnitType.VaisseauColon);
            int maxColons = Math.Max(1, DifficultyCatalog.Get(s.difficulty).AiMaxColonShips + doc.ColonShips);
            int free = s.stars.Count(st => !st.IsOwned);
            double colonValue = GameConfig.Units[UnitType.VaisseauColon].Cost;

            foreach (var yard in colonies.Where(c => GameRules.HasFactory(c, GameRules.Lane.Vaisseaux)))
            {
                if (e.money < reserve) return;
                if (yard.queue.Exists(q => !q.isBuilding && GameConfig.Units[q.unit].IsShip)) continue;
                double army = mine.Sum(AiWar.Value), expansion = (colonies.Count + colons) * colonValue;
                bool canColonize = free > colons && colons < maxColons;
                bool canArm = army < doc.FleetPerColony * colonies.Count * (1 + e.money / 1500000);
                bool arm = canArm && (!canColonize || army < doc.MilitaryShare * (army + expansion));
                if (!arm && !canColonize) return;
                int fighters = mine.Count(t => GameConfig.Units[t].IsFighter), big = mine.Count - fighters - colons;
                if (arm && big >= MaxCapitalShips && Retire(s, e, mine)) big--;
                var unit = arm ? Pick(e, doc.Ships, mine, t => GameConfig.Units[t].IsFighter ? fighters < MaxFighters : big < MaxCapitalShips)
                               : UnitType.VaisseauColon;
                if (unit == null && canColonize) { unit = UnitType.VaisseauColon; arm = false; }
                if (unit == null || !GameRules.Recruit(s, yard, unit.Value)) return;
                if (!arm) colons++;
                mine.AddRange(Enumerable.Repeat(unit.Value, GameConfig.Units[unit.Value].Group));
            }
        }

        /// <summary>Flotte au plafond : met à la casse un navire dépassé (bien moins cher que le meilleur connu) qui attend en orbite.</summary>
        static bool Retire(GameState s, EmpireData e, List<UnitType> mine)
        {
            double best = AiDoctrine.Get(e.raceId).Ships.Keys.Where(t => Research.IsUnlocked(e, t)).Max(AiWar.Value);
            foreach (var f in s.fleets)
            {
                if (f.ownerId != e.id || f.IsMoving || f.Count < 2 || s.Star(f.starId)?.ownerId != e.id) continue;
                var old = f.Ships.Where(t => !GameConfig.Units[t].IsFighter && t != UnitType.VaisseauColon && AiWar.Value(t) * 1.7 <= best)
                                 .OrderBy(AiWar.Value).Take(1).ToList();
                if (old.Count == 0) continue;
                f.ships.Remove(old[0]);
                mine.Remove(old[0]);
                f.type = GameRules.Lead(f);
                GameRules.TrimCargo(s, f);
                return true;
            }
            return false;
        }

        /// <summary>Blindés : la garnison de la capitale, plus de quoi remplir les soutes de la flotte.</summary>
        static void ProduceTanks(GameState s, EmpireData e, AiDoctrine doc, StarData capital)
        {
            if (e.money < doc.Reserve || capital.queue.Exists(q => !q.isBuilding && !GameConfig.Units[q.unit].IsShip)) return;
            int holds = s.fleets.Where(f => f.ownerId == e.id && f.CargoCount == 0).Sum(f => Equipment.Capacity(e, f));
            if (capital.armored >= doc.Garrison + Math.Min(holds, 40)) return;
            if (Pick(e, doc.Tanks, GameRules.GroundUnits(capital)) is { } t) GameRules.Recruit(s, capital, t);
        }

        /// <summary>Modèle le plus en retard sur la composition voulue, parmi ceux que l'empire sait fabriquer.</summary>
        static UnitType? Pick(EmpireData e, Dictionary<UnitType, float> mix, IEnumerable<UnitType> owned, Func<UnitType, bool> allowed = null)
        {
            var value = owned.GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count() * AiWar.Value(g.Key));
            UnitType? best = null;
            double least = double.MaxValue;
            foreach (var (t, w) in mix)
            {
                if (w <= 0 || !Research.IsUnlocked(e, t) || (allowed != null && !allowed(t))) continue;
                double share = (value.TryGetValue(t, out var v) ? v : 0) / w;
                if (share < least) { least = share; best = t; }
            }
            return best;
        }
    }
}
