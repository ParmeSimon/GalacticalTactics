using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using UnityEngine;

namespace GalacticTactics.View
{
    /// <summary>
    /// Affiche la galaxie : planètes, noms, cercles radar, vaisseaux, sélection.
    /// Applique le brouillard de guerre du joueur (Visibility) : seules les planètes repérées
    /// et les vaisseaux dans le radar sont affichés.
    /// </summary>
    public class GalaxyView : MonoBehaviour
    {

        class StarVis
        {
            public StarData data;
            public GameObject root;
            public SpriteRenderer halo, core, flare;
            public TextMesh label;
            public float phase;
            public float brightness = 1f;
        }

        class FleetVis
        {
            public GameObject root;     // position de la flotte
            public Transform model;     // marqueur (3D, ou sprite de secours) : orientation et rotation sur lui-même
            public string marker;       // marqueur affiché : vaisseau ou chasseur
            public RouteArrow route;   // flèche vers la destination (flottes du joueur)
            public Vector3 current;
            public bool placed;
            public float spinPhase;
            public Vector2 heading = Vector2.right; // cap affiché (direction du nez sur la carte)
            public bool flat;           // sprite de secours (modèle 3D absent)
        }

        // Marqueurs de la carte : toujours la même taille, quel que soit le vaisseau (l'échelle réelle ne compte qu'en combat).
        const float MarkerSize = 1.3f, FighterMarkerSize = 0.9f;
        const float SpinSpeed = 60f;    // tonneaux : degrés par seconde autour de l'axe nez-queue

        GameState state;
        Visibility vis;
        Camera cam;
        bool showLabels;
        readonly List<StarVis> stars = new();
        readonly Dictionary<int, FleetVis> fleets = new();
        Material radarMat, shipRadarMat;
        SpriteRenderer selectionRing, fleetRing;
        int selectedFleetId = -1;
        int selectedStarId = -1;
        int drawnRevision = -1;
        float syncTimer;
        Font font;

        public Rect Bounds => new(0, 0, state.width, state.height);

        public static Color StarColor(StarClass c) => c switch
        {
            StarClass.Jaune => new Color(1f, 0.9f, 0.6f),
            StarClass.Orange => new Color(1f, 0.68f, 0.38f),
            StarClass.Rouge => new Color(1f, 0.42f, 0.36f),
            StarClass.Blanche => new Color(0.9f, 0.94f, 1f),
            _ => new Color(0.55f, 0.72f, 1f),
        };

        public void Init(GameState s, Visibility visibility, Camera camera, bool labels = true)
        {
            state = s;
            vis = visibility;
            cam = camera;
            showLabels = labels;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            radarMat = CreateRadarLayer("Radar", -50);
            shipRadarMat = CreateRadarLayer("ShipRadars", -49);
            if (labels) CreateMapBorder(-48); // pas derrière les menus

            foreach (var st in s.stars) stars.Add(BuildStar(st));

            var selGo = new GameObject("Selection");
            selGo.transform.SetParent(transform, false);
            selectionRing = selGo.AddComponent<SpriteRenderer>();
            selectionRing.sprite = ProceduralArt.Ring;
            selectionRing.sortingOrder = 25;
            selectionRing.color = new Color(1f, 1f, 1f, 0.85f);
            selectionRing.sharedMaterial = ProceduralArt.SpriteMaterial;
            selGo.SetActive(false);

            var fsGo = new GameObject("FleetSelection");
            fsGo.transform.SetParent(transform, false);
            fleetRing = fsGo.AddComponent<SpriteRenderer>();
            fleetRing.sprite = ProceduralArt.Ring;
            fleetRing.sortingOrder = 31;
            fleetRing.color = new Color(0.55f, 0.85f, 1f, 0.95f);
            fleetRing.sharedMaterial = ProceduralArt.SpriteMaterial;
            fsGo.SetActive(false);

            Refresh();
        }

