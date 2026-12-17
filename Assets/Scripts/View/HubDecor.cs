using System.Collections.Generic;
using UnityEngine;

namespace GalacticTactics.View
{
    /// <summary>
    /// Décor de l'écran d'accueil : une grande planète qui tourne lentement dans le tiers droit,
    /// et de temps en temps un vaisseau qui traverse l'écran (devant, ou au loin derrière la planète).
    /// Suit la caméra du hub (qui dérive lentement). La planète est celle de la cinématique d'introduction,
    /// cuite une fois dans Blender (Tools/art/hub_planet.py) : deux images à charger, rien à calculer.
    /// </summary>
    public class HubDecor : MonoBehaviour
    {
        const float PlanetZ = -3f;       // devant la nébuleuse (z = 0)
        const float NearShipZ = -7.5f;   // vaisseaux qui passent devant la planète
        const float FarShipZ = -1f;      // vaisseaux lointains, cachés par la planète

        static readonly string[] ShipNames =
        {
            "vaisseau_corvette", "vaisseau_corvette_lourde", "vaisseau_destroyer", "vaisseau_destroyer_lourd",
            "vaisseau_amiral", "vaisseau_colon", "vaisseau_chasseur", "vaisseau_intercepteur", "vaisseau_super_chasseur",
        };

        Camera cam;
        Transform planetRoot, planet, halo;
        Material planetMat;
        float cloudOffset;

        class Flyby { public Transform root; public SpriteRenderer glow; public Vector3 velocity; public float life; public float phase; }
        readonly List<Flyby> flybys = new();
        float nextShip = 2.5f;

        public static HubDecor Create(Camera camera)
        {
            var go = new GameObject("HubDecor");
            DontDestroyOnLoad(go);
            var d = go.AddComponent<HubDecor>();
            d.cam = camera;
            d.Build();
            return d;
        }

        void Build()
        {
            // Aplatie en profondeur : invisible en vue orthographique, mais tient entre la caméra et la nébuleuse.
            planetRoot = new GameObject("Planet").transform;
            planetRoot.SetParent(transform, false);
            planetRoot.localScale = new Vector3(1, 1, 0.25f);

            var tilt = new GameObject("Tilt").transform;
            tilt.SetParent(planetRoot, false);
            tilt.localRotation = Quaternion.Euler(18f, 0f, -22f); // axe incliné, pôle nord un peu vers nous

            planet = new GameObject("Surface").transform;
            planet.SetParent(tilt, false);
            planet.gameObject.AddComponent<MeshFilter>().sharedMesh = SphereMesh(128, 64);
            var mr = planet.gameObject.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            planetMat = new Material(Shader.Find("GalacticTactics/Planet3D"));
            planetMat.SetTexture("_MainTex", Resources.Load<Texture2D>("Textures/hub_planete_surface"));
            planetMat.SetTexture("_Clouds", Resources.Load<Texture2D>("Textures/hub_planete_nuages"));
            mr.sharedMaterial = planetMat;

            // Halo d'atmosphère derrière la planète, décalé vers le soleil.
            var hg = new GameObject("Atmosphere");
            hg.transform.SetParent(transform, false);
            var sr = hg.AddComponent<SpriteRenderer>();
            sr.sprite = HaloSprite(256, 1f / 1.16f);
            sr.color = new Color(0.35f, 0.6f, 1f, 0.55f);
            sr.sortingOrder = -80;
            sr.sharedMaterial = ProceduralArt.SpriteMaterial;
            halo = hg.transform;
        }

        void LateUpdate()
        {
            if (cam == null) return;
            float halfH = cam.orthographicSize, halfW = halfH * cam.aspect;
            var c = cam.transform.position;
            transform.position = new Vector3(c.x, c.y, 0);

            // Planète : dans le tiers droit, assez grande pour équilibrer le menu.
            float radius = halfH * 0.6f;
            var centre = new Vector3(Mathf.Min(halfW * 0.5f, halfW - radius - halfH * 0.12f), -halfH * 0.04f, 0);
            planetRoot.localPosition = new Vector3(centre.x, centre.y, PlanetZ);
            planet.localScale = Vector3.one * radius;
            halo.localPosition = new Vector3(centre.x - radius * 0.035f, centre.y + radius * 0.015f, -0.5f);
            halo.localScale = Vector3.one * radius * 2f * 1.16f;

            float dt = Time.deltaTime;
            planet.Rotate(0f, -2.2f * dt, 0f, Space.Self); // un tour en ~2 min 45
            cloudOffset += 0.0018f * dt;
            planetMat.SetFloat("_CloudOffset", cloudOffset);

            UpdateShips(dt, halfW, halfH);
        }

        // ---------------- Vaisseaux de passage ----------------

