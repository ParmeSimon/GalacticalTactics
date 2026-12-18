using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticTactics.Core
{
    public enum Biome { Tempere, Desert, Roche, Glace, Cristal, Ocean, Lave }

    /// <summary>Nature d'une case de la carte.</summary>
    public enum TileKind : byte { Vide, Sol, Eau, Montagne }

    /// <summary>Carte (vue isométrique) d'une planète : terrain, relief, eau, forêts et obstacles.</summary>
    public class PlanetSurface
    {
        public const byte DecorRocher = 1, DecorCratere = 2, DecorForet = 3;

        public int Size;
        public Biome Biome;
        public TileKind[] Ground;
        public byte[] Decor;     // 0 : rien, 1 : rocher, 2 : cratère, 3 : forêt (défrichée si l'on construit dessus)
        public byte[] Variant;   // variante de visuel (0..3)
        public Vector2Int Center;
        public float[] Heights;  // relief (voir Relief) : grille de Relief.Side(Size) points de côté

        /// <summary>Hauteur du relief en un point (coordonnées de case en réels, y compris hors de la carte).</summary>
        public float HeightAt(float i, float j)
        {
            int V = Relief.Side(Size);
            float a = Mathf.Clamp((i + Relief.Margin) * Relief.Res, 0, V - 1.001f);
            float b = Mathf.Clamp((j + Relief.Margin) * Relief.Res, 0, V - 1.001f);
            int a0 = (int)a, b0 = (int)b;
            float fa = a - a0, fb = b - b0;
            float h00 = Heights[b0 * V + a0], h10 = Heights[b0 * V + a0 + 1];
            float h01 = Heights[(b0 + 1) * V + a0], h11 = Heights[(b0 + 1) * V + a0 + 1];
            return Mathf.Lerp(Mathf.Lerp(h00, h10, fa), Mathf.Lerp(h01, h11, fa), fb);
        }

        public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < Size && y < Size;
        public TileKind At(int x, int y) => Inside(x, y) ? Ground[y * Size + x] : TileKind.Vide;
        public bool IsLand(int x, int y) => At(x, y) != TileKind.Vide;
        public int DecorAt(int x, int y) => Inside(x, y) ? Decor[y * Size + x] : 0;

        /// <summary>Case où l'on peut construire : sol nu ou forêt (les rochers et cratères gênent).</summary>
        public bool Buildable(int x, int y)
        {
            if (At(x, y) != TileKind.Sol) return false;
            int d = DecorAt(x, y);
            return d == 0 || d == DecorForet;
        }

    }

    /// <summary>
    /// Génération aléatoire des cartes de planète et placement des bâtiments.
    /// La carte se déduit de la graine de la partie et de la planète : rien à sauvegarder à part les bâtiments.
    /// </summary>
    public static class Surface
    {
        static readonly Dictionary<long, PlanetSurface> cache = new();

        public static string BiomeName(Biome b) => Loc.T(b switch
        {
            Biome.Tempere => "Tempéré",
            Biome.Desert => "Désertique",
            Biome.Roche => "Rocheux",
            Biome.Glace => "Glacé",
            Biome.Cristal => "Cristallin",
            Biome.Ocean => "Océanique",
            _ => "Volcanique",
        });

        public static string BiomeKey(Biome b) => b switch
        {
            Biome.Tempere => "tempere",
            Biome.Desert => "desert",
            Biome.Roche => "roche",
            Biome.Glace => "glace",
            Biome.Cristal => "cristal",
            Biome.Ocean => "ocean",
            _ => "lave",
        };

        /// <summary>Type de planète : tiré au hasard selon la couleur de l'étoile (les capitales sont tempérées).</summary>
        public static Biome BiomeOf(StarData st, System.Random rng)
        {
            if (st.isCapital) return Biome.Tempere;
            (Biome b, int w)[] table = st.starClass switch
            {
                StarClass.Jaune => new[] { (Biome.Tempere, 40), (Biome.Ocean, 25), (Biome.Desert, 20), (Biome.Roche, 15) },
                StarClass.Orange => new[] { (Biome.Desert, 40), (Biome.Roche, 25), (Biome.Tempere, 20), (Biome.Lave, 15) },
                StarClass.Rouge => new[] { (Biome.Lave, 35), (Biome.Roche, 35), (Biome.Desert, 20), (Biome.Glace, 10) },
                StarClass.Blanche => new[] { (Biome.Glace, 45), (Biome.Cristal, 25), (Biome.Roche, 20), (Biome.Ocean, 10) },
                _ => new[] { (Biome.Cristal, 40), (Biome.Glace, 30), (Biome.Lave, 30) },
            };
            int total = 0;
            foreach (var (_, w) in table) total += w;
            int r = rng.Next(total);
            foreach (var (b, w) in table)
            {
                if (r < w) return b;
                r -= w;
            }
            return table[0].b;
        }

        static int SeedOf(GameState s, StarData st) => s.seed * 7919 + st.id * 104729;

        /// <summary>Type d'une planète, sans générer sa carte.</summary>
        public static Biome BiomeOf(GameState s, StarData st) => BiomeOf(st, new System.Random(SeedOf(s, st) ^ 0x5bd1e995));

        public static PlanetSurface Get(GameState s, StarData st)
        {
            long key = ((long)s.seed << 20) ^ st.id;
            // Verrou : une nouvelle partie se génère en arrière-plan (écran de chargement).
            PlanetSurface m;
            lock (cache) if (cache.TryGetValue(key, out m)) return m;
            m = Generate(SeedOf(s, st), BiomeOf(s, st));
            lock (cache) cache[key] = m;
            return m;
        }

        // ---------------------------------------------------------------- Génération

        struct Tuning
        {
            public float Water, Mountain, Forest, Rocks, Craters;
            public Tuning(float water, float mountain, float forest, float rocks, float craters)
            { Water = water; Mountain = mountain; Forest = forest; Rocks = rocks; Craters = craters; }
        }

        // Seuils de bruit : forêt au-dessus de Forest, puis probabilité de rochers et de cratères
        // (l'eau et les montagnes viennent du relief : voir Relief).
        static Tuning TuningOf(Biome b) => b switch
        {
            Biome.Tempere => new Tuning(0.30f, 0.72f, 0.56f, 0.010f, 0.004f),
            Biome.Desert => new Tuning(0.20f, 0.70f, 0.72f, 0.020f, 0.010f),
            Biome.Roche => new Tuning(0.20f, 0.67f, 0.74f, 0.030f, 0.025f),
            Biome.Glace => new Tuning(0.30f, 0.70f, 0.60f, 0.015f, 0.008f),
            Biome.Cristal => new Tuning(0.26f, 0.69f, 0.64f, 0.015f, 0.010f),
            Biome.Ocean => new Tuning(0.47f, 0.78f, 0.58f, 0.008f, 0.003f),
            _ => new Tuning(0.28f, 0.69f, 0.72f, 0.020f, 0.030f),
        };

        static PlanetSurface Generate(int seed, Biome biome)
        {
            var rng = new System.Random(seed);
            int n = 34 + rng.Next(9); // 34 à 42 cases de côté
            var m = new PlanetSurface
            {
                Size = n, Biome = biome, Ground = new TileKind[n * n], Decor = new byte[n * n], Variant = new byte[n * n],
                Center = new Vector2Int(n / 2 - 1, n / 2 - 1),
            };
            var tune = TuningOf(biome);
            var forest = new Noise(rng.Next());
            Vector2 mid = m.Center + Vector2.one;

            // Relief continu (plaines, lacs, chaînes de montagnes érodées) ; la nature des cases en découle.
            m.Heights = Relief.Generate(rng.Next(), n, biome, mid);
            int V = Relief.Side(n), R = Relief.Res, M = Relief.Margin;

            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x;
                m.Variant[i] = (byte)rng.Next(4);
                float lo = float.MaxValue, hi = float.MinValue;
                for (int b = 0; b <= R; b++)
                for (int a = 0; a <= R; a++)
                {
                    float h = m.Heights[((y + M) * R + b) * V + (x + M) * R + a];
                    lo = Mathf.Min(lo, h);
                    hi = Mathf.Max(hi, h);
                }
                float centre = m.Heights[((y + M) * R + R / 2) * V + (x + M) * R + R / 2];
                if (hi <= 0.04f && lo >= -0.06f) m.Ground[i] = TileKind.Sol;      // plaine plate : constructible
                else if (centre < 0f) m.Ground[i] = TileKind.Eau;                  // lac
                else { m.Ground[i] = TileKind.Montagne; continue; }                // pente, colline, montagne

                if (m.Ground[i] != TileKind.Sol || (new Vector2(x, y) - mid).magnitude < 3.5f) continue;
                double r = rng.NextDouble();
                if (forest.Fractal(x, y, 0.12f) > tune.Forest) m.Decor[i] = PlanetSurface.DecorForet;
                else if (r < tune.Rocks) m.Decor[i] = PlanetSurface.DecorRocher;
                else if (r < tune.Rocks + tune.Craters) m.Decor[i] = PlanetSurface.DecorCratere;
            }
            return m;
        }

        /// <summary>Bruit fractal déterministe (FastNoiseLite, OpenSimplex2 avec déformation du domaine), résultat entre 0 et 1.</summary>
        class Noise
        {
            readonly FastNoiseLite fn = new();
            readonly FastNoiseLite warp = new();

            public Noise(int seed)
            {
                fn.SetSeed(seed);
                fn.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
                fn.SetFractalType(FastNoiseLite.FractalType.FBm);
                fn.SetFractalOctaves(4);
                fn.SetFrequency(1f);
                warp.SetSeed(seed + 1013);
                warp.SetDomainWarpType(FastNoiseLite.DomainWarpType.OpenSimplex2);
                warp.SetDomainWarpAmp(1.4f);
                warp.SetFrequency(0.08f);
            }

            public float Fractal(float x, float y, float freq)
            {
                // Déformation du domaine : contours plus naturels (côtes, chaînes de montagnes).
                warp.DomainWarp(ref x, ref y);
                float v = fn.GetNoise(x * freq, y * freq);
                return Mathf.Clamp01(0.5f + v * 0.62f);
            }
        }

        // ---------------------------------------------------------------- Bâtiments

        /// <summary>Cases occupées par les bâtiments construits et les chantiers en cours.</summary>
        public static HashSet<Vector2Int> Occupied(StarData st)
        {
            var occ = new HashSet<Vector2Int>();
            for (int i = 0; i < st.buildings.Count && i < st.buildingTiles.Count; i++)
                Mark(occ, st.buildingTiles[i], GameConfig.Buildings[st.buildings[i]].Tiles);
            foreach (var q in st.queue)
                if (q.isBuilding && q.tileX >= 0) Mark(occ, new Vector2Int(q.tileX, q.tileY), GameConfig.Buildings[q.building].Tiles);
            return occ;
        }

        static void Mark(HashSet<Vector2Int> occ, Vector2Int at, int size)
        {
            for (int dy = 0; dy < size; dy++)
            for (int dx = 0; dx < size; dx++)
                occ.Add(new Vector2Int(at.x + dx, at.y + dy));
        }

        /// <summary>
        /// Un bâtiment tient à cet endroit : toute son emprise est constructible et libre.
        /// Les bâtiments peuvent se coller (chacun est posé sur sa dalle, les dalles voisines se rejoignent).
        /// </summary>
        public static bool Fits(PlanetSurface m, HashSet<Vector2Int> occ, Vector2Int at, int size)
        {
            for (int dy = 0; dy < size; dy++)
            for (int dx = 0; dx < size; dx++)
            {
                var c = new Vector2Int(at.x + dx, at.y + dy);
                if (!m.Buildable(c.x, c.y) || occ.Contains(c)) return false;
            }
            return true;
        }

        public static bool CanPlace(GameState s, StarData st, BuildingType b, Vector2Int at) =>
            Fits(Get(s, st), Occupied(st), at, GameConfig.Buildings[b].Tiles);

        /// <summary>Meilleur emplacement libre : le plus près du centre de la colonie, de préférence sans forêt à abattre.</summary>
        public static Vector2Int? FindSpot(GameState s, StarData st, BuildingType b)
        {
            var m = Get(s, st);
            var occ = Occupied(st);
            int size = GameConfig.Buildings[b].Tiles;
            Vector2 center = m.Center + Vector2.one;
            Vector2Int? best = null;
            float bestD = float.MaxValue;
            for (int y = 0; y < m.Size; y++)
            for (int x = 0; x < m.Size; x++)
            {
                var at = new Vector2Int(x, y);
                if (!Fits(m, occ, at, size)) continue;
                float d = (new Vector2(x + size * 0.5f, y + size * 0.5f) - center).sqrMagnitude;
                // Éviter les forêts quand c'est possible.
                for (int dy = 0; dy < size; dy++)
                for (int dx = 0; dx < size; dx++)
                    if (m.DecorAt(x + dx, y + dy) == PlanetSurface.DecorForet) d += 6f;
                if (d < bestD) { bestD = d; best = at; }
            }
            return best;
        }

        /// <summary>Ajoute un bâtiment terminé sur la carte (à l'emplacement donné ou au meilleur endroit libre).</summary>
        public static bool AddBuilding(GameState s, StarData st, BuildingType b, Vector2Int? at = null)
        {
            var spot = at ?? (b == BuildingType.CentreColonie ? Get(s, st).Center : FindSpot(s, st, b));
            if (spot == null) return false;
            st.buildings.Add(b);
            st.buildingTiles.Add(spot.Value);
            return true;
        }

        /// <summary>Index du bâtiment qui occupe une case (-1 si aucun).</summary>
        public static int BuildingAt(StarData st, Vector2Int tile)
        {
            for (int i = 0; i < st.buildings.Count && i < st.buildingTiles.Count; i++)
            {
                var at = st.buildingTiles[i];
                int size = GameConfig.Buildings[st.buildings[i]].Tiles;
                if (tile.x >= at.x && tile.y >= at.y && tile.x < at.x + size && tile.y < at.y + size) return i;
            }
            return -1;
        }

        /// <summary>Chantier en cours sur une case (null si aucun).</summary>
        public static ProductionItem SiteAt(StarData st, Vector2Int tile)
        {
            foreach (var q in st.queue)
            {
                if (!q.isBuilding || q.tileX < 0) continue;
                int size = GameConfig.Buildings[q.building].Tiles;
                if (tile.x >= q.tileX && tile.y >= q.tileY && tile.x < q.tileX + size && tile.y < q.tileY + size) return q;
            }
            return null;
        }
    }
}