        /// <summary>Limite de la carte : trait fin en pointillés, d'épaisseur constante à l'écran (shader MapBorder).</summary>
        void CreateMapBorder(int order)
        {
            var corners = new[] { new Vector2(0, 0), new Vector2(state.width, 0), new Vector2(state.width, state.height), new Vector2(0, state.height) };
            var verts = new List<Vector3>();
            var edge = new List<Vector2>();   // distance le long du côté, longueur du côté
            var offset = new List<Vector2>(); // sens de l'épaississement
            var ends = new List<Vector2>();   // -1 au début du côté, +1 à la fin
            var tris = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = corners[i], b = corners[(i + 1) % 4];
                float length = (b - a).magnitude;
                var dir = (b - a) / length;
                var side = new Vector2(-dir.y, dir.x);
                int k = verts.Count;
                void Vertex(Vector2 p, float along, float end, float s)
                {
                    verts.Add(p);
                    edge.Add(new Vector2(along, length));
                    offset.Add(side * s + dir * end);
                    ends.Add(new Vector2(end, 0));
                }
                Vertex(a, 0, -1, -1); Vertex(a, 0, -1, 1); Vertex(b, length, 1, 1); Vertex(b, length, 1, -1);
                tris.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            var mesh = new Mesh { name = "MapBorder" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, edge);
            mesh.SetUVs(1, offset);
            mesh.SetUVs(2, ends);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            var go = new GameObject("MapBorder");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sortingOrder = order;
            mr.sharedMaterial = new Material(Resources.Load<Shader>("Shaders/MapBorder"));
        }

        SpriteRenderer Layer(Transform parent, string name, Sprite sprite, Color color, float scale, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            sr.sharedMaterial = ProceduralArt.SpriteMaterial;
            return sr;
        }

        StarVis BuildStar(StarData d)
        {
            var root = new GameObject("Planet " + d.name);
            root.transform.SetParent(transform, false);
            root.transform.localPosition = new Vector3(d.x, d.y, 0);

            var col = StarColor(d.starClass);
            var v = new StarVis { data = d, root = root, phase = Random.value * 10f };
            v.halo = Layer(root.transform, "Halo", ProceduralArt.Glow, col, 2.6f * d.scale, 10);
            v.core = Layer(root.transform, "Core", ProceduralArt.Glow, Color.Lerp(col, Color.white, 0.7f), 0.75f * d.scale, 11);
            if (d.starClass is StarClass.Bleue or StarClass.Blanche)
                v.flare = Layer(root.transform, "Flare", ProceduralArt.Flare, new Color(col.r, col.g, col.b, 0.5f), 2.4f * d.scale, 11);
            // Pas d'anneau autour des planètes : le propriétaire se lit à la couleur du nom (et à la zone radar pour les siennes).

            if (showLabels)
            {
                var lg = new GameObject("Label");
                lg.transform.SetParent(root.transform, false);
                var tm = lg.AddComponent<TextMesh>();
                tm.font = font;
                tm.fontSize = 48;
                tm.characterSize = 0.1f;
                tm.anchor = TextAnchor.UpperCenter;
                tm.alignment = TextAlignment.Center;
                tm.text = d.name.ToUpperInvariant();
                var mr = lg.GetComponent<MeshRenderer>();
                mr.sharedMaterial = font.material;
                mr.sortingOrder = 20;
                v.label = tm;
            }
            return v;
        }

