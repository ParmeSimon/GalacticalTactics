using System;
using UnityEngine;

namespace GalacticTactics.View
{
    /// <summary>
    /// Textures générées par code (halos d'étoiles, nébuleuses, vaisseaux, coins arrondis).
    /// Temporaire : à remplacer progressivement par de vrais assets graphiques.
    /// </summary>
    public static class ProceduralArt
    {
        static Sprite glow, ring, ship, rounded, flare;
        static Material spriteMaterial;

        public static Material SpriteMaterial => spriteMaterial ??= new Material(Shader.Find("Sprites/Default"));

        /// <summary>Halo radial doux, 1 unité de large.</summary>
        public static Sprite Glow => glow ??= Radial(128, t => Mathf.Pow(1f - t, 2.4f));

        /// <summary>Anneau fin, 1 unité de large.</summary>
        public static Sprite Ring => ring ??= Radial(128, t => Mathf.Exp(-Mathf.Pow((t - 0.86f) / 0.04f, 2f)));

        /// <summary>Croix de diffraction pour les étoiles brillantes.</summary>
        public static Sprite Flare => flare ??= MakeFlare(128);

        public static Sprite Ship => ship ??= MakeShip(64);

        static Sprite fadeRight;

        /// <summary>Dégradé horizontal opaque à gauche, transparent à droite (UI).</summary>
        public static Sprite FadeRight => fadeRight ??= MakeFadeRight(256);

        static Sprite MakeFadeRight(int w)
        {
            var tex = NewTex(w, 1);
            var px = new Color32[w];
            for (int x = 0; x < w; x++)
            {
                float t = x / (w - 1f);
                px[x] = new Color32(255, 255, 255, (byte)(255 * (1f - Mathf.SmoothStep(0.35f, 1f, t))));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, 1), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>Rectangle à coins arrondis, découpé en 9 (UI).</summary>
        public static Sprite Rounded => rounded ??= MakeRounded(64, 18);

        static Texture2D NewTex(int w, int h)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
        }

        static Sprite Radial(int size, Func<float, float> alpha)
        {
            var tex = NewTex(size, size);
            var px = new Color32[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                float t = Mathf.Sqrt(dx * dx + dy * dy) / r;
                float a = t >= 1f ? 0f : Mathf.Clamp01(alpha(t));
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        static Sprite MakeFlare(int size)
        {
            var tex = NewTex(size, size);
            var px = new Color32[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Abs(x + 0.5f - r) / r, dy = Mathf.Abs(y + 0.5f - r) / r;
                float a = Mathf.Exp(-dy * 40f) * (1f - dx) + Mathf.Exp(-dx * 40f) * (1f - dy);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        static Sprite MakeShip(int size)
        {
            // Flèche pointant vers le haut (+Y), aile gauche plus sombre pour donner du volume.
            var tex = NewTex(size, size);
            var px = new Color32[size * size];
            Vector2 nose = new(32, 60), tailL = new(10, 6), tailR = new(54, 6), notch = new(32, 20);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                byte v = 0, a = 0;
                if (InTri(p, tailL, notch, nose)) { v = 175; a = 255; }
                else if (InTri(p, notch, tailR, nose)) { v = 255; a = 255; }
                px[y * size + x] = new Color32(v, v, v, a);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Sign(Vector2 p1, Vector2 p2, Vector2 p3) => (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
            float d1 = Sign(p, a, b), d2 = Sign(p, b, c), d3 = Sign(p, c, a);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        static Sprite MakeRounded(int size, int radius)
        {
            var tex = NewTex(size, size);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                float a = Mathf.Clamp01(radius - d + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            float b = radius + 2;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        // ---------- Fonds ----------

        static float Fbm(float x, float y, int octaves = 5)
        {
            float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Mathf.PerlinNoise(x * freq, y * freq) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.03f;
            }
            return sum / norm;
        }

        /// <summary>Nébuleuse violette/bleue avec distorsion, bords fondus au noir.</summary>
        public static Texture2D Nebula(int w, int h, int seed)
        {
            var rng = new System.Random(seed);
            float ox = rng.Next(0, 1000), oy = rng.Next(0, 1000);
            var tex = NewTex(w, h);
            var px = new Color[w * h];

            Color baseCol = new(0.012f, 0.014f, 0.03f);
            Color purple = new(0.42f, 0.16f, 0.55f);
            Color blue = new(0.12f, 0.22f, 0.5f);
            Color rose = new(0.55f, 0.2f, 0.32f);
            float aspect = (float)w / h;

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (float)x / w * 4.2f * aspect / 1.78f + ox, v = (float)y / h * 4.2f / 1.78f + oy;
                float q = Fbm(u, v);
                float n1 = Fbm(u + q * 1.8f + 5.2f, v + q * 1.8f + 1.3f);
                float n2 = Fbm(u * 1.6f + 9.1f, v * 1.6f + 3.7f);
                float n3 = Fbm(u * 0.7f + 21f, v * 0.7f + 11f, 3);

                float a1 = Mathf.Pow(Mathf.Clamp01((n1 - 0.33f) * 2.2f), 1.8f);
                float a2 = Mathf.Pow(Mathf.Clamp01((n2 - 0.38f) * 2.4f), 2.1f);
                float a3 = Mathf.Pow(Mathf.Clamp01((n3 - 0.5f) * 3f), 2f);

                // Fondu elliptique vers le noir pur (= couleur de fond de la caméra) : aucune limite visible.
                float ex = (x + 0.5f) / w * 2f - 1f, ey = (y + 0.5f) / h * 2f - 1f;
                float edge = 1f - Mathf.SmoothStep(0.72f, 1f, Mathf.Sqrt(ex * ex + ey * ey));

                var c = (baseCol + purple * a1 * 1.9f + blue * a2 * 1.7f + rose * a3 * 0.75f) * edge;
                c.a = 1f;
                px[y * w + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        /// <summary>Champ d'étoiles lointaines sur fond transparent.</summary>
        public static Texture2D Starfield(int w, int h, int seed, int count)
        {
            var rng = new System.Random(seed);
            var tex = NewTex(w, h);
            var px = new Color32[w * h];
            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(w), y = rng.Next(h);
                float b = Mathf.Pow((float)rng.NextDouble(), 3f);
                byte a = (byte)(60 + b * 195);
                double tint = rng.NextDouble();
                var c = tint < 0.15 ? new Color32(255, 220, 190, a) : tint < 0.3 ? new Color32(190, 210, 255, a) : new Color32(255, 255, 255, a);
                px[y * w + x] = c;
                if (b > 0.6f && x + 1 < w && y + 1 < h)
                {
                    c.a = (byte)(a / 2);
                    px[y * w + x + 1] = c;
                    px[(y + 1) * w + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
