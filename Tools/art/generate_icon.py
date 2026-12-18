"""
Génère l'icône de l'app : monogramme « GT » en pierre taillée (même rendu que le titre)
sur un fond spatial (nébuleuse, étoiles) avec la planète du menu principal en bas à droite.

Usage : python Tools/art/generate_icon.py <racine du projet Unity> [racine contenant les textures du hub]
Sortie : Assets/Icons/app_icon.png (1024 x 1024, opaque, comme l'exige l'App Store)
"""
import os
import sys

import numpy as np
from PIL import Image, ImageFilter, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from generate_ui import (C, FONTS, ROOT, blur, fbm, from_img, lighting, ramp,  # noqa: E402
                         stone_texture, text_mask, to_img)

OUT = os.path.join(ROOT, "Assets", "Icons")
S = 2048          # rendu en 2x puis réduit en 1024
FINAL = 1024


def fblur(arr, sigma):
    """Flou gaussien en flottant (sans quantification 8 bits), par FFT."""
    h, w = arr.shape
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.rfftfreq(w)[None, :]
    g = np.exp(-2 * (np.pi * sigma) ** 2 * (fx * fx + fy * fy))
    return np.fft.irfft2(np.fft.rfft2(arr) * g, s=(h, w)).astype(np.float32)


def upscaled(fn, h, w, k):
    """Calcule une texture à basse résolution puis l'agrandit (garde l'échelle du titre)."""
    small = fn(max(2, h // k), max(2, w // k))
    chans = [np.asarray(Image.fromarray(small[..., i].astype(np.float32), "F").resize((w, h), Image.BICUBIC))
             for i in range(small.shape[2])]
    return np.dstack(chans)


# ----------------------------------------------------------------- fond spatial

def space_background(n, seed=11, include_planet=True):
    ys, xs = np.mgrid[0:n, 0:n].astype(np.float32) / n

    # Dégradé de base : bleu nuit profond.
    col = np.dstack([0.010 + 0.02 * ys, 0.014 + 0.025 * ys, 0.035 + 0.05 * (1 - ys)])

    # Nébuleuse : nuages fbm colorés (violet / bleu / touche dorée), déformés pour un aspect gazeux.
    warp = fbm(n, n, n / 3, 4, seed + 5)
    neb1 = fbm(n, n, n / 2.2, 7, seed)
    neb2 = fbm(n, n, n / 3.0, 7, seed + 40)
    neb3 = fbm(n, n, n / 4.0, 6, seed + 80)
    d = np.sqrt((xs - 0.38 - 0.12 * warp) ** 2 + (ys - 0.42) ** 2)
    band = np.exp(-((xs * 0.8 + ys * 0.6 - 0.75 - 0.25 * (warp - 0.5)) ** 2) / 0.05)  # traînée diagonale
    m1 = np.clip((neb1 - 0.42) * 2.6, 0, 1) ** 1.6 * (0.35 + 0.9 * band)
    m2 = np.clip((neb2 - 0.48) * 3.0, 0, 1) ** 1.8 * (0.25 + band)
    m3 = np.clip((neb3 - 0.55) * 3.5, 0, 1) ** 2.0 * np.exp(-d * d / 0.10)
    col += m1[..., None] * C(0.30, 0.10, 0.45) * 0.9
    col += m2[..., None] * C(0.06, 0.22, 0.50) * 0.9
    col += m3[..., None] * C(0.75, 0.48, 0.20) * 0.55
    # Poussière sombre qui découpe la nébuleuse.
    dust = np.clip((fbm(n, n, n / 6, 6, seed + 120) - 0.5) * 3, 0, 1)
    col *= (1 - 0.55 * dust)[..., None]

    # Étoiles : beaucoup de petites, quelques brillantes avec halo et aigrettes.
    rng = np.random.default_rng(seed)
    stars = np.zeros((n, n), np.float32)
    k = 5200
    sx, sy = rng.integers(0, n, k), rng.integers(0, n, k)
    stars[sy, sx] = rng.random(k) ** 3 * 0.9 + 0.1
    fine = fblur(stars, 1.1) * 3.5
    big = np.zeros((n, n), np.float32)
    for _ in range(26):
        x, y = rng.integers(40, n - 40, 2)
        big[y, x] = 1.0
    glow = fblur(big, 3) * 40 + fblur(big, 12) * 120
    spikes = np.zeros((n, n), np.float32)
    for _ in range(5):
        x, y = rng.integers(160, n - 160, 2)
        L = rng.integers(60, 140)
        r = np.arange(-L, L + 1)
        fall = (1 - np.abs(r) / L) ** 3
        spikes[y, x + r] = np.maximum(spikes[y, x + r], fall)
        spikes[y + r, x] = np.maximum(spikes[y + r, x], fall)
    spikes = fblur(spikes, 1.5) * 2.0 + fblur(spikes, 6) * 1.5
    tint = np.dstack([np.ones((n, n)), 0.95 + 0.05 * neb1, 0.9 + 0.15 * neb2])
    col += (fine + glow + spikes)[..., None] * tint * C(0.95, 0.95, 1.0)

    if include_planet:
        col = hub_planet(col, xs, ys, n)

    # Vignettage.
    v = np.sqrt((xs - 0.5) ** 2 + (ys - 0.5) ** 2)
    col *= (1.05 - 0.55 * v ** 1.6)[..., None]
    return np.clip(col, 0, 1)


# ----------------------------------------------------------------- planète du menu principal

TEX = os.path.join(sys.argv[2] if len(sys.argv) > 2 else ROOT, "Assets", "Resources", "Textures")


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def euler_unity(x, y, z):
    """Matrice de Quaternion.Euler(x, y, z) de Unity (rotation Z, puis X, puis Y)."""
    x, y, z = np.radians([x, y, z])
    rx = np.array([[1, 0, 0], [0, np.cos(x), -np.sin(x)], [0, np.sin(x), np.cos(x)]])
    ry = np.array([[np.cos(y), 0, np.sin(y)], [0, 1, 0], [-np.sin(y), 0, np.cos(y)]])
    rz = np.array([[np.cos(z), -np.sin(z), 0], [np.sin(z), np.cos(z), 0], [0, 0, 1]])
    return ry @ rx @ rz


def hub_planet(col, xs, ys, n, cx=1.18, cy=1.22, R=0.62, spin=0.62, texture_dir=TEX):
    """La planète de l'accueil (HubDecor + shader Planet3D) : mêmes textures, même inclinaison,
    même éclairage (soleil à gauche), vue en grand bord dans le coin bas-droit."""
    surf_img = np.asarray(Image.open(os.path.join(texture_dir, "hub_planete_surface.png")).convert("RGBA"), np.float32) / 255
    cl_img = np.asarray(Image.open(os.path.join(texture_dir, "hub_planete_nuages.png")).convert("RGBA"), np.float32) / 255
    th, tw = surf_img.shape[:2]

    # Repère de vue Unity : x à droite, y en haut, z vers la caméra.
    vx, vy = (xs - cx) / R, -(ys - cy) / R
    r2 = vx * vx + vy * vy
    disk = np.clip((1 - np.sqrt(r2)) * R * n / 2.0, 0, 1)
    vz = np.sqrt(np.clip(1 - r2, 0, 1))
    inside = r2 < 1

    # Point de la sphère vu par la caméra (qui regarde vers +z du monde) -> repère de l'objet.
    world = np.stack([vx, vy, -vz], -1)
    obj = world @ euler_unity(18, 0, -22)  # inverse de la rotation = transposée
    ox, oy, oz = obj[..., 0], obj[..., 1], obj[..., 2]
    v = np.arccos(np.clip(-oy, -1, 1)) / np.pi
    u = (np.arctan2(oz, ox) / (2 * np.pi) + spin) % 1.0

    def sample(img, du=0.0, dv=0.0):
        px_ = (((u + du) % 1.0) * (tw - 1)).astype(np.int32)
        py_ = ((1 - np.clip(v + dv, 0, 1)) * (th - 1)).astype(np.int32)
        return img[py_, px_]

    surf = sample(surf_img)
    cl = sample(cl_img)
    shadow = sample(cl_img, 0.004, -0.003)[..., 0]

    nrm = np.stack([vx, vy, vz], -1)
    lv = np.array([-0.72, 0.32, 0.6]); lv /= np.linalg.norm(lv)
    ndl = nrm @ lv
    day = smoothstep(-0.12, 0.55, ndl)
    ground = surf[..., :3] * (1 - shadow * 0.45)[..., None]
    h = lv + np.array([0, 0, 1.0]); h /= np.linalg.norm(h)
    spec = np.clip(nrm @ h, 0, 1) ** 70 * surf[..., 3] * (1 - cl[..., 0]) * 0.9
    c = (ground * (1 - cl[..., :1]) + np.array([0.95, 0.96, 1.0]) * cl[..., :1]) * day[..., None]
    c += (spec * day)[..., None] * np.array([1, 0.93, 0.8])
    night = 1 - smoothstep(-0.3, 0.05, ndl)
    c += (cl[..., 1] * night * (1 - cl[..., 0] * 0.8))[..., None] * np.array([1.0, 0.68, 0.32]) * 1.1
    atmo = np.array([0.35, 0.62, 1.0])
    fres = (1 - np.clip(vz, 0, 1)) ** 2.6
    c += atmo * (fres * np.clip(ndl * 0.9 + 0.35, 0, 1))[..., None] * 1.5
    c = c * (1 - (fres * 0.5)[..., None]) + c * np.array([0.85, 0.92, 1.05]) * (fres * 0.5)[..., None]
    c = np.where(inside[..., None], c + 0.012, 0).astype(np.float32)

    # Halo d'atmosphère derrière la planète (comme le sprite du hub), décalé vers le soleil.
    hx, hy = (xs - cx + 0.012) / (R * 1.16), (ys - cy + 0.005) / (R * 1.16)
    t = np.sqrt(hx * hx + hy * hy)
    inner = 1 / 1.16
    halo = np.where(t <= inner, 1.0, np.clip(1 - (t - inner) / (1 - inner), 0, 1) ** 2.6)
    col = col + halo[..., None] * np.array([0.35, 0.6, 1.0]) * 0.55 * 0.6
    return (col * (1 - disk[..., None]) + c * disk[..., None]).astype(np.float32)


# ----------------------------------------------------------------- monogramme en pierre

def monogram(n):
    font = ImageFont.truetype(os.path.join(FONTS, "Cinzel.ttf"), 1000)
    font.set_variation_by_axes([900])
    t = text_mask("GT", font, 30)
    # Le monogramme occupe ~70 % de la largeur (zone sûre des coins arrondis iOS).
    target_w = int(n * 0.70)
    t = t.resize((target_w, int(t.height * target_w / t.width)), Image.LANCZOS)
    letters = Image.new("L", (n, n), 0)
    letters.paste(t, ((n - t.width) // 2, (n - t.height) // 2 - int(n * 0.015)))

    k = n / 400.0  # rapport d'échelle avec le titre (lettres ~145 px de haut dans title.png)
    m = from_img(letters)
    bevel = int(9 * k * 0.9)
    height = blur(ramp(m, bevel), 1.2 * k)
    light = np.clip(lighting(height, 16.0 * k * 1.6), 0.15, 2.4)
    stone = upscaled(lambda h, w: stone_texture(h, w, 4), n, n, max(1, int(k * 0.5)))
    col = stone * (0.35 + 0.85 * light)[..., None]
    col += (np.clip(light - 1.2, 0, 1) * 0.45)[..., None] * C(0.95, 0.9, 0.8)
    ys = np.linspace(0, 1, n, dtype=np.float32)
    col *= (1.10 - 0.30 * ys)[:, None, None]

    # Liseré de bronze, plus épais que sur le titre pour rester lisible en petit.
    rim_px = int(2.2 * k) | 1
    dil = from_img(letters.filter(ImageFilter.MaxFilter(rim_px)))
    rim = np.clip(dil - m, 0, 1)
    rim_light = np.clip(lighting(blur(dil, 2 * k), 10.0 * k), 0.3, 2.0)
    bronze = C(0.62, 0.45, 0.22) * (0.55 + 0.55 * rim_light[..., None])

    # Halo doré derrière les lettres + ombre portée pour les détacher du ciel.
    halo = fblur(dil, 14 * k) * 1.0
    shadow = fblur(np.roll(np.roll(dil, int(4 * k), 0), int(2.5 * k), 1), 4 * k) * 0.9
    return col, m, bronze, rim, halo, shadow


def build():
    os.makedirs(OUT, exist_ok=True)
    bg = space_background(S)
    col, m, bronze, rim, halo, shadow = monogram(S)

    out = bg + halo[..., None] * C(0.85, 0.60, 0.25) * 0.45
    out *= (1 - shadow * 0.85)[..., None]
    for c, a in [(bronze, rim), (col, m)]:
        out = out * (1 - a[..., None]) + c * a[..., None]

    img = to_img(out).convert("RGB").resize((FINAL, FINAL), Image.LANCZOS)
    path = os.path.join(OUT, "app_icon.png")
    img.save(path)
    print("  ", path, img.size)


if __name__ == "__main__":
    build()