        /// <summary>Met à jour propriétaires, brouillard et vaisseaux.</summary>
        public void Refresh()
        {
            foreach (var v in stars)
            {
                bool visible = vis == null || vis.IsStarVisible(v.data);
                v.root.SetActive(visible);
                if (!visible) continue;

                // Planète connue mais hors radar : affichée en plus sombre (informations anciennes).
                v.brightness = vis == null || vis.starsInRadar.Contains(v.data.id) ? 1f : 0.45f;

                var owner = state.Empire(v.data.ownerId);
                var oc = owner != null ? owner.color : Color.clear;
                var coreCol = v.core.color;
                coreCol.a = v.brightness;
                v.core.color = coreCol;
                if (v.label != null)
                {
                    // Le nom porte la couleur du propriétaire (seul repère des planètes ennemies) : il reste lisible hors radar.
                    var lc = owner != null ? Color.Lerp(oc, Color.white, 0.1f) : new Color(0.62f, 0.62f, 0.95f, 0.85f);
                    lc.a *= owner != null ? Mathf.Max(v.brightness, 0.8f) : v.brightness;
                    v.label.color = lc;
                }
            }

            if (vis == null || vis.Revision != drawnRevision)
            {
                drawnRevision = vis?.Revision ?? 0;
                RebuildRadar();
            }
            SyncFleets();
        }

        // ---------------- Cercles radar ----------------

        const int MaxRadarCircles = 192;
        readonly Vector4[] radarCircles = new Vector4[MaxRadarCircles];
        readonly Vector4[] radarColors = new Vector4[8];

        static readonly Color ShipRadarColor = new(0.3f, 0.62f, 1f);
        readonly Vector4[] shipCircles = new Vector4[MaxRadarCircles];
        readonly Vector4[] shipColors = new Vector4[8];
        readonly Vector4[] shipMask = new Vector4[MaxRadarCircles];
        int shipMaskCount;

        Material CreateRadarLayer(string name, int order)
        {
            // Quad couvrant la carte + la plus grande portée : un cercle au bord de la carte n'est jamais coupé.
            float m = GameRules.RadarRange(state.Player, GameConfig.Radars[GameConfig.Radars.Length - 1]) + 2f;
            float x0 = -m, y0 = -m, x1 = state.width + m, y1 = state.height + m;
            var mesh = new Mesh { name = "RadarQuad" };
            mesh.vertices = new[] { new Vector3(x0, y0), new Vector3(x1, y0), new Vector3(x0, y1), new Vector3(x1, y1) };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();

            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sortingOrder = order;
            var mat = new Material(Resources.Load<Shader>("Shaders/RadarZones"));
            mr.sharedMaterial = mat;
            return mat;
        }

        /// <summary>Le point est-il couvert par le radar d'une planète du joueur ?</summary>
        bool InPlayerPlanetRadar(Vector2 p)
        {
            foreach (var st in state.stars)
            {
                if (st.ownerId != state.playerEmpireId) continue;
                float r = GameConfig.Radar(state, st);
                if ((st.Position - p).sqrMagnitude < r * r) return true;
            }
            return false;
        }

        /// <summary>
        /// Le cercle (centre, rayon) est-il entièrement dans le radar des planètes du joueur ?
        /// On teste des points répartis sur son contour.
        /// </summary>
        bool CoveredByPlanetRadar(Vector2 center, float radius)
        {
            const int Samples = 32;
            for (int i = 0; i < Samples; i++)
            {
                float a = i * Mathf.PI * 2f / Samples;
                if (!InPlayerPlanetRadar(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius)) return false;
            }
            return true;
        }

        /// <summary>
        /// Radars des vaisseaux du joueur, en bleu : affichés dès qu'ils dépassent du radar des planètes
        /// (entièrement à l'intérieur, ils n'apportent rien et surchargeraient la carte).
        /// </summary>
        void UpdateShipRadars()
        {
            int n = 0;
            foreach (var f in state.fleets)
            {
                if (n >= MaxRadarCircles) break;
                if (f.ownerId != state.playerEmpireId || !fleets.TryGetValue(f.id, out var fv) || !fv.placed) continue;
                float range = GameConfig.ShipRadar(state, f.ownerId, fv.current); // diminue loin des planètes
                if (range <= 0.05f || CoveredByPlanetRadar(fv.current, range)) continue; // radar éteint : pas de cercle
                shipCircles[n++] = new Vector4(fv.current.x, fv.current.y, range, 0);
            }
            shipColors[0] = ShipRadarColor;
            shipRadarMat.SetVectorArray("_Circles", shipCircles);
            shipRadarMat.SetVectorArray("_Colors", shipColors);
            shipRadarMat.SetInt("_Count", n);
        }

