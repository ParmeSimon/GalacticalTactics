using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Un vaisseau pendant une bataille spatiale, ou un groupe de 2 à 4 vaisseaux du même modèle dans les grosses flottes :
    /// il se déplace et se commande comme un seul, avec une barre de vie et le nombre de vaisseaux restants. Les dégâts
    /// les détruisent l'un après l'autre, et le groupe tire avec ceux qui restent.
    /// </summary>
    public class BattleShip
    {
        public UnitType type;
        public int side;                 // 0 : notre flotte (en bas), 1 : l'ennemi (en haut)
        public bool fighter;             // se pilote tout seul, ne reçoit pas d'ordres
        public Vector2 pos, dir;         // position et cap (vecteur unité)
        public int count = 1;            // vaisseaux du groupe au départ
        public float unitHull;           // coque d'un seul vaisseau, équipement compris
        public float hull, maxHull;      // coque de tout le groupe
        public float attack;             // dégâts par seconde d'un seul vaisseau, avant Battle.DamageScale
        public float range, speed, turn; // portée de tir, vitesse, rotation (radians par seconde)
        public float length;             // taille à l'écran et encombrement
        public int guns;                 // tirs par salve et par vaisseau, répartis entre les cibles à portée

        // Ordres du joueur (gros vaisseaux uniquement).
        public Vector2? moveOrder;       // aller ici, puis y rester
        public BattleShip attackOrder;   // approcher et tirer en priorité sur cette cible

        internal BattleShip target;
        internal float reload, retarget, breakOff, damage;
        internal Vector2 breakDir;

        public bool Alive => hull > 0f;
        /// <summary>Vaisseaux encore en vie dans le groupe.</summary>
        public int Left => hull <= 0f ? 0 : Math.Min(count, (int)Math.Ceiling(hull / unitHull - 1e-3f));
        /// <summary>Vie du vaisseau n° i du groupe, de 0 à 1 (le dernier est touché en premier).</summary>
        public float Health(int i) => Mathf.Clamp01(hull / unitHull - i);
    }

    /// <summary>Bilan d'une bataille, vu du joueur.</summary>
    public class BattleReport
    {
        public bool won, draw;
        /// <summary>Par type : vaisseaux engagés et perdus (nous, puis l'ennemi).</summary>
        public List<(UnitType type, int count, int lost)> ours, theirs;
    }

    /// <summary>
    /// Bataille spatiale entre deux flottes : toutes les règles, sans affichage. La même simulation sert aux deux réglages
    /// du joueur : « simuler » la déroule d'un coup, sinon elle avance image par image en acceptant des ordres.
    /// Les chasseurs attaquent tout seuls ; les gros vaisseaux s'approchent et tirent tout seuls tant qu'ils n'ont pas d'ordre.
    /// Finie quand un camp n'a plus de vaisseau. Les vaisseaux survivants sont réparés.
    /// </summary>
    public class Battle
    {
        // ---- Réglages ----
        /// <summary>Distance sur la carte à laquelle deux flottes ennemies se rencontrent.</summary>
        public const float EncounterRadius = 1.2f;
        /// <summary>Part de l'attaque infligée par seconde : plus petit = batailles plus longues.</summary>
        public const float DamageScale = 0.11f;
        public const float HalfWidth = 40f, HalfHeight = 22f; // champ de bataille
        public const float Step = 0.05f;       // pas de la simulation (s)
        const float MaxSeconds = 1200f;        // garde-fou d'une bataille simulée
        const float ReloadSeconds = 1.2f;
        const double DefenseShare = 1 / 3.0;   // part des tirs d'un gros vaisseau sans escorte contre les chasseurs
        /// <summary>Au-delà de ce nombre par camp, les vaisseaux se regroupent : la bataille reste fluide et lisible sur un téléphone.</summary>
        public const int MaxFighterGroups = 160, MaxShipGroups = 24;
        /// <summary>Vaisseaux par groupe, au plus.</summary>
        public const int MaxStack = 4;

        public readonly int playerFleetId, enemyFleetId;
        public readonly List<BattleShip> ships = new();
        /// <summary>Tirs du dernier pas (tireur, cible), pour l'affichage.</summary>
        public readonly List<(BattleShip from, BattleShip to)> shots = new();
        public float Time { get; private set; }

        readonly System.Random rng;
        readonly List<(float d, BattleShip ship)> inRange = new();
        float pending; // temps reçu mais pas encore simulé

        public Battle(GameState s, FleetData player, FleetData enemy)
        {
            playerFleetId = player.id;
            enemyFleetId = enemy.id;
            rng = new System.Random(s.seed ^ (player.id * 7919) ^ (enemy.id * 104729) ^ (int)s.gameTime);
            Deploy(s.Empire(player.ownerId), player, 0);
            Deploy(s.Empire(enemy.ownerId), enemy, 1);
        }

        /// <summary>Vaisseaux encore en vie de ce camp (ceux des groupes comptés un par un).</summary>
        public int Count(int side) => ships.Where(x => x.side == side).Sum(x => x.Left);

        /// <summary>Finie : un camp n'a plus de vaisseau, ou plus personne n'a d'arme.</summary>
        public bool Over
        {
            get
            {
                bool a = false, b = false, armed = false;
                foreach (var x in ships)
                {
                    if (!x.Alive) continue;
                    if (x.side == 0) a = true; else b = true;
                    if (x.attack > 0) armed = true;
                }
                return !a || !b || !armed;
            }
        }

        // ---------------- Mise en place ----------------

        /// <summary>
        /// Longueur en unités de bataille : échelle réelle des modèles (47 m par unité), avec un minimum pour que
        /// les corvettes et les chasseurs restent visibles et touchables sur un téléphone.
        /// </summary>
        public static float LengthOf(UnitType t) => t switch
        {
            UnitType.Chasseur => 0.65f,
            UnitType.SuperChasseur => 0.8f,
            UnitType.Intercepteur => 0.72f,
            UnitType.Corvette => 1.65f,
            UnitType.CorvetteLourde => 2.1f,
            UnitType.Destroyer => 3.2f,
            UnitType.DestroyerLourd => 4.7f,
            UnitType.VaisseauAmiral => 7.2f,
            _ => 2.55f, // colon
        };

        /// <summary>
        /// Partage une flotte en groupes d'un même modèle : le plus petit groupe possible (1 à MaxStack vaisseaux) qui tient
        /// dans le nombre de groupes permis. Une petite flotte n'est pas regroupée ; une très grande a des groupes en plus.
        /// </summary>
        public static List<(UnitType type, int count)> Stacks(IEnumerable<UnitType> ships)
        {
            var result = new List<(UnitType, int)>();
            foreach (var kind in ships.GroupBy(t => GameConfig.Units[t].IsFighter))
            {
                var types = kind.GroupBy(t => t).Select(g => (type: g.Key, n: g.Count())).ToList();
                int size = 1, max = kind.Key ? MaxFighterGroups : MaxShipGroups;
                while (size < MaxStack && types.Sum(t => (t.n + size - 1) / size) > max) size++;
                foreach (var (type, n) in types)
                {
                    int groups = (n + size - 1) / size;
                    for (int i = 0; i < groups; i++) result.Add((type, n / groups + (i < n % groups ? 1 : 0))); // groupes égaux, à un près
                }
            }
            return result;
        }

        void Deploy(EmpireData e, FleetData f, int side)
        {
            float forward = side == 0 ? 1f : -1f; // chaque camp regarde l'autre
            var mine = new List<BattleShip>();
            foreach (var (t, n) in Stacks(f.Ships))
            {
                var u = GameConfig.Units[t];
                float hull = Equipment.Hull(e, t);
                int cls = Equipment.SpeedClass(e, t);
                mine.Add(new BattleShip
                {
                    type = t, side = side, fighter = u.IsFighter, dir = new Vector2(0, forward), length = LengthOf(t),
                    count = n, unitHull = hull, hull = hull * n, maxHull = hull * n, attack = Equipment.Attack(e, t),
                    range = u.IsFighter ? 7f : 15f + u.MissileSlots,
                    speed = cls * (u.IsFighter ? 1.1f : 0.35f),
                    turn = u.IsFighter ? 3.4f : 0.7f,
                    guns = u.IsFighter ? 1 : Mathf.Max(1, u.MissileSlots),
                    reload = (float)rng.NextDouble() * ReloadSeconds,
                });
            }

            // Gros vaisseaux en ligne, les plus gros au centre ; une deuxième ligne derrière s'il n'y a plus la place.
            float y = HalfHeight - 4f;
            float left = 0, right = 0;
            bool onRight = true;
            foreach (var x in mine.Where(x => !x.fighter).OrderByDescending(x => x.length))
            {
                float w = x.length * 0.5f + 1.4f;
                if (Mathf.Min(left, right) + w > HalfWidth) { left = right = 0; y += 3f; }
                float px;
                if (left == 0 && right == 0) { px = 0; left = right = w * 0.5f; }
                else if (onRight) { px = right + w * 0.5f; right += w; }
                else { px = -(left + w * 0.5f); left += w; }
                onRight = right <= left;
                // Les très longs (amiral) avancent un peu pour ne pas dépasser du champ de bataille.
                x.pos = new Vector2(px, -forward * Mathf.Min(y, HalfHeight + 1f - x.length * 0.5f));
            }

            // Chasseurs devant, en larges rangs.
            const int Row = 40;
            int i = 0;
            var fighters = mine.Where(x => x.fighter).ToList();
            foreach (var x in fighters)
            {
                int row = i / Row, inRow = Mathf.Min(Row, fighters.Count - row * Row);
                float px = (i % Row - (inRow - 1) * 0.5f) * 1.5f;
                x.pos = new Vector2(px, -forward * Mathf.Min(HalfHeight, 10f + row * 1.1f));
                i++;
            }
            ships.AddRange(mine);
        }

        // ---------------- Déroulement ----------------

        /// <summary>Avance la bataille de dt secondes, par pas fixes (même résultat quelle que soit la fluidité).</summary>
        public void Advance(float dt)
        {
            shots.Clear();
            pending += dt;
            while (pending >= Step && !Over) { pending -= Step; Tick(); }
        }

        /// <summary>Termine la bataille d'un coup : les ordres du joueur sont oubliés, tout le monde se bat tout seul.</summary>
        public void Finish()
        {
            foreach (var x in ships) { x.moveOrder = null; x.attackOrder = null; }
            float end = Time + MaxSeconds;
            while (!Over && Time < end) { shots.Clear(); Tick(); }
            shots.Clear();
            if (Over) return;
            // Ne devrait pas arriver : le camp le plus abîmé perd.
            int loser = ships.Where(x => x.side == 0).Sum(x => Math.Max(0f, x.hull)) >= ships.Where(x => x.side == 1).Sum(x => Math.Max(0f, x.hull)) ? 1 : 0;
            foreach (var x in ships) if (x.side == loser) x.hull = 0;
        }

        void Tick()
        {
            Time += Step;
            foreach (var x in ships)
            {
                if (!x.Alive) continue;
                if (x.attackOrder != null && !x.attackOrder.Alive) x.attackOrder = null;
                ChooseTarget(x);
                if (x.fighter) FlyFighter(x); else SailShip(x);
                Shoot(x);
            }
            KeepApart();
            // Dégâts appliqués tous ensemble : aucun camp ne profite d'être traité en premier.
            foreach (var x in ships)
            {
                if (x.damage <= 0) continue;
                x.hull -= x.damage;
                x.damage = 0;
            }
        }

        /// <summary>Adversaire naturel : chasseur contre chasseur, gros vaisseau armé contre gros vaisseau armé.</summary>
        static bool Peers(BattleShip a, BattleShip b) => a.fighter == b.fighter && b.attack > 0;

        /// <summary>
        /// Faut-il laisser tranquilles ceux de l'autre catégorie ? Oui tant qu'il reste un adversaire naturel ;
        /// mais sans chasseurs pour les couvrir, les gros vaisseaux se défendent avec un tir
        /// sur trois (DefenseShare), le reste va aux gros.
        /// </summary>
        bool OnlyPeers(BattleShip x)
        {
            bool peer = false, escort = false;
            foreach (var o in ships)
            {
                if (!o.Alive) continue;
                if (o.side != x.side) peer |= Peers(x, o);
                else escort |= o.fighter;
            }
            return peer && escort; // un chasseur est sa propre escorte
        }

        void ChooseTarget(BattleShip x)
        {
            if (x.attackOrder != null) { x.target = x.attackOrder; return; }
            x.retarget -= Step;
            if (x.target != null && x.target.Alive
                && (x.retarget > 0 || (!x.fighter && Peers(x, x.target) && (x.target.pos - x.pos).magnitude < x.range))) return; // un canon finit sa cible
            x.retarget = 0.8f + (float)rng.NextDouble() * 0.6f;
            x.target = null;
            float best = float.MaxValue;
            foreach (var o in ships)
            {
                if (o.side == x.side || !o.Alive) continue;
                float d = (o.pos - x.pos).magnitude;
                if (o.attack <= 0) d += 2000f;       // les vaisseaux sans arme en dernier
                else if (!Peers(x, o)) d += 1000f;   // d'abord ceux de sa catégorie
                if (d < best) { best = d; x.target = o; }
            }
        }

        /// <summary>Chasseur : fonce sur sa cible en tirant, se dégage en passant dessus, puis revient.</summary>
        void FlyFighter(BattleShip x)
        {
            var want = x.dir;
            if (x.breakOff > 0) { x.breakOff -= Step; want = x.breakDir; }
            else if (x.target != null)
            {
                var to = x.target.pos - x.pos;
                if (to.magnitude < 1f + x.target.length * 0.3f)
                {
                    x.breakOff = 0.6f + (float)rng.NextDouble() * 0.7f;
                    x.breakDir = Rotate(x.dir, ((float)rng.NextDouble() - 0.5f) * 2.4f);
                    want = x.breakDir;
                }
                else want = to.normalized;
            }
            // Au bord du champ de bataille : demi-tour.
            if (Math.Abs(x.pos.x) > HalfWidth || Math.Abs(x.pos.y) > HalfHeight) { want = (-x.pos).normalized; x.breakOff = 0; }
            x.dir = TurnTo(x.dir, want, x.turn * Step);
            x.pos += x.dir * (x.speed * Step);
        }

        /// <summary>Gros vaisseau : suit l'ordre du joueur, sinon s'approche de sa cible jusqu'à bonne portée de tir.</summary>
        void SailShip(BattleShip x)
        {
            Vector2 to;
            float stop;
            if (x.moveOrder is { } goal) { to = goal - x.pos; stop = 0.3f; }
            else if (x.target != null && x.attack > 0) { to = x.target.pos - x.pos; stop = x.range * 0.75f; }
            else return;

            float d = to.magnitude;
            if (d < 1e-3f) return;
            if (d <= stop && x.moveOrder.HasValue) return; // en place : garde son cap
            var want = to.normalized;
            x.dir = TurnTo(x.dir, want, x.turn * Step);
            if (d <= stop) return;
            // Il avance d'autant plus vite qu'il est bien orienté.
            float facing = Mathf.Clamp01(x.dir.x * want.x + x.dir.y * want.y);
            x.pos += x.dir * Mathf.Min(d, x.speed * (0.15f + 0.85f * facing) * Step);
            x.pos = InArena(x.pos);
        }

        void Shoot(BattleShip x)
        {
            if (x.attack <= 0) return;
            x.reload -= Step;
            if (x.reload > 0) return;

            inRange.Clear();
            bool onlyPeers = OnlyPeers(x);
            int peers = 0;
            foreach (var o in ships)
            {
                if (o.side == x.side || !o.Alive) continue;
                bool peer = Peers(x, o) || o == x.attackOrder;
                if (!peer && onlyPeers) continue;
                var to = o.pos - x.pos;
                float d = Mathf.Max(0f, to.magnitude - o.length * 0.4f); // on tire sur la coque, pas sur son centre
                if (d > x.range) continue;
                if (x.fighter && d > 0.5f && (to.x * x.dir.x + to.y * x.dir.y) < 0.5f * to.magnitude) continue; // droit devant seulement
                // D'abord sa cible, puis sa catégorie, puis les plus proches, en préférant ceux qui sont déjà touchés.
                if (peer) peers++;
                inRange.Add((o == x.target && peer ? -1f : d * (0.15f + 0.85f * o.hull / o.maxHull) + (peer ? 0f : 1000f), o));
            }
            if (inRange.Count == 0) return;
            x.reload += ReloadSeconds;
            if (inRange.Count > 1) inRange.Sort((a, b) => a.d.CompareTo(b.d));

            float each = x.attack * DamageScale * ReloadSeconds / x.guns;
            int salvo = x.guns * x.Left; // tous les vaisseaux du groupe tirent
            bool focus = x.attackOrder != null && inRange[0].ship == x.attackOrder; // ordre : toute la salve sur la cible
            int others = inRange.Count - peers, nextPeer = 0, nextOther = 0;
            for (int i = 0; i < salvo; i++)
            {
                bool atPeer = others == 0 || (peers > 0 && rng.NextDouble() >= DefenseShare);
                var o = focus ? x.attackOrder : atPeer ? inRange[nextPeer++ % peers].ship : inRange[peers + nextOther++ % others].ship;
                o.damage += each * (0.8f + 0.4f * (float)rng.NextDouble());
                shots.Add((x, o));
            }
        }

        /// <summary>Les gros vaisseaux ne se montent pas dessus.</summary>
        void KeepApart()
        {
            for (int i = 0; i < ships.Count; i++)
            {
                var a = ships[i];
                if (a.fighter || !a.Alive) continue;
                for (int j = i + 1; j < ships.Count; j++)
                {
                    var b = ships[j];
                    if (b.fighter || !b.Alive) continue;
                    float min = (a.length + b.length) * 0.3f + 0.4f;
                    var gap = b.pos - a.pos;
                    float d = gap.magnitude;
                    if (d >= min) continue;
                    var push = (d > 1e-3f ? gap / d : new Vector2(1, 0)) * ((min - d) * 0.1f);
                    a.pos = InArena(a.pos - push);
                    b.pos = InArena(b.pos + push);
                }
            }
        }

        // ---------------- Ordres du joueur ----------------

        public static bool CanOrder(BattleShip x) => x.side == 0 && !x.fighter && x.Alive;

        public void OrderMove(BattleShip x, Vector2 to)
        {
            if (!CanOrder(x)) return;
            x.moveOrder = InArena(to);
            x.attackOrder = null;
        }

        public void OrderAttack(BattleShip x, BattleShip enemy)
        {
            if (!CanOrder(x) || enemy == null || enemy.side == x.side || !enemy.Alive) return;
            x.attackOrder = enemy;
            x.moveOrder = null;
        }

        // ---------------- Géométrie ----------------

        static Vector2 InArena(Vector2 p) => new(Mathf.Clamp(p.x, -HalfWidth, HalfWidth), Mathf.Clamp(p.y, -HalfHeight, HalfHeight));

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

        // ---------------- Rencontre et résultat ----------------

        static bool Armed(EmpireData e, FleetData f) => f.Ships.Any(t => Equipment.Attack(e, t) > 0);

        /// <summary>Une flotte invisible en route passe sans être interceptée ; à l'arrêt, elle se bat.</summary>
        public static bool SlipsBy(EmpireData e, FleetData f) => f.IsMoving && Equipment.IsStealthy(e, f);

        /// <summary>
        /// Première rencontre entre une flotte du joueur et une flotte d'un rival (null sinon). Les combats
        /// entre rivaux sont réglés par AiWar. Deux flottes sans arme s'ignorent.
        /// </summary>
        public static (FleetData player, FleetData enemy)? FindEncounter(GameState s)
        {
            (FleetData, FleetData)? found = null;
            float best = EncounterRadius;
            foreach (var p in s.fleets)
            {
                if (p.ownerId != s.playerEmpireId) continue;
                foreach (var f in s.fleets)
                {
                    if (!Diplomacy.AtWar(s, f.ownerId, s.playerEmpireId)) continue;
                    float d = (f.Position - p.Position).magnitude;
                    if (d > best || (found != null && d >= best)) continue;
                    var e = s.Empire(f.ownerId);
                    if (!Armed(s.Player, p) && !Armed(e, f)) continue;
                    if (SlipsBy(s.Player, p) || SlipsBy(e, f)) continue;
                    best = d;
                    found = (p, f);
                }
            }
            return found;
        }

        /// <summary>Applique le résultat : chaque flotte garde ses survivants, une flotte sans survivant disparaît.</summary>
        public BattleReport Apply(GameState s)
        {
            var report = new BattleReport { ours = Summary(0), theirs = Summary(1) };
            if (s.fleets.Find(f => f.id == enemyFleetId) is { } rival) Diplomacy.OnBattle(s, rival.ownerId);
            int a = Count(0), b = Count(1);
            report.won = a > 0 && b == 0;
            report.draw = (a > 0) == (b > 0);
            Keep(s, playerFleetId, 0);
            Keep(s, enemyFleetId, 1);
            return report;
        }

        List<(UnitType, int, int)> Summary(int side) =>
            ships.Where(x => x.side == side).GroupBy(x => x.type)
                 .OrderByDescending(g => GameConfig.Units[g.Key].Hull)
                 .Select(g => (g.Key, g.Sum(x => x.count), g.Sum(x => x.count - x.Left))).ToList();

        void Keep(GameState s, int fleetId, int side)
        {
            var f = s.fleets.Find(x => x.id == fleetId);
            if (f == null) return;
            var alive = ships.Where(x => x.side == side && x.Alive).SelectMany(x => Enumerable.Repeat(x.type, x.Left)).ToList();
            if (alive.Count == 0) { s.fleets.Remove(f); return; }
            f.ships = alive;
            f.type = GameRules.Lead(f);
            GameRules.TrimCargo(s, f); // les blindés des vaisseaux détruits sont perdus avec eux
        }
    }
}
