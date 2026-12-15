using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Règles du jeu en temps réel : économie continue, files de production, déplacements.
    /// Tick() fait avancer la simulation de dt secondes de jeu.
    /// </summary>
    public static class GameRules
    {
        public const float AiThinkInterval = 5f;

        public static IEnumerable<StarData> Colonies(GameState s, int empireId) =>
            s.stars.Where(st => st.ownerId == empireId);

        // ---------------- Économie (par minute) ----------------

        /// <summary>Revenu brut d'une planète : impôts payés par les habitants + bâtiments.</summary>
        public static double PlanetIncomePerMin(StarData st) => Population.TaxIncomePerMin(st) + BuildingIncomePerMin(st);

        public static double BuildingIncomePerMin(StarData st)
        {
            double g = 0;
            foreach (var b in st.buildings) g += GameConfig.Buildings[b].IncomePerMin;
            return g * Population.Stats(st).Efficiency;
        }

        public static double GrossPerMin(GameState s, EmpireData e) =>
            Colonies(s, e.id).Sum(PlanetIncomePerMin) * RaceCatalog.Get(e.raceId).IncomeMultiplier;

        public static double UpkeepPerMin(GameState s, EmpireData e)
        {
            double u = 0;
            foreach (var st in Colonies(s, e.id))
            {
                foreach (var b in st.buildings) u += GameConfig.Buildings[b].UpkeepPerMin;
                u += st.armored * GameConfig.Units[UnitType.Blinde].UpkeepPerMin;
            }
            foreach (var f in s.fleets)
                if (f.ownerId == e.id)
                    foreach (var t in f.Ships) u += GameConfig.Units[t].UpkeepPerMin;
            return u;
        }

        public static double NetPerMin(GameState s, EmpireData e) => GrossPerMin(s, e) - UpkeepPerMin(s, e);

        /// <summary>Durée réelle (secondes de jeu) d'une production sur cette planète, selon sa fabrication.</summary>
        public static float RealSeconds(StarData st, float baseSeconds) => baseSeconds * 100f / (Mathf.Max(1, st.fabrication) * Research.ProductionMultiplier(st.ownerId));

        // ---------------- Production ----------------

        public static bool CanBuild(GameState s, StarData star, BuildingType b, out string reason)
        {
            var e = s.Empire(star.ownerId);
            if (e == null) { reason = "Planète non colonisée"; return false; }
            var def = GameConfig.Buildings[b];
            if (!def.Buildable) { reason = "Ne se construit pas"; return false; }
            if (!Research.IsUnlocked(e, b)) { reason = "Recherche : " + Research.TechFor(b).Name; return false; }
            if (def.Unique && star.Has(b)) { reason = "Déjà construit"; return false; }
            if (def.Unique && star.IsQueued(b)) { reason = "En construction"; return false; }
            if (e.money < GameConfig.Buildings[b].Cost) { reason = "Fonds insuffisants"; return false; }
            if (Surface.FindSpot(s, star, b) == null) { reason = "Plus de place"; return false; }
            reason = null;
            return true;
        }

        /// <summary>Lance la construction d'un bâtiment : à l'emplacement choisi, sinon au meilleur endroit libre.</summary>
        public static bool Build(GameState s, StarData star, BuildingType b, Vector2Int? at = null)
        {
            if (!CanBuild(s, star, b, out _)) return false;
            var spot = at ?? Surface.FindSpot(s, star, b);
            if (spot == null || !Surface.CanPlace(s, star, b, spot.Value)) return false;
            var def = GameConfig.Buildings[b];
            s.Empire(star.ownerId).money -= def.Cost;
            star.queue.Add(new ProductionItem { isBuilding = true, building = b, total = def.BuildSeconds, tileX = spot.Value.x, tileY = spot.Value.y });
            return true;
        }

        public const float DemolishRefund = 0.5f;

        public static bool CanDemolish(StarData star, int index) =>
            index >= 0 && index < star.buildings.Count && GameConfig.Buildings[star.buildings[index]].Buildable;

        /// <summary>Démolit un bâtiment : un quart de son prix est récupéré.</summary>
        public static bool Demolish(GameState s, StarData star, int index)
        {
            if (!CanDemolish(star, index)) return false;
            var def = GameConfig.Buildings[star.buildings[index]];
            var e = s.Empire(star.ownerId);
            if (e != null) e.money += def.Cost * DemolishRefund;
            star.buildings.RemoveAt(index);
            if (index < star.buildingTiles.Count) star.buildingTiles.RemoveAt(index);
            return true;
        }

        /// <summary>Annule un chantier : le prix est remboursé.</summary>
        public static bool CancelProduction(GameState s, StarData star, ProductionItem item)
        {
            if (!star.queue.Remove(item)) return false;
            var e = s.Empire(star.ownerId);
            if (e != null) e.money += item.isBuilding ? GameConfig.Buildings[item.building].Cost : GameConfig.Units[item.unit].Cost;
            return true;
        }

        public static bool CanRecruit(GameState s, StarData star, UnitType u, out string reason)
        {
            var e = s.Empire(star.ownerId);
            var def = GameConfig.Units[u];
            if (e == null) { reason = "Planète non colonisée"; return false; }
            if (!Research.IsUnlocked(e, u)) { reason = "Recherche : " + Research.TechFor(u).Name; return false; }
            if (!star.Has(def.RequiredBuilding))
            {
                reason = "Nécessite : " + GameConfig.Buildings[def.RequiredBuilding].Name;
                return false;
            }
            if (e.money < def.Cost) { reason = "Fonds insuffisants"; return false; }
            reason = null;
            return true;
        }

        public static bool Recruit(GameState s, StarData star, UnitType u)
        {
            if (!CanRecruit(s, star, u, out _)) return false;
            var def = GameConfig.Units[u];
            s.Empire(star.ownerId).money -= def.Cost;
            star.queue.Add(new ProductionItem { isBuilding = false, unit = u, total = def.BuildSeconds });
            return true;
        }

        // ---------------- Radar (amélioration commune à tout l'empire) ----------------

        public static RadarDef CurrentRadar(EmpireData e) => GameConfig.Radars[e.radarLevel];
        public static RadarDef NextRadar(EmpireData e) =>
            e.radarLevel + 1 < GameConfig.Radars.Length ? GameConfig.Radars[e.radarLevel + 1] : null;

        public static bool CanUpgradeRadar(EmpireData e, out string reason)
        {
            var next = NextRadar(e);
            if (next == null) { reason = "Niveau maximal atteint"; return false; }
            if (e.radarUpgrading) { reason = "Amélioration en cours"; return false; }
            if (e.money < next.Cost) { reason = "Fonds insuffisants"; return false; }
            reason = null;
            return true;
        }

        public static bool StartRadarUpgrade(EmpireData e)
        {
            if (!CanUpgradeRadar(e, out _)) return false;
            e.money -= NextRadar(e).Cost;
            e.radarUpgrading = true;
            e.radarProgress = 0;
            return true;
        }

        // ---------------- Déplacements ----------------

        public static void OrderMove(FleetData f, StarData target)
        {
            if (target == null || (target.id == f.starId && !f.IsMoving)) return;
            f.targetStarId = target.id;
            f.moveToPoint = false;
        }

        /// <summary>Envoie le vaisseau vers un point de l'espace (il y restera en attente).</summary>
        public static void OrderMoveTo(FleetData f, Vector2 point)
        {
            f.targetStarId = -1;
            f.moveToPoint = true;
            f.tx = point.x;
            f.ty = point.y;
        }

        /// <summary>Position visée par le vaisseau (null s'il n'a pas d'ordre).</summary>
        public static Vector2? Destination(GameState s, FleetData f)
        {
            if (f.moveToPoint) return new Vector2(f.tx, f.ty);
            var st = s.Star(f.targetStarId);
            return st != null ? st.Position : null;
        }

        /// <summary>Temps de trajet en secondes de jeu.</summary>
        public static float TravelSeconds(FleetData f, StarData target) => TravelSeconds(f, target.Position);

        public static float TravelSeconds(FleetData f, Vector2 point) =>
            Vector2.Distance(f.Position, point) / FleetSpeed(f);

        /// <summary>
        /// Classe de vitesse d'une flotte (6, 8, 10 ou 12) : celle du plus lent de ses navires principaux.
        /// Les petits vaisseaux (chasseurs…) suivent ; seuls, ils vont à leur propre vitesse (6).
        /// </summary>
        public static int SpeedClass(FleetData f)
        {
            int main = int.MaxValue, small = int.MaxValue;
            foreach (var t in f.Ships)
            {
                var d = GameConfig.Units[t];
                if (d.IsFighter) small = Mathf.Min(small, d.SpeedClass);
                else main = Mathf.Min(main, d.SpeedClass);
            }
            return main != int.MaxValue ? main : small != int.MaxValue ? small : 6;
        }

        /// <summary>Unités de carte par seconde, recherches comprises.</summary>
        public static float FleetSpeed(FleetData f) => SpeedClass(f) * 0.1f * Research.SpeedMultiplier(f.ownerId);

        /// <summary>Vaisseau le plus important de la flotte (le plus solide).</summary>
        public static UnitType Lead(FleetData f)
        {
            UnitType best = f.type;
            int hull = -1;
            foreach (var t in f.Ships)
                if (GameConfig.Units[t].Hull > hull) { hull = GameConfig.Units[t].Hull; best = t; }
            return best;
        }

        public static string FleetName(FleetData f) =>
            f.Count == 1 ? GameConfig.Units[f.type].Name : $"Flotte ({GameConfig.Units[Lead(f)].Name.ToLowerInvariant()} + {f.Count - 1})";

        /// <summary>Composition lisible : « 1 destroyer, 3 chasseurs ».</summary>
        public static string Composition(FleetData f)
        {
            var parts = new List<string>();
            foreach (var g in f.Ships.GroupBy(t => t).OrderByDescending(g => GameConfig.Units[g.Key].Hull))
                parts.Add($"{g.Count()} {GameConfig.Units[g.Key].Name.ToLowerInvariant()}{(g.Count() > 1 ? "s" : "")}");
            return string.Join(", ", parts);
        }

        // ---------------- Simulation ----------------

        /// <summary>Avance la partie de dt secondes de jeu. Les événements destinés au joueur sont ajoutés à events.</summary>
        public static void Tick(GameState s, float dt, List<string> events)
        {
            if (dt <= 0) return;
            s.gameTime += dt;
            var player = s.Player;

            // IA : réfléchit toutes les quelques secondes.
            foreach (var e in s.empires)
            {
                if (e.isPlayer) continue;
                e.aiTimer -= dt;
                if (e.aiTimer > 0) continue;
                e.aiTimer = AiThinkInterval;
                AiController.Play(s, e);
            }

            Research.Tick(s, dt, events);

            // Amélioration des radars.
            foreach (var e in s.empires)
            {
                if (!e.radarUpgrading) continue;
                var next = NextRadar(e);
                e.radarProgress += dt;
                if (next == null || e.radarProgress < next.UpgradeSeconds) continue;
                e.radarLevel++;
                e.radarUpgrading = false;
                e.radarProgress = 0;
                if (e.isPlayer) events.Add($"{next.Name} opérationnel : portée {next.Range:0} sur toutes vos planètes.");
            }

            // Production : seul le premier élément de chaque file avance.
            foreach (var st in s.stars)
            {
                if (!st.IsOwned || st.queue.Count == 0) continue;
                var item = st.queue[0];
                item.progress += dt * st.fabrication / 100f * Research.ProductionMultiplier(st.ownerId);
                if (item.progress < item.total) continue;
                st.queue.RemoveAt(0);
                Complete(s, st, item, events, st.ownerId == player.id);
            }

            // Habitants et moral.
            Population.Tick(s, dt, events);

            // Déplacements.
            foreach (var f in s.fleets.ToList())
            {
                if (!f.IsMoving) continue;
                var target = s.Star(f.targetStarId);
                var dest = f.moveToPoint ? new Vector2(f.tx, f.ty) : target != null ? target.Position : f.Position;
                float step = FleetSpeed(f) * dt;
                var toTarget = dest - f.Position;
                f.starId = -1;
                if (toTarget.magnitude > step)
                {
                    f.Position += toTarget.normalized * step;
                    continue;
                }
                if (f.moveToPoint || target == null)
                {
                    // Arrivé dans l'espace : le vaisseau attend de nouveaux ordres.
                    f.Position = dest;
                    f.moveToPoint = false;
                    f.targetStarId = -1;
                    continue;
                }
                f.Position = target.Position;
                f.starId = target.id;
                f.targetStarId = -1;
                OnArrival(s, f, target, events);
            }

            // Économie continue.
            foreach (var e in s.empires) e.money += NetPerMin(s, e) / 60.0 * dt;
        }

        static void Complete(GameState s, StarData st, ProductionItem item, List<string> events, bool mine)
        {
            if (item.isBuilding)
            {
                Vector2Int? at = item.tileX >= 0 ? new Vector2Int(item.tileX, item.tileY) : null;
                Surface.AddBuilding(s, st, item.building, at);
            }
            else if (item.unit == UnitType.Blinde)
            {
                st.armored++;
            }
            else
            {
                // Un vaisseau de guerre rejoint la flotte qui stationne déjà au chantier ; le vaisseau colon reste seul.
                var fleet = item.unit == UnitType.VaisseauColon ? null : s.fleets.FirstOrDefault(f =>
                    f.ownerId == st.ownerId && f.starId == st.id && !f.IsMoving && f.type != UnitType.VaisseauColon);
                if (fleet != null)
                {
                    fleet.ships ??= new List<UnitType>();
                    if (fleet.ships.Count == 0) fleet.ships.Add(fleet.type);
                    fleet.ships.Add(item.unit);
                    fleet.type = Lead(fleet);
                }
                else
                {
                    s.fleets.Add(new FleetData
                    {
                        id = s.nextFleetId++, ownerId = st.ownerId, type = item.unit, ships = new List<UnitType> { item.unit },
                        Position = st.Position, starId = st.id,
                    });
                }
            }
            if (mine) events.Add($"{st.name} : {item.Name} terminé.");
        }

        static void OnArrival(GameState s, FleetData f, StarData star, List<string> events)
        {
            bool mine = f.ownerId == s.playerEmpireId;
            if (f.type != UnitType.VaisseauColon) return;

            if (!star.IsOwned)
            {
                star.ownerId = f.ownerId;
                star.buildings.Clear();
                star.buildingTiles.Clear();
                star.queue.Clear();
                star.armored = 0;
                Population.Settle(star, Population.Colonists);
                Surface.AddBuilding(s, star, BuildingType.CentreColonie);
                s.fleets.Remove(f);
                if (mine) events.Add($"Nouvelle colonie fondée sur {star.name} !");
                else if (s.knownStars.Contains(star.id)) events.Add($"Les {s.Empire(f.ownerId).name} ont colonisé {star.name}.");
            }
            else if (mine && star.ownerId != f.ownerId)
            {
                events.Add($"{star.name} est déjà occupée : votre vaisseau colon attend de nouveaux ordres.");
            }
        }
    }
}