        void RebuildRadar()
        {
            for (int e = 0; e < state.empires.Count && e < radarColors.Length; e++)
                radarColors[e] = state.empires[e].color;

            // Seuls les radars qui servent au joueur sont dessinés (les siens, ceux de ses alliés) : une planète perdue
            // ou ennemie n'a pas de zone, son propriétaire se lit à la couleur du nom.
            int n = 0;
            foreach (var st in state.stars)
            {
                if (n >= MaxRadarCircles) break;
                if (vis != null && !vis.GivesRadar(st)) continue;
                if (!st.IsOwned) continue;
                int idx = state.empires.FindIndex(e => e.id == st.ownerId);
                if (idx < 0 || idx >= radarColors.Length) continue;
                float r = GameConfig.Radar(state, st);
                if (r <= 0f) continue; // colonie en construction : pas encore de radar
                radarCircles[n++] = new Vector4(st.x, st.y, r, idx);
            }
            // Zone jaune du joueur : masque du calque bleu des vaisseaux (le bleu passe dessous).
            shipMaskCount = 0;
            foreach (var st in state.stars)
                if (st.ownerId == state.playerEmpireId && shipMaskCount < MaxRadarCircles && GameConfig.Radar(state, st) > 0f)
                    shipMask[shipMaskCount++] = new Vector4(st.x, st.y, GameConfig.Radar(state, st), 0); // mêmes cercles que la zone jaune
            shipRadarMat.SetVectorArray("_Mask", shipMask);
            shipRadarMat.SetInt("_MaskCount", shipMaskCount);

            radarMat.SetVectorArray("_Circles", radarCircles);
            radarMat.SetVectorArray("_Colors", radarColors);
            radarMat.SetInt("_Count", n);
            radarMat.SetInt("_MaskCount", 0);
        }
        // ---------------- Vaisseaux ----------------

        void SyncFleets()
        {
            var alive = new HashSet<int>(state.fleets.Select(f => f.id));
            foreach (var id in fleets.Keys.ToList())
            {
                if (alive.Contains(id)) continue;
                Destroy(fleets[id].root);
                fleets.Remove(id);
            }

            foreach (var f in state.fleets)
            {
                if (fleets.TryGetValue(f.id, out var existing))
                {
                    // La composition a changé (chasseurs rejoints par un navire, ou l'inverse) : autre marqueur.
                    if (existing.marker != MarkerFor(f)) BuildMarker(existing, f);
                    continue;
                }
                var go = new GameObject("Fleet " + f.id);
                go.transform.SetParent(transform, false);
                var ec = state.Empire(f.ownerId).color;

                var route = RouteArrow.Create(go.transform, ec, 5);
                var fv = new FleetVis { root = go, route = route, spinPhase = Random.value * 360f };
                BuildMarker(fv, f);
                fleets[f.id] = fv;
            }
        }

        /// <summary>Flotte composée uniquement de chasseurs (chasseur, super chasseur, intercepteur) : marqueur chasseur.</summary>
        static string MarkerFor(FleetData f) =>
            f.Ships.All(t => GameConfig.Units[t].IsFighter) ? ShipModels.MarkerFighter : ShipModels.MarkerShip;

