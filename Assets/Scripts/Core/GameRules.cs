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
        public static IEnumerable<StarData> Colonies(GameState s, int empireId) =>
            s.stars.Where(st => st.ownerId == empireId);

        // ---------------- Économie (par minute) ----------------

        /// <summary>Revenu brut d'une planète : impôts payés par les habitants + bâtiments (race du propriétaire comprise).</summary>
        public static double PlanetIncomePerMin(StarData st) => Population.TaxIncomePerMin(st) + BuildingIncomePerMin(st);

        /// <summary>Commerce : un pourcentage des impôts perçus sur la planète, selon le rendement des bâtiments.</summary>
        public static double BuildingIncomePerMin(StarData st)
        {
            double percent = 0;
            foreach (var b in st.buildings) percent += GameConfig.Buildings[b].IncomePercent;
            if (percent <= 0) return 0;
            // Les impôts comptent déjà le bonus de revenus de la race.
            return Population.TaxIncomePerMin(st) * percent / 100.0 * Population.Stats(st).Efficiency * RaceCatalog.OfOwner(st).BusinessMultiplier;
        }

        public static double GrossPerMin(GameState s, EmpireData e) =>
            Colonies(s, e.id).Sum(PlanetIncomePerMin) * Diplomacy.TradeMultiplier(s, e) * DifficultyIncome(s, e);

        /// <summary>Multiplicateur de revenus de la difficulté : bonus du joueur ou des rivaux.</summary>
        public static double DifficultyIncome(GameState s, EmpireData e)
        {
            var d = DifficultyCatalog.Get(s.difficulty);
            return e.isPlayer ? d.PlayerIncome : d.AiIncome;
        }

        /// <summary>Revenu net par minute : aucun entretien, on ne paie que la construction.</summary>
        public static double NetPerMin(GameState s, EmpireData e) => GrossPerMin(s, e);

        // ---------------- Production ----------------
        // Bâtiments : payés en entier à la pose, construits en un temps fixe (30 s), tous en même temps.
        // Unités : prix payé petit à petit pendant la fabrication ; la vitesse est l'argent que la planète peut y
        // mettre chaque minute. Deux chaînes par planète : vaisseaux (chantiers spatiaux) et blindés (usines).

        public enum Lane { Vaisseaux, Blindes }

        public static Lane LaneOf(UnitType u) => GameConfig.Units[u].IsShip ? Lane.Vaisseaux : Lane.Blindes;
        public static Lane LaneOf(ProductionItem item) => LaneOf(item.unit);

        /// <summary>
        /// € par minute que la planète peut consacrer à cette chaîne : somme de ses chantiers ou de ses
        /// usines, fabrication de la planète et rendement (employés et énergie disponibles).
        /// </summary>
        public static double Capacity(StarData st, Lane lane)
        {
            double perMin = 0;
            foreach (var b in st.buildings) perMin += PerMin(GameConfig.Buildings[b], lane);
            if (perMin <= 0) return 0;
            return perMin * Mathf.Max(1, st.fabrication) / 100.0 * Population.Stats(st).Efficiency;
        }

        /// <summary>Production de ce bâtiment sur cette chaîne, en € par minute (0 si ce n'est pas une de ses usines).</summary>
        public static double PerMin(BuildingDef def, Lane lane) => lane == Lane.Vaisseaux ? def.ShipsPerMin : def.TanksPerMin;

        /// <summary>La planète a un chantier spatial (ou une usine de blindés), quelle que soit sa version.</summary>
        public static bool HasFactory(StarData st, Lane lane) => st.buildings.Exists(b => PerMin(GameConfig.Buildings[b], lane) > 0);

        /// <summary>Durée (secondes de jeu) pour dépenser cette somme sur cette chaîne de la planète.</summary>
        public static float BuildSeconds(StarData st, double euros, Lane lane)
        {
            double cap = Capacity(st, lane);
            return cap <= 0 ? float.PositiveInfinity : (float)(euros / cap * 60.0);
        }

        public static float SecondsLeft(StarData st, ProductionItem item) =>
            item.isBuilding ? item.total - item.progress : BuildSeconds(st, item.total - item.progress, LaneOf(item));

        /// <summary>Centre d'une nouvelle colonie : 5 minutes, gratuit.</summary>
        public static bool IsColonyCentre(ProductionItem item) => item.isBuilding && item.building == BuildingType.CentreColonie;

        /// <summary>Vrai pour une commande qui avance : tous les bâtiments en même temps, la première unité de sa chaîne.</summary>
        public static bool IsActive(StarData st, ProductionItem item) =>
            item.isBuilding || st.queue.FirstOrDefault(q => !q.isBuilding && LaneOf(q) == LaneOf(item)) == item;

        // ---------------- Garnison (blindés au sol) ----------------

        /// <summary>Blindés en garnison, modèle par modèle (les anciens blindés sans modèle sont des blindés légers).</summary>
        public static IEnumerable<UnitType> GroundUnits(StarData st)
        {
            int listed = 0;
            if (st.garrison != null)
                foreach (var t in st.garrison) { if (listed >= st.armored) yield break; listed++; yield return t; }
            for (int i = listed; i < st.armored; i++) yield return UnitType.Blinde;
        }

        public static void AddGround(StarData st, UnitType t)
        {
            st.garrison ??= new List<UnitType>();
            while (st.garrison.Count < st.armored) st.garrison.Add(UnitType.Blinde); // complète les anciens blindés
            st.garrison.Add(t);
            st.armored++;
        }

        public static void ClearGround(StarData st)
        {
            st.armored = 0;
            st.garrison?.Clear();
        }

        /// <summary>Retire un blindé de ce modèle de la garnison (faux s'il n'y en a pas).</summary>
        public static bool RemoveGround(StarData st, UnitType t)
        {
            var all = GroundUnits(st).ToList();
            if (!all.Remove(t)) return false;
            ClearGround(st);
            foreach (var x in all) AddGround(st, x);
            return true;
        }

        /// <summary>Remplace la garnison par ces blindés.</summary>
        public static void SetGround(StarData st, IEnumerable<UnitType> units)
        {
            var list = units.ToList();
            ClearGround(st);
            foreach (var x in list) AddGround(st, x);
        }

        /// <summary>Garnison lisible : « 2 chars lourds, 3 blindés légers ».</summary>
        public static string GroundComposition(StarData st) => GroundComposition(GroundUnits(st));

        public static string GroundComposition(IEnumerable<UnitType> units)
        {
            var parts = new List<string>();
            foreach (var g in units.GroupBy(t => t).OrderByDescending(g => GameConfig.Units[g.Key].Hull))
                parts.Add(Counted(g.Key, g.Count()));
            return parts.Count > 0 ? string.Join(", ", parts) : Loc.T("aucun blindé");
        }

        /// <summary>Formats « 1 chasseur » / « {0} chasseurs » : une clé de traduction par unité et par nombre.</summary>
        static readonly Dictionary<UnitType, (string one, string many)> CountFormats = new()
        {
            [UnitType.Blinde] = ("1 blindé léger", "{0} blindés légers"),
            [UnitType.CharLourd] = ("1 char lourd", "{0} chars lourds"),
            [UnitType.Artillerie] = ("1 artillerie mobile", "{0} artilleries mobiles"),
            [UnitType.VaisseauColon] = ("1 vaisseau colon", "{0} vaisseaux colons"),
            [UnitType.Chasseur] = ("1 chasseur", "{0} chasseurs"),
            [UnitType.SuperChasseur] = ("1 super chasseur", "{0} supers chasseurs"),
            [UnitType.Intercepteur] = ("1 intercepteur", "{0} intercepteurs"),
            [UnitType.Destroyer] = ("1 destroyer", "{0} destroyers"),
            [UnitType.DestroyerLourd] = ("1 destroyer lourd", "{0} destroyers lourds"),
            [UnitType.Corvette] = ("1 corvette", "{0} corvettes"),
            [UnitType.CorvetteLourde] = ("1 corvette lourde", "{0} corvettes lourdes"),
            [UnitType.VaisseauAmiral] = ("1 vaisseau amiral", "{0} vaisseaux amiraux"),
        };

        /// <summary>« 3 chasseurs », « 1 char lourd »… dans la langue du joueur.</summary>
        static string Counted(UnitType t, int n)
        {
            if (CountFormats.TryGetValue(t, out var f)) return n > 1 ? Loc.F(f.many, n) : Loc.T(f.one);
            return n > 1 ? $"{n} {Plural(t)}" : $"1 {GameConfig.Units[t].Name.ToLowerInvariant()}";
        }

        // ---------------- Blindés embarqués ----------------

        /// <summary>Places libres dans les soutes de la flotte.</summary>
        public static int FreeCargo(GameState s, FleetData f) =>
            Math.Max(0, Equipment.Capacity(s.Empire(f.ownerId), f) - f.CargoCount);

        /// <summary>Planète de l'empire où la flotte est en orbite (null sinon) : on y embarque et débarque les blindés.</summary>
        public static StarData HomeOrbit(GameState s, FleetData f)
        {
            if (f.IsMoving) return null;
            var st = s.Star(f.starId);
            return st != null && st.ownerId == f.ownerId ? st : null;
        }

        /// <summary>
        /// Embarque des blindés de la garnison (les plus solides d'abord) jusqu'à remplir les soutes.
        /// Renvoie le nombre embarqué (au plus max).
        /// </summary>
        public static int Embark(GameState s, FleetData f, int max = int.MaxValue)
        {
            var st = HomeOrbit(s, f);
            if (st == null) return 0;
            int free = Math.Min(max, FreeCargo(s, f));
            if (free <= 0) return 0;
            var all = GroundUnits(st).ToList();
            var taken = all.OrderByDescending(t => GameConfig.Units[t].Hull).Take(free).ToList();
            foreach (var t in taken) all.Remove(t);
            SetGround(st, all);
            f.cargo ??= new List<UnitType>();
            f.cargo.AddRange(taken);
            return taken.Count;
        }

        /// <summary>Débarque tous les blindés de la flotte dans la garnison de la planète. Renvoie le nombre débarqué.</summary>
        public static int Disembark(GameState s, FleetData f)
        {
            var st = HomeOrbit(s, f);
            if (st == null || f.CargoCount == 0) return 0;
            int n = f.cargo.Count;
            foreach (var t in f.cargo) AddGround(st, t);
            f.cargo.Clear();
            return n;
        }

        /// <summary>Après des pertes : les blindés qui n'ont plus de place dans les soutes sont perdus avec leur vaisseau.</summary>
        public static void TrimCargo(GameState s, FleetData f)
        {
            if (f.cargo == null) return;
            int cap = Equipment.Capacity(s.Empire(f.ownerId), f);
            if (f.cargo.Count > cap) f.cargo.RemoveRange(cap, f.cargo.Count - cap);
        }

        // ---------------- Conquête ----------------

        /// <summary>Stations de défense de la planète.</summary>
        public static int Stations(StarData st) => st.CountOf(BuildingType.StationDefense);

        /// <summary>La planète a des défenses au sol : il faudra un combat terrestre pour la prendre.</summary>
        public static bool HasDefenses(StarData st) => st.armored > 0 || Stations(st) > 0;

        /// <summary>
        /// Première flotte du joueur en orbite d'une planète ennemie avec des blindés à bord (null sinon) :
        /// elle l'attaque. Sans blindé, une flotte ne peut pas prendre une planète.
        /// </summary>
        public static (FleetData fleet, StarData star)? FindAssault(GameState s)
        {
            foreach (var f in s.fleets)
            {
                if (f.ownerId != s.playerEmpireId || f.IsMoving || f.CargoCount == 0) continue;
                var st = s.Star(f.starId);
                if (st != null && st.IsOwned && Diplomacy.AtWar(s, st.ownerId, f.ownerId)) return (f, st);
            }
            return null;
        }

        /// <summary>Première flotte d'un rival en orbite d'une planète du joueur avec des blindés à bord (null sinon) : elle débarque.</summary>
        public static (FleetData fleet, StarData star)? FindInvasion(GameState s)
        {
            foreach (var f in s.fleets)
            {
                if (f.ownerId == s.playerEmpireId || f.IsMoving || f.CargoCount == 0) continue;
                var st = s.Star(f.starId);
                if (st != null && st.ownerId == s.playerEmpireId && Diplomacy.AtWar(s, f.ownerId, st.ownerId)) return (f, st);
            }
            return null;
        }

        /// <summary>
        /// La planète change de camp : les blindés vainqueurs forment sa garnison, les commandes de l'ancien
        /// propriétaire sont perdues (sauf un centre de colonie en construction), le moral chute.
        /// La capitale d'un empire reste marquée comme telle sur la carte (son type de sol en dépend).
        /// </summary>
        public static void Conquer(GameState s, StarData st, int ownerId, IEnumerable<UnitType> garrison)
        {
            Diplomacy.OnConquest(s, st.ownerId, ownerId);
            st.ownerId = ownerId;
            st.queue.RemoveAll(q => !IsColonyCentre(q));
            SetGround(st, garrison);
            st.morale = Math.Min(st.morale, 30f);
            st.taxLevel = Population.TaxDefault;
        }

        // ---------------- Production ----------------

        public static bool CanBuild(GameState s, StarData star, BuildingType b, out string reason)
        {
            var e = s.Empire(star.ownerId);
            if (e == null) { reason = Loc.T("Planète non colonisée"); return false; }
            var def = GameConfig.Buildings[b];
            if (!def.Buildable) { reason = Loc.T("Ne se construit pas"); return false; }
            if (!Research.IsUnlocked(e, b)) { reason = Loc.F("Recherche : {0}", Research.TechFor(b).Name); return false; }
            if (star.queue.Exists(IsColonyCentre)) { reason = Loc.T("Centre de colonie en construction"); return false; }
            if (def.Unique && star.Has(b)) { reason = Loc.T("Déjà construit"); return false; }
            if (def.Unique && star.IsQueued(b)) { reason = Loc.T("En construction"); return false; }
            if (e.money < def.Cost) { reason = Loc.T("Fonds insuffisants"); return false; } // payé en entier à la pose
            if (Surface.FindSpot(s, star, b) == null) { reason = Loc.T("Plus de place"); return false; }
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
            // Payé tout de suite ; total et progress sont en secondes pour un bâtiment.
            s.Empire(star.ownerId).money -= def.Cost;
            star.queue.Add(new ProductionItem { isBuilding = true, building = b, total = GameConfig.BuildingSeconds, paid = def.Cost,
                                                tileX = spot.Value.x, tileY = spot.Value.y });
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

        /// <summary>Annule une commande : l'argent déjà dépensé est remboursé.</summary>
        public static bool CancelProduction(GameState s, StarData star, ProductionItem item)
        {
            if (IsColonyCentre(item) || !star.queue.Remove(item)) return false; // le centre de colonie ne s'annule pas
            var e = s.Empire(star.ownerId);
            if (e != null) e.money += item.isBuilding ? item.paid : item.progress; // bâtiment : prix payé ; unité : ce qui a été dépensé
            return true;
        }

        public static bool CanRecruit(GameState s, StarData star, UnitType u, out string reason)
        {
            var e = s.Empire(star.ownerId);
            var def = GameConfig.Units[u];
            if (e == null) { reason = Loc.T("Planète non colonisée"); return false; }
            if (!Research.IsUnlocked(e, u)) { reason = Loc.F("Recherche : {0}", Research.TechFor(u).Name); return false; }
            if (!HasFactory(star, LaneOf(u)))
            {
                reason = Loc.F("Nécessite : {0}", GameConfig.Buildings[def.RequiredBuilding].Name);
                return false;
            }
            if (e.money <= 0) { reason = Loc.T("Fonds insuffisants"); return false; } // le prix est payé pendant la fabrication
            reason = null;
            return true;
        }

        public static bool Recruit(GameState s, StarData star, UnitType u)
        {
            if (!CanRecruit(s, star, u, out _)) return false;
            var e = s.Empire(star.ownerId);
            long cost = Equipment.UnitCost(e, u); // prix du modèle avec son équipement, payé pendant la fabrication
            star.queue.Add(new ProductionItem { isBuilding = false, unit = u, total = cost, paid = cost });
            return true;
        }

        // ---------------- Équipement ----------------

        /// <summary>Unités de ce modèle déjà construites par l'empire (flottes et garnisons), une par une.</summary>
        public static int UnitsInService(GameState s, EmpireData e, UnitType t) =>
            s.fleets.Where(f => f.ownerId == e.id).Sum(f => f.Ships.Count(x => x == t))
            + s.stars.Where(st => st.ownerId == e.id).Sum(st => GroundUnits(st).Count(x => x == t));

        /// <summary>
        /// Prix pour monter cet équipement sur les unités déjà construites : prix par emplacement x emplacements x unités.
        /// Retirer un équipement est gratuit, mais rien n'est remboursé.
        /// </summary>
        public static long RefitCost(GameState s, EmpireData e, UnitType t, EquipSlot slot, string id)
        {
            var eq = Equipment.Get(id);
            if (eq == null || Equipment.Design(e, t)?.Get(slot) == id) return 0;
            return eq.Cost * Equipment.Slots(GameConfig.Units[t], slot) * UnitsInService(s, e, t);
        }

        public static bool CanEquip(GameState s, EmpireData e, UnitType t, EquipSlot slot, string id)
        {
            var u = GameConfig.Units[t];
            if (Equipment.Slots(u, slot) <= 0) return false;
            if (id != null && !Equipment.Available(e, u, slot).Any(d => d.Id == id)) return false;
            long cost = RefitCost(s, e, t, slot, id);
            return cost == 0 || e.money >= cost;
        }

        /// <summary>
        /// Monte un équipement (null : aucun) sur un modèle. Les unités déjà construites sont rééquipées et payées tout de suite ;
        /// les commandes en cours passent au nouveau prix, payé pendant la fabrication.
        /// </summary>
        public static bool Equip(GameState s, EmpireData e, UnitType t, EquipSlot slot, string id)
        {
            if (!CanEquip(s, e, t, slot, id)) return false;
            e.money -= RefitCost(s, e, t, slot, id);
            long before = Equipment.UnitCost(e, t);
            Equipment.Design(e, t, create: true).Set(slot, id);
            long change = Equipment.UnitCost(e, t) - before;
            foreach (var st in s.stars)
            {
                if (st.ownerId != e.id) continue;
                foreach (var q in st.queue)
                    if (!q.isBuilding && q.unit == t) { q.total += change; q.paid += change; }
            }
            return true;
        }

        // ---------------- Radar (amélioration commune à tout l'empire) ----------------

        public static RadarDef CurrentRadar(EmpireData e) => GameConfig.Radars[e.radarLevel];
        /// <summary>Portée réelle d'un niveau de radar pour cet empire (selon sa race).</summary>
        public static float RadarRange(EmpireData e, RadarDef radar) => radar.Range * RaceCatalog.Of(e).RadarMultiplier;
        public static RadarDef NextRadar(EmpireData e) =>
            e.radarLevel + 1 < GameConfig.Radars.Length ? GameConfig.Radars[e.radarLevel + 1] : null;

        public static bool CanUpgradeRadar(EmpireData e, out string reason)
        {
            var next = NextRadar(e);
            if (next == null) { reason = Loc.T("Niveau maximal atteint"); return false; }
            if (e.radarUpgrading) { reason = Loc.T("Amélioration en cours"); return false; }
            if (e.money < next.Cost) { reason = Loc.T("Fonds insuffisants"); return false; }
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
            f.targetFleetId = 0;
        }

        /// <summary>Envoie le vaisseau vers un point de l'espace (il y restera en attente).</summary>
        public static void OrderMoveTo(FleetData f, Vector2 point)
        {
            f.targetStarId = -1;
            f.moveToPoint = true;
            f.targetFleetId = 0;
            f.tx = point.x;
            f.ty = point.y;
        }

        /// <summary>
        /// Vrai si la flotte peut en rejoindre une autre : même empire, et la cible n'est pas un vaisseau colon
        /// parti fonder une colonie (en s'y joignant, on ferait échouer la colonisation).
        /// </summary>
        public static bool CanJoin(GameState s, FleetData f, FleetData target) =>
            target != null && target != f && target.ownerId == f.ownerId
            && !(IsLoneColonist(target) && s.Star(target.targetStarId) is { IsOwned: false });

        /// <summary>Envoie la flotte rejoindre une autre de vos flottes, même en mouvement : elle s'y intègre en arrivant.</summary>
        public static bool OrderJoin(GameState s, FleetData f, FleetData target)
        {
            if (!CanJoin(s, f, target)) return false;
            f.targetStarId = -1;
            f.moveToPoint = false;
            f.targetFleetId = target.id;
            return true;
        }

        /// <summary>Flotte que celle-ci est en train de rejoindre (null sinon).</summary>
        public static FleetData JoinTarget(GameState s, FleetData f) =>
            f.targetFleetId > 0 ? s.fleets.Find(o => o.id == f.targetFleetId) : null;

        /// <summary>La flotte s'intègre à une autre, qui garde sa position et ses ordres.</summary>
        static void Merge(GameState s, FleetData f, FleetData into)
        {
            EnsureShips(into);
            into.ships.AddRange(f.Ships);
            if (f.CargoCount > 0)
            {
                into.cargo ??= new List<UnitType>();
                into.cargo.AddRange(f.cargo);
            }
            into.type = Lead(into);
            s.fleets.Remove(f);
            // Ceux qui rejoignaient la flotte absorbée suivent maintenant la flotte fusionnée.
            foreach (var o in s.fleets)
                if (o.targetFleetId == f.id) o.targetFleetId = o == into ? 0 : into.id;
        }

        /// <summary>Anciennes sauvegardes : liste vide = un seul vaisseau, type.</summary>
        static void EnsureShips(FleetData f)
        {
            f.ships ??= new List<UnitType>();
            if (f.ships.Count == 0) f.ships.Add(f.type);
        }

        /// <summary>Position visée par le vaisseau (null s'il n'a pas d'ordre).</summary>
        public static Vector2? Destination(GameState s, FleetData f)
        {
            if (f.moveToPoint) return new Vector2(f.tx, f.ty);
            if (f.targetFleetId > 0) return JoinTarget(s, f)?.Position;
            var st = s.Star(f.targetStarId);
            return st != null ? st.Position : null;
        }

        /// <summary>Temps de trajet en secondes de jeu.</summary>
        public static float TravelSeconds(FleetData f, StarData target) => TravelSeconds(f, target.Position);

        public static float TravelSeconds(FleetData f, Vector2 point) =>
            Vector2.Distance(f.Position, point) / FleetSpeed(f);

        /// <summary>
        /// Classe de vitesse d'une flotte (6 de base, plus le propulseur monté) : celle du plus lent de ses navires principaux.
        /// Les petits vaisseaux (chasseurs…) suivent ; seuls, ils vont à leur propre vitesse.
        /// </summary>
        public static int SpeedClass(FleetData f)
        {
            int main = int.MaxValue, small = int.MaxValue;
            foreach (var t in f.Ships)
            {
                var d = GameConfig.Units[t];
                int sp = Equipment.SpeedClass(f.ownerId, t); // propulseur compris
                if (d.IsFighter) small = Mathf.Min(small, sp);
                else main = Mathf.Min(main, sp);
            }
            return main != int.MaxValue ? main : small != int.MaxValue ? small : 6;
        }

        /// <summary>Unités de carte par seconde, propulseurs compris.</summary>
        public static float FleetSpeed(FleetData f) =>
            SpeedClass(f) * 0.1f * GameConfig.FleetSpeedScale;

        /// <summary>Vaisseau le plus important de la flotte (le plus solide) ; un vaisseau colon ne mène jamais une flotte de guerre.</summary>
        public static UnitType Lead(FleetData f)
        {
            UnitType best = UnitType.VaisseauColon;
            int hull = -1;
            foreach (var t in f.Ships)
                if (t != UnitType.VaisseauColon && GameConfig.Units[t].Hull > hull) { hull = GameConfig.Units[t].Hull; best = t; }
            return best;
        }

        /// <summary>Vrai pour un vaisseau colon qui voyage seul (lui seul fonde une colonie en arrivant).</summary>
        public static bool IsLoneColonist(FleetData f) => f.type == UnitType.VaisseauColon && f.Count == 1;

        /// <summary>Vaisseau colon de cet empire déjà en route vers cette planète (null sinon).</summary>
        public static FleetData ColonistHeadingTo(GameState s, int ownerId, StarData target) =>
            s.fleets.FirstOrDefault(f => f.ownerId == ownerId && IsLoneColonist(f) && f.targetStarId == target.id);

        /// <summary>
        /// Vaisseau colon disponible le plus proche de la cible : seul et sans mission, ou dans une flotte de guerre
        /// (même en vol). Les colons seuls déjà envoyés vers une autre planète ne sont pas réquisitionnés.
        /// </summary>
        public static FleetData FindColonist(GameState s, int ownerId, StarData target) =>
            s.fleets.Where(f => f.ownerId == ownerId && f.Ships.Contains(UnitType.VaisseauColon)
                                && !(IsLoneColonist(f) && f.IsMoving))
                    .OrderBy(f => (f.Position - target.Position).sqrMagnitude)
                    .FirstOrDefault();

        /// <summary>
        /// Envoie un vaisseau colon de la flotte vers la planète : il quitte la flotte (qui garde ses ordres)
        /// et part seul. Renvoie le vaisseau colon envoyé.
        /// </summary>
        public static FleetData SendColonist(GameState s, FleetData from, StarData target, List<string> events = null)
        {
            var colon = from;
            if (!IsLoneColonist(from))
            {
                from.ships.Remove(UnitType.VaisseauColon);
                from.type = Lead(from);
                colon = new FleetData
                {
                    id = s.nextFleetId++, ownerId = from.ownerId, type = UnitType.VaisseauColon,
                    ships = new List<UnitType> { UnitType.VaisseauColon },
                    Position = from.Position, starId = from.starId,
                };
                s.fleets.Add(colon);
            }
            // Déjà en orbite de la planète : on colonise tout de suite (aucun trajet, donc aucune arrivée).
            if (colon.starId == target.id && !colon.IsMoving) OnArrival(s, colon, target, events ?? new List<string>());
            else OrderMove(colon, target);
            return colon;
        }

        /// <summary>
        /// Nom court : le vaisseau s'il est seul, sinon le contenu de la flotte,
        /// « Flotte (2V 3C 1B) » (V = vaisseaux, C = chasseurs, B = blindés).
        /// </summary>
        public static string FleetName(FleetData f)
        {
            if (f.Count == 1) return GameConfig.Units[f.type].Name;
            int v = 0, c = 0, b = 0;
            foreach (var t in f.Ships)
            {
                var d = GameConfig.Units[t];
                if (!d.IsShip) b++;
                else if (d.IsFighter) c++;
                else v++;
            }
            b += f.CargoCount; // blindés embarqués
            var parts = new List<string>();
            if (v > 0) parts.Add(Loc.F("{0}V", v));
            if (c > 0) parts.Add(Loc.F("{0}C", c));
            if (b > 0) parts.Add(Loc.F("{0}B", b));
            return Loc.F("Flotte ({0})", string.Join(" ", parts));
        }

        /// <summary>Composition lisible : « 1 destroyer, 3 chasseurs ».</summary>
        public static string Composition(FleetData f)
        {
            var parts = new List<string>();
            foreach (var g in f.Ships.GroupBy(t => t).OrderByDescending(g => GameConfig.Units[g.Key].Hull))
                parts.Add(Counted(g.Key, g.Count()));
            return string.Join(", ", parts);
        }

        /// <summary>Nom au pluriel : « corvettes lourdes », « vaisseaux amiraux ».</summary>
        static string Plural(UnitType t) => t switch
        {
            UnitType.VaisseauAmiral => "vaisseaux amiraux",
            UnitType.VaisseauColon => "vaisseaux colons",
            _ => GameConfig.Units[t].Name.ToLowerInvariant().Replace(" ", "s ") + "s",
        };

        // ---------------- Simulation ----------------

        /// <summary>Avance la partie de dt secondes de jeu. Les événements destinés au joueur sont ajoutés à events.</summary>
        public static void Tick(GameState s, float dt, List<string> events)
        {
            if (dt <= 0) return;
            s.gameTime += dt;
            var player = s.Player;

            // IA : réfléchit toutes les quelques secondes (jamais dans le tutoriel : le rival y est une cible).
            // Copie d'une partie en ligne : seul l'hôte fait jouer l'IA, ses ordres arrivent avec ses instantanés.
            foreach (var e in s.empires)
            {
                if ((e.isPlayer && !e.autopilot) || s.tutorial || s.replica) continue; // commandant absent : l'IA le remplace
                e.aiTimer -= dt;
                if (e.aiTimer > 0) continue;
                e.aiTimer = DifficultyCatalog.Get(s.difficulty).AiThinkSeconds;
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
                if (e.id == s.playerEmpireId) events.Add(Loc.F("{0} opérationnel : portée {1:0} sur toutes vos planètes.", next.Name, RadarRange(e, next)));
            }

            // Production : sur chaque planète, la première commande de chaque chaîne (bâtiments, vaisseaux,
            // blindés) avance en dépensant l'argent de l'empire au rythme de la capacité. Sans argent, elle attend.
            foreach (var st in s.stars)
            {
                if (!st.IsOwned || st.queue.Count == 0) continue;
                var e = s.Empire(st.ownerId);
                var active = st.queue.Where(q => q.isBuilding).ToList(); // tous les bâtiments en même temps
                var ship = st.queue.FirstOrDefault(q => !q.isBuilding && LaneOf(q) == Lane.Vaisseaux);
                var tank = st.queue.FirstOrDefault(q => !q.isBuilding && LaneOf(q) == Lane.Blindes);
                if (ship != null) active.Add(ship);
                if (tank != null) active.Add(tank);
                foreach (var item in active)
                {
                    if (item.isBuilding) item.progress += dt; // bâtiment déjà payé : temps fixe
                    else
                    {
                        if (e == null || e.money <= 0) continue;
                        double spend = Math.Min(Capacity(st, LaneOf(item)) / 60.0 * dt, item.total - item.progress);
                        if (spend <= 0 && item.progress < item.total) continue; // pas de chantier ou d'usine
                        item.progress += (float)spend;
                        e.money -= spend;
                    }
                    if (item.progress < item.total - 0.01f) continue;
                    st.queue.Remove(item);
                    Complete(s, st, item, events, e != null && e.isPlayer, st.ownerId == player.id);
                }
            }

            // Habitants et moral.
            Population.Tick(s, dt, events);

            Diplomacy.Tick(s, dt, events); // en ligne : relations par paire, tenues par le serveur

            // Déplacements.
            foreach (var f in s.fleets.ToList())
            {
                if (!f.IsMoving) continue;
                var join = JoinTarget(s, f);
                if (f.targetFleetId > 0 && !CanJoin(s, f, join))
                {
                    // La flotte à rejoindre n'existe plus, ou c'est un colon parti fonder une colonie.
                    f.targetFleetId = 0;
                    if (f.ownerId == player.id) events.Add(Loc.F("{0} : plus de flotte à rejoindre, en attente d'ordres.", FleetName(f)));
                    continue;
                }
                var target = s.Star(f.targetStarId);
                var dest = join != null ? join.Position
                         : f.moveToPoint ? new Vector2(f.tx, f.ty) : target != null ? target.Position : f.Position;
                float step = FleetSpeed(f) * dt;
                var toTarget = dest - f.Position;
                f.starId = -1;
                if (toTarget.magnitude > step)
                {
                    f.Position += toTarget.normalized * step;
                    continue;
                }
                if (join != null)
                {
                    string name = FleetName(f);
                    Merge(s, f, join);
                    if (f.ownerId == player.id) events.Add(Loc.F("{0} a rejoint sa cible : {1}.", name, FleetName(join)));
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

            // Guerres entre rivaux : une fois par seconde de jeu (celles du joueur passent par l'interface ; en ligne,
            // toutes sont réglées ici, et seulement par l'hôte).
            if (!s.replica && Math.Floor(s.gameTime) > Math.Floor(s.gameTime - dt)) AiWar.Tick(s, events);

            // Économie continue.
            foreach (var e in s.empires) e.money += NetPerMin(s, e) / 60.0 * dt;
        }

        /// <summary>human : l'empire est joué par un humain (règles du joueur) ; mine : c'est celui de cet appareil (notifications).</summary>
        static void Complete(GameState s, StarData st, ProductionItem item, List<string> events, bool human, bool mine)
        {
            if (item.isBuilding)
            {
                Vector2Int? at = item.tileX >= 0 ? new Vector2Int(item.tileX, item.tileY) : null;
                Surface.AddBuilding(s, st, item.building, at);
                if (item.building == BuildingType.CentreColonie)
                {
                    Population.Settle(st, Population.Colonists);
                    if (mine) events.Add(Loc.F("Centre de colonie terminé sur {0} : les colons s'installent.", st.name));
                }
            }
            else if (!GameConfig.Units[item.unit].IsShip)
            {
                AddGround(st, item.unit); // blindé : rejoint la garnison
            }
            else
            {
                // Le nouveau vaisseau rejoint la flotte (même un simple colon, chez le joueur) qui stationne déjà au-dessus de la planète.
                // Vaisseau colon : il la rejoint aussi chez le joueur (bouton COLONISER pour l'envoyer) ; l'IA garde ses colons seuls.
                // Chasseurs : toute l'escadrille (5) sort du chantier d'un coup.
                bool joins = item.unit != UnitType.VaisseauColon || human;
                int group = GameConfig.Units[item.unit].Group;
                var fleet = !joins ? null : s.fleets
                    .Where(f => f.ownerId == st.ownerId && f.starId == st.id && !f.IsMoving && (human || !IsLoneColonist(f)))
                    .OrderBy(f => IsLoneColonist(f)) // une flotte de guerre d'abord, sinon un colon seul
                    .FirstOrDefault();
                if (fleet == null)
                {
                    fleet = new FleetData { id = s.nextFleetId++, ownerId = st.ownerId, type = item.unit, Position = st.Position, starId = st.id };
                    s.fleets.Add(fleet);
                }
                else EnsureShips(fleet);
                for (int k = 0; k < group; k++) fleet.ships.Add(item.unit);
                fleet.type = Lead(fleet);
            }
            int made = item.isBuilding ? 1 : GameConfig.Units[item.unit].Group;
            if (mine) events.Add(made > 1 ? Loc.F("{0} : escadrille de {1} {2}s terminée.", st.name, made, item.Name.ToLowerInvariant())
                                          : Loc.F("{0} : {1} terminé.", st.name, item.Name));
        }

        static void OnArrival(GameState s, FleetData f, StarData star, List<string> events)
        {
            bool mine = f.ownerId == s.playerEmpireId;
            if (!IsLoneColonist(f)) return; // une flotte de guerre (même avec un colon à bord) ne colonise pas

            if (!star.IsOwned)
            {
                star.ownerId = f.ownerId;
                star.buildings.Clear();
                star.buildingTiles.Clear();
                star.queue.Clear();
                ClearGround(star);
                star.population = 0; // les colons s'installent quand le centre de colonie est terminé
                var spot = Surface.FindSpot(s, star, BuildingType.CentreColonie);
                star.queue.Add(new ProductionItem
                {
                    isBuilding = true, building = BuildingType.CentreColonie, total = GameConfig.ColonyCentreSeconds,
                    tileX = spot?.x ?? -1, tileY = spot?.y ?? -1,
                });
                s.fleets.Remove(f);
                if (mine) events.Add(Loc.F("Nouvelle colonie fondée sur {0} !", star.name));
                else if (s.knownStars.Contains(star.id)) events.Add(Loc.F("Les {0} ont colonisé {1}.", Loc.T(s.Empire(f.ownerId).name), star.name));
            }
            else if (mine && star.ownerId != f.ownerId)
            {
                events.Add(Loc.F("{0} est déjà occupée : votre vaisseau colon attend de nouveaux ordres.", star.name));
            }
        }
    }
}