        void UpdateShips(float dt, float halfW, float halfH)
        {
            nextShip -= dt;
            if (nextShip <= 0f)
            {
                nextShip = Random.Range(6f, 14f);
                SpawnShip(halfW, halfH);
            }

            for (int i = flybys.Count - 1; i >= 0; i--)
            {
                var f = flybys[i];
                f.life -= dt;
                f.root.localPosition += f.velocity * dt;
                if (f.glow != null)
                {
                    var g = f.glow.color;
                    g.a = 0.75f + 0.25f * Mathf.Sin(Time.time * 17f + f.phase);
                    f.glow.color = g;
                }
                if (f.life <= 0f)
                {
                    Destroy(f.root.gameObject);
                    flybys.RemoveAt(i);
                }
            }
        }

        void SpawnShip(float halfW, float halfH)
        {
            string name = ShipNames[Random.Range(0, ShipNames.Length)];
            bool far = Random.value < 0.4f;
            bool small = name.Contains("chasseur") || name.Contains("intercepteur");
            float size = (far ? Random.Range(0.7f, 1.1f) : Random.Range(1.8f, 2.8f)) * (small ? 0.6f : 1f);
            float speed = far ? Random.Range(1.6f, 2.6f) : Random.Range(4f, 6.5f);

            // Traverse tout l'écran, de gauche à droite ou l'inverse, avec une légère pente.
            bool leftToRight = Random.value < 0.5f;
            float margin = size + 2f;
            float y0 = Random.Range(-0.75f, 0.75f) * halfH;
            float y1 = Mathf.Clamp(y0 + Random.Range(-0.5f, 0.5f) * halfH, -0.85f * halfH, 0.85f * halfH);
            float z = far ? FarShipZ : NearShipZ;
            var from = new Vector3(leftToRight ? -halfW - margin : halfW + margin, y0, z);
            var to = new Vector3(leftToRight ? halfW + margin : -halfW - margin, y1, z);
            var dir = (to - from).normalized;

            var root = new GameObject("Flyby " + name).transform;
            root.SetParent(transform, false);
            root.localPosition = from;

            var hull = new GameObject("Hull").transform;
            hull.SetParent(root, false);
            // Avant du modèle = +Z, haut = +Y : vu de dessus et de trois quarts, légèrement incliné dans le virage.
            hull.localRotation = Quaternion.LookRotation(dir, Vector3.back) * Quaternion.Euler(-12f, 0f, (leftToRight ? 1 : -1) * 28f);
            var model = ShipModels.Spawn(name, hull, size, sortingOrder: far ? -70 : 40);
            if (model == null) { Destroy(root.gameObject); return; }

            // Lueur des réacteurs, à l'arrière.
            var gg = new GameObject("Engine");
            gg.transform.SetParent(root, false);
            gg.transform.localPosition = -dir * size * 0.5f;
            gg.transform.localScale = Vector3.one * size * 0.55f;
            var glow = gg.AddComponent<SpriteRenderer>();
            glow.sprite = ProceduralArt.Glow;
            glow.color = new Color(0.55f, 0.78f, 1f, 0.9f);
            glow.sortingOrder = far ? -69 : 41;
            glow.sharedMaterial = ProceduralArt.SpriteMaterial;

            flybys.Add(new Flyby
            {
                root = root, glow = glow, velocity = dir * speed,
                life = Vector3.Distance(from, to) / speed, phase = Random.value * 10f,
            });
        }

        void OnDisable()
        {
            // En quittant le hub, on ne garde pas de vaisseau à moitié passé.
            foreach (var f in flybys) if (f.root != null) Destroy(f.root.gameObject);
            flybys.Clear();
            nextShip = 2.5f;
        }

        // ---------------- Maillage et halo ----------------

        /// <summary>Sphère UV de rayon 1 (u autour de l'axe Y, v du pôle sud au pôle nord), faces vers l'extérieur.</summary>
        static Mesh SphereMesh(int lon, int lat)
        {
            var verts = new Vector3[(lon + 1) * (lat + 1)];
            var uvs = new Vector2[verts.Length];
            for (int j = 0; j <= lat; j++)
            {
                float v = (float)j / lat, theta = v * Mathf.PI;
                for (int i = 0; i <= lon; i++)
                {
                    float u = (float)i / lon, phi = u * Mathf.PI * 2f;
                    int k = j * (lon + 1) + i;
                    verts[k] = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), -Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                    uvs[k] = new Vector2(u, v);
                }
            }
            var tris = new int[lon * lat * 6];
            int t = 0;
            for (int j = 0; j < lat; j++)
            for (int i = 0; i < lon; i++)
            {
                int a = j * (lon + 1) + i, b = a + lon + 1, c = a + 1, d = b + 1;
                tris[t++] = a; tris[t++] = b; tris[t++] = c;
                tris[t++] = c; tris[t++] = b; tris[t++] = d;
            }
            var mesh = new Mesh { name = "PlanetSphere", vertices = verts, uv = uvs, triangles = tris };
            mesh.normals = verts; // sphère unité : la normale est la position
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Halo : plein jusqu'au bord de la planète (caché par elle), puis s'estompe vers l'extérieur.</summary>
        static Sprite HaloSprite(int size, float inner)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                float t = Mathf.Sqrt(dx * dx + dy * dy) / r;
                float a = t <= inner ? 1f : t >= 1f ? 0f : Mathf.Pow(1f - (t - inner) / (1f - inner), 2.6f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
