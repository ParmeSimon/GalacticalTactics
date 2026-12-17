using System.Collections.Generic;
using GalacticTactics.Core;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GalacticTactics.View
{
    /// <summary>
    /// Combat terrestre en 3D, sur la vue de la colonie attaquée (ColonyView3D : relief, bâtiments, nuit) :
    /// blindés qui descendent des vaisseaux, tourelles qui suivent leur cible, tirs, explosions, épaves.
    /// N'affiche que l'état de GroundBattle ; aucune règle ici. Une unité de la scène = une case de la carte.
    /// Modèles : Resources/Models/Blindes (Tools/art/blender_tanks.py) ; à défaut, des formes simples.
    /// </summary>
    public class GroundBattleView : MonoBehaviour
    {
        const int MaxTracers = 60, MaxBooms = 160;
        const float DropHeight = 9f;
        static readonly Color OurFire = new(0.55f, 0.85f, 1f), EnemyFire = new(1f, 0.55f, 0.3f), StationFire = new(1f, 0.35f, 0.3f);

        public ColonyView3D Colony { get; private set; }
        public Camera Cam => Colony.Cam;

        GroundBattle battle;
        Transform root;
        HashSet<Vector2Int> slabs; // cases couvertes par les dalles des bâtiments (un peu au-dessus du sol)
        Color ourPaint, enemyPaint;
        CosmeticDef explosionSkin;

        class UnitVis
        {
            public GroundUnit unit;
            public Transform root, body, turret;
            public Quaternion turretBase;   // rotation de la tourelle quand elle regarde vers +Z
            public float muzzle;            // distance du pivot de la tourelle à la bouche du canon
            public Transform bar, barFill;
            public SpriteRenderer ring, thrust;
            public LineRenderer order;
            public Renderer[] renderers;
            public bool dead, touched;
            public float burn;              // épave : secondes de flammes restantes
        }
        readonly List<UnitVis> units = new();
        readonly Dictionary<GroundUnit, UnitVis> byUnit = new();

        class Tracer { public LineRenderer line; public float life; public Color color; }
        readonly List<Tracer> tracers = new();

        class Boom { public SpriteRenderer sprite; public float delay, age, life, from, to; public Color color; public Vector3 rise; }
        readonly List<Boom> booms = new();
        readonly Stack<SpriteRenderer> freeBooms = new();
        static Sprite white;
        static Sprite White => white ??= Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0f, 0.5f), 4f);
        MaterialPropertyBlock wreckBlock;

        public static GroundBattleView Create(GameState s, StarData st, GroundBattle battle, Color ours, Color enemy)
        {
            var colony = ColonyView3D.Create(s, st);
            colony.Night = 0.8f; // la nuit de la colonie, un peu éclaircie : on doit suivre les blindés
            colony.RebuildObjects();
            var go = new GameObject("GroundBattleView");
            go.transform.SetParent(colony.transform, false);
            var v = go.AddComponent<GroundBattleView>();
            v.Colony = colony;
            v.battle = battle;
            v.root = go.transform;
            v.slabs = Surface.Occupied(st);
            v.ourPaint = Profile.Equipped(CosmeticCategory.FleetTint)?.Primary ?? ours;
            v.enemyPaint = Color.Lerp(enemy, new Color(0.75f, 0.2f, 0.16f), 0.5f); // toujours tirant sur le rouge
            v.explosionSkin = Profile.Equipped(CosmeticCategory.Explosion);
            v.Build();
            return v;
        }

        void Build()
        {
            wreckBlock = new MaterialPropertyBlock();
            wreckBlock.SetColor("_Color", new Color(0.08f, 0.07f, 0.065f));
            foreach (var u in battle.units)
            {
                var v = u.station ? StationVis(u) : TankVis(u);
                units.Add(v);
                byUnit[u] = v;
            }
            Isolate(root);

            // Caméra : derrière la zone de débarquement, tournée vers la colonie.
            var lz = Ground(battle.LandingZone);
            var centre = Ground(battle.ColonyCentre);
            var look = centre - lz;
            Colony.Yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
            Colony.Focus(Vector3.Lerp(lz, centre, 0.3f));
            Colony.Distance = 19f;
            Sync(1f);
        }

        // ---------------- Unités ----------------

        UnitVis TankVis(GroundUnit u)
        {
            var v = new UnitVis { unit = u };
            v.root = New("Blindé " + GameConfig.Units[u.type].Name, root);
            v.body = New("Caisse", v.root);
            var model = SpawnTank(u, v.body);
            v.turret = Find(model.transform, "tourelle");
            if (v.turret != null) v.turretBase = Quaternion.Inverse(v.body.rotation) * v.turret.rotation;
            v.muzzle = GroundBattle.LengthOf(u.type) * (u.type == UnitType.Artillerie ? 0.75f : 0.62f);
            v.renderers = model.GetComponentsInChildren<Renderer>();
            HealthBar(v, 0.9f);

            v.thrust = SpriteObject("Poussée", v.root, ProceduralArt.Glow, 12, new Color(0.6f, 0.8f, 1f, 0.9f));
            v.thrust.transform.localPosition = new Vector3(0, -0.15f, 0);
            v.thrust.gameObject.SetActive(false);

            if (u.side == 0)
            {
                v.ring = SpriteObject("Anneau", v.root, ProceduralArt.Ring, 6, new Color(0.5f, 0.85f, 1f, 0.95f));
                v.ring.transform.localPosition = new Vector3(0, 0.04f, 0);
                v.ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                v.ring.transform.localScale = Vector3.one * (GroundBattle.LengthOf(u.type) * 1.9f);
                v.ring.gameObject.SetActive(false);
                v.order = Line("Ordre", 5, 0.05f);
            }
            return v;
        }

        UnitVis StationVis(GroundUnit u)
        {
            var v = new UnitVis { unit = u };
            v.root = New("Station de défense", root);
            v.root.position = Ground(u.pos);
            var building = Colony.BuildingObject(u.building);
            v.renderers = building != null ? building.GetComponentsInChildren<Renderer>() : new Renderer[0];
            v.turret = Colony.StationTurret(u.building);
            if (v.turret != null)
            {
                // Posée tournée de 180° (canon vers -Z) : on garde de quoi la remettre dans n'importe quelle direction.
                v.turretBase = Quaternion.Inverse(Quaternion.Euler(0, 180f, 0)) * v.turret.rotation;
                var list = new List<Renderer>(v.renderers);
                list.AddRange(v.turret.GetComponentsInChildren<Renderer>());
                v.renderers = list.ToArray();
            }
            v.muzzle = 0.55f;
            HealthBar(v, 1.25f);
            return v;
        }

        void HealthBar(UnitVis v, float height)
        {
            v.bar = New("Barre", v.root);
            v.bar.localPosition = new Vector3(0, height, 0);
            const float w = 0.7f;
            Bar("Fond", v.bar, w + 0.06f, 0.13f, new Color(0, 0, 0, 0.7f), 30, -w * 0.5f - 0.03f);
            v.barFill = Bar("Vie", v.bar, w, 0.08f, v.unit.side == 0 ? new Color(0.45f, 0.95f, 0.55f) : new Color(1f, 0.4f, 0.35f), 31, -w * 0.5f);
        }

        static Transform Bar(string name, Transform parent, float width, float height, Color color, int order, float x)
        {
            var sr = SpriteObject(name, parent, White, order, color);
            sr.transform.localPosition = new Vector3(x, 0, 0);
            sr.transform.localScale = new Vector3(width, height, 1f);
            return sr.transform;
        }

        static Transform Find(Transform t, string prefix)
        {
            if (t.name.ToLowerInvariant().StartsWith(prefix)) return t;
            foreach (Transform c in t)
            {
                var f = Find(c, prefix);
                if (f != null) return f;
            }
            return null;
        }

        // ---------------- Modèles ----------------

        static readonly Dictionary<string, Material> mats = new();

        static string ModelName(UnitType t) => t switch
        {
            UnitType.CharLourd => "char_lourd",
            UnitType.Artillerie => "artillerie",
            _ => "blinde_leger",
        };

        /// <summary>Le modèle du blindé, posé au sol (origine sous la caisse), avant vers +Z, à sa longueur de jeu.</summary>
        GameObject SpawnTank(GroundUnit u, Transform parent)
        {
            var paint = u.side == 0 ? ourPaint : enemyPaint;
            var prefab = Resources.Load<GameObject>("Models/Blindes/" + ModelName(u.type));
            var model = prefab != null ? Instantiate(prefab) : PlaceholderTank(u.type);
            model.name = ModelName(u.type);
            model.transform.position = Vector3.zero;
            var renderers = model.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var r in renderers)
            {
                bounds.Encapsulate(r.bounds);
                var src = r.sharedMaterials;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++) dst[i] = Convert(src[i], paint);
                r.sharedMaterials = dst;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            float k = bounds.size.z > 1e-4f ? GroundBattle.LengthOf(u.type) / bounds.size.z : 1f;
            model.transform.localScale *= k;
            model.transform.position = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z) * k;
            model.transform.SetParent(parent, false);
            return model;
        }

        /// <summary>Matériau importé de Blender → matériau éclairé de la colonie. « peinture » prend la couleur du camp.</summary>
        static Material Convert(Material src, Color paint)
        {
            string n = src != null ? src.name.ToLowerInvariant() : "";
            string key = n + "|" + ColorUtility.ToHtmlStringRGB(paint);
            if (mats.TryGetValue(key, out var m)) return m;
            var col = src != null && src.HasProperty("_Color") ? src.color : new Color(0.45f, 0.47f, 0.42f);
            m = new Material(Shader.Find("GalacticTactics/Building3D")) { name = "Blindé " + n };
            bool glow = n.StartsWith("feu") || n.StartsWith("optique");
            if (n.StartsWith("peinture"))
            {
                float lum = col.r * 0.3f + col.g * 0.59f + col.b * 0.11f;
                col = Color.Lerp(col, paint * (0.35f + lum), 0.6f);
            }
            col.a = 1f;
            m.color = col;
            m.SetFloat("_Glossiness", n.StartsWith("chenille") ? 0.15f : 0.35f);
            m.SetFloat("_Metallic", n.StartsWith("metal") || n.StartsWith("canon") ? 0.6f : 0.2f);
            m.SetFloat("_Grime", glow ? 0f : 0.25f);
            if (glow) m.SetColor("_EmissionColor", col * 2.2f);
            mats[key] = m;
            return m;
        }

        /// <summary>Blindé fait de formes simples, tant que les modèles n'ont pas été exportés de Blender.</summary>
        static GameObject PlaceholderTank(UnitType t)
        {
            var go = new GameObject("blinde");
            float len = 1f, wid = 0.62f;
            var hull = Part(PrimitiveType.Cube, go.transform, "peinture", new Vector3(0, 0.22f, 0), new Vector3(wid, 0.2f, len));
            hull.name = "caisse";
            Part(PrimitiveType.Cube, go.transform, "chenille", new Vector3(-wid * 0.5f, 0.12f, 0), new Vector3(0.14f, 0.24f, len * 1.04f));
            Part(PrimitiveType.Cube, go.transform, "chenille", new Vector3(wid * 0.5f, 0.12f, 0), new Vector3(0.14f, 0.24f, len * 1.04f));
            var turret = new GameObject("tourelle").transform;
            turret.SetParent(go.transform, false);
            turret.localPosition = new Vector3(0, 0.32f, t == UnitType.Artillerie ? -0.15f : -0.05f);
            Part(PrimitiveType.Cube, turret, "peinture", new Vector3(0, 0.07f, 0), new Vector3(0.4f, 0.14f, 0.45f));
            float gun = t == UnitType.Artillerie ? 0.85f : 0.6f;
            Part(PrimitiveType.Cylinder, turret, "canon", new Vector3(0, 0.08f, gun * 0.5f + 0.15f), new Vector3(0.06f, gun * 0.5f, 0.06f))
                .localRotation = Quaternion.Euler(90f, 0, 0);
            return go;
        }

        static Transform Part(PrimitiveType type, Transform parent, string material, Vector3 pos, Vector3 scale)
        {
            var p = GameObject.CreatePrimitive(type);
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(parent, false);
            p.transform.localPosition = pos;
            p.transform.localScale = scale;
            var col = material == "chenille" ? new Color(0.12f, 0.12f, 0.12f) : material == "canon" ? new Color(0.25f, 0.26f, 0.27f) : new Color(0.42f, 0.45f, 0.38f);
            p.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("GalacticTactics/Building3D")) { name = material, color = col };
            return p.transform;
        }

        // ---------------- Placement ----------------

        Vector3 Ground(Vector2 cell)
        {
            float h = Colony.HeightAt(cell.x, cell.y);
            if (slabs.Contains(new Vector2Int(Mathf.FloorToInt(cell.x), Mathf.FloorToInt(cell.y)))) h = Mathf.Max(h, ColonyView3D.SlabTop);
            return Colony.World(cell.x, cell.y, h + 0.005f);
        }

        static Vector3 Flat(Vector2 d) => new(d.x, 0, -d.y); // direction de la carte → direction de la scène

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            Sync(1f - Mathf.Exp(-dt * 14f));
            UpdateEffects(dt);
        }

        /// <summary>Place les unités là où elles en sont ; k : part du chemin parcourue cette image (mouvement lissé).</summary>
        void Sync(float k)
        {
            foreach (var v in units)
            {
                var u = v.unit;
                if (v.dead) { Smoulder(v); continue; }
                if (!u.Alive) { Destroyed(v); continue; }

                if (!u.station)
                {
                    var ground = Ground(u.pos);
                    if (!u.Landed)
                    {
                        // Descente : invisible tant qu'il attend son tour dans le vaisseau, puis freinage jusqu'au sol.
                        float t = u.landing / GroundBattle.LandingSeconds;
                        v.root.gameObject.SetActive(t <= 1f);
                        v.root.position = ground + Vector3.up * (DropHeight * t * t);
                        v.thrust.gameObject.SetActive(true);
                        v.thrust.transform.rotation = Cam.transform.rotation;
                        v.thrust.transform.localScale = Vector3.one * (0.5f + 0.6f * t + Random.Range(-0.05f, 0.05f));
                        v.body.rotation = Quaternion.LookRotation(Flat(u.dir), Vector3.up);
                    }
                    else
                    {
                        if (!v.touched)
                        {
                            v.touched = true;
                            v.thrust.gameObject.SetActive(false);
                            v.root.gameObject.SetActive(true);
                            v.root.position = ground;
                            AddBoom(ground + Vector3.up * 0.05f, 0f, 0.6f, 0.3f, 1.6f, new Color(0.75f, 0.68f, 0.58f, 0.7f), Vector3.zero); // poussière
                        }
                        v.root.position = Vector3.Lerp(v.root.position, ground, k);
                        var fwd = Flat(u.dir);
                        v.body.rotation = Quaternion.Slerp(v.body.rotation, Quaternion.LookRotation(fwd, Vector3.up), k);
                    }
                }
                if (v.turret != null)
                {
                    var aim = Quaternion.LookRotation(Flat(u.aim), Vector3.up);
                    v.turret.rotation = Quaternion.Slerp(v.turret.rotation, aim * v.turretBase, k);
                }

                v.bar.gameObject.SetActive(u.Landed && u.hull < u.maxHull);
                v.bar.rotation = Cam.transform.rotation;
                var fill = v.barFill.localScale;
                fill.x = 0.7f * Mathf.Clamp01(u.hull / u.maxHull);
                v.barFill.localScale = fill;
            }
        }

        /// <summary>Unité détruite : explosion, puis épave noircie qui brûle un moment.</summary>
        void Destroyed(UnitVis v)
        {
            v.dead = true;
            v.burn = 7f;
            var at = v.root.position + Vector3.up * 0.2f;
            var skin = v.unit.side == 1 ? explosionSkin : null;
            var fire = skin?.Primary ?? new Color(1f, 0.7f, 0.35f);
            var flash = skin != null ? Color.Lerp(skin.Secondary, Color.white, 0.5f) : Color.white;
            float size = v.unit.station ? 2.2f : 1.4f;
            AddBoom(at, 0f, 0.25f, 0.3f, size * 1.6f, flash, Vector3.zero);
            AddBoom(at, 0.05f, 0.8f, 0.4f, size * 1.3f, fire, Vector3.up * 0.4f);
            for (int i = 0; i < (v.unit.station ? 7 : 4); i++)
                AddBoom(at + new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(0f, 0.3f), Random.Range(-0.3f, 0.3f)), Random.Range(0.05f, 0.5f),
                    Random.Range(0.4f, 0.8f), 0.2f, Random.Range(0.6f, 1.2f) * size * 0.6f, Color.Lerp(fire, Color.white, Random.value * 0.3f), Vector3.up * 0.6f);
            foreach (var r in v.renderers) if (r != null) r.SetPropertyBlock(wreckBlock);
            if (v.unit.station && v.turret != null)
            {
                v.turret.localRotation *= Quaternion.Euler(14f, 0, 9f); // tourelle arrachée, de travers
                v.turret.position += Vector3.down * 0.08f;
            }
            else if (v.turret != null) v.turret.localRotation *= Quaternion.Euler(0, Random.Range(-40f, 40f), Random.Range(-8f, 8f));
            if (v.bar != null) v.bar.gameObject.SetActive(false);
            if (v.ring != null) v.ring.gameObject.SetActive(false);
            if (v.order != null) v.order.enabled = false;
            if (v.thrust != null) v.thrust.gameObject.SetActive(false);
        }

        void Smoulder(UnitVis v)
        {
            if (v.burn <= 0f) return;
            v.burn -= Time.unscaledDeltaTime;
            if (Random.value > 0.12f) return;
            var at = v.root.position + new Vector3(Random.Range(-0.15f, 0.15f), 0.25f, Random.Range(-0.15f, 0.15f));
            float a = Mathf.Clamp01(v.burn / 7f);
            AddBoom(at, 0f, 0.7f, 0.15f, 0.45f, new Color(1f, 0.55f, 0.2f, 0.8f * a), Vector3.up * 0.5f);
        }

        /// <summary>Anneau des blindés choisis, et leur chemin vers la destination ou la cible.</summary>
        public void ShowOrders(ICollection<GroundUnit> selected)
        {
            foreach (var v in units)
            {
                if (v.ring == null || v.dead) continue;
                bool chosen = selected.Contains(v.unit);
                v.ring.gameObject.SetActive(chosen && v.root.gameObject.activeSelf);
                var u = v.unit;
                bool attack = u.attackOrder != null;
                var path = u.Path;
                bool show = (attack || u.moveOrder.HasValue) && (chosen || attack);
                if (!show) { v.order.enabled = false; continue; }
                var c = attack ? new Color(1f, 0.4f, 0.35f) : new Color(0.5f, 0.85f, 1f);
                c.a = chosen ? 0.85f : 0.3f;
                v.order.startColor = v.order.endColor = c;
                var pts = new List<Vector3> { v.root.position + Vector3.up * 0.06f };
                if (path != null) for (int i = u.PathIndex; i < path.Count; i++) pts.Add(Ground(path[i]) + Vector3.up * 0.06f);
                if (attack) pts.Add(Ground(u.attackOrder.pos) + Vector3.up * 0.06f);
                else if (path == null && u.moveOrder is { } goal) pts.Add(Ground(goal) + Vector3.up * 0.06f);
                if (pts.Count < 2) { v.order.enabled = false; continue; }
                v.order.positionCount = pts.Count;
                v.order.SetPositions(pts.ToArray());
                v.order.enabled = true;
            }
        }

        // ---------------- Tirs et explosions ----------------

        /// <summary>Dessine les tirs du dernier pas de simulation.</summary>
        public void ShowShots()
        {
            foreach (var (from, to) in battle.shots)
            {
                if (!byUnit.TryGetValue(from, out var a) || !byUnit.TryGetValue(to, out var b)) continue;
                var t = FreeTracer();
                if (t == null) return;
                var pivot = a.turret != null ? a.turret.position : a.root.position + Vector3.up * 0.3f;
                var start = pivot + Flat(from.aim) * a.muzzle + Vector3.up * 0.04f;
                float spread = to.station ? 0.3f : 0.12f;
                var hit = b.root.position + new Vector3(Random.Range(-spread, spread), to.station ? 0.4f : 0.18f, Random.Range(-spread, spread));
                t.color = from.station ? StationFire : from.side == 0 ? OurFire : EnemyFire;
                t.life = 1f;
                t.line.widthMultiplier = from.station ? 0.07f : from.type == UnitType.Artillerie ? 0.06f : 0.04f;
                t.line.SetPosition(0, start);
                t.line.SetPosition(1, hit);
                t.line.enabled = true;
                AddBoom(start, 0f, 0.12f, 0.15f, 0.55f, Color.Lerp(t.color, Color.white, 0.5f), Vector3.zero);       // bouche du canon
                AddBoom(hit, 0.06f, 0.3f, 0.1f, 0.7f, new Color(1f, 0.75f, 0.4f), Vector3.up * 0.3f);                 // impact
            }
        }

        Tracer FreeTracer()
        {
            foreach (var t in tracers) if (t.life <= 0f) return t;
            if (tracers.Count >= MaxTracers) return null;
            var n = new Tracer { line = Line("Tir", 20, 0.05f) };
            tracers.Add(n);
            return n;
        }

        void AddBoom(Vector3 at, float delay, float life, float from, float to, Color color, Vector3 rise)
        {
            if (booms.Count >= MaxBooms) return;
            var sr = freeBooms.Count > 0 ? freeBooms.Pop() : SpriteObject("Lueur", root, ProceduralArt.Glow, 25, color);
            sr.transform.position = at;
            sr.enabled = false;
            booms.Add(new Boom { sprite = sr, delay = delay, life = life, from = from, to = to, color = color, rise = rise });
        }

        void UpdateEffects(float dt)
        {
            foreach (var t in tracers)
            {
                if (t.life <= 0f) continue;
                t.life -= dt / 0.14f;
                if (t.life <= 0f) { t.line.enabled = false; continue; }
                var c = t.color;
                c.a = t.life;
                t.line.startColor = t.line.endColor = c;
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
                b.sprite.transform.position += b.rise * dt;
                b.sprite.transform.rotation = Cam.transform.rotation;
                b.sprite.transform.localScale = Vector3.one * Mathf.Lerp(b.from, b.to, 1f - (1f - t) * (1f - t));
                var c = b.color;
                c.a = b.color.a * (1f - t * t);
                b.sprite.color = c;
            }
        }

        // ---------------- Toucher ----------------

        /// <summary>Unité touchée à l'écran : un de nos blindés, ou n'importe quel ennemi (null si aucune).</summary>
        public GroundUnit Pick(Vector2 screen)
        {
            GroundUnit best = null;
            float bestD = 1f;
            float finger = Screen.height * 0.05f;
            foreach (var v in units)
            {
                var u = v.unit;
                if (!u.Alive || !v.root.gameObject.activeSelf) continue;
                var p = Cam.WorldToScreenPoint(v.root.position + Vector3.up * (u.station ? 0.35f : 0.15f));
                if (p.z <= 0) continue;
                float d = ((Vector2)p - screen).magnitude / (finger * (u.station ? 1.6f : 1f));
                if (d < bestD) { bestD = d; best = u; }
            }
            return best;
        }

        /// <summary>Point de la carte (coordonnées de case) touché à l'écran.</summary>
        public bool GroundPoint(Vector2 screen, out Vector2 cell) => Colony.ScreenToCell(screen, out cell);

        // ---------------- Outils ----------------

        static void Isolate(Transform t)
        {
            t.gameObject.layer = ColonyView3D.Layer;
            foreach (Transform c in t) Isolate(c);
        }

        static Transform New(string name, Transform parent)
        {
            var go = new GameObject(name) { layer = ColonyView3D.Layer };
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
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return sr;
        }

        LineRenderer Line(string name, int order, float width)
        {
            var l = New(name, root).gameObject.AddComponent<LineRenderer>();
            l.sharedMaterial = ProceduralArt.SpriteMaterial;
            l.positionCount = 2;
            l.useWorldSpace = true;
            l.widthMultiplier = width;
            l.sortingOrder = order;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.numCornerVertices = 2;
            l.enabled = false;
            return l;
        }
    }
}
