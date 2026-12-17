using System.Collections.Generic;
using GalacticTactics.Core;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GalacticTactics.View
{
    /// <summary>
    /// Bataille spatiale en 3D, vue de trois quarts : notre flotte en bas, l'ennemi en face.
    /// N'affiche que l'état de Battle (vaisseaux, tirs, explosions, ordres) ; aucune règle ici.
    /// Le plan de la bataille (x, y) est le sol de la scène (x, z).
    /// </summary>
    public class BattleView : MonoBehaviour
    {
        const int Layer = 28;        // calque réservé à la bataille : sa caméra ne voit rien d'autre
        static readonly Vector3 Origin = new(0f, -3000f, 0f);
        const float Pitch = 62f, Fov = 38f;
        public const float IntroSeconds = 1.8f;
        const int MaxTracers = 160, MaxBooms = 160;
        const float FighterScale = 1.6f; // chasseurs dessinés plus gros que nature : visibles sur un téléphone

        static readonly Color OurFire = new(0.5f, 0.85f, 1f), EnemyFire = new(1f, 0.5f, 0.3f);

        public Camera Cam { get; private set; }

        Battle battle;
        Camera hiddenCamera;
        SpriteRenderer nebula, field;
        Color ourTint, enemyTint;
        CosmeticDef trailSkin, explosionSkin, shipSkin; // cosmétiques équipés par le joueur (null = apparence par défaut)
        float introTime, aspect, distance, lookZ;

        class ShipVis
        {
            public BattleShip ship;
            public Transform root, hull;
            public Transform bar;
            public Transform barFill;
            public TextMesh number;    // vaisseaux restants du groupe (null : vaisseau seul)
            public int left;           // vaisseaux encore en vie au dernier affichage
            public SpriteRenderer ring;
            public LineRenderer order;
            public float roll;
        }
        readonly List<ShipVis> ships = new();

        class Tracer { public LineRenderer line; public float life; public Color color; }
        readonly List<Tracer> tracers = new();

        class Boom { public SpriteRenderer sprite; public float delay, age, life, from, to; public Color color; }
        readonly List<Boom> booms = new();
        readonly Stack<SpriteRenderer> freeBooms = new();

        static Sprite white;
        static Sprite White => white ??= Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0f, 0.5f), 4f);

        public static BattleView Create(Battle battle, Color ours, Color enemy)
        {
            var go = new GameObject("BattleView");
            go.transform.position = Origin;
            var v = go.AddComponent<BattleView>();
            v.battle = battle;
            v.ourTint = Color.Lerp(Profile.Equipped(CosmeticCategory.FleetTint)?.Primary ?? ours, Color.white, 0.35f);
            v.enemyTint = Color.Lerp(enemy, new Color(1f, 0.38f, 0.32f), 0.55f); // toujours tirant sur le rouge : on voit tout de suite qui est l'ennemi
            v.trailSkin = Profile.Equipped(CosmeticCategory.Trail);
            v.explosionSkin = Profile.Equipped(CosmeticCategory.Explosion);
            v.shipSkin = Profile.Equipped(CosmeticCategory.ShipSkin);
            v.Build();
            return v;
        }

        void Build()
        {
            hiddenCamera = Camera.main;
            if (hiddenCamera != null) hiddenCamera.enabled = false;

            var camGo = new GameObject("BattleCamera");
            camGo.transform.SetParent(transform, false);
            Cam = camGo.AddComponent<Camera>();
            Cam.cullingMask = 1 << Layer;
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.backgroundColor = new Color(0.01f, 0.012f, 0.03f);
            Cam.fieldOfView = Fov;
            Cam.nearClipPlane = 1f;
            Cam.farClipPlane = 700f;
            Cam.allowHDR = false;

            // Fond : la nébuleuse et les étoiles de la carte, accrochées à la caméra.
            nebula = Backdrop("Nebula", BackgroundView.NebulaSprite, -100);
            field = Backdrop("Stars", BackgroundView.FieldSprite, -90);

            foreach (var s in battle.ships) ships.Add(Spawn(s));
            UpdateCamera();
            SyncShips(1f);
        }

        void OnDestroy()
        {
            if (hiddenCamera != null) hiddenCamera.enabled = true;
        }

        // ---------------- Vaisseaux ----------------

        ShipVis Spawn(BattleShip s)
        {
            var def = GameConfig.Units[s.type];
            var root = New("Ship " + def.Name, transform);
            var hull = New("Hull", root);
            var tint = s.side == 0 ? ourTint : enemyTint;
            // Chasseurs : petit modèle de la carte, à la couleur de leur camp (très petits et très nombreux).
            // Gros vaisseaux : leur vrai modèle ; ceux de l'ennemi sont teintés à sa couleur.
            var model = s.fighter
                ? ShipModels.Spawn(ShipModels.MarkerFighter, hull, s.length * FighterScale, tint, Layer, 10)
                : ShipModels.Spawn("vaisseau_" + def.Icon, hull, s.length, s.side == 0 ? null : tint, Layer, 10, s.side == 0 ? shipSkin : null);
            if (model == null)
            {
                var sr = SpriteObject("Icon", hull, ProceduralArt.Ship, 10, tint);
                sr.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                sr.transform.localScale = Vector3.one * s.length;
            }

            var v = new ShipVis { ship = s, root = root, hull = hull, left = s.count };
            root.localPosition = Ground(s.pos);

            if (s.fighter)
            {
                var trail = root.gameObject.AddComponent<TrailRenderer>();
                trail.sharedMaterial = ProceduralArt.SpriteMaterial;
                trail.time = 0.35f;
                trail.startWidth = 0.08f;
                trail.endWidth = 0f;
                var trailStart = s.side == 0 && trailSkin != null ? trailSkin.Primary : tint;
                var trailEnd = s.side == 0 && trailSkin != null ? trailSkin.Secondary : tint;
                trail.startColor = new Color(trailStart.r, trailStart.g, trailStart.b, 0.6f);
                trail.endColor = new Color(trailEnd.r, trailEnd.g, trailEnd.b, 0f);
                trail.sortingOrder = 8;
                return v;
            }

            var glow = SpriteObject("Engine", hull, ProceduralArt.Glow, 9, new Color(0.55f, 0.78f, 1f, 0.85f));
            glow.transform.localPosition = new Vector3(0, 0, -s.length * 0.5f);
            glow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            glow.transform.localScale = Vector3.one * Mathf.Max(1f, s.length * 0.35f);

            AddBar(v);

            if (s.side == 0)
            {
                v.ring = SpriteObject("Ring", root, ProceduralArt.Ring, 7, new Color(0.5f, 0.85f, 1f, s.length > 6f ? 0.45f : 0.9f));
                v.ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                v.ring.transform.localScale = Vector3.one * Mathf.Max(2.6f, s.length * 1.25f);
                v.ring.gameObject.SetActive(false);
                v.order = Line("Order", 6, 0.12f);
            }
            return v;
        }

        /// <summary>Une barre de vie (gros vaisseaux seulement) ; pour un groupe, le nombre de vaisseaux restants est écrit à côté.</summary>
        static void AddBar(ShipVis v)
        {
            var s = v.ship;
            v.bar = New("Bar", v.root);
            float w = BarWidth(s);
            var color = s.side == 0 ? new Color(0.45f, 0.95f, 0.55f) : new Color(1f, 0.4f, 0.35f);
            Bar("Back", v.bar, w + 0.12f, 0.34f, new Color(0, 0, 0, 0.7f), 30, -0.06f);
            v.barFill = Bar("Fill", v.bar, w, 0.22f, color, 31, 0f);
            if (s.count < 2) return;
            var text = New("Count", v.bar).gameObject.AddComponent<TextMesh>();
            text.font = UI.UISkin.FontBold;
            text.fontSize = 48;
            text.characterSize = 0.26f;
            text.anchor = TextAnchor.MiddleRight;
            text.color = Color.Lerp(color, Color.white, 0.5f);
            text.text = s.count.ToString();
            text.transform.localPosition = new Vector3(-0.15f, 0, 0);
            var r = text.GetComponent<MeshRenderer>();
            r.sharedMaterial = text.font.material;
            r.sortingOrder = 32;
            v.number = text;
        }

        /// <summary>Toujours plus étroite que la place du vaisseau dans la ligne : les barres voisines ne se touchent pas.</summary>
        static float BarWidth(BattleShip s) => s.length * 0.5f + (s.count > 1 ? 0.2f : 0.9f);

        static Transform Bar(string name, Transform parent, float width, float height, Color color, int order, float x)
        {
            var sr = SpriteObject(name, parent, White, order, color);
            sr.transform.localPosition = new Vector3(x, 0, 0);
            sr.transform.localScale = new Vector3(width, height, 1f);
            return sr.transform;
        }

        /// <summary>Place les vaisseaux là où ils en sont ; k : part du chemin parcourue cette image (mouvement lissé).</summary>
        void SyncShips(float k)
        {
            for (int i = ships.Count - 1; i >= 0; i--)
            {
                var v = ships[i];
                var s = v.ship;
                if (!s.Alive)
                {
                    Explode(v);
                    if (v.order != null) Destroy(v.order.gameObject);
                    Destroy(v.root.gameObject);
                    ships.RemoveAt(i);
                    continue;
                }
                for (int left = s.Left; v.left > left; v.left--) LoseOne(v); // le groupe a perdu un vaisseau
                v.root.localPosition = Vector3.Lerp(v.root.localPosition, Ground(s.pos), k);

                var fwd = new Vector3(s.dir.x, 0, s.dir.y);
                var cur = v.hull.localRotation * Vector3.forward;
                // Penché dans les virages (surtout les chasseurs).
                float side = Vector3.Cross(cur, fwd).y;
                v.roll = Mathf.Lerp(v.roll, Mathf.Clamp(-side * (s.fighter ? 260f : 60f), -55f, 55f), k * 0.4f);
                v.hull.localRotation = Quaternion.LookRotation(Vector3.Slerp(cur, fwd, k), Vector3.up) * Quaternion.Euler(0, 0, v.roll);

                if (v.bar == null) continue;
                float w = BarWidth(s);
                v.bar.rotation = Cam.transform.rotation;
                v.bar.localPosition = new Vector3(0, 1.2f, s.length * 0.35f + 0.9f) - v.bar.localRotation * new Vector3(w * 0.5f - (s.count > 1 ? 0.4f : 0f), 0, 0); // barre et nombre centrés ensemble
                v.barFill.localScale = new Vector3(w * s.Health(s.Left - 1), 0.22f, 1f); // celle du vaisseau qui encaisse
            }
        }

        /// <summary>Anneau des vaisseaux choisis, et trait vers leur destination ou leur cible.</summary>
        public void ShowOrders(ICollection<BattleShip> selected)
        {
            foreach (var v in ships)
            {
                if (v.ring == null) continue;
                bool chosen = selected.Contains(v.ship);
                v.ring.gameObject.SetActive(chosen);
                bool attack = v.ship.attackOrder != null;
                v.order.enabled = attack || v.ship.moveOrder.HasValue;
                if (!v.order.enabled) continue;
                var to = attack ? v.ship.attackOrder.pos : v.ship.moveOrder.Value;
                if (!attack && (to - v.ship.pos).magnitude < 0.6f) { v.order.enabled = false; continue; } // arrivé
                var c = attack ? new Color(1f, 0.4f, 0.35f) : new Color(0.5f, 0.85f, 1f);
                c.a = chosen ? 0.8f : 0.25f;
                v.order.startColor = v.order.endColor = c;
                v.order.SetPosition(0, v.root.position);
                v.order.SetPosition(1, transform.TransformPoint(Ground(to)));
            }
        }

        // ---------------- Tirs et explosions ----------------

        /// <summary>Dessine les tirs du dernier pas de simulation.</summary>
        public void ShowShots()
        {
            foreach (var (from, to) in battle.shots)
            {
                var t = FreeTracer();
                if (t == null) return; // assez de tirs à l'écran
                float spread = to.length * 0.25f;
                var hit = Ground(to.pos) + new Vector3(Random.Range(-spread, spread), 0.2f, Random.Range(-spread, spread));
                float off = from.length * 0.25f;
                var start = Ground(from.pos) + new Vector3(Random.Range(-off, off), 0.2f, Random.Range(-off, off));
                t.color = Color.Lerp(from.side == 0 ? OurFire : EnemyFire, Color.white, 0.35f);
                t.life = 1f;
                t.line.widthMultiplier = from.fighter ? 0.035f : 0.06f;
                t.line.SetPosition(0, transform.TransformPoint(start));
                t.line.SetPosition(1, transform.TransformPoint(hit));
                t.line.enabled = true;
                if (!from.fighter) AddBoom(hit, 0f, 0.15f, 0.2f, 0.6f, t.color);
            }
        }

        Tracer FreeTracer()
        {
            foreach (var t in tracers) if (t.life <= 0f) return t;
            if (tracers.Count >= MaxTracers) return null;
            var n = new Tracer { line = Line("Shot", 20, 0.1f) };
            tracers.Add(n);
            return n;
        }

        /// <summary>Un vaisseau du groupe est détruit : une explosion à côté de ceux qui restent.</summary>
        void LoseOne(ShipVis v)
        {
            float len = v.ship.length;
            var at = v.root.localPosition + new Vector3(Random.Range(-0.5f, 0.5f), 0, Random.Range(-0.5f, 0.5f)) * len;
            var color = v.ship.side == 1 && explosionSkin != null ? explosionSkin.Primary : new Color(1f, 0.75f, 0.4f);
            if (v.number != null) v.number.text = (v.left - 1).ToString();
            AddBoom(at, 0f, 0.35f + len * 0.04f, len * 0.4f, len * 1.3f + 0.8f, color);
        }

        void Explode(ShipVis v)
        {
            float len = v.ship.length;
            var at = v.root.localPosition;
            // Cosmétique d'explosion : appliqué aux ennemis que le joueur détruit.
            var skin = v.ship.side == 1 ? explosionSkin : null;
            var fire = skin?.Primary ?? new Color(1f, 0.75f, 0.4f);
            var flash = skin != null ? Color.Lerp(skin.Secondary, Color.white, 0.5f) : Color.white;
            var debris = skin?.Secondary ?? new Color(1f, 0.55f, 0.25f);
            AddBoom(at, 0f, 0.35f + len * 0.04f, len * 0.5f, len * 1.8f + 0.8f, fire);
            if (v.ship.fighter) return;
            AddBoom(at, 0f, 0.2f, len, len * 2.6f, flash);
            // Gros vaisseau : explosions en chaîne le long de la coque.
            int n = 2 + Mathf.RoundToInt(len * 0.6f);
            var fwd = new Vector3(v.ship.dir.x, 0, v.ship.dir.y);
            for (int i = 0; i < n; i++)
                AddBoom(at + fwd * (Random.Range(-0.45f, 0.45f) * len), Random.Range(0f, 0.6f), Random.Range(0.3f, 0.6f),
                    0.4f, Random.Range(1.4f, 2.8f), Color.Lerp(debris, Color.white, Random.value * 0.4f));
        }

        void AddBoom(Vector3 local, float delay, float life, float from, float to, Color color)
        {
            if (booms.Count >= MaxBooms) return;
            var sr = freeBooms.Count > 0 ? freeBooms.Pop() : SpriteObject("Boom", transform, ProceduralArt.Glow, 25, color);
            sr.transform.localPosition = local + Vector3.up * 0.5f;
            sr.transform.rotation = Cam.transform.rotation;
            sr.enabled = false;
            booms.Add(new Boom { sprite = sr, delay = delay, life = life, from = from, to = to, color = color });
        }

        void UpdateEffects(float dt)
        {
            foreach (var t in tracers)
            {
                if (t.life <= 0f) continue;
                t.life -= dt / 0.16f;
                if (t.life <= 0f) { t.line.enabled = false; continue; }
                var c = t.color;
                c.a = t.life;
                t.line.startColor = t.line.endColor = c; // faisceau d'une seule intensité, comme un laser
            }
            for (int i = booms.Count - 1; i >= 0; i--)
            {
                var b = booms[i];
                if (b.delay > 0f) { b.delay -= dt; continue; }
                b.age += dt;
                float t = b.age / b.life;
                if (t >= 1f)
                {
                    b.sprite.enabled = false;
                    freeBooms.Push(b.sprite);
                    booms.RemoveAt(i);
                    continue;
                }
                b.sprite.enabled = true;
                b.sprite.transform.localScale = Vector3.one * Mathf.Lerp(b.from, b.to, 1f - (1f - t) * (1f - t));
                var c = b.color;
                c.a = 1f - t * t;
                b.sprite.color = c;
            }
        }

        // ---------------- Caméra ----------------

        void LateUpdate()
        {
            introTime += Time.unscaledDeltaTime;
            UpdateCamera();
            SyncShips(1f - Mathf.Exp(-Time.unscaledDeltaTime * 14f));
            UpdateEffects(Time.unscaledDeltaTime);
        }

        void UpdateCamera()
        {
            if (!Mathf.Approximately(aspect, Cam.aspect)) { aspect = Cam.aspect; Frame(); }
            // Ouverture : la caméra plonge sur les deux flottes.
            float t = Mathf.SmoothStep(0f, 1f, introTime / IntroSeconds);
            PlaceCamera(distance * Mathf.Lerp(2.2f, 1f, t), lookZ);

            // Fond : remplit l'image quelle que soit la forme de l'écran.
            const float depth = 350f;
            float h = 2f * depth * Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad), w = h * Cam.aspect;
            Fill(nebula, w * 1.5f, h * 1.5f, depth + 10f);
            Fill(field, w * 1.02f, h * 1.02f, depth);
        }

        /// <summary>Recule juste assez pour voir tout le champ de bataille entre les boutons du haut et du bas.</summary>
        void Frame()
        {
            for (distance = 25f; distance < 250f; distance += 1f)
                for (lookZ = -Battle.HalfHeight * 0.45f; lookZ <= Battle.HalfHeight * 0.45f; lookZ += 0.5f)
                {
                    PlaceCamera(distance, lookZ);
                    if (Fits(-1, -1) && Fits(1, -1) && Fits(-1, 1) && Fits(1, 1)) return;
                }
            lookZ = 0f;
        }

        bool Fits(int x, int y)
        {
            var p = Cam.WorldToViewportPoint(transform.TransformPoint(Ground(new Vector2(x * Battle.HalfWidth, y * Battle.HalfHeight))));
            return p.z > 0 && p.x > 0.02f && p.x < 0.98f && p.y > 0.1f && p.y < 0.88f;
        }

        void PlaceCamera(float dist, float z)
        {
            var rot = Quaternion.Euler(Pitch, 0, 0);
            Cam.transform.localRotation = rot;
            Cam.transform.localPosition = new Vector3(0, 0, z) - rot * Vector3.forward * dist;
        }

        /// <summary>Point du champ de bataille touché à l'écran.</summary>
        public bool GroundPoint(Vector2 screen, out Vector2 point)
        {
            var ray = Cam.ScreenPointToRay(screen);
            point = Vector2.zero;
            if (ray.direction.y > -1e-3f) return false;
            var p = transform.InverseTransformPoint(ray.origin + ray.direction * ((transform.position.y - ray.origin.y) / ray.direction.y));
            point = new Vector2(p.x, p.z);
            return true;
        }

        /// <summary>Vaisseau touché à l'écran : un de nos gros vaisseaux, ou n'importe quel ennemi (null si aucun).</summary>
        public BattleShip Pick(Vector2 screen)
        {
            BattleShip best = null;
            float bestD = 1f;
            float finger = Screen.height * 0.055f; // au moins la moitié d'un bout de doigt autour du centre
            foreach (var v in ships)
            {
                var s = v.ship;
                if (!s.Alive || (s.side == 0 && s.fighter)) continue;
                Vector2 p = Cam.WorldToScreenPoint(v.root.position);
                Vector2 nose = Cam.WorldToScreenPoint(v.root.position + new Vector3(s.dir.x, 0, s.dir.y) * (s.length * 0.4f));
                // Distance au corps du vaisseau (de la poupe à la proue), pas seulement à son centre.
                var half = nose - p;
                float along = half.sqrMagnitude > 1f ? Mathf.Clamp(Vector2.Dot(screen - p, half) / half.sqrMagnitude, -1f, 1f) : 0f;
                float d = (screen - (p + half * along)).magnitude / (s.fighter ? finger * 0.6f : finger);
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        // ---------------- Outils ----------------

        static Vector3 Ground(Vector2 p) => new(p.x, 0, p.y);

        static Transform New(string name, Transform parent)
        {
            var go = new GameObject(name) { layer = Layer };
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static SpriteRenderer SpriteObject(string name, Transform parent, Sprite sprite, int order, Color color)
        {
            var sr = New(name, parent).gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sharedMaterial = ProceduralArt.SpriteMaterial;
            sr.sortingOrder = order;
            sr.color = color;
            return sr;
        }

        LineRenderer Line(string name, int order, float width)
        {
            var l = New(name, transform).gameObject.AddComponent<LineRenderer>();
            l.sharedMaterial = ProceduralArt.SpriteMaterial;
            l.positionCount = 2;
            l.useWorldSpace = true;
            l.widthMultiplier = width;
            l.sortingOrder = order;
            l.enabled = false;
            return l;
        }

        SpriteRenderer Backdrop(string name, Sprite sprite, int order) => SpriteObject(name, Cam.transform, sprite, order, Color.white);

        static void Fill(SpriteRenderer sr, float w, float h, float depth)
        {
            if (sr.sprite == null) return;
            var size = sr.sprite.bounds.size;
            sr.transform.localPosition = new Vector3(0, 0, depth);
            sr.transform.localScale = Vector3.one * Mathf.Max(w / size.x, h / size.y);
        }
    }
}
