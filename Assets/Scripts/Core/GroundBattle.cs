using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>Un blindé ou une station de défense pendant un combat terrestre.</summary>
    public class GroundUnit
    {
        public UnitType type;              // modèle du blindé (sans objet pour une station)
        public bool station;
        public int building = -1;          // station : index dans StarData.buildings
        public int side;                   // 0 : nos blindés débarqués, 1 : la défense de la planète
        public Vector2 pos;                // coordonnées de case de la carte de la planète (réels)
        public Vector2 dir = new(0, 1);    // cap de la caisse (vecteur unité)
        public Vector2 aim = new(0, 1);    // cap de la tourelle (vecteur unité)
        public float hull, maxHull;        // équipement compris
        public float attack;               // dégâts par seconde, avant GroundBattle.DamageScale
        public float range;                // portée de tir (cases)
        public float speed, turn;          // cases par seconde, rotation de la caisse (radians par seconde)
        public float radius;               // encombrement (cases)
        public float landing;              // secondes avant de toucher le sol (débarquement)

        // Ordres du joueur (nos blindés seulement).
        public Vector2? moveOrder;         // aller ici, puis y rester
        public GroundUnit attackOrder;     // poursuivre cette cible et tirer dessus en priorité

        /// <summary>Cible actuelle (la tourelle la suit).</summary>
        public GroundUnit target;
        public bool Moving { get; internal set; }
        /// <summary>Chemin en cours (points de passage, en coordonnées de case) et prochain point visé.</summary>
        public List<Vector2> Path { get; internal set; }
        public int PathIndex { get; internal set; }

        internal Vector2 pathGoal;
        internal float repath, reload, damage, retarget;
        internal readonly List<GroundUnit> queue = new(); // station : ennemis à portée, dans l'ordre d'arrivée

        public bool Alive => hull > 0f;
        public bool Landed => landing <= 0f;
        /// <summary>Au sol et en vie : il agit et peut être pris pour cible.</summary>
        public bool Active => Alive && Landed;
    }

    /// <summary>Bilan d'un combat terrestre, vu du joueur (l'attaquant).</summary>
    public class GroundReport
    {
        public bool won;
        public string planet;
        /// <summary>Par modèle : blindés engagés et perdus (les nôtres, puis ceux de la défense).</summary>
        public List<(UnitType type, int count, int lost)> ours, theirs;
        public int stations, stationsLost;
    }

    /// <summary>
    /// Combat terrestre : une flotte débarque ses blindés sur une planète ennemie défendue par des blindés
    /// et des stations de défense. Toutes les règles, sans affichage ; la même simulation sert aux deux réglages du joueur
    /// (« simuler » la déroule d'un coup, sinon elle avance image par image en acceptant des ordres).
    /// - Nos blindés : le joueur les déplace et choisit leur cible ; sans ordre, ils tiennent leur position et tirent
    ///   sur ce qui passe à portée. En combat simulé, ils foncent tout seuls sur l'ennemi le plus proche.
    /// - Les blindés de la défense cherchent tout seuls nos blindés.
    /// - Une station tire sur le premier ennemi entré à sa portée, jusqu'à ce qu'il meure ou en sorte.
    /// La planète est prise quand il ne reste ni blindé ni station de défense. Les déplacements suivent une grille
    /// d'une demi-case : l'eau, les montagnes, les rochers et les bâtiments bloquent ; les blindés passent entre
    /// les bâtiments, sur les dalles.
    /// </summary>
    public class GroundBattle
    {
        // ---- Réglages ----
        public const float Step = 0.05f;             // pas de la simulation (s)
        /// <summary>Part de l'attaque infligée par seconde : plus petit = combats plus longs.</summary>
        public const float DamageScale = 0.55f;
        public const float LandingSeconds = 2.6f;    // descente d'un blindé
        const float LandingSpread = 2.4f;            // les blindés touchent le sol les uns après les autres
        const float ReloadSeconds = 1.5f;
        const float MaxSeconds = 900f;               // garde-fou d'un combat simulé
        public const float StationHull = 160f, StationAttack = 7f, StationRange = 6.5f;
        const float LandingDistance = 13f;           // distance (cases) entre la zone de débarquement et la colonie
        const int Sub = 2;                           // cellules de la grille de déplacement par case

        public readonly int fleetId, starId, attackerId, defenderId;
        public readonly List<GroundUnit> units = new();
        /// <summary>Tirs du dernier pas (tireur, cible), pour l'affichage.</summary>
        public readonly List<(GroundUnit from, GroundUnit to)> shots = new();
        public float Time { get; private set; }
        /// <summary>Nos blindés se battent tout seuls (combat simulé, ou « simuler la fin »).</summary>
        public bool Auto { get; set; }
        public Vector2 LandingZone { get; private set; }
        public Vector2 ColonyCentre { get; private set; }

        readonly PlanetSurface map;
        readonly int G;              // côté de la grille
        readonly bool[] blocked;
        readonly int[] zone;         // composante connexe de chaque cellule libre (-1 : bloquée)
        int mainZone = -1;           // celle de la colonie : tout le combat s'y déroule
        readonly System.Random rng;
        float pending;

        public GroundBattle(GameState s, FleetData fleet, StarData st)
        {
            fleetId = fleet.id;
            starId = st.id;
            attackerId = fleet.ownerId;
            defenderId = st.ownerId;
            map = Surface.Get(s, st);
            G = map.Size * Sub;
            blocked = new bool[G * G];
            zone = new int[G * G];
            rng = new System.Random(s.seed ^ (fleet.id * 7919) ^ (st.id * 104729) ^ (int)s.gameTime);

            BuildGrid(st);
            ColonyCentre = FindCentre(st);
            var start = NearestFree(ColonyCentre, -1);
            if (start >= 0) mainZone = zone[start];

            DeployStations(s.Empire(st.ownerId), st);
            DeployDefenders(s.Empire(st.ownerId), st);
            DeployAttackers(s.Empire(fleet.ownerId), fleet);
        }

        public int Count(int side) => units.Count(x => x.side == side && x.Alive);
        public int Tanks(int side) => units.Count(x => x.side == side && !x.station && x.Alive);
        public int StationsLeft => units.Count(x => x.station && x.Alive);

        /// <summary>Fini : nous n'avons plus de blindé, ou la défense n'a plus rien.</summary>
        public bool Over => Count(0) == 0 || Count(1) == 0;
        public bool Won => Count(0) > 0 && Count(1) == 0;

        // ---------------- Caractéristiques ----------------

        /// <summary>Portée de base d'un modèle de blindé (cases), avant les modules de portée.</summary>
        public static float BaseRange(UnitType t) => t switch
        {
            UnitType.Artillerie => 7.5f,
            UnitType.CharLourd => 4.5f,
            _ => 4f,
        };

        public static float Speed(UnitType t) => t switch
        {
            UnitType.CharLourd => 0.9f,
            UnitType.Artillerie => 0.8f,
            _ => 1.3f,
        };

        /// <summary>Longueur du blindé (cases) : un peu plus gros que nature (1 case ≈ 16 m) pour rester visible et touchable.</summary>
        public static float LengthOf(UnitType t) => t switch
        {
            UnitType.CharLourd => 0.8f,
            UnitType.Artillerie => 0.85f,
            _ => 0.65f,
        };

        /// <summary>Blindé au combat ; strength : modificateur de race des garnisons (1 pour l'attaquant).</summary>
        GroundUnit Tank(EmpireData e, UnitType t, int side, float strength = 1f) => new()
        {
            type = t, side = side,
            hull = Equipment.Hull(e, t) * strength, maxHull = Equipment.Hull(e, t) * strength, attack = Equipment.Attack(e, t) * strength,
            range = BaseRange(t) + Equipment.Range(e, t) * 0.5f,
            speed = Speed(t), turn = t == UnitType.Blinde ? 2.4f : 1.7f,
            radius = LengthOf(t) * 0.45f,
            reload = (float)rng.NextDouble() * ReloadSeconds,
        };

        // ---------------- Mise en place ----------------

        Vector2 FindCentre(StarData st)
        {
            for (int i = 0; i < st.buildings.Count && i < st.buildingTiles.Count; i++)
                if (st.buildings[i] == BuildingType.CentreColonie)
                    return st.buildingTiles[i] + Vector2.one * (GameConfig.Buildings[BuildingType.CentreColonie].Tiles * 0.5f);
            return map.Center + Vector2.one;
        }

        void BuildGrid(StarData st)
        {
            for (int gy = 0; gy < G; gy++)
            for (int gx = 0; gx < G; gx++)
            {
                int tx = gx / Sub, ty = gy / Sub;
                blocked[gy * G + gx] = map.At(tx, ty) != TileKind.Sol || map.DecorAt(tx, ty) == PlanetSurface.DecorRocher;
            }
            // Les bâtiments (sans leur dalle) et les chantiers bloquent ; la dalle autour reste un passage.
            for (int i = 0; i < st.buildings.Count && i < st.buildingTiles.Count; i++)
                BlockBody(st.buildingTiles[i], GameConfig.Buildings[st.buildings[i]].Size);
            foreach (var q in st.queue)
                if (q.isBuilding && q.tileX >= 0) BlockBody(new Vector2Int(q.tileX, q.tileY), GameConfig.Buildings[q.building].Size);

            // Composantes connexes (8 voisins, sans couper les coins).
            for (int i = 0; i < zone.Length; i++) zone[i] = -1;
            int next = 0;
            var stack = new Stack<int>();
            for (int c = 0; c < zone.Length; c++)
            {
                if (blocked[c] || zone[c] >= 0) continue;
                zone[c] = next;
                stack.Push(c);
                while (stack.Count > 0)
                {
                    int k = stack.Pop();
                    foreach (int n in Neighbours(k))
                    {
                        if (zone[n] >= 0) continue;
                        zone[n] = next;
                        stack.Push(n);
                    }
                }
                next++;
            }
        }

        void BlockBody(Vector2Int at, int size)
        {
            int x0 = at.x * Sub + Sub / 2, y0 = at.y * Sub + Sub / 2, n = size * Sub;
            for (int dy = 0; dy < n; dy++)
            for (int dx = 0; dx < n; dx++)
            {
                int x = x0 + dx, y = y0 + dy;
                if (x >= 0 && y >= 0 && x < G && y < G) blocked[y * G + x] = true;
            }
        }

        void DeployStations(EmpireData e, StarData st)
        {
            float strength = RaceCatalog.Of(e).StationMultiplier;
            var def = GameConfig.Buildings[BuildingType.StationDefense];
            for (int i = 0; i < st.buildings.Count && i < st.buildingTiles.Count; i++)
            {
                if (st.buildings[i] != BuildingType.StationDefense) continue;
                var p = st.buildingTiles[i] + Vector2.one * (def.Tiles * 0.5f);
                units.Add(new GroundUnit
                {
                    station = true, building = i, side = 1, pos = p, dir = (LandingZoneGuess() - p).normalized,
                    hull = StationHull * strength, maxHull = StationHull * strength, attack = StationAttack * strength, range = StationRange,
                    radius = def.Size * 0.5f, turn = 1.8f, reload = (float)rng.NextDouble() * ReloadSeconds,
                });
                units[units.Count - 1].aim = units[units.Count - 1].dir;
            }
        }

        Vector2 guess;
        bool guessed;

        /// <summary>Zone de débarquement : un terrain dégagé, relié à la colonie, à bonne distance d'elle.</summary>
        Vector2 LandingZoneGuess()
        {
            if (guessed) return guess;
            guessed = true;
            guess = ColonyCentre + new Vector2(0, LandingDistance);
            float best = float.MaxValue;
            for (int c = 0; c < blocked.Length; c++)
            {
                if (zone[c] != mainZone || mainZone < 0) continue;
                var p = CellCentre(c);
                // Assez de place autour pour poser plusieurs blindés.
                if (!Clear(c, 3)) continue;
                float d = (p - ColonyCentre).magnitude;
                float score = Math.Abs(d - LandingDistance) + (float)rng.NextDouble() * 1.5f;
                if (score < best) { best = score; guess = p; }
            }
            return guess;
        }

        bool Clear(int c, int r)
        {
            int cx = c % G, cy = c / G;
            for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int x = cx + dx, y = cy + dy;
                if (x < 0 || y < 0 || x >= G || y >= G || blocked[y * G + x]) return false;
            }
            return true;
        }

        void DeployDefenders(EmpireData e, StarData st)
        {
            var tanks = GameRules.GroundUnits(st).ToList();
            var spots = Spots(ColonyCentre, 2.5f, 7.5f, tanks.Count);
            var lz = LandingZoneGuess();
            for (int i = 0; i < tanks.Count; i++)
            {
                var u = Tank(e, tanks[i], 1, RaceCatalog.Of(e).GarrisonMultiplier);
                u.pos = spots[i];
                u.dir = u.aim = (lz - u.pos).sqrMagnitude > 1e-4f ? (lz - u.pos).normalized : new Vector2(0, 1);
                units.Add(u);
            }
        }

        void DeployAttackers(EmpireData e, FleetData fleet)
        {
            LandingZone = LandingZoneGuess();
            var tanks = (fleet.cargo ?? new List<UnitType>()).ToList();
            var spots = Spots(LandingZone, 0f, 3.5f, tanks.Count);
            for (int i = 0; i < tanks.Count; i++)
            {
                var u = Tank(e, tanks[i], 0);
                u.pos = spots[i];
                u.dir = u.aim = (ColonyCentre - u.pos).sqrMagnitude > 1e-4f ? (ColonyCentre - u.pos).normalized : new Vector2(0, -1);
                u.landing = LandingSeconds + (tanks.Count > 1 ? LandingSpread * i / (tanks.Count - 1) : 0f);
                units.Add(u);
            }
        }

        /// <summary>Emplacements libres (zone de la colonie) entre deux distances d'un point, bien espacés ; on élargit s'il en manque.</summary>
        List<Vector2> Spots(Vector2 around, float min, float max, int count)
        {
            var result = new List<Vector2>();
            if (count == 0) return result;
            for (int attempt = 0; attempt < 6 && result.Count < count; attempt++)
            {
                var cand = new List<Vector2>();
                for (int c = 0; c < blocked.Length; c++)
                {
                    if (blocked[c] || zone[c] != mainZone) continue;
                    var p = CellCentre(c);
                    float d = (p - around).magnitude;
                    if (d >= min && d <= max) cand.Add(p);
                }
                // Mélange déterministe, puis les plus proches d'abord (rangs serrés).
                var keyed = cand.Select(p => (p, k: (p - around).magnitude + (float)rng.NextDouble() * 2f)).OrderBy(x => x.k).Select(x => x.p);
                float spacing = attempt < 3 ? 1.1f : 0.7f;
                foreach (var p in keyed)
                {
                    if (result.Count >= count) break;
                    if (result.Any(q => (q - p).sqrMagnitude < spacing * spacing)) continue;
                    if (units.Any(u => u.station && (u.pos - p).magnitude < u.radius + 0.6f)) continue;
                    result.Add(p);
                }
                max += 3f;
            }
            while (result.Count < count) result.Add(around); // ne devrait pas arriver
            return result;
        }

        // ---------------- Déroulement ----------------

        /// <summary>Avance le combat de dt secondes, par pas fixes (même résultat quelle que soit la fluidité).</summary>
        public void Advance(float dt)
        {
            shots.Clear();
            pending += dt;
            while (pending >= Step && !Over) { pending -= Step; Tick(); }
        }

        /// <summary>Termine le combat d'un coup : les ordres du joueur sont oubliés, ses blindés se battent tout seuls.</summary>
        public void Finish()
        {
            Auto = true;
            foreach (var x in units) { x.moveOrder = null; x.attackOrder = null; x.Path = null; }
            float end = Time + MaxSeconds;
            while (!Over && Time < end) { shots.Clear(); Tick(); }
            shots.Clear();
            if (Over) return;
            // Plus personne ne se trouve : l'attaque échoue, nos blindés sont perdus.
            foreach (var x in units) if (x.side == 0) x.hull = 0;
        }

        void Tick()
        {
            Time += Step;
            foreach (var x in units)
            {
                if (!x.Alive) continue;
                if (!x.Landed) { x.landing -= Step; continue; }
                if (x.attackOrder != null && !x.attackOrder.Alive) x.attackOrder = null;
                if (x.station) StationTarget(x);
                else if (x.side == 0 && !Auto) Obey(x);
                else Hunt(x);
                Aim(x);
                Shoot(x);
            }
            KeepApart();
            // Dégâts appliqués tous ensemble : aucun camp ne profite d'être traité en premier.
            foreach (var x in units)
            {
                if (x.damage <= 0) continue;
                x.hull -= x.damage;
                x.damage = 0;
                if (!x.Alive) { x.Moving = false; x.Path = null; }
            }
        }

        static float Gap(GroundUnit a, GroundUnit b) => Mathf.Max(0f, (b.pos - a.pos).magnitude - b.radius);
        static bool InRange(GroundUnit a, GroundUnit b) => Gap(a, b) <= a.range;

        GroundUnit Nearest(GroundUnit x, bool inRangeOnly)
        {
            GroundUnit best = null;
            float bestD = float.MaxValue;
            foreach (var o in units)
            {
                if (o.side == x.side || !o.Active) continue;
                float d = Gap(x, o);
                if (inRangeOnly && d > x.range) continue;
                if (o.station && x.side == 0 && Auto) d += 2f; // tout seuls, nos blindés règlent d'abord les blindés proches
                if (d < bestD) { bestD = d; best = o; }
            }
            return best;
        }

        /// <summary>Station : vise le premier ennemi entré à sa portée, tant qu'il y reste.</summary>
        void StationTarget(GroundUnit x)
        {
            x.queue.RemoveAll(o => !o.Active || !InRange(x, o));
            List<GroundUnit> fresh = null;
            foreach (var o in units)
            {
                if (o.side == x.side || !o.Active || x.queue.Contains(o) || !InRange(x, o)) continue;
                (fresh ??= new List<GroundUnit>()).Add(o);
            }
            if (fresh != null)
            {
                fresh.Sort((a, b) => Gap(x, a).CompareTo(Gap(x, b))); // entrés au même instant : le plus proche d'abord
                x.queue.AddRange(fresh);
            }
            x.target = x.queue.Count > 0 ? x.queue[0] : null;
        }

        /// <summary>Blindé qui se bat tout seul : poursuit l'ennemi le plus proche jusqu'à bonne portée.</summary>
        void Hunt(GroundUnit x)
        {
            x.retarget -= Step;
            if (x.target == null || !x.target.Active || (x.retarget <= 0f && !InRange(x, x.target)))
            {
                x.retarget = 1f + (float)rng.NextDouble() * 0.5f;
                x.target = Nearest(x, false);
            }
            if (x.target == null) { Stop(x); return; }
            if (CloseEnough(x, x.target)) Stop(x);
            else Go(x, x.target.pos);
        }

        /// <summary>Notre blindé : ses ordres ; sans ordre, il tient sa position et tire sur ce qui passe à portée.</summary>
        void Obey(GroundUnit x)
        {
            if (x.attackOrder != null)
            {
                x.target = x.attackOrder;
                if (CloseEnough(x, x.target)) Stop(x);
                else Go(x, x.target.pos);
                return;
            }
            if (x.moveOrder is { } goal)
            {
                Go(x, goal);
                if (!x.Moving && (x.Path == null || x.PathIndex >= x.Path.Count)) x.moveOrder = null; // arrivé (ou bloqué)
            }
            else Stop(x);
            if (x.target == null || !x.target.Active || !InRange(x, x.target)) x.target = Nearest(x, true);
        }

        /// <summary>Assez près pour tirer : il s'arrête un peu en deçà de sa portée, et ne repart que si la cible s'éloigne nettement.</summary>
        static bool CloseEnough(GroundUnit x, GroundUnit t) => Gap(x, t) <= x.range * (x.Moving ? 0.8f : 0.95f);

        void Stop(GroundUnit x)
        {
            x.Moving = false;
            x.Path = null;
        }

        void Go(GroundUnit x, Vector2 goal)
        {
            x.repath -= Step;
            bool done = x.Path != null && x.PathIndex >= x.Path.Count;
            if (x.Path == null || (x.repath <= 0f && ((goal - x.pathGoal).sqrMagnitude > 1f || (done && (goal - x.pos).sqrMagnitude > 0.25f))))
            {
                x.Path = FindPath(x.pos, goal);
                x.PathIndex = 1; // le premier point est la position de départ
                x.pathGoal = goal;
                x.repath = 1.2f + (float)rng.NextDouble() * 0.5f;
            }
            if (x.Path == null || x.PathIndex >= x.Path.Count) { x.Moving = false; return; }

            var to = x.Path[x.PathIndex] - x.pos;
            float d = to.magnitude;
            if (d < 0.08f)
            {
                x.pos = x.Path[x.PathIndex];
                x.PathIndex++;
                x.Moving = x.PathIndex < x.Path.Count;
                return;
            }
            var want = to / d;
            x.dir = TurnTo(x.dir, want, x.turn * Step);
            // Il pivote sur place, puis avance d'autant plus vite qu'il est bien orienté.
            float facing = Mathf.Clamp01((x.dir.x * want.x + x.dir.y * want.y - 0.4f) / 0.6f);
            var next = x.pos + want * Mathf.Min(d, x.speed * facing * Step);
            if (!IsBlocked(next)) x.pos = next;
            x.Moving = true;
        }

        /// <summary>La tourelle pivote vers la cible (ou reprend l'axe de la caisse).</summary>
        void Aim(GroundUnit x)
        {
            var want = x.target != null && x.target.Active && (x.target.pos - x.pos).sqrMagnitude > 1e-4f
                ? (x.target.pos - x.pos).normalized
                : x.station ? x.aim : x.dir;
            x.aim = TurnTo(x.aim, want, (x.station ? 1.8f : 2.6f) * Step);
        }

        void Shoot(GroundUnit x)
        {
            if (x.attack <= 0) return;
            if (x.reload > 0f) x.reload -= Step;
            var t = x.target;
            if (t == null || !t.Active || !InRange(x, t)) return;
            var to = (t.pos - x.pos).normalized;
            if (x.aim.x * to.x + x.aim.y * to.y < 0.97f) return; // la tourelle n'est pas encore pointée
            if (x.reload > 0f) return;
            x.reload += ReloadSeconds;
            t.damage += x.attack * DamageScale * ReloadSeconds * (0.85f + 0.3f * (float)rng.NextDouble());
            shots.Add((x, t));
        }

        /// <summary>Les blindés ne se montent pas dessus (les stations ne bougent pas).</summary>
        void KeepApart()
        {
            for (int i = 0; i < units.Count; i++)
            {
                var a = units[i];
                if (!a.Active) continue;
                for (int j = i + 1; j < units.Count; j++)
                {
                    var b = units[j];
                    if (!b.Active || (a.station && b.station)) continue;
                    float min = a.radius + b.radius;
                    var gap = b.pos - a.pos;
                    float d = gap.magnitude;
                    if (d >= min) continue;
                    var n = d > 1e-3f ? gap / d : new Vector2(1, 0);
                    float push = (min - d) * 0.25f;
                    if (a.station) Nudge(b, n * (push * 2f));
                    else if (b.station) Nudge(a, -n * (push * 2f));
                    else { Nudge(a, -n * push); Nudge(b, n * push); }
                }
            }
        }

        void Nudge(GroundUnit u, Vector2 by)
        {
            var p = u.pos + by;
            if (!IsBlocked(p)) u.pos = p;
        }

        // ---------------- Ordres du joueur ----------------

        public static bool CanOrder(GroundUnit x) => x.side == 0 && !x.station && x.Alive;

        public void OrderMove(GroundUnit x, Vector2 to)
        {
            if (!CanOrder(x)) return;
            x.moveOrder = Reachable(to);
            x.attackOrder = null;
            x.Path = null;
        }

        public void OrderAttack(GroundUnit x, GroundUnit enemy)
        {
            if (!CanOrder(x) || enemy == null || enemy.side == x.side || !enemy.Alive) return;
            x.attackOrder = enemy;
            x.moveOrder = null;
            x.Path = null;
        }

        /// <summary>Point accessible le plus proche (zone de la colonie).</summary>
        public Vector2 Reachable(Vector2 p)
        {
            int c = NearestFree(p, mainZone);
            if (c < 0) return p;
            int own = CellOf(p);
            return own == c ? p : CellCentre(c);
        }

        // ---------------- Grille et chemins ----------------

        public bool IsBlocked(Vector2 p)
        {
            int c = CellOf(p);
            return c < 0 || blocked[c];
        }

        int CellOf(Vector2 p)
        {
            int x = Mathf.FloorToInt(p.x * Sub), y = Mathf.FloorToInt(p.y * Sub);
            return x < 0 || y < 0 || x >= G || y >= G ? -1 : y * G + x;
        }

        Vector2 CellCentre(int c) => new((c % G + 0.5f) / Sub, (c / G + 0.5f) / Sub);

        /// <summary>Cellule libre la plus proche d'un point (dans cette zone, ou n'importe laquelle si wantZone &lt; 0) ; -1 si aucune.</summary>
        int NearestFree(Vector2 p, int wantZone)
        {
            int cx = Mathf.Clamp(Mathf.FloorToInt(p.x * Sub), 0, G - 1), cy = Mathf.Clamp(Mathf.FloorToInt(p.y * Sub), 0, G - 1);
            for (int r = 0; r < G; r++)
            {
                int best = -1;
                float bestD = float.MaxValue;
                for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue; // l'anneau seulement
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || y < 0 || x >= G || y >= G) continue;
                    int c = y * G + x;
                    if (blocked[c] || (wantZone >= 0 && zone[c] != wantZone)) continue;
                    float d = (CellCentre(c) - p).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = c; }
                }
                if (best >= 0) return best;
            }
            return -1;
        }

        IEnumerable<int> Neighbours(int c)
        {
            int x = c % G, y = c / G;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= G || ny >= G || blocked[ny * G + nx]) continue;
                // En diagonale : seulement si les deux cases voisines sont libres (on ne coupe pas les coins).
                if (dx != 0 && dy != 0 && (blocked[y * G + nx] || blocked[ny * G + x])) continue;
                yield return ny * G + nx;
            }
        }

        // A* : tableaux réutilisés d'une recherche à l'autre (marqués par un numéro de recherche).
        float[] cost;
        int[] from, seen, closed;
        int search;
        readonly List<(float f, int c)> heap = new();

        /// <summary>Chemin (points de passage) de a vers b, lissé en lignes droites ; null si b est inaccessible.</summary>
        List<Vector2> FindPath(Vector2 a, Vector2 b)
        {
            int start = IsBlocked(a) ? NearestFree(a, mainZone) : CellOf(a);
            int goal = NearestFree(b, start >= 0 ? zone[start] : mainZone);
            if (start < 0 || goal < 0) return null;
            var end = CellOf(b) == goal ? b : CellCentre(goal);
            if (start == goal || LineFree(a, end)) return new List<Vector2> { a, end };

            if (cost == null)
            {
                cost = new float[G * G];
                from = new int[G * G];
                seen = new int[G * G];
                closed = new int[G * G];
            }
            search++;
            heap.Clear();
            cost[start] = 0;
            from[start] = -1;
            seen[start] = search;
            Push(Heuristic(start, goal), start);
            bool found = false;
            while (heap.Count > 0)
            {
                int c = Pop();
                if (closed[c] == search) continue;
                closed[c] = search;
                if (c == goal) { found = true; break; }
                foreach (int n in Neighbours(c))
                {
                    if (closed[n] == search) continue;
                    float step = (n % G != c % G && n / G != c / G) ? 1.4142f : 1f;
                    float g = cost[c] + step;
                    if (seen[n] == search && g >= cost[n]) continue;
                    seen[n] = search;
                    cost[n] = g;
                    from[n] = c;
                    Push(g + Heuristic(n, goal), n);
                }
            }
            if (!found) return null;

            var cells = new List<Vector2>();
            for (int c = goal; c >= 0; c = from[c]) cells.Add(CellCentre(c));
            cells.Reverse();
            cells[0] = a;
            cells[cells.Count - 1] = end;

            // Lissage : on saute les points intermédiaires tant que la ligne droite reste libre.
            var path = new List<Vector2> { cells[0] };
            int i = 0;
            while (i < cells.Count - 1)
            {
                int j = cells.Count - 1;
                while (j > i + 1 && !LineFree(cells[i], cells[j])) j--;
                path.Add(cells[j]);
                i = j;
            }
            return path;
        }

        float Heuristic(int a, int b)
        {
            int dx = Math.Abs(a % G - b % G), dy = Math.Abs(a / G - b / G);
            return Math.Max(dx, dy) + 0.4142f * Math.Min(dx, dy);
        }

        void Push(float f, int c)
        {
            heap.Add((f, c));
            int i = heap.Count - 1;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (heap[p].f <= heap[i].f) break;
                (heap[p], heap[i]) = (heap[i], heap[p]);
                i = p;
            }
        }

        int Pop()
        {
            int top = heap[0].c;
            int last = heap.Count - 1;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1, r = l + 1, m = i;
                if (l < heap.Count && heap[l].f < heap[m].f) m = l;
                if (r < heap.Count && heap[r].f < heap[m].f) m = r;
                if (m == i) break;
                (heap[m], heap[i]) = (heap[i], heap[m]);
                i = m;
            }
            return top;
        }

        /// <summary>La ligne droite entre deux points ne traverse aucun obstacle (ni ne frôle un coin).</summary>
        bool LineFree(Vector2 a, Vector2 b)
        {
            var d = b - a;
            float len = d.magnitude;
            int n = (int)Math.Ceiling(len * Sub * 3f) + 1;
            var side = len > 1e-4f ? new Vector2(-d.y, d.x) / len * 0.22f : Vector2.zero; // largeur d'un blindé
            for (int k = 0; k <= n; k++)
            {
                var p = a + d * (k / (float)n);
                if (IsBlocked(p) || IsBlocked(p + side) || IsBlocked(p - side)) return false;
            }
            return true;
        }

        // ---------------- Géométrie ----------------

        static Vector2 Rotate(Vector2 v, float angle)
        {
            float c = Mathf.Cos(angle), n = Mathf.Sin(angle);
            return new Vector2(v.x * c - v.y * n, v.x * n + v.y * c);
        }

        static Vector2 TurnTo(Vector2 from, Vector2 to, float max)
        {
            float angle = (float)Math.Atan2(from.x * to.y - from.y * to.x, from.x * to.x + from.y * to.y);
            return Rotate(from, Mathf.Clamp(angle, -max, max)).normalized;
        }

        // ---------------- Résultat ----------------

        /// <summary>
        /// Applique le résultat : stations détruites rasées, garnison de la défense réduite à ses survivants.
        /// Victoire : la planète passe au joueur, nos blindés survivants y restent en garnison. La flotte a débarqué
        /// tous ses blindés : ses soutes sont vides.
        /// </summary>
        public GroundReport Apply(GameState s)
        {
            var st = s.Star(starId);
            var report = new GroundReport
            {
                won = Won, planet = st?.name,
                ours = Summary(0), theirs = Summary(1),
                stations = units.Count(x => x.station), stationsLost = units.Count(x => x.station && !x.Alive),
            };
            var fleet = s.fleets.Find(f => f.id == fleetId);
            fleet?.cargo?.Clear();
            if (st == null) return report;

            foreach (int i in units.Where(x => x.station && !x.Alive).Select(x => x.building).OrderByDescending(i => i))
            {
                if (i < 0 || i >= st.buildings.Count) continue;
                st.buildings.RemoveAt(i);
                if (i < st.buildingTiles.Count) st.buildingTiles.RemoveAt(i);
            }
            var survivors = units.Where(x => !x.station && x.Alive).ToList();
            if (report.won) GameRules.Conquer(s, st, attackerId, survivors.Where(x => x.side == 0).Select(x => x.type));
            else GameRules.SetGround(st, survivors.Where(x => x.side == 1).Select(x => x.type));
            return report;
        }

        List<(UnitType, int, int)> Summary(int side) =>
            units.Where(x => x.side == side && !x.station).GroupBy(x => x.type)
                 .OrderByDescending(g => GameConfig.Units[g.Key].Hull)
                 .Select(g => (g.Key, g.Count(), g.Count(x => !x.Alive))).ToList();
    }
}
