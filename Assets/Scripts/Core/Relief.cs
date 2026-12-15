using System;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Relief d'une planète, calculé une fois pour toutes à partir de la graine :
    /// grandes plaines, quelques vrais lacs, chaînes de montagnes continues, puis érosion hydraulique
    /// (gouttes de pluie qui creusent ravines et vallées, d'après l'algorithme de Sebastian Lague, licence MIT).
    /// La grille couvre la carte et un large paysage autour (Margin cases de chaque côté), Res points par case.
    /// Hauteurs finales : 0 = plaine constructible, négatif = fond de lac, positif = collines et montagnes.
    /// </summary>
    public static class Relief
    {
        public const int Margin = 26;
        public const int Res = 3;

        struct Params
        {
            public float Offset, BaseAmp, RangeThreshold, RangeAmp, PlainTop;
            public Params(float offset, float baseAmp, float rangeThreshold, float rangeAmp, float plainTop)
            { Offset = offset; BaseAmp = baseAmp; RangeThreshold = rangeThreshold; RangeAmp = rangeAmp; PlainTop = plainTop; }
        }

        // Offset/BaseAmp : niveau et ampleur du terrain de fond (sous 0 : lacs) ;
        // RangeThreshold : plus il est bas, plus les chaînes de montagnes sont larges et nombreuses ;
        // RangeAmp : hauteur des sommets ; PlainTop : jusqu'où le terrain de fond reste une plaine plate.
        static Params ParamsOf(Biome b) => b switch
        {
            Biome.Tempere => new Params(0.26f, 1.05f, 0.76f, 7.0f, 0.85f),
            Biome.Desert => new Params(0.55f, 0.95f, 0.78f, 5.0f, 0.95f),
            Biome.Roche => new Params(0.45f, 1.00f, 0.68f, 7.5f, 0.80f),
            Biome.Glace => new Params(0.32f, 1.00f, 0.72f, 7.5f, 0.85f),
            Biome.Cristal => new Params(0.32f, 1.00f, 0.76f, 6.0f, 0.85f),
            Biome.Ocean => new Params(-0.05f, 1.15f, 0.82f, 5.0f, 0.80f),
            _ => new Params(0.40f, 1.00f, 0.72f, 6.5f, 0.85f),
        };

        public static int Side(int n) => (n + 2 * Margin) * Res + 1;

        public static float[] Generate(int seed, int n, Biome biome, Vector2 center)
        {
            var p = ParamsOf(biome);
            int V = Side(n);
            var rng = new System.Random(seed);

            var baseNoise = new FastNoiseLite(rng.Next());
            baseNoise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
            baseNoise.SetFractalType(FastNoiseLite.FractalType.FBm);
            baseNoise.SetFractalOctaves(4);
            baseNoise.SetFrequency(0.032f);

            // Tracé des chaînes : bruit « en crêtes » à basse fréquence = longues lignes sinueuses.
            var chain = new FastNoiseLite(rng.Next());
            chain.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
            chain.SetFractalType(FastNoiseLite.FractalType.Ridged);
            chain.SetFractalOctaves(1);
            chain.SetFrequency(0.016f);

            // Détail des sommets : arêtes et vallées secondaires.
            var peaks = new FastNoiseLite(rng.Next());
            peaks.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
            peaks.SetFractalType(FastNoiseLite.FractalType.Ridged);
            peaks.SetFractalOctaves(5);
            peaks.SetFrequency(0.07f);

            // Cols et interruptions le long des chaînes : jamais un mur continu autour de la colonie.
            var gaps = new FastNoiseLite(rng.Next());
            gaps.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
            gaps.SetFrequency(0.03f);

            var warp = new FastNoiseLite(rng.Next());
            warp.SetDomainWarpType(FastNoiseLite.DomainWarpType.OpenSimplex2);
            warp.SetDomainWarpAmp(9f);
            warp.SetFrequency(0.02f);

            var h = new float[V * V];
            for (int b = 0; b < V; b++)
            for (int a = 0; a < V; a++)
            {
                float u = a / (float)Res - Margin, v = b / (float)Res - Margin;
                float wu = u, wv = v;
                warp.DomainWarp(ref wu, ref wv);
                float dc = Vector2.Distance(new Vector2(u, v), center);

                float baseH = p.Offset + p.BaseAmp * baseNoise.GetNoise(wu, wv);

                float line = chain.GetNoise(wu, wv) * 0.5f + 0.5f;
                float mask = Smooth(Mathf.InverseLerp(p.RangeThreshold, p.RangeThreshold + 0.24f, line));
                mask *= Smooth(Mathf.InverseLerp(-0.35f, 0.25f, gaps.GetNoise(u, v)));
                mask *= Smooth(Mathf.InverseLerp(10f, 20f, dc));                    // pas de montagne sur la colonie
                float ridge = peaks.GetNoise(u, v) * 0.5f + 0.5f;
                float mountain = mask * mask * p.RangeAmp * (0.3f + 0.95f * ridge) + mask * 1.1f;
                h[b * V + a] = baseH + mountain;
            }

            Erode(h, V, V * V, rng);

            // Cœur de la colonie : terrain de plaine garanti.
            for (int b = 0; b < V; b++)
            for (int a = 0; a < V; a++)
            {
                float u = a / (float)Res - Margin, v = b / (float)Res - Margin;
                float k = 1f - Smooth(Mathf.InverseLerp(5f, 9f, Vector2.Distance(new Vector2(u, v), center)));
                int i = b * V + a;
                h[i] = Mathf.Lerp(h[i], Mathf.Clamp(h[i], 0.2f, p.PlainTop * 0.8f), k);
            }

            // Plaines : tout le terrain de fond entre l'eau et PlainTop devient plat ; au-dessus, le relief monte en douceur.
            const float w = 0.5f;
            for (int i = 0; i < h.Length; i++)
            {
                float r = h[i];
                if (r < 0f) h[i] = r * 0.9f;
                else if (r <= p.PlainTop) h[i] = 0f;
                else
                {
                    float d = r - p.PlainTop;
                    h[i] = d < w ? d * d / (2f * w) : d - w * 0.5f;
                }
            }
            return h;
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }

        // ---------------------------------------------------------------- Érosion hydraulique

        const float Inertia = 0.05f, CapacityFactor = 4f, MinCapacity = 0.01f, DepositSpeed = 0.3f, ErodeSpeed = 0.3f,
            Evaporate = 0.02f, Gravity = 4f, StartWater = 1f, StartSpeed = 1f;
        const int Lifetime = 30, Radius = 3;

        static void Erode(float[] map, int V, int drops, System.Random rng)
        {
            // Pinceau d'érosion : poids des points voisins (dans un rayon), normalisés.
            var dxs = new System.Collections.Generic.List<(int dx, int dy, float w)>();
            float sum = 0;
            for (int y = -Radius; y <= Radius; y++)
            for (int x = -Radius; x <= Radius; x++)
            {
                float d = Mathf.Sqrt(x * x + y * y);
                if (d > Radius) continue;
                float wgt = 1 - d / Radius;
                sum += wgt;
                dxs.Add((x, y, wgt));
            }
            var brush = dxs.ToArray();
            for (int k = 0; k < brush.Length; k++) brush[k].w /= sum;

            for (int it = 0; it < drops; it++)
            {
                float px = (float)rng.NextDouble() * (V - 2), py = (float)rng.NextDouble() * (V - 2);
                float dirX = 0, dirY = 0, speed = StartSpeed, water = StartWater, sediment = 0;
                for (int life = 0; life < Lifetime; life++)
                {
                    int nx = (int)px, ny = (int)py;
                    int idx = ny * V + nx;
                    float ox = px - nx, oy = py - ny;
                    var (height, gx, gy) = Gradient(map, V, px, py);

                    dirX = dirX * Inertia - gx * (1 - Inertia);
                    dirY = dirY * Inertia - gy * (1 - Inertia);
                    float len = Mathf.Sqrt(dirX * dirX + dirY * dirY);
                    if (len > 1e-6f) { dirX /= len; dirY /= len; }
                    px += dirX; py += dirY;
                    if ((dirX == 0 && dirY == 0) || px < 0 || px >= V - 1 || py < 0 || py >= V - 1) break;

                    float newHeight = Gradient(map, V, px, py).h;
                    float dh = newHeight - height;
                    float capacity = Mathf.Max(-dh * speed * water * CapacityFactor, MinCapacity);

                    if (sediment > capacity || dh > 0)
                    {
                        // Dépôt : comble le creux (en montée) ou rend le surplus de sédiments.
                        float amount = dh > 0 ? Mathf.Min(dh, sediment) : (sediment - capacity) * DepositSpeed;
                        sediment -= amount;
                        map[idx] += amount * (1 - ox) * (1 - oy);
                        map[idx + 1] += amount * ox * (1 - oy);
                        map[idx + V] += amount * (1 - ox) * oy;
                        map[idx + V + 1] += amount * ox * oy;
                    }
                    else
                    {
                        float amount = Mathf.Min((capacity - sediment) * ErodeSpeed, -dh);
                        foreach (var (bx, by, wgt) in brush)
                        {
                            int x = nx + bx, y = ny + by;
                            if (x < 0 || y < 0 || x >= V || y >= V) continue;
                            int j = y * V + x;
                            float e = amount * wgt;
                            map[j] -= e;
                            sediment += e;
                        }
                    }
                    speed = Mathf.Sqrt(Mathf.Max(0, speed * speed + dh * Gravity));
                    water *= 1 - Evaporate;
                }
            }
        }

        static (float h, float gx, float gy) Gradient(float[] map, int V, float px, float py)
        {
            int x = (int)px, y = (int)py;
            float ox = px - x, oy = py - y;
            int i = y * V + x;
            float nw = map[i], ne = map[i + 1], sw = map[i + V], se = map[i + V + 1];
            float gx = (ne - nw) * (1 - oy) + (se - sw) * oy;
            float gy = (sw - nw) * (1 - ox) + (se - ne) * ox;
            float h = nw * (1 - ox) * (1 - oy) + ne * ox * (1 - oy) + sw * (1 - ox) * oy + se * ox * oy;
            return (h, gx, gy);
        }

        /// <summary>Image du relief (débogage) : bleu = eau, vert = plaine, brun à blanc = relief.</summary>
        public static Texture2D DebugTexture(PlanetSurface m)
        {
            int V = Side(m.Size);
            var tex = new Texture2D(V, V);
            for (int b = 0; b < V; b++)
            for (int a = 0; a < V; a++)
            {
                float y = m.Heights[b * V + a];
                Color c = y < -0.12f ? new Color(0.1f, 0.3f, 0.6f)
                    : y <= 0.001f ? new Color(0.35f, 0.6f, 0.3f)
                    : Color.Lerp(new Color(0.5f, 0.45f, 0.3f), Color.white, y / 6f);
                bool inside = a >= Margin * Res && b >= Margin * Res && a <= (Margin + m.Size) * Res && b <= (Margin + m.Size) * Res;
                if (!inside) c *= 0.7f;
                tex.SetPixel(a, V - 1 - b, c);
            }
            tex.Apply();
            return tex;
        }
    }
}