        /// <summary>(Re)crée le marqueur d'une flotte : petit vaisseau 3D à la couleur de l'empire (sprite si le modèle manque).</summary>
        void BuildMarker(FleetVis fv, FleetData f)
        {
            if (fv.model != null) Destroy(fv.model.gameObject);
            fv.flat = false;
            fv.marker = MarkerFor(f);
            var fleetColor = f.ownerId == state.playerEmpireId ? Profile.Equipped(CosmeticCategory.FleetTint)?.Primary : null;
            var tint = Color.Lerp(fleetColor ?? state.Empire(f.ownerId).color, Color.white, 0.35f);
            var holder = new GameObject("Marker").transform;
            holder.SetParent(fv.root.transform, false);
            bool fighter = fv.marker == ShipModels.MarkerFighter;
            var model = ShipModels.Spawn(fv.marker, holder, fighter ? FighterMarkerSize : MarkerSize, tint, sortingOrder: 30);
            if (model == null)
            {
                var sr = holder.gameObject.AddComponent<SpriteRenderer>();
                sr.sprite = ProceduralArt.Ship;
                sr.sortingOrder = 30;
                sr.sharedMaterial = ProceduralArt.SpriteMaterial;
                sr.color = tint;
                holder.localScale = Vector3.one * (fighter ? 0.5f : 0.75f);
                fv.flat = true;
            }
            fv.model = holder;
        }

        /// <summary>
        /// Orientation du marqueur : nez vers son cap (la destination en route, le dernier cap à l'arrêt),
        /// et il fait des tonneaux en permanence, en tournant autour de son axe nez-queue.
        /// Un sprite de secours se contente de pointer vers son cap.
        /// </summary>
        Quaternion MarkerRotation(FleetVis fv)
        {
            var h = fv.heading.sqrMagnitude > 1e-6f ? fv.heading.normalized : Vector2.right;
            if (fv.flat) return Quaternion.Euler(0, 0, Mathf.Atan2(h.y, h.x) * Mathf.Rad2Deg - 90f);
            var fwd = new Vector3(h.x, h.y, 0);
            return Quaternion.LookRotation(fwd, Vector3.back)              // à plat, le dessus face à la caméra
                 * Quaternion.AngleAxis(-fv.spinPhase, Vector3.forward);   // tonneau autour de l'axe nez-queue (Y du modèle Blender), sens + vers -
        }

        Vector3 FleetTargetPosition(FleetData f, out Vector2 facing)
        {
            if (f.IsMoving || f.starId < 0)
            {
                var d = GameRules.Destination(state, f);
                facing = d.HasValue ? (d.Value - f.Position).normalized : Vector2.zero; // à l'arrêt : garde son cap
                return new Vector3(f.x, f.y, 0);
            }

            // En stationnement : immobiles, posés sur la planète (côte à côte s'ils sont plusieurs), pointe vers le haut.
            int idx = 0, count = 0;
            foreach (var o in state.fleets)
            {
                if (o.starId != f.starId || o.IsMoving) continue;
                if (o.id == f.id) idx = count;
                count++;
            }
            var offset = new Vector2((idx - (count - 1) * 0.5f) * MarkerSize * 1.05f, 0f); // les marqueurs qui tournent ne se chevauchent pas
            facing = Vector2.up;
            return new Vector3(f.x + offset.x, f.y + offset.y, 0);
        }

        // ---------------- Interaction ----------------

        public StarData PickStar(Vector2 world, float radius)
        {
            StarData best = null;
            float bestD = radius * radius;
            foreach (var st in state.stars)
            {
                if (vis != null && !vis.IsStarVisible(st)) continue;
                float d = (st.Position - world).sqrMagnitude;
                if (d < bestD) { bestD = d; best = st; }
            }
            return best;
        }

        /// <summary>Vaisseau du joueur affiché le plus proche du point touché (positions à l'écran, orbites comprises).</summary>
        public FleetData PickFleet(Vector2 world, float radius, int ownerId)
        {
            FleetData best = null;
            float bestD = radius * radius;
            foreach (var f in state.fleets)
            {
                if (f.ownerId != ownerId || !fleets.TryGetValue(f.id, out var fv) || !fv.placed) continue;
                float d = ((Vector2)fv.current - world).sqrMagnitude;
                if (d < bestD) { bestD = d; best = f; }
            }
            return best;
        }

