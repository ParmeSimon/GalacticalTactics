using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Guerres des empires rivaux : regroupement des flottes, défense, offensives contre les autres rivaux et le joueur.
    /// Les combats entre rivaux, que personne ne regarde, sont réglés d'un coup par un calcul de rapport de force
    /// (une vraie bataille ferait saccader le jeu). Ceux qui visent le joueur passent par les vraies batailles (GameHUD).
    /// </summary>
    public static class AiWar
    {
        /// <summary>Avantage du terrain pour les stations de défense, qui tirent de loin.</summary>
        const double StationBonus = 1.3;
        const float Luck = 0.15f; // part de hasard d'un combat réglé d'un coup

        // ---------------- Forces ----------------

        /// <summary>Prix de base d'une unité (un seul chasseur, pas l'escadrille) ; un vaisseau colon ne compte pas.</summary>
        public static double Value(UnitType t) =>
            t == UnitType.VaisseauColon ? 0 : GameConfig.Units[t].Cost / (double)GameConfig.Units[t].Group;

        public static double Value(FleetData f) => f.Ships.Sum(Value);

        /// <summary>Force de combat : double avec deux fois plus d'unités, équipement compris.</summary>
        public static double Strength(EmpireData e, IEnumerable<UnitType> units)
        {
            double attack = 0, hull = 0;
            foreach (var g in units.GroupBy(t => t))
            {
                int n = g.Count();
                attack += Equipment.Attack(e, g.Key) * n;
                hull += Equipment.Hull(e, g.Key) * n;
            }
            return Math.Sqrt(attack * hull);
        }

        /// <summary>Défense au sol d'une planète : blindés et stations.</summary>
        public static double GroundStrength(GameState s, StarData st)
        {
            var e = s.Empire(st.ownerId);
            var race = RaceCatalog.Of(e);
            double stations = GameRules.Stations(st) * StationBonus * race.StationMultiplier;
            double attack = stations * GroundBattle.StationAttack, hull = stations * GroundBattle.StationHull;
            foreach (var t in GameRules.GroundUnits(st))
            {
                attack += Equipment.Attack(e, t) * race.GarrisonMultiplier;
                hull += Equipment.Hull(e, t) * race.GarrisonMultiplier;
            }
            return Math.Sqrt(attack * hull);
        }

        /// <summary>Flottes du propriétaire en orbite de sa planète, ou en route vers elle.</summary>
        static double OrbitStrength(GameState s, StarData st) =>
            Strength(s.Empire(st.ownerId), s.fleets.Where(f => f.ownerId == st.ownerId
                && (f.targetStarId == st.id || (f.Position - st.Position).magnitude <= Battle.EncounterRadius)).SelectMany(f => f.Ships));

        // ---------------- Ordres ----------------

        public static void Command(GameState s, EmpireData e, AiDoctrine doc, List<StarData> colonies, StarData capital)
        {
            var home = new List<FleetData>(); // une flotte par planète de l'empire
            foreach (var f in s.fleets)
            {
                if (f.ownerId != e.id || f.IsMoving || GameRules.IsLoneColonist(f)) continue;
                var st = s.Star(f.starId);
                if (st == null || st.ownerId != e.id)
                {
                    // Devant une planète ennemie avec des blindés : le débarquement va avoir lieu. Sinon, retour.
                    if (st == null || !st.IsOwned || f.CargoCount == 0 || !Diplomacy.AtWar(s, e.id, st.ownerId)) GameRules.OrderMove(f, capital);
                    continue;
                }
                var host = home.Find(h => h.starId == f.starId);
                if (host != null) GameRules.OrderJoin(s, f, host); // même planète : elles se regroupent
                else home.Add(f);
            }
            if (home.Count == 0) return;

            var threats = Threats(s, e);
            int raids = s.fleets.Count(f => f.ownerId == e.id && !GameRules.IsLoneColonist(f)
                                            && s.Star(f.targetStarId) is { IsOwned: true } st && st.ownerId != e.id);
            foreach (var f in home.OrderByDescending(Value))
            {
                GameRules.Disembark(s, f); // les blindés attendent dans la garnison
                if (Defend(s, e, f, threats)) continue;
                if (raids < doc.Raids && Attack(s, e, doc, f, colonies, capital)) raids++;
                else if (f.starId != capital.id) GameRules.OrderMove(f, capital); // regroupement
            }
        }

        /// <summary>Planètes de l'empire visées ou assiégées par une flotte ennemie que ses radars voient.</summary>
        static List<(StarData star, double strength)> Threats(GameState s, EmpireData e)
        {
            var list = new List<(StarData, double)>();
            foreach (var f in s.fleets)
            {
                if (!Diplomacy.AtWar(s, f.ownerId, e.id)) continue;
                var st = s.Star(f.targetStarId >= 0 ? f.targetStarId : f.starId);
                if (st == null || st.ownerId != e.id) continue;
                if ((f.Position - st.Position).magnitude > GameConfig.Radar(s, st)) continue;
                var owner = s.Empire(f.ownerId);
                if (Equipment.IsStealthy(owner, f)) continue;
                double strength = Strength(owner, f.Ships);
                if (strength > 0) list.Add((st, strength));
            }
            return list;
        }

        /// <summary>Vrai si la flotte part défendre une planète menacée, ou y reste.</summary>
        static bool Defend(GameState s, EmpireData e, FleetData f, List<(StarData star, double strength)> threats)
        {
            if (threats.Count == 0) return false;
            if (threats.Any(t => t.star.id == f.starId)) return true; // elle tient la position
            double mine = Strength(e, f.Ships);
            var star = threats.Where(t => mine >= t.strength).OrderBy(t => (t.star.Position - f.Position).sqrMagnitude).FirstOrDefault().star;
            if (star == null) return false;
            GameRules.OrderMove(f, star);
            return true;
        }

        /// <summary>Compose un groupe d'attaque, choisit sa cible et l'envoie. Faux si aucune attaque ne vaut le coup.</summary>
        static bool Attack(GameState s, EmpireData e, AiDoctrine doc, FleetData f, List<StarData> colonies, StarData capital)
        {
            if (s.gameTime < doc.WarAfter * 60) return false;
            var at = s.Star(f.starId);

            // Le groupe : les transports de blindés d'abord, en laissant la garde à la maison.
            double total = Value(f);
            double size = Math.Min(total * (at == capital ? 1 - doc.HomeGuard : 1), Math.Max(doc.StrikeMax, total / doc.Raids));
            var group = new List<UnitType>();
            double value = 0;
            foreach (var t in f.Ships.Where(t => t != UnitType.VaisseauColon)
                               .OrderByDescending(t => Equipment.Capacity(e, t) > 0).ThenBy(Value))
            {
                if (value + Value(t) > size + 1) continue;
                group.Add(t);
                value += Value(t);
            }
            if (value < doc.StrikeMin) return false;

            // Les blindés disponibles, les plus solides d'abord (ceux que GameRules.Embark choisira).
            int seats = Math.Min(group.Sum(t => Equipment.Capacity(e, t)), at.armored - (at == capital ? doc.Garrison : 1));
            if (seats <= 0) return false;
            var tanks = GameRules.GroundUnits(at).OrderByDescending(t => GameConfig.Units[t].Hull).Take(seats);

            var target = ChooseTarget(s, e, doc, f, colonies, Strength(e, group), Strength(e, tanks));
            if (target == null) return false;
            var strike = Detach(s, f, group);
            GameRules.Embark(s, strike, seats);
            GameRules.OrderMove(strike, target);
            return true;
        }

        static StarData ChooseTarget(GameState s, EmpireData e, AiDoctrine doc, FleetData f, List<StarData> colonies, double space, double ground)
        {
            bool truce = s.gameTime < DifficultyCatalog.Get(s.difficulty).AiPeaceMinutes * MapSizeCatalog.Get(s.mapSize).TruceFactor * 60;
            StarData best = null;
            double bestScore = double.MinValue;
            foreach (var st in s.stars)
            {
                if (!st.IsOwned || !Diplomacy.AtWar(s, e.id, st.ownerId) || (truce && s.Empire(st.ownerId).isPlayer)) continue; // trêve : les humains
                if (st.queue.Exists(GameRules.IsColonyCentre)) continue; // rien à prendre avant la fin du centre de colonie
                if (colonies.Min(c => (c.Position - st.Position).magnitude) > doc.Reach) continue;
                if (s.fleets.Exists(o => o.ownerId == e.id && o.targetStarId == st.id)) continue; // déjà visée
                double guard = GroundStrength(s, st);
                if (ground < guard * doc.Odds) continue;
                double orbit = OrbitStrength(s, st);
                if (space < orbit * doc.Odds) continue;

                double distance = (f.Position - st.Position).magnitude / 10.0;
                double wealth = st.population / 1_000_000 + st.buildings.Count * 0.3;
                double danger = guard / Math.Max(1, ground) + orbit / Math.Max(1, space);
                double score = doc.Target switch
                {
                    AiTarget.Faible => wealth * 0.5 - danger * 12 - distance * 0.5,
                    AiTarget.Riche => wealth * 1.5 - danger * 2 - distance * 0.7,
                    AiTarget.Imprevisible => wealth * 0.3 - danger * 2 - distance * 0.3 + Whim(s, e, st) * 15,
                    _ => wealth * 0.4 - danger * 2 - distance * 2,
                };
                if (score > bestScore) { bestScore = score; best = st; }
            }
            return best;
        }

        /// <summary>Humeur du moment (0 à 1) : change toutes les 5 minutes, sans rien enregistrer.</summary>
        static double Whim(GameState s, EmpireData e, StarData st) =>
            new System.Random(s.seed ^ (e.id * 7919) ^ (st.id * 104729) ^ ((int)(s.gameTime / 300) * 31337)).NextDouble();

        /// <summary>Sépare ces vaisseaux de la flotte (tous : elle part telle quelle).</summary>
        static FleetData Detach(GameState s, FleetData f, List<UnitType> group)
        {
            if (group.Count >= f.Count) return f;
            var left = f.Ships.ToList();
            foreach (var t in group) left.Remove(t);
            f.ships = left;
            f.type = GameRules.Lead(f);
            var strike = new FleetData { id = s.nextFleetId++, ownerId = f.ownerId, ships = group, Position = f.Position, starId = f.starId };
            strike.type = GameRules.Lead(strike);
            s.fleets.Add(strike);
            return strike;
        }

        // ---------------- Combats entre rivaux ----------------

        /// <summary>
        /// Règle les combats entre rivaux ; events reçoit ce que le joueur peut en savoir.
        /// En multijoueur, tous les combats passent par ici, ceux des humains compris (pas de bataille jouée) :
        /// chacun est noté dans s.combats pour prévenir les camps (CombatLog).
        /// </summary>
        public static void Tick(GameState s, List<string> events)
        {
            bool all = s.multiplayer;
            SpaceBattles(s);
            foreach (var f in s.fleets.ToList())
            {
                if ((!all && f.ownerId == s.playerEmpireId) || f.IsMoving || f.CargoCount == 0) continue;
                var st = s.Star(f.starId);
                if (st == null || !st.IsOwned || st.ownerId == f.ownerId || (!all && st.ownerId == s.playerEmpireId)) continue;
                if (!Diplomacy.AtWar(s, f.ownerId, st.ownerId)) continue;
                Assault(s, f, st, events);
            }
        }

        static void SpaceBattles(GameState s)
        {
            var fleets = s.fleets.Where(f => s.multiplayer || f.ownerId != s.playerEmpireId).ToList();
            var dead = new HashSet<FleetData>();
            for (int i = 0; i < fleets.Count; i++)
            for (int j = i + 1; j < fleets.Count; j++)
            {
                FleetData a = fleets[i], b = fleets[j];
                if (a.ownerId == b.ownerId || (a.Position - b.Position).sqrMagnitude > Battle.EncounterRadius * Battle.EncounterRadius) continue;
                if (dead.Contains(a) || dead.Contains(b)) continue;
                if (!Diplomacy.AtWar(s, a.ownerId, b.ownerId)) continue;
                EmpireData ea = s.Empire(a.ownerId), eb = s.Empire(b.ownerId);
                if (Battle.SlipsBy(ea, a) || Battle.SlipsBy(eb, b)) continue;
                double sa = Strength(ea, a.Ships), sb = Strength(eb, b.Ships);
                if (sa <= 0 && sb <= 0) continue;
                var rng = Dice(s, a.id, b.id);
                var (la, lb) = Losses(sa, sb, rng);
                int na = a.Count, nb = b.Count;
                bool aAlive = Keep(s, a, Survivors(ea, a.Ships, la, rng));
                bool bAlive = Keep(s, b, Survivors(eb, b.Ships, lb, rng));
                if (!aAlive) dead.Add(a);
                if (!bAlive) dead.Add(b);
                // L'attaquant : celui qui bougeait (sinon le premier).
                bool aFirst = a.IsMoving || !b.IsMoving;
                var (att, def) = aFirst ? (a, b) : (b, a);
                Record(s, new CombatRecord
                {
                    starId = NearestStar(s, a.Position),
                    attackerId = att.ownerId, defenderId = def.ownerId,
                    attackerLost = aFirst ? na - (aAlive ? a.Count : 0) : nb - (bAlive ? b.Count : 0),
                    defenderLost = aFirst ? nb - (bAlive ? b.Count : 0) : na - (aAlive ? a.Count : 0),
                    attackerWiped = aFirst ? !aAlive : !bAlive,
                    defenderWiped = aFirst ? !bAlive : !aAlive,
                });
            }
        }

        static System.Random Dice(GameState s, int a, int b) => new(s.seed ^ (a * 7919) ^ (b * 104729) ^ (int)s.gameTime);

        /// <summary>
        /// Part des forces perdue par chaque camp (1 : anéanti). Loi de Lanchester : le vainqueur garde
        /// racine(1 - (faible / fort)²) de ses forces ; deux fois plus fort, il n'en perd que 13 %.
        /// </summary>
        static (double a, double b) Losses(double a, double b, System.Random rng)
        {
            a *= 1 + (rng.NextDouble() * 2 - 1) * Luck;
            b *= 1 + (rng.NextDouble() * 2 - 1) * Luck;
            return a >= b ? (1 - Math.Sqrt(1 - b * b / (a * a)), 1) : (1, 1 - Math.Sqrt(1 - a * a / (b * b)));
        }

        static List<UnitType> Survivors(EmpireData e, IEnumerable<UnitType> units, double lost, System.Random rng)
        {
            if (lost >= 1) return new List<UnitType>();
            var left = units.ToList();
            double hull = left.Sum(t => Equipment.Hull(e, t)) * lost;
            foreach (var t in left.OrderBy(_ => rng.Next()).ToList())
            {
                double h = Equipment.Hull(e, t);
                if (left.Count == 1 || hull < h * 0.5) continue; // à peine touché : réparé
                left.Remove(t);
                hull -= h;
            }
            return left;
        }

        /// <summary>La flotte garde ses survivants ; faux si elle est détruite.</summary>
        static bool Keep(GameState s, FleetData f, List<UnitType> ships)
        {
            if (ships.Count == 0) { s.fleets.Remove(f); return false; }
            f.ships = ships;
            f.type = GameRules.Lead(f);
            GameRules.TrimCargo(s, f);
            return true;
        }

        static void Assault(GameState s, FleetData f, StarData st, List<string> events)
        {
            EmpireData attacker = s.Empire(f.ownerId), defender = s.Empire(st.ownerId);
            bool known = !s.multiplayer && s.knownStars.Contains(st.id); // en ligne : CombatLog prévient les camps
            double guard = GroundStrength(s, st);
            var rng = Dice(s, f.id, st.id);
            var (la, lb) = guard > 0 ? Losses(Strength(attacker, f.cargo), guard, rng) : (0, 1);
            var landed = Survivors(attacker, f.cargo, la, rng);
            int sent = f.cargo.Count, guards = GameRules.GroundUnits(st).Count();
            f.cargo.Clear();
            var record = new CombatRecord
            {
                assault = true, starId = st.id, attackerId = attacker.id, defenderId = defender.id,
                attackerLost = sent - landed.Count,
            };

            if (la >= 1)
            {
                // Repoussés : la garnison et les stations ont leurs pertes aussi.
                GameRules.SetGround(st, Survivors(defender, GameRules.GroundUnits(st), lb, rng));
                RazeStations(st, (int)Math.Round(GameRules.Stations(st) * lb));
                record.attackerWiped = true;
                record.defenderLost = guards - GameRules.GroundUnits(st).Count();
                Record(s, record);
                if (known) events?.Add(Loc.F("{0} : les {1} ont repoussé les {2}.", st.name, Loc.T(defender.name), Loc.T(attacker.name)));
                return;
            }
            RazeStations(st, GameRules.Stations(st));
            GameRules.Conquer(s, st, attacker.id, landed);
            record.defenderLost = guards;
            record.defenderWiped = record.conquered = true;
            Record(s, record);
            if (known) events?.Add(Loc.F("Les {0} ont pris {1} aux {2}.", Loc.T(attacker.name), st.name, Loc.T(defender.name)));
            if (!GameRules.Colonies(s, defender.id).Any()) events?.Add(Loc.F("Les {0} ont perdu leur dernière planète.", Loc.T(defender.name)));
        }

        /// <summary>Combats gardés pour les notifications (multijoueur) : assez pour quelques secondes de retard réseau.</summary>
        public const int CombatsKept = 60;

        /// <summary>Note un combat où un humain est impliqué (multijoueur seulement : en solo, l'interface s'en charge).</summary>
        static void Record(GameState s, CombatRecord r)
        {
            if (!s.multiplayer) return;
            if (!(s.Empire(r.attackerId)?.isPlayer ?? false) && !(s.Empire(r.defenderId)?.isPlayer ?? false)) return;
            if (!r.assault) Diplomacy.OnClash(s, r.attackerId, r.defenderId); // les conquêtes passent par OnConquest
            r.id = s.nextCombatId++;
            r.time = s.gameTime;
            s.combats.Add(r);
            if (s.combats.Count > CombatsKept) s.combats.RemoveRange(0, s.combats.Count - CombatsKept);
        }

        static int NearestStar(GameState s, Vector2 p)
        {
            int best = -1;
            float bestD = float.MaxValue;
            foreach (var st in s.stars)
            {
                float d = (st.Position - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = st.id; }
            }
            return best;
        }

        static void RazeStations(StarData st, int count)
        {
            for (int i = st.buildings.Count - 1; i >= 0 && count > 0; i--)
            {
                if (st.buildings[i] != BuildingType.StationDefense) continue;
                st.buildings.RemoveAt(i);
                if (i < st.buildingTiles.Count) st.buildingTiles.RemoveAt(i);
                count--;
            }
        }
    }
}
