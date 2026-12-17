using System.Collections.Generic;
using GalacticTactics.Core;
using UnityEngine;

namespace GalacticTactics.View
{
    /// <summary>
    /// Vue 3D d'une colonie : relief naturel (plaines, lacs, chaînes de montagnes érodées) qui se prolonge au-delà
    /// de la carte (bordure en pointillés), eau, forêts,
    /// bâtiments 3D modélisés dans Blender, cycle jour / nuit. Caméra libre : déplacer, tourner, zoomer.
    /// Une unité = une case de la carte de la planète.
    /// </summary>
    public class ColonyView3D : MonoBehaviour
    {
        const int Margin = Relief.Margin;   // cases de paysage autour de la carte (assez pour ne jamais en voir le bord)
        const int Res = Relief.Res;         // sommets du terrain par case
        public const int Layer = 30; // calque réservé à la colonie : la caméra ne voit pas la galaxie (et inversement)
        const float WaterLevel = -0.12f;
        public const float MinDistance = 4f, MaxDistance = 46f;

        GameState s;
        StarData st;
        CosmeticDef buildingSkin; // skin de bâtiment équipé, pour les colonies du joueur (null sinon)
        PlanetSurface map;
        float c0;

        public Camera Cam { get; private set; }
        Light sun;
        Camera hiddenCamera;
        Transform objectsRoot, overlayRoot;
        Material ghostMat, frameMat;
        readonly Dictionary<string, Material> converted = new();
        readonly List<(Material mat, Color baseColor, int kind)> nightMats = new();
        GameObject ghost;
        BuildingType? ghostType;
        GameObject selectionFrame, ghostFrame;

        // Caméra
        Vector3 target;
        float yaw = -45f, distance = 13f;

        // Réglages de rendu remplacés pendant la vue (restaurés à la fermeture)
        float savedShadowDistance;
        ShadowResolution savedShadowResolution;
        int savedCascades;
        bool savedFog;
        ShadowQuality savedShadows;
        UnityEngine.Rendering.DefaultReflectionMode savedReflectionMode;
        Texture savedReflection;
        float savedReflectionIntensity;
        UnityEngine.Rendering.AmbientMode savedAmbient;
        Color savedAmbientLight;
        UnityEngine.Rendering.SphericalHarmonicsL2 savedProbe;

        float night;
        public float Night { get => night; set { night = Mathf.Clamp01(value); ApplyNight(); } }

        public static ColonyView3D Create(GameState s, StarData st)
        {
            var go = new GameObject("ColonyView3D");
            var v = go.AddComponent<ColonyView3D>();
            v.s = s;
            v.st = st;
            v.buildingSkin = st.ownerId == s.playerEmpireId ? Profile.Equipped(CosmeticCategory.BuildingSkin) : null;
            v.map = Surface.Get(s, st);
            v.c0 = v.map.Size * 0.5f;
            v.Build();
            return v;
        }

        // ---------------------------------------------------------------- Repères

        /// <summary>Point du sol pour des coordonnées de case (i vers la droite de la carte, j vers le bas).</summary>
        public Vector3 World(float i, float j, float y = 0f) => new(i - c0, y, c0 - j);

        public Vector3 FootprintCenter(Vector2Int at, int size, float y = 0f) => World(at.x + size * 0.5f, at.y + size * 0.5f, y);

        /// <summary>Case visée par un point de l'écran (coordonnées de case en réels).</summary>
        public bool ScreenToCell(Vector2 screen, out Vector2 cell)
        {
            var ray = Cam.ScreenPointToRay(screen);
            cell = default;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = -ray.origin.y / ray.direction.y;
            if (t < 0) return false;
            var p = ray.origin + ray.direction * t;
            cell = new Vector2(p.x + c0, c0 - p.z);
            return true;
        }

        // ---------------------------------------------------------------- Construction de la scène

        void Build()
        {
            hiddenCamera = Camera.main;
            if (hiddenCamera != null) hiddenCamera.enabled = false;

            savedShadowDistance = QualitySettings.shadowDistance;
            savedFog = RenderSettings.fog;
            savedAmbient = RenderSettings.ambientMode;
            savedAmbientLight = RenderSettings.ambientLight;
            savedProbe = RenderSettings.ambientProbe;
            savedShadowResolution = QualitySettings.shadowResolution;
            savedCascades = QualitySettings.shadowCascades;
            savedShadows = QualitySettings.shadows;
            savedReflectionMode = RenderSettings.defaultReflectionMode;
            savedReflection = RenderSettings.customReflectionTexture;
            savedReflectionIntensity = RenderSettings.reflectionIntensity;
            // Ombres douces et fines (bâtiments et arbres de la carte) : la distance suit le zoom (voir UpdateCamera),
            // pour garder des ombres nettes de près.
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.High;
            QualitySettings.shadowCascades = 2;
            QualitySettings.shadowCascade2Split = 0.3f;

            var camGo = new GameObject("ColonyCamera");
            camGo.transform.SetParent(transform, false);
            Cam = camGo.AddComponent<Camera>();
            Cam.fieldOfView = 38f;
            Cam.nearClipPlane = 0.1f;
            Cam.farClipPlane = 250f;
            Cam.depth = 5;
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.allowHDR = false;
            Cam.allowMSAA = true;
            Cam.cullingMask = 1 << Layer;

            var sunGo = new GameObject("Soleil");
            sunGo.transform.SetParent(transform, false);
            sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.8f;
            sun.shadowBias = 0.03f;
            sun.shadowNormalBias = 0.3f;
            sunGo.transform.rotation = Quaternion.Euler(52f, -60f, 0f);
            sun.cullingMask = 1 << Layer;

            ghostMat = new Material(Shader.Find("GalacticTactics/Ghost3D"));
            frameMat = new Material(Shader.Find("GalacticTactics/Ghost3D"));

            BuildTerrain();
            BuildBorder();
            objectsRoot = new GameObject("Objets").transform;
            objectsRoot.SetParent(transform, false);
            overlayRoot = new GameObject("Repères").transform;
            overlayRoot.SetParent(transform, false);
            selectionFrame = FrameObject("Sélection");
            ghostFrame = FrameObject("Emprise");

            target = World(map.Center.x + 1, map.Center.y + 1);
            UpdateCamera();
            RebuildObjects();
            ApplyNight();
        }