        public void SetSelectedFleet(FleetData f)
        {
            selectedFleetId = f != null ? f.id : -1;
            fleetRing.gameObject.SetActive(f != null);
        }

        public void SetSelected(StarData star)
        {
            selectedStarId = star != null ? star.id : -1;
            selectionRing.gameObject.SetActive(star != null);
            if (star != null) selectionRing.transform.localPosition = new Vector3(star.x, star.y, 0);
        }

        void Update()
        {
            if (state == null) return;
            float t = Time.time;

            syncTimer -= Time.unscaledDeltaTime;
            if (syncTimer <= 0)
            {
                syncTimer = 0.2f;
                Refresh();
            }

            float labelScale = cam != null ? Mathf.Clamp(cam.orthographicSize / 11f, 0.7f, 5f) : 1f;
            foreach (var v in stars)
            {
                if (!v.root.activeSelf) continue;
                var col = StarColor(v.data.starClass);
                col.a = 0.55f * v.brightness * (0.82f + 0.18f * Mathf.Sin(t * 1.4f + v.phase));
                v.halo.color = col;
                if (v.label != null)
                {
                    v.label.transform.localScale = Vector3.one * labelScale;
                    v.label.transform.localPosition = new Vector3(0, -0.7f * v.data.scale - 0.45f * labelScale, 0);
                }
            }

            if (selectedStarId >= 0)
            {
                selectionRing.transform.localScale = Vector3.one * (3.1f + 0.15f * Mathf.Sin(t * 3f));
                selectionRing.transform.Rotate(0, 0, 20f * Time.deltaTime);
            }

            foreach (var f in state.fleets)
            {
                if (!fleets.TryGetValue(f.id, out var fv)) continue;
                bool visible = vis == null || vis.IsFleetVisible(f);
                fv.root.SetActive(visible);
                if (!visible) { fv.placed = false; continue; }

                var target = FleetTargetPosition(f, out var facing);
                // Cap : vers la destination en route ; à l'arrêt, le vaisseau garde le dernier.
                if (f.IsMoving && facing.sqrMagnitude > 0.001f)
                    fv.heading = fv.placed ? Vector2.Lerp(fv.heading, facing.normalized, Time.deltaTime * 5f) : facing.normalized;
                fv.current = fv.placed ? Vector3.Lerp(fv.current, target, Time.deltaTime * 4f) : target;
                fv.root.transform.localPosition = fv.current;
                // Le vaisseau tourne sur lui-même en permanence, à l'arrêt comme en route.
                fv.spinPhase = (fv.spinPhase + SpinSpeed * Time.deltaTime) % 360f;
                fv.model.localRotation = MarkerRotation(fv);
                fv.placed = true;

                var dest = GameRules.Destination(state, f);
                bool showRoute = dest.HasValue && f.ownerId == state.playerEmpireId;
                if (showRoute)
                {
                    // Du nez du vaisseau au bord de la planète visée (ou au point exact, dans l'espace).
                    var aimed = f.moveToPoint || f.targetFleetId > 0 ? null : state.Star(f.targetStarId);
                    float endGap = aimed != null ? 0.75f * aimed.scale : f.moveToPoint ? 0f : MarkerSize * 0.6f;
                    fv.route.Show(transform.TransformPoint(fv.current), transform.TransformPoint(dest.Value),
                        fv.marker == ShipModels.MarkerFighter ? FighterMarkerSize : MarkerSize, endGap, cam.orthographicSize);
                }
                else fv.route.Hide();

                if (f.id == selectedFleetId)
                {
                    fleetRing.transform.localPosition = fv.current;
                    fleetRing.transform.localScale = Vector3.one * (1.9f + 0.12f * Mathf.Sin(t * 4f));
                    fleetRing.transform.Rotate(0, 0, -40f * Time.deltaTime);
                }
            }
            if (selectedFleetId >= 0 && !fleets.ContainsKey(selectedFleetId)) SetSelectedFleet(null);

            UpdateShipRadars();
        }
    }
}
