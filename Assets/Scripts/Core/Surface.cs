using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticTactics.Core
{
    public enum Biome { Tempere, Desert, Roche, Glace, Cristal }

    /// <summary>Carte (vue isométrique) d'une planète : cases de terrain, obstacles naturels.</summary>
    public class PlanetSurface
    {
        public int Size;
        public Biome Biome;
        public bool[] Land;      // case de terrain (sinon vide)
        public byte[] Decor;     // 0 : rien, 1 : rocher, 2 : cratère
        public byte[] Variant;   // variante de sol (0..3)
        public Vector2Int Center;

        public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < Size && y < Size;
        public bool IsLand(int x, int y) => Inside(x, y) && Land[y * Size + x];
        public int DecorAt(int x, int y) => Inside(x, y) ? Decor[y * Size + x] : 0;
    }

    /// <summary>
    /// Génération des cartes de planète et placement des bâtiments.
    /// La carte se déduit de la graine de la partie et de la planète : rien à sauvegarder à part les bâtiments.
    /// </summary>
    public static class Surface
    {
        public const int MapSize = 14;
        static readonly Dictionary<long, PlanetSurface> cache = new();

        public static Biome BiomeOf(StarClass c) => c switch
        {
            StarClass.Jaune => Biome.Tempere,
            StarClass.Orange => Biome.Desert,
            StarClass.Rouge => Biome.Roche,
            StarClass.Blanche => Biome.Glace,
            _ => Biome.Cristal,
        };

        public static string BiomeName(Biome b) => b switch
        {
            Biome.Tempere => "Tempéré",
            Biome.Desert => "Désertique",
            Biome.Roche => "Rocheux",
            Biome.Glace => "Glacé",
            _ => "Cristallin",
        };

        public static string BiomeKey(Biome b) => b switch
        {
            Biome.Tempere => "tempere",
            Biome.Desert => "desert",
            Biome.Roche => "roche",
            Biome.Glace => "glace",
            _ => "cristal",
        };

        public static PlanetSurface Get(GameState s, StarData st)
        {
            long key = ((long)s.seed << 20) ^ st.id;
            if (cache.TryGetValue(key, out var m)) return m;
            m = Generate(s.seed * 7919 + st.id * 104729, BiomeOf(st.starClass));
            cache[key] = m;
            return m;
        }

        static PlanetSurface Generate(int seed, Biome biome)
        {
            var rng = new System.Random(seed);
            int n = MapSize;
            var m = new PlanetSurface
            {
                Size = n, Biome = biome, Land = new bool[n * n], Decor = new byte[n * n], Variant = new byte[n * n],
                Center = new Vector2Int(n / 2 - 1, n / 2 - 1),
            };
            // Contour irrégulier : quelques bosses aléatoires sur un disque.
            var bumps = new float[8];
            for (int i = 0; i < bumps.Length; i++) bumps[i] = (float)rng.NextDouble();
            float c = (n - 1) / 2f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x - c, dy = y - c;
                float ang = Mathf.Atan2(dy, dx) / (2 * Mathf.PI) * bumps.Length;
                int a0 = ((int)Mathf.Floor(ang) % bumps.Length + bumps.Length) % bumps.Length;
                int a1 = (a0 + 1) % bumps.Length;
                float t = ang - Mathf.Floor(ang);
                float r = c + 0.6f - Mathf.Lerp(bumps[a0], bumps[a1], t) * 2.2f;
                bool land = Mathf.Sqrt(dx * dx + dy * dy) <= r;
                m.Land[y * n + x] = land;
                m.Variant[y * n + x] = (byte)rng.Next(4);
            }
            // Obstacles naturels, jamais près du centre (réservé au centre de colonie).
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                if (!m.Land[y * n + x]) continue;
                if (Mathf.Abs(x - c) <= 2.5f && Mathf.Abs(y - c) <= 2.5f) continue;
                double r = rng.NextDouble();
                if (r < 0.045) m.Decor[y * n + x] = 1;
                else if (r < 0.065) m.Decor[y * n + x] = 2;
            }
            return m;
        }

        /// <summary>Cases occupées par les bâtiments construits et les chantiers en cours.</summary>
        public static HashSet<Vector2Int> Occupied(StarData st)
        {
            var occ = new HashSet<Vector2Int>();
            for (int i = 0; i < st.buildings.Count && i < st.buildingTiles.Count; i++)
                Mark(occ, st.buildingTiles[i], GameConfig.Buildings[st.buildings[i]].Size);
            foreach (var q in st.queue)
                if (q.isBuilding && q.tileX >= 0) Mark(occ, new Vector2Int(q.tileX, q.tileY), GameConfig.Buildings[q.building].Size);
            return occ;
        }

        static void Mark(HashSet<Vector2Int> occ, Vector2Int at, int size)
        {
            for (int dy = 0; dy < size; dy++)
            for (int dx = 0; dx < size; dx++)
                occ.Add(new Vector2Int(at.x + dx, at.y + dy));
        }

        public static bool Fits(PlanetSurface m, HashSet<Vector2Int> occ, Vector2Int at, int size)
        {
            for (int dy = 0; dy < size; dy++)
            for (int dx = 0; dx < size; dx++)
            {
                int x = at.x + dx, y = at.y + dy;
                if (!m.IsLand(x, y) || m.DecorAt(x, y) != 0 || occ.Contains(new Vector2Int(x, y))) return false;
            }
            return true;
        }

        public static bool CanPlace(GameState s, StarData st, BuildingType b, Vector2Int at) =>
            Fits(Get(s, st), Occupied(st), at, GameConfig.Buildings[b].Size);

        /// <summary>Meilleur emplacement libre : le plus près du centre de la colonie.</summary>
        public static Vector2Int? FindSpot(GameState s, StarData st, BuildingType b)
        {
            var m = Get(s, st);
            var occ = Occupied(st);
            int size = GameConfig.Buildings[b].Size;
            Vector2 center = m.Center + Vector2.one;
            Vector2Int? best = null;
            float bestD = float.MaxValue;
            for (int y = 0; y < m.Size; y++)
            for (int x = 0; x < m.Size; x++)
            {
                var at = new Vector2Int(x, y);
                if (!Fits(m, occ, at, size)) continue;
                float d = (new Vector2(x + size * 0.5f, y + size * 0.5f) - center).sqrMagnitude;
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
                int size = GameConfig.Buildings[st.buildings[i]].Size;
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
                int size = GameConfig.Buildings[q.building].Size;
                if (tile.x >= q.tileX && tile.y >= q.tileY && tile.x < q.tileX + size && tile.y < q.tileY + size) return q;
            }
            return null;
        }
    }
}
