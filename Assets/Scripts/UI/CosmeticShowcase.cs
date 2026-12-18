using System.Collections.Generic;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Aperçu « en action » d'un cosmétique, avant de l'acheter : une petite scène animée en boucle (vaisseau qui file avec
    /// sa traînée, escadrille aux couleurs de la flotte, explosion qui se rejoue, nébuleuse qui dérive, coque qui tourne,
    /// façades de jour puis de nuit, titre sous le nom du commandant).
    /// </summary>
    public class CosmeticShowcase : MonoBehaviour
    {
        CosmeticDef item;
        RectTransform stage;
        float t;

        // Éléments animés, selon la catégorie.
        Image ship, glow, flash, ring, day, night, nebulaA, nebulaB, shine;
        readonly List<Image> ships = new();
        readonly List<(Image img, Vector2 velocity, float life)> particles = new();
        readonly List<Image> pool = new();
        readonly List<Image> stars = new();
        float spawn;

        public static CosmeticShowcase Create(Transform parent, CosmeticDef d)
        {
            var bg = UIKit.Panel(parent, new Color(0.01f, 0.015f, 0.04f, 1f), "Showcase");
            bg.gameObject.AddComponent<RectMask2D>();
            var show = bg.gameObject.AddComponent<CosmeticShowcase>();
            show.item = d;
            show.stage = bg.rectTransform;
            show.Build();
            return show;
        }

        Image Img(Sprite sprite, Color color, Vector2 size, bool keepAspect = true)
        {
            var img = UIKit.NewRect(stage, "Fx").gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.preserveAspect = keepAspect;
            img.raycastTarget = false;
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            img.rectTransform.sizeDelta = size;
            return img;
        }

        void Build()
        {
            // Champ d'étoiles qui scintille, commun à toutes les scènes.
            var rng = new System.Random(item.Id.GetHashCode());
            for (int i = 0; i < 40; i++)
            {
                float size = 2f + (float)rng.NextDouble() * 4f;
                var star = Img(ProceduralArt.Glow, new Color(1, 1, 1, 0.4f), new Vector2(size, size) * 2f);
                star.rectTransform.anchorMin = star.rectTransform.anchorMax = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
                stars.Add(star);
            }

            var d = item;
            switch (d.Category)
            {
                case CosmeticCategory.Trail:
                    ship = Img(UISkin.Sprite("vaisseau_chasseur"), Color.white, new Vector2(110, 110));
                    break;
                case CosmeticCategory.FleetTint:
                    var tint = Color.Lerp(d.Primary, Color.white, 0.35f);
                    for (int i = 0; i < 3; i++)
                    {
                        var e = Img(ProceduralArt.Glow, d.Secondary, new Vector2(60, 60));
                        ships.Add(e);
                        ships.Add(Img(UISkin.Sprite("vaisseau_chasseur"), tint, new Vector2(i == 0 ? 130 : 100, i == 0 ? 130 : 100)));
                    }
                    break;
                case CosmeticCategory.Explosion:
                    ship = Img(UISkin.Sprite("vaisseau_destroyer"), new Color(0.8f, 0.85f, 0.95f), new Vector2(200, 200));
                    flash = Img(ProceduralArt.Glow, d.Primary, new Vector2(10, 10));
                    ring = Img(ProceduralArt.Ring, d.Secondary, new Vector2(10, 10));
                    break;
                case CosmeticCategory.Nebula:
                    nebulaA = Img(ProceduralArt.Glow, new Color(d.Primary.r, d.Primary.g, d.Primary.b, 0.85f), new Vector2(700, 420), false);
                    nebulaB = Img(ProceduralArt.Glow, new Color(d.Secondary.r, d.Secondary.g, d.Secondary.b, 0.7f), new Vector2(600, 380), false);
                    break;
                case CosmeticCategory.ShipSkin:
                    glow = Img(ProceduralArt.Glow, new Color(d.Secondary.r, d.Secondary.g, d.Secondary.b, 0.7f), new Vector2(420, 300), false);
                    ship = Img(UISkin.Sprite("vaisseau_destroyer"), d.Primary, new Vector2(300, 300));
                    shine = Img(ProceduralArt.Flare, new Color(1, 1, 1, 0.5f), new Vector2(120, 120));
                    break;
                case CosmeticCategory.BuildingSkin:
                    glow = Img(ProceduralArt.Glow, new Color(d.Secondary.r, d.Secondary.g, d.Secondary.b, 0.4f), new Vector2(460, 300), false);
                    day = Img(UISkin.Sprite("bat_immeubles"), Color.Lerp(d.Primary, Color.white, 0.3f), new Vector2(260, 260));
                    night = Img(UISkin.Sprite("bat_immeubles_nuit"), Color.Lerp(d.Primary, Color.white, 0.3f), new Vector2(260, 260));
                    break;
                default: // titre : la plaque du commandant
                    string commander = Net.ServerConnection.KnownName;
                    if (string.IsNullOrEmpty(commander)) commander = Loc.T("Commandant");
                    var name = UISkin.Text(stage, commander.ToUpperInvariant(), 44, UISkin.TextSteel, UISkin.FontTitle, TextAnchor.MiddleCenter);
                    UIKit.Place(name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 36), new Vector2(900, 60));
                    var title = UISkin.Text(stage, Loc.F("« {0} »", d.Name), 34, d.Primary, UISkin.FontTitle, TextAnchor.MiddleCenter);
                    UIKit.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -26), new Vector2(900, 50));
                    title.gameObject.AddComponent<Shadow>().effectColor = new Color(d.Secondary.r, d.Secondary.g, d.Secondary.b, 0.8f);
                    glow = Img(ProceduralArt.Glow, new Color(d.Primary.r, d.Primary.g, d.Primary.b, 0.25f), new Vector2(700, 180), false);
                    glow.transform.SetSiblingIndex(stars.Count);
                    shine = Img(ProceduralArt.FadeRight, new Color(1, 1, 1, 0.18f), new Vector2(160, 60), false);
                    break;
            }
        }

        Image Particle(Color color, float size)
        {
            Image img;
            if (pool.Count > 0)
            {
                img = pool[pool.Count - 1];
                pool.RemoveAt(pool.Count - 1);
                img.gameObject.SetActive(true);
            }
            else img = Img(ProceduralArt.Glow, color, Vector2.one);
            img.color = color;
            img.rectTransform.sizeDelta = new Vector2(size, size);
            if (ship != null) img.transform.SetSiblingIndex(ship.transform.GetSiblingIndex()); // derrière le vaisseau
            return img;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            var size = stage.rect.size;
            float w = size.x, h = size.y;
            var d = item;

            for (int i = 0; i < stars.Count; i++)
            {
                var c = stars[i].color;
                c.a = 0.25f + 0.25f * Mathf.Sin(t * (1.3f + i * 0.17f) + i);
                stars[i].color = c;
            }

            switch (d.Category)
            {
                case CosmeticCategory.Trail:
                {
                    // Le vaisseau traverse la scène en ondulant ; sa traînée s'étire derrière lui.
                    float loop = (t % 3.2f) / 3.2f;
                    float x = Mathf.Lerp(-w * 0.6f, w * 0.6f, loop);
                    float y = Mathf.Sin(loop * Mathf.PI * 2f) * h * 0.18f;
                    var pos = new Vector2(x, y);
                    float slope = Mathf.Cos(loop * Mathf.PI * 2f) * h * 0.18f * Mathf.PI * 2f / (w * 1.2f);
                    ship.rectTransform.anchoredPosition = pos;
                    ship.rectTransform.localEulerAngles = new Vector3(0, 0, Mathf.Atan(slope) * Mathf.Rad2Deg);
                    spawn -= dt;
                    while (spawn <= 0)
                    {
                        spawn += 0.012f;
                        var p = Particle(Random.value < 0.6f ? d.Primary : d.Secondary, 26f);
                        p.rectTransform.anchoredPosition = pos + new Vector2(-40, Random.Range(-4f, 4f));
                        particles.Add((p, new Vector2(-30f, Random.Range(-12f, 12f)), 0.9f));
                    }
                    break;
                }
                case CosmeticCategory.FleetTint:
                {
                    var formation = new[] { new Vector2(60, 0), new Vector2(-70, 70), new Vector2(-70, -70) };
                    float drift = Mathf.Sin(t * 0.6f) * 40f;
                    for (int i = 0; i < 3; i++)
                    {
                        var at = formation[i] + new Vector2(drift, Mathf.Sin(t * 1.4f + i) * 8f);
                        ships[i * 2 + 1].rectTransform.anchoredPosition = at;
                        var engine = ships[i * 2];
                        engine.rectTransform.anchoredPosition = at + new Vector2(i == 0 ? -58 : -45, 0);
                        float k = 0.7f + 0.3f * Mathf.Sin(t * 12f + i * 2f);
                        engine.rectTransform.sizeDelta = new Vector2(70, 50) * k;
                    }
                    break;
                }
                case CosmeticCategory.Explosion:
                {
                    // Un destroyer touché explose, puis un autre arrive : la boucle dure 2,4 s.
                    float loop = t % 2.4f;
                    bool alive = loop < 0.9f;
                    ship.enabled = alive || loop > 2.1f;
                    ship.rectTransform.anchoredPosition = new Vector2(loop > 2.1f ? Mathf.Lerp(-w * 0.6f, 0, (loop - 2.1f) / 0.3f) : 0, 0);
                    float e = loop - 0.9f;
                    if (e >= 0 && e < 1.2f)
                    {
                        float k = e / 1.2f;
                        flash.enabled = ring.enabled = true;
                        flash.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(80, 420, Mathf.Sqrt(k));
                        flash.color = new Color(d.Primary.r, d.Primary.g, d.Primary.b, 1f - k);
                        ring.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(40, 520, k);
                        ring.color = new Color(d.Secondary.r, d.Secondary.g, d.Secondary.b, (1f - k) * 0.9f);
                        if (e < dt * 1.5f)
                            for (int i = 0; i < 24; i++)
                            {
                                float a = i / 24f * Mathf.PI * 2f + Random.value * 0.3f;
                                var p = Particle(Random.value < 0.5f ? d.Primary : Color.Lerp(d.Secondary, Color.white, 0.4f), Random.Range(14f, 30f));
                                p.rectTransform.anchoredPosition = Vector2.zero;
                                particles.Add((p, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(160f, 320f), 1f));
                            }
                    }
                    else flash.enabled = ring.enabled = false;
                    break;
                }
                case CosmeticCategory.Nebula:
                    nebulaA.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(t * 0.25f) * 90f - 120f, Mathf.Cos(t * 0.2f) * 40f);
                    nebulaB.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(t * 0.22f) * 90f + 140f, Mathf.Sin(t * 0.27f) * 50f - 20f);
                    nebulaA.rectTransform.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(t * 0.5f));
                    nebulaB.rectTransform.localScale = Vector3.one * (1f + 0.08f * Mathf.Cos(t * 0.45f));
                    break;
                case CosmeticCategory.ShipSkin:
                {
                    // La coque se balance doucement, un reflet passe sur elle.
                    ship.rectTransform.anchoredPosition = new Vector2(0, Mathf.Sin(t * 1.2f) * 10f);
                    ship.rectTransform.localEulerAngles = new Vector3(0, 0, Mathf.Sin(t * 0.7f) * 6f);
                    ship.rectTransform.localScale = new Vector3(1f + 0.03f * Mathf.Sin(t * 0.9f), 1f, 1f);
                    glow.rectTransform.localScale = Vector3.one * (0.95f + 0.08f * Mathf.Sin(t * 2f));
                    float sweep = (t % 2.6f) / 2.6f;
                    shine.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-170, 170, sweep), Mathf.Lerp(40, -40, sweep));
                    shine.color = new Color(1, 1, 1, 0.55f * Mathf.Sin(sweep * Mathf.PI));
                    break;
                }
                case CosmeticCategory.BuildingSkin:
                {
                    // Le jour tombe puis se lève : les façades s'allument la nuit.
                    float k = 0.5f + 0.5f * Mathf.Sin(t * 0.9f);
                    night.color = new Color(night.color.r, night.color.g, night.color.b, k);
                    day.color = new Color(day.color.r, day.color.g, day.color.b, 1f - k * 0.6f);
                    glow.color = new Color(d.Secondary.r, d.Secondary.g, d.Secondary.b, 0.15f + 0.4f * k);
                    break;
                }
                default:
                {
                    float sweep = (t % 2.8f) / 2.8f;
                    shine.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-360, 360, sweep), -26);
                    glow.rectTransform.localScale = Vector3.one * (0.95f + 0.07f * Mathf.Sin(t * 1.6f));
                    break;
                }
            }

            for (int i = particles.Count - 1; i >= 0; i--)
            {
                var (img, v, life) = particles[i];
                life -= dt;
                if (life <= 0)
                {
                    img.gameObject.SetActive(false);
                    pool.Add(img);
                    particles.RemoveAt(i);
                    continue;
                }
                img.rectTransform.anchoredPosition += v * dt;
                var c = img.color;
                c.a = Mathf.Clamp01(life);
                img.color = c;
                img.rectTransform.sizeDelta *= 1f - 0.6f * dt;
                particles[i] = (img, v * (1f - 1.5f * dt), life);
            }
        }
    }
}