        void OnDestroy()
        {
            if (hiddenCamera != null) hiddenCamera.enabled = true;
            QualitySettings.shadowDistance = savedShadowDistance;
            QualitySettings.shadowResolution = savedShadowResolution;
            QualitySettings.shadowCascades = savedCascades;
            QualitySettings.shadows = savedShadows;
            RenderSettings.defaultReflectionMode = savedReflectionMode;
            RenderSettings.customReflectionTexture = savedReflection;
            RenderSettings.reflectionIntensity = savedReflectionIntensity;
            if (skyCube != null) Destroy(skyCube);
            RenderSettings.fog = savedFog;
            RenderSettings.ambientMode = savedAmbient;
            RenderSettings.ambientLight = savedAmbientLight;
            RenderSettings.ambientProbe = savedProbe;
        }

        // ---------------------------------------------------------------- Terrain

        bool Snowy => map.Biome is Biome.Tempere or Biome.Glace;

        void BuildTerrain()
        {
            int n = map.Size;
            int cells = n + 2 * Margin;
            int V = Relief.Side(n);
            var h = map.Heights;
            float U(int a) => a / (float)Res - Margin;

            // Maillage.
            var verts = new Vector3[V * V];
            var cols = new Color[V * V];
            for (int b = 0; b < V; b++)
            for (int a = 0; a < V; a++)
                verts[b * V + a] = World(U(a), U(b), h[b * V + a]);
            var tris = new int[(V - 1) * (V - 1) * 6];
            int ti = 0;
            for (int b = 0; b < V - 1; b++)
            for (int a = 0; a < V - 1; a++)
            {
                int i0 = b * V + a, i1 = i0 + 1, i2 = i0 + V, i3 = i2 + 1;
                tris[ti++] = i0; tris[ti++] = i1; tris[ti++] = i2;
                tris[ti++] = i1; tris[ti++] = i3; tris[ti++] = i2;
            }
            var mesh = new Mesh { name = "Terrain", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            var normals = mesh.normals;

            float snowLine = map.Biome == Biome.Glace ? 0.4f : 3.2f;
            for (int k = 0; k < verts.Length; k++)
            {
                float y = verts[k].y;
                float slope = 1f - normals[k].y;
                float rock = Mathf.Clamp01((slope - 0.22f) * 4f) + Mathf.Clamp01((y - 1.2f) * 0.6f);
                float snow = Snowy ? Mathf.Clamp01((y - snowLine) * 1.5f) * Mathf.Clamp01(1.2f - slope * 2.2f) : 0f;
                float sand = y < -0.02f ? Mathf.Clamp01(-y * 5f) : 0f;
                if (map.Biome == Biome.Glace) { snow = Mathf.Max(snow, 0.35f * Mathf.Clamp01(1f - slope * 2f)); }
                rock = Mathf.Clamp01(rock) * (1 - snow);
                float ground = Mathf.Clamp01(1f - rock - snow - sand);
                cols[k] = new Color(ground, rock, snow, sand);
            }
            mesh.colors = cols;
            // UV = position au sol : le shader en tire le relief fin (tangentes alignées sur x et z).
            var uvs = new Vector2[verts.Length];
            for (int k = 0; k < verts.Length; k++) uvs[k] = new Vector2(verts[k].x, verts[k].z);
            mesh.uv = uvs;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            var go = new GameObject("Terrain");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var tm = new Material(Shader.Find("GalacticTactics/Terrain3D"));
            string key = Surface.BiomeKey(map.Biome);
            tm.SetTexture("_Tex0", Resources.Load<Texture2D>("Textures/sol_" + key));
            tm.SetTexture("_Tex1", Resources.Load<Texture2D>("Textures/roche_" + key));
            tm.SetTexture("_Tex2", Resources.Load<Texture2D>("Textures/neige"));
            tm.SetTexture("_Tex3", Resources.Load<Texture2D>(map.Biome == Biome.Lave ? "Textures/roche_lave" : "Textures/sable"));
            tm.SetFloat("_Scale0", 0.5f);
            tm.SetFloat("_Scale1", 0.3f);
            mr.sharedMaterial = tm;
            mr.receiveShadows = true;

            // Plan d'eau (ou de lave) sur toute la vallée.
            if (HasWater())
            {
                var water = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(water.GetComponent<Collider>());
                water.name = "Eau";
                water.transform.SetParent(transform, false);
                water.transform.position = World(n * 0.5f, n * 0.5f, WaterLevel);
                water.transform.rotation = Quaternion.Euler(90, 0, 0);
                water.transform.localScale = new Vector3(cells, cells, 1);
                var wm = new Material(Shader.Find("GalacticTactics/Water3D"));
                wm.SetTexture("_Tex", Resources.Load<Texture2D>("Textures/eau_" + key));
                ConfigureWater(wm);
                var wr = water.GetComponent<MeshRenderer>();
                wr.sharedMaterial = wm;
                wr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        /// <summary>Hauteur du terrain sous un point (coordonnées de case en réels).</summary>
        public float HeightAt(float i, float j) => map.HeightAt(i, j);

        /// <summary>Bordure de la carte : rectangle en pointillés posé sur le relief.</summary>
        void BuildBorder()
        {
            const float dash = 0.6f, gap = 0.4f, w = 0.14f, lift = 0.07f, step = 0.12f;
            int n = map.Size;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            // Les quatre côtés, parcourus dans le même sens (de coin à coin).
            var sides = new[] { (new Vector2(0, 0), new Vector2(1, 0)), (new Vector2(n, 0), new Vector2(0, 1)),
                                (new Vector2(n, n), new Vector2(-1, 0)), (new Vector2(0, n), new Vector2(0, -1)) };
            foreach (var (start, dir) in sides)
            {
                var side = new Vector2(-dir.y, dir.x) * (w * 0.5f);
                for (float t0 = 0; t0 < n; t0 += dash + gap)
                {
                    float t1 = Mathf.Min(t0 + dash, n);
                    int first = verts.Count;
                    int steps = Mathf.Max(1, Mathf.CeilToInt((t1 - t0) / step));
                    for (int k = 0; k <= steps; k++)
                    {
                        var p = start + dir * Mathf.Lerp(t0, t1, k / (float)steps);
                        float y = Mathf.Max(HeightAt(p.x, p.y), WaterLevel) + lift;
                        verts.Add(World(p.x - side.x, p.y - side.y, y));
                        verts.Add(World(p.x + side.x, p.y + side.y, y));
                        if (k == 0) continue;
                        int b = first + (k - 1) * 2;
                        tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                        tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
                    }
                }
            }
            var mesh = new Mesh { name = "Bordure", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            var go = new GameObject("Bordure");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            borderMat = new Material(Shader.Find("GalacticTactics/Ghost3D")) { color = new Color(1f, 0.95f, 0.7f, 1f) };
            mr.sharedMaterial = borderMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        Material borderMat;

        /// <summary>Place tout le contenu de la vue sur son calque.</summary>
        void Isolate(Transform t)
        {
            t.gameObject.layer = Layer;
            foreach (Transform c in t) Isolate(c);
        }

        bool HasWater()
        {
            foreach (var y in map.Heights) if (y < WaterLevel) return true;
            return false;
        }

        void ConfigureWater(Material wm)
        {
            switch (map.Biome)
            {
                case Biome.Lave:
                    wm.SetColor("_Color", new Color(1f, 0.42f, 0.08f, 1f));
                    wm.SetColor("_Deep", new Color(0.35f, 0.05f, 0.01f, 1f));
                    wm.SetFloat("_Emission", 1.6f);
                    wm.SetFloat("_Smooth", 0.3f);
                    break;
                case Biome.Glace:
                    wm.SetColor("_Color", new Color(0.75f, 0.88f, 0.95f, 0.92f));
                    wm.SetColor("_Deep", new Color(0.5f, 0.7f, 0.85f, 0.95f));
                    wm.SetFloat("_Smooth", 0.8f);
                    break;
                case Biome.Cristal:
                    wm.SetColor("_Color", new Color(0.32f, 0.18f, 0.45f, 0.85f));
                    wm.SetColor("_Deep", new Color(0.1f, 0.03f, 0.18f, 0.94f));
                    wm.SetFloat("_Emission", 0.08f);
                    break;
                case Biome.Desert:
                    wm.SetColor("_Color", new Color(0.12f, 0.5f, 0.5f, 0.8f));
                    wm.SetColor("_Deep", new Color(0.02f, 0.18f, 0.22f, 0.92f));
                    break;
                default:
                    wm.SetColor("_Color", new Color(0.1f, 0.32f, 0.42f, 0.78f));
                    wm.SetColor("_Deep", new Color(0.01f, 0.07f, 0.14f, 0.93f));
                    break;
            }
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }

        // ---------------------------------------------------------------- Objets

        /// <summary>Reconstruit bâtiments, chantiers et forêts (après une construction ou une démolition).</summary>
        public void RebuildObjects()
        {
            foreach (Transform c in objectsRoot) Destroy(c.gameObject);
            buildingObjects.Clear();
            stationTurrets.Clear();

            for (int i = 0; i < st.buildings.Count && i < st.buildingTiles.Count; i++)
            {
                var def = GameConfig.Buildings[st.buildings[i]];
                var go = Spawn("bat_" + def.Sprite, FootprintCenter(st.buildingTiles[i], def.Tiles, SlabTop), objectsRoot);
                if (go != null)
                {
                    go.name = def.Name;
                    AddSmoke(go);
                }
                buildingObjects[i] = go;
                // Station de défense : la tourelle est un modèle à part, pour qu'elle puisse pivoter pendant un combat.
                if (def.Type == BuildingType.StationDefense)
                {
                    var turret = Spawn(StationTurretModel, FootprintCenter(st.buildingTiles[i], def.Tiles, SlabTop + StationTurretHeight), objectsRoot, 180f);
                    if (turret != null) stationTurrets[i] = turret.transform;
                }
            }
            foreach (var q in st.queue)
            {
                if (!q.isBuilding || q.tileX < 0) continue;
                var def = GameConfig.Buildings[q.building];
                Spawn("bat_construction" + def.Size, FootprintCenter(new Vector2Int(q.tileX, q.tileY), def.Tiles, SlabTop), objectsRoot);
            }
            BuildSlabs();
            BuildDecor();
            Isolate(transform);
            ApplyNight();
        }

        Material slabMat;
        public const float SlabTop = 0.03f; // dessus de la dalle : les bâtiments y sont posés

        /// <summary>Tourelle des stations de défense (modèle à part, posé sur le socle) et hauteur de son pivot au-dessus de la dalle.</summary>
        public const string StationTurretModel = "Blindes/tourelle_defense";
        public const float StationTurretHeight = 0.3f;
        readonly Dictionary<int, GameObject> buildingObjects = new();
        readonly Dictionary<int, Transform> stationTurrets = new();

        /// <summary>Modèle 3D du bâtiment n° index de la planète (null s'il n'y en a pas).</summary>
        public GameObject BuildingObject(int index) => buildingObjects.TryGetValue(index, out var go) ? go : null;

        /// <summary>Tourelle de la station de défense n° index (null s'il n'y en a pas).</summary>
        public Transform StationTurret(int index) => stationTurrets.TryGetValue(index, out var t) ? t : null;

        /// <summary>
        /// Dalle de béton sous chaque bâtiment et chantier, sur toute son emprise : des bâtiments collés
        /// ont des dalles qui se rejoignent et forment un seul parvis.
        /// </summary>
        void BuildSlabs()
        {
            const float top = SlabTop, bottom = -0.06f;
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var tris = new List<int>();
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                int k = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                for (int t = 0; t < 4; t++) normals.Add(n);
                tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
                tris.Add(k); tris.Add(k + 2); tris.Add(k + 3);
            }
            void Slab(Vector2Int at, int size)
            {
                float i0 = at.x, j0 = at.y, i1 = at.x + size, j1 = at.y + size;
                // World(i, j) : x = i, z = -j. Faces orientées vers l'extérieur.
                Face(World(i0, j0, top), World(i1, j0, top), World(i1, j1, top), World(i0, j1, top), Vector3.up);
                Face(World(i0, j0, bottom), World(i1, j0, bottom), World(i1, j0, top), World(i0, j0, top), Vector3.forward);
                Face(World(i1, j1, bottom), World(i0, j1, bottom), World(i0, j1, top), World(i1, j1, top), Vector3.back);
                Face(World(i0, j1, bottom), World(i0, j0, bottom), World(i0, j0, top), World(i0, j1, top), Vector3.left);
                Face(World(i1, j0, bottom), World(i1, j1, bottom), World(i1, j1, top), World(i1, j0, top), Vector3.right);
            }
            for (int i = 0; i < st.buildings.Count && i < st.buildingTiles.Count; i++)
                Slab(st.buildingTiles[i], GameConfig.Buildings[st.buildings[i]].Tiles);
            foreach (var q in st.queue)
                if (q.isBuilding && q.tileX >= 0) Slab(new Vector2Int(q.tileX, q.tileY), GameConfig.Buildings[q.building].Tiles);
            if (verts.Count == 0) return;

            var mesh = new Mesh { name = "Dalles", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            var go = new GameObject("Dalles");
            go.transform.SetParent(objectsRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (slabMat == null)
            {
                slabMat = new Material(Shader.Find("GalacticTactics/Building3D")) { color = new Color(0.72f, 0.72f, 0.70f) };
                slabMat.SetFloat("_Glossiness", 0.15f);
                slabMat.SetFloat("_Metallic", 0f);
            }
            mr.sharedMaterial = slabMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        GameObject Spawn(string model, Vector3 pos, Transform parent, float rotY = 0f, float scale = 1f)
        {
            var prefab = Resources.Load<GameObject>("Models/" + model);
            if (prefab == null) return null;
            var go = Instantiate(prefab, parent);
            Place(go.transform, prefab.transform, pos, rotY, scale);
            var baked = BakedMaterial(model);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                if (IsSmokeMarker(r.transform)) { r.enabled = false; continue; }
                var mats = r.sharedMaterials;
                for (int k = 0; k < mats.Length; k++) mats[k] = Skinned(baked != null ? baked : Convert(mats[k]));
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            return go;
        }

        readonly Dictionary<Material, Material> skinnedMats = new();

        /// <summary>
        /// Skin de bâtiment du joueur (ses colonies seulement) : copie recolorée du matériau. Les lumières de nuit,
        /// le verre et les matériaux transparents gardent leurs couleurs.
        /// </summary>
        Material Skinned(Material m)
        {
            if (buildingSkin == null || m == null) return m;
            if (skinnedMats.TryGetValue(m, out var s)) return s;
            s = m;
            if (m.HasProperty("_Tint"))
            {
                s = new Material(m) { name = m.name + " " + buildingSkin.Id };
                s.SetColor("_Tint", new Color(buildingSkin.Primary.r, buildingSkin.Primary.g, buildingSkin.Primary.b, 0.65f));
                s.SetColor("_Warm", Color.Lerp(new Color(1f, 0.74f, 0.45f), buildingSkin.Secondary, 0.6f));
            }
            else if (m.shader.name == "GalacticTactics/Building3D" && !nightMats.Exists(x => x.mat == m) && !m.name.ToLowerInvariant().StartsWith("vitre"))
            {
                var col = m.color;
                float lum = col.r * 0.3f + col.g * 0.59f + col.b * 0.11f;
                s = new Material(m) { name = m.name + " " + buildingSkin.Id };
                s.color = Color.Lerp(col, buildingSkin.Primary * (lum * 1.6f), 0.65f);
            }
            skinnedMats[m] = s;
            return s;
        }

        /// <summary>
        /// Pose un modèle : la racine d'un FBX à un seul objet garde la position, la rotation et l'échelle
        /// de cet objet dans Blender ; on les compose avec la pose voulue au lieu de les écraser.
        /// </summary>
        static void Place(Transform t, Transform src, Vector3 pos, float rotY, float scale)
        {
            var rot = Quaternion.Euler(0, rotY, 0);
            t.rotation = rot * src.localRotation;
            t.localScale = src.localScale * scale;
            t.position = pos + rot * (src.localPosition * scale);
        }

        readonly Dictionary<string, Material> bakedMats = new();

        /// <summary>Matériau aux textures cuites dans Blender (bâtiments), s'il existe.</summary>
        Material BakedMaterial(string model)
        {
            if (bakedMats.TryGetValue(model, out var m)) return m;
            var a = Resources.Load<Texture2D>("Textures/Batiments/" + model + "_a");
            var b = Resources.Load<Texture2D>("Textures/Batiments/" + model + "_b");
            if (a != null && b != null)
            {
                m = new Material(Shader.Find("GalacticTactics/BuildingBaked3D")) { name = model };
                m.SetTexture("_MainTex", a);
                m.SetTexture("_DataTex", b);
            }
            bakedMats[model] = m;
            return m;
        }

        /// <summary>Matériau importé de Blender → matériau du jeu (partagé entre tous les exemplaires).</summary>
        Material Convert(Material src)
        {
            if (src == null) return null;
            if (converted.TryGetValue(src.name, out var m)) return m;
            string n = src.name.ToLowerInvariant();
            var col = src.HasProperty("_Color") ? src.color : Color.white;
            bool transparent = n.StartsWith("champ") || n.StartsWith("fumee") || n.StartsWith("vapeur") || n.StartsWith("serre");
            if (transparent)
            {
                m = new Material(Shader.Find("GalacticTactics/Ghost3D"));
                float a = n.StartsWith("champ") ? 0.16f : n.StartsWith("serre") ? 0.35f : 0.45f;
                m.color = new Color(col.r, col.g, col.b, a);
            }
            else
            {
                m = new Material(Shader.Find("GalacticTactics/Building3D"));
                col.a = 1f;
                m.color = col;
                float gloss = src.HasProperty("_Glossiness") ? src.GetFloat("_Glossiness") : 0.3f;
                float metal = src.HasProperty("_Metallic") ? src.GetFloat("_Metallic") : 0f;
                bool glass = n.StartsWith("vitre");
                m.SetFloat("_Glossiness", glass ? 0.93f : Mathf.Clamp(gloss, 0.05f, 0.75f));
                m.SetFloat("_Metallic", glass ? 0.2f : metal);
                m.SetFloat("_Grime", glass || n.StartsWith("lampe") || n.StartsWith("neon") ? 0f : 0.14f);
                int kind = n.StartsWith("vitre_eclairee") ? 1
                    : n.StartsWith("lampe") ? 2
                    : n.StartsWith("neon") ? 3
                    : n.StartsWith("braise") || n.StartsWith("lave") || n.StartsWith("cristal") ? 4
                    : 0;
                if (kind != 0) nightMats.Add((m, col, kind));
            }
            m.name = src.name;
            converted[src.name] = m;
            return m;
        }

        // ---------------------------------------------------------------- Décors (instanciation GPU)
        // Des milliers d'arbres et de rochers : aucun GameObject, chaque morceau de modèle est dessiné
        // en quelques appels (1023 exemplaires par appel), sans ombre portée (la colonie est vue de nuit).

        /// <summary>Morceau d'un modèle de décor : maillage, sous-maillage, matériau et position dans le modèle.</summary>
        struct DecorPart { public Mesh mesh; public int sub; public Material mat; public Matrix4x4 local; }

        /// <summary>Un morceau et toutes ses positions, par paquets de 1023 (limite d'un appel de dessin).</summary>
        class DecorBatch
        {
            public DecorPart part;
            public bool instanced;
            public bool shadows; // seuls les arbres de la carte portent une ombre (le paysage lointain non : trop coûteux)
            public readonly List<Matrix4x4[]> chunks = new();
            public int last; // exemplaires dans le dernier paquet

            public void Add(Matrix4x4 m)
            {
                if (chunks.Count == 0 || last == 1023) { chunks.Add(new Matrix4x4[1023]); last = 0; }
                chunks[chunks.Count - 1][last++] = m;
            }
        }

        readonly Dictionary<string, DecorPart[]> decorModels = new();
        readonly List<(string model, Matrix4x4 m)> outerDecor = new(); // paysage hors de la carte : calculé une seule fois
        readonly List<DecorBatch> decorBatches = new();

        DecorPart[] DecorParts(string model)
        {
            if (decorModels.TryGetValue(model, out var parts)) return parts;
            var list = new List<DecorPart>();
            var prefab = Resources.Load<GameObject>("Models/" + model);
            if (prefab != null)
            {
                var baked = BakedMaterial(model);
                foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr == null || mf.sharedMesh == null) continue;
                    var mats = mr.sharedMaterials;
                    for (int k = 0; k < mf.sharedMesh.subMeshCount && mats.Length > 0; k++)
                    {
                        var mat = baked != null ? baked : Convert(mats[Mathf.Min(k, mats.Length - 1)]);
                        if (mat == null) continue;
                        // Position du morceau dans le modèle (racine comprise) : même pose que Place().
                        list.Add(new DecorPart { mesh = mf.sharedMesh, sub = k, mat = mat, local = mf.transform.localToWorldMatrix });
                    }
                }
            }
            parts = list.ToArray();
            decorModels[model] = parts;
            return parts;
        }

        static (string, Matrix4x4) Decor(string model, Vector3 pos, float rotY, float scale) =>
            (model, Matrix4x4.TRS(pos, Quaternion.Euler(0, rotY, 0), Vector3.one * scale));

        /// <summary>Nombre pseudo-aléatoire stable par case : les forêts ne bougent pas quand on construit.</summary>
        System.Random TileRandom(int i, int j) => new(st.id * 7919 + j * 4099 + i * 131 + 7);

        void BuildDecor()
        {
            string key = Surface.BiomeKey(map.Biome);
            if (outerDecor.Count == 0) BuildOuterDecor(key);
            var items = new List<(string model, Matrix4x4 m)>();

            var occupied = Surface.Occupied(st);
            for (int j = 0; j < map.Size; j++)
            for (int i = 0; i < map.Size; i++)
            {
                if (map.At(i, j) != TileKind.Sol) continue;
                int d = map.DecorAt(i, j);
                if (d == 0 || occupied.Contains(new Vector2Int(i, j))) continue;
                var rnd = TileRandom(i, j);
                if (d == PlanetSurface.DecorForet)
                {
                    int count = 3 + rnd.Next(3);
                    for (int t = 0; t < count; t++)
                    {
                        var p = World(i + 0.15f + (float)rnd.NextDouble() * 0.7f, j + 0.15f + (float)rnd.NextDouble() * 0.7f);
                        items.Add(Decor($"arbre_{key}_{rnd.Next(3)}", p, (float)rnd.NextDouble() * 360f, 0.75f + (float)rnd.NextDouble() * 0.5f));
                    }
                }
                else if (d == PlanetSurface.DecorRocher || d == PlanetSurface.DecorCratere)
                {
                    items.Add(Decor("rocher_" + key, World(i + 0.5f, j + 0.5f), (float)rnd.NextDouble() * 360f, d == PlanetSurface.DecorRocher ? 1.2f : 0.7f));
                }
            }

            // Regroupement par morceau de modèle.
            decorBatches.Clear();
            var byPart = new Dictionary<(Mesh, int, Material, bool), DecorBatch>();
            void Batch(List<(string model, Matrix4x4 m)> list, bool shadows)
            {
                foreach (var (model, m) in list)
                foreach (var p in DecorParts(model))
                {
                    if (!byPart.TryGetValue((p.mesh, p.sub, p.mat, shadows), out var b))
                    {
                        b = new DecorBatch { part = p, shadows = shadows, instanced = SystemInfo.supportsInstancing && p.mat.shader.name.StartsWith("GalacticTactics/Building") };
                        if (b.instanced) p.mat.enableInstancing = true;
                        byPart[(p.mesh, p.sub, p.mat, shadows)] = b;
                        decorBatches.Add(b);
                    }
                    b.Add(m * p.local);
                }
            }
            Batch(items, true);
            Batch(outerDecor, false);
        }

        void LateUpdate()
        {
            if (Cam == null) return;
            foreach (var b in decorBatches)
            for (int c = 0; c < b.chunks.Count; c++)
            {
                int count = c == b.chunks.Count - 1 ? b.last : b.chunks[c].Length;
                if (b.instanced)
                    Graphics.DrawMeshInstanced(b.part.mesh, b.part.sub, b.part.mat, b.chunks[c], count, null,
                        b.shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off, true, Layer, Cam);
                else
                    for (int k = 0; k < count; k++)
                        Graphics.DrawMesh(b.part.mesh, b.chunks[c][k], b.part.mat, Layer, Cam, b.part.sub, null, b.shadows, true);
            }
        }

        /// <summary>Forêts et rochers hors de la carte : le paysage continue jusqu'à l'horizon.</summary>
        void BuildOuterDecor(string key)
        {
            var rnd = new System.Random(st.id * 31 + 7);
            var fn = new FastNoiseLite(st.id * 131 + 17);
            fn.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
            fn.SetFractalType(FastNoiseLite.FractalType.FBm);
            fn.SetFractalOctaves(3);
            fn.SetFrequency(0.09f);
            bool barren = map.Biome is Biome.Lave or Biome.Roche;
            const int Ring = 12;
            for (int j = -Ring; j < map.Size + Ring; j++)
            for (int i = -Ring; i < map.Size + Ring; i++)
            {
                if (map.Inside(i, j)) continue;
                float y = HeightAt(i + 0.5f, j + 0.5f);
                if (y < WaterLevel + 0.08f || y > 1.4f) continue;
                float f = fn.GetNoise(i, j);
                if (!barren && f > 0.18f)
                {
                    int count = 1 + rnd.Next(2);
                    for (int t = 0; t < count; t++)
                    {
                        float pi = i + 0.15f + (float)rnd.NextDouble() * 0.7f, pj = j + 0.15f + (float)rnd.NextDouble() * 0.7f;
                        outerDecor.Add(Decor($"arbre_{key}_{rnd.Next(3)}", World(pi, pj, HeightAt(pi, pj) - 0.03f),
                            (float)rnd.NextDouble() * 360f, 0.8f + (float)rnd.NextDouble() * 0.5f));
                    }
                }
                else if (rnd.NextDouble() < (barren ? 0.05 : 0.015))
                {
                    outerDecor.Add(Decor("rocher_" + key, World(i + 0.5f, j + 0.5f, y - 0.05f), (float)rnd.NextDouble() * 360f,
                        0.8f + (float)rnd.NextDouble() * 0.8f));
                }
            }
        }

        // ---------------------------------------------------------------- Sélection et placement

        GameObject FrameObject(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(overlayRoot, false);
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = new Material(frameMat);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return go;
        }

        void ShapeFrame(GameObject go, Vector2Int at, int size, Color color)
        {
            const float w = 0.06f, y = 0.05f;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            void Quad(float i0, float j0, float i1, float j1)
            {
                int b = verts.Count;
                verts.Add(World(i0, j0, y)); verts.Add(World(i1, j0, y)); verts.Add(World(i1, j1, y)); verts.Add(World(i0, j1, y));
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
            }
            float x0 = at.x, y0 = at.y, x1 = at.x + size, y1 = at.y + size;
            Quad(x0, y0, x1, y0 + w);
            Quad(x0, y1 - w, x1, y1);
            Quad(x0, y0, x0 + w, y1);
            Quad(x1 - w, y0, x1, y1);
            var mf = go.GetComponent<MeshFilter>();
            if (mf.sharedMesh == null) mf.sharedMesh = new Mesh();
            mf.sharedMesh.Clear();
            mf.sharedMesh.SetVertices(verts);
            mf.sharedMesh.SetTriangles(tris, 0);
            mf.sharedMesh.RecalculateNormals();
            go.GetComponent<MeshRenderer>().sharedMaterial.color = color;
            go.SetActive(true);
        }

        public void ShowSelection(Vector2Int? at, int size)
        {
            if (at == null) { selectionFrame.SetActive(false); return; }
            ShapeFrame(selectionFrame, at.Value, size, new Color(0.45f, 0.85f, 1f, 0.95f));
        }

        public void ShowGhost(BuildingType? type, Vector2Int at, bool ok)
        {
            if (type == null)
            {
                if (ghost != null) Destroy(ghost);
                ghost = null;
                ghostType = null;
                ghostFrame.SetActive(false);
                return;
            }
            var def = GameConfig.Buildings[type.Value];
            if (ghostType != type)
            {
                if (ghost != null) Destroy(ghost);
                var prefab = Resources.Load<GameObject>("Models/bat_" + def.Sprite);
                ghost = prefab != null ? Instantiate(prefab, overlayRoot) : null;
                ghostType = type;
                if (ghost != null) Isolate(ghost.transform);
                if (ghost != null)
                    foreach (var r in ghost.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (IsSmokeMarker(r.transform)) { r.enabled = false; continue; }
                        var mats = new Material[r.sharedMaterials.Length];
                        for (int k = 0; k < mats.Length; k++) mats[k] = ghostMat;
                        r.sharedMaterials = mats;
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
            }
            var color = ok ? new Color(0.4f, 1f, 0.55f, 0.5f) : new Color(1f, 0.35f, 0.3f, 0.5f);
            ghostMat.color = color;
            if (ghost != null)
            {
                var src = Resources.Load<GameObject>("Models/bat_" + def.Sprite);
                Place(ghost.transform, src.transform, FootprintCenter(at, def.Tiles, 0.01f), 0f, 1f);
            }
            ShapeFrame(ghostFrame, at, def.Tiles, new Color(color.r, color.g, color.b, 0.95f));
        }

        // ---------------------------------------------------------------- Fumée (particules)
        // Les modèles portent des repères (objets « fumee_N » ou « vapeur_N », exportés par blender_export.py) :
        // le repère est caché et remplacé par un panache de particules qui monte et se disperse au vent.

        Material smokeMat;
        static readonly Vector3 Wind = new(0.35f, 0f, 0.12f);

        static bool IsSmokeMarker(Transform t) => t.name.StartsWith("fumee") || t.name.StartsWith("vapeur");

        void AddSmoke(GameObject building)
        {
            foreach (var r in building.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!IsSmokeMarker(r.transform)) continue;
                var at = r.bounds.center; // centre du repère, quels que soient les axes de l'import
                SmokePlume(building.transform, at, r.transform.name.StartsWith("vapeur"));
            }
        }

        void SmokePlume(Transform parent, Vector3 at, bool steam)
        {
            if (smokeMat == null)
            {
                smokeMat = new Material(Shader.Find("GalacticTactics/Smoke3D")) { name = "Fumée" };
                smokeMat.mainTexture = PuffTexture();
                ApplyNight();
            }
            var go = new GameObject(steam ? "Vapeur" : "Fumée");
            go.transform.SetParent(parent, false);
            go.transform.position = at;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f); // le cône émet vers le haut

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 5f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = steam ? new ParticleSystem.MinMaxCurve(6f, 8f) : new ParticleSystem.MinMaxCurve(5f, 7f);
            main.startSpeed = steam ? new ParticleSystem.MinMaxCurve(0.35f, 0.5f) : new ParticleSystem.MinMaxCurve(0.25f, 0.4f);
            main.startSize = steam ? new ParticleSystem.MinMaxCurve(0.45f, 0.65f) : new ParticleSystem.MinMaxCurve(0.15f, 0.25f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = steam ? new Color(0.96f, 0.96f, 0.97f, 0.55f) : new Color(0.42f, 0.4f, 0.39f, 0.6f);
            main.maxParticles = 80;
            main.gravityModifier = steam ? -0.01f : -0.02f;

            var emission = ps.emission;
            emission.rateOverTime = steam ? 7f : 6f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = steam ? 12f : 8f;
            shape.radius = steam ? 0.22f : 0.04f;

            // Le vent pousse le panache, qui ralentit en montant.
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(Wind.x * 0.6f, Wind.x);
            vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(Wind.z * 0.6f, Wind.z);
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 0.6f;
            limit.dampen = 0.08f;

            // Les volutes grossissent et s'effacent.
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.4f, 1.6f), new Keyframe(1f, steam ? 3.2f : 3.6f)));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.55f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.12f;
            noise.frequency = 0.4f;
            noise.scrollSpeed = 0.2f;

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = smokeMat;
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.sortMode = ParticleSystemSortMode.Distance;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.maxParticleSize = 2f;
            ps.Play();
        }

        /// <summary>Volute de fumée : disque très doux aux bords irréguliers (bruit), blanc, opacité en alpha.</summary>
        static Texture2D PuffTexture()
        {
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "Volute", wrapMode = TextureWrapMode.Clamp };
            var fn = new FastNoiseLite(7);
            fn.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
            fn.SetFractalType(FastNoiseLite.FractalType.FBm);
            fn.SetFractalOctaves(4);
            fn.SetFrequency(0.08f);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2 - 1, dy = (y + 0.5f) / N * 2 - 1;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float n = fn.GetNoise(x, y) * 0.5f + 0.5f;
                float a = Mathf.Clamp01(1f - d / (0.6f + 0.4f * n));
                a = a * a * (3 - 2 * a) * Mathf.Lerp(0.55f, 1f, n);
                px[y * N + x] = new Color(1, 1, 1, a);
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        // ---------------------------------------------------------------- Jour et nuit

        void ApplyNight()
        {
            if (sun == null) return;
            float n = night;
            var daySky = SkyColor();
            var nightSky = new Color(0.02f, 0.03f, 0.07f);
            var sky = Color.Lerp(daySky, nightSky, n);
            Cam.backgroundColor = sky;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = sky;
            RenderSettings.fogStartDistance = 34f + distance * 0.4f;
            RenderSettings.fogEndDistance = 80f + distance * 0.8f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.55f, 0.62f, 0.75f), new Color(0.06f, 0.08f, 0.16f), n);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.42f, 0.44f, 0.46f), new Color(0.04f, 0.05f, 0.09f), n);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.22f, 0.2f, 0.18f), new Color(0.02f, 0.02f, 0.04f), n);
            // Lumière d'ambiance réellement appliquée (sans ciel, la sonde d'ambiance doit être remplie à la main).
            var sh = new UnityEngine.Rendering.SphericalHarmonicsL2();
            sh.AddAmbientLight(RenderSettings.ambientEquatorColor);
            sh.AddDirectionalLight(Vector3.up, (RenderSettings.ambientSkyColor - RenderSettings.ambientEquatorColor) * 1.2f, 1f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Custom;
            RenderSettings.ambientProbe = sh;
            UpdateSkyReflection(sky, RenderSettings.ambientSkyColor, RenderSettings.ambientGroundColor);
            sun.intensity = Mathf.Lerp(1.25f, 0.22f, n);
            sun.color = Color.Lerp(new Color(1f, 0.95f, 0.86f), new Color(0.55f, 0.65f, 1f), n);
            sun.shadowStrength = Mathf.Lerp(0.8f, 0.35f, n);

            var warm = new Color(1f, 0.72f, 0.42f);
            foreach (var (m, baseColor, kind) in nightMats)
            {
                Color e = kind switch
                {
                    1 => warm * (1.8f * n),
                    2 => baseColor * (3f * n),
                    3 => baseColor * (0.25f + 2f * n),
                    _ => baseColor * 1.4f,
                };
                m.SetColor("_EmissionColor", e);
            }
            foreach (var bm in bakedMats.Values) if (bm != null) bm.SetFloat("_Night", n);
            foreach (var sm in skinnedMats.Values) if (sm.HasProperty("_Night")) sm.SetFloat("_Night", n);
            // Fumée éclairée par le ciel : claire le jour, bleutée et sombre la nuit (un peu de lueur de la ville).
            if (smokeMat != null) smokeMat.SetColor("_Tint", Color.Lerp(new Color(1f, 0.98f, 0.95f), new Color(0.24f, 0.26f, 0.34f), n));
        }

        Cubemap skyCube;

        /// <summary>
        /// Reflets du ciel (vitres, carrosseries, métal) : sans ciel dans la scène, Unity n'a rien à refléter
        /// et les surfaces brillantes paraissent noires. Petit dégradé ciel / horizon / sol calculé ici.
        /// </summary>
        void UpdateSkyReflection(Color horizon, Color zenith, Color ground)
        {
            const int N = 16;
            if (skyCube == null) skyCube = new Cubemap(N, TextureFormat.RGBA32, false) { name = "Reflets du ciel" };
            var px = new Color[N * N];
            foreach (CubemapFace face in System.Enum.GetValues(typeof(CubemapFace)))
            {
                if (face == CubemapFace.Unknown) continue;
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2 - 1, v = (y + 0.5f) / N * 2 - 1;
                    Vector3 d = face switch
                    {
                        CubemapFace.PositiveX => new Vector3(1, -v, -u),
                        CubemapFace.NegativeX => new Vector3(-1, -v, u),
                        CubemapFace.PositiveY => new Vector3(u, 1, v),
                        CubemapFace.NegativeY => new Vector3(u, -1, -v),
                        CubemapFace.PositiveZ => new Vector3(u, -v, 1),
                        _ => new Vector3(-u, -v, -1),
                    };
                    float h = d.normalized.y;
                    px[y * N + x] = h >= 0 ? Color.Lerp(horizon, zenith, Mathf.Sqrt(h)) : Color.Lerp(horizon * 0.6f, ground, Mathf.Sqrt(-h));
                }
                skyCube.SetPixels(px, face);
            }
            skyCube.Apply();
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = skyCube;
            RenderSettings.reflectionIntensity = 1f;
        }

        Color SkyColor() => map.Biome switch
        {
            Biome.Desert => new Color(0.82f, 0.72f, 0.58f),
            Biome.Lave => new Color(0.35f, 0.22f, 0.18f),
            Biome.Glace => new Color(0.78f, 0.86f, 0.94f),
            Biome.Cristal => new Color(0.6f, 0.5f, 0.75f),
            Biome.Roche => new Color(0.62f, 0.6f, 0.58f),
            _ => new Color(0.62f, 0.74f, 0.88f),
        };

        // ---------------------------------------------------------------- Caméra

        public void Pan(Vector2 screenDelta)
        {
            float k = distance * 0.0016f * (1080f / Mathf.Max(400, Screen.height)) * 1.2f;
            var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            target -= (right * screenDelta.x + fwd * screenDelta.y) * k;
            UpdateCamera();
        }

        public void Zoom(float factor)
        {
            distance = Mathf.Clamp(distance / factor, MinDistance, MaxDistance);
            UpdateCamera();
        }

        public void Rotate(float degrees)
        {
            yaw += degrees;
            UpdateCamera();
        }

        public float Distance { get => distance; set { distance = Mathf.Clamp(value, MinDistance, MaxDistance); UpdateCamera(); } }

        /// <summary>Cap de la caméra (degrés) : elle regarde vers (sin, 0, cos).</summary>
        public float Yaw { get => yaw; set { yaw = value; UpdateCamera(); } }

        public void Focus(Vector3 point)
        {
            target = new Vector3(point.x, 0, point.z);
            UpdateCamera();
        }

        void UpdateCamera()
        {
            float lim = map.Size * 0.5f + 1f;
            target.x = Mathf.Clamp(target.x, -lim, lim);
            target.z = Mathf.Clamp(target.z, -lim, lim);
            float t = Mathf.InverseLerp(MinDistance, MaxDistance, distance);
            float pitch = Mathf.Lerp(30f, 58f, t);
            var rot = Quaternion.Euler(pitch, yaw, 0);
            var camPos = target + rot * new Vector3(0, 0, -distance);
            float ground = HeightAt(camPos.x + c0, c0 - camPos.z) + 1.2f;
            if (camPos.y < ground) camPos.y = ground;
            Cam.transform.position = camPos;
            Cam.transform.rotation = rot;
            if (sun != null)
            {
                RenderSettings.fogStartDistance = 34f + distance * 0.4f;
                RenderSettings.fogEndDistance = 80f + distance * 0.8f;
                QualitySettings.shadowDistance = Mathf.Clamp(distance * 2.2f + 8f, 18f, 90f);
            }
        }
    }
}
