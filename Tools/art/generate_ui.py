"""
Génère les visuels d'interface (titre en pierre, cadres de boutons, panneaux, ornements).

Usage : python Tools/art/generate_ui.py <racine du projet Unity>
Sortie : Assets/Resources/UI/*.png
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
OUT = os.path.join(ROOT, "Assets", "Resources", "UI")
FONTS = os.path.join(ROOT, "Assets", "Resources", "Fonts")
SS = 4  # suréchantillonnage pour des bords lisses

os.makedirs(OUT, exist_ok=True)


# ----------------------------------------------------------------- outils

def to_img(arr):
    return Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8))


def from_img(img):
    return np.asarray(img, np.float32) / 255.0


def value_noise(h, w, scale, seed):
    r = np.random.default_rng(seed)
    gh, gw = max(2, int(h / scale) + 3), max(2, int(w / scale) + 3)
    g = Image.fromarray(r.random((gh, gw)).astype(np.float32), mode="F")
    return np.asarray(g.resize((w, h), Image.BICUBIC), np.float32)


def fbm(h, w, scale, octaves, seed):
    total, amp, norm = np.zeros((h, w), np.float32), 1.0, 0.0
    for i in range(octaves):
        total += value_noise(h, w, max(1.5, scale / (2 ** i)), seed + i * 17) * amp
        norm += amp
        amp *= 0.5
    return total / norm


def blur(arr, r):
    return from_img(to_img(arr).filter(ImageFilter.GaussianBlur(r)))


def ramp(mask, width):
    """Hauteur 0 au bord de la forme -> 1 à 'width' pixels à l'intérieur (biseau)."""
    cur = to_img(mask)
    acc = mask.copy()
    for _ in range(width):
        cur = cur.filter(ImageFilter.MinFilter(3))
        acc += from_img(cur)
    return acc / (width + 1)


def lighting(height, strength, light=(-0.55, 0.65, 1.0)):
    """Éclairage d'une carte de hauteur ; 1.0 = surface plate."""
    gy, gx = np.gradient(height)
    nx, ny = -gx * strength, gy * strength
    L = np.array(light, np.float32)
    L /= np.linalg.norm(L)
    d = (nx * L[0] + ny * L[1] + L[2]) / np.sqrt(nx * nx + ny * ny + 1)
    return d / L[2]


def chamfer(x0, y0, x1, y1, tl, tr, br, bl):
    return [(x0 + tl, y0), (x1 - tr, y0), (x1, y0 + tr), (x1, y1 - br),
            (x1 - br, y1), (x0 + bl, y1), (x0, y1 - bl), (x0, y0 + tl)]


def shape_mask(w, h, inset, cuts):
    im = Image.new("L", (w, h), 0)
    i = inset * SS
    c = [max(0, k) * SS for k in cuts]
    ImageDraw.Draw(im).polygon(chamfer(i, i, w - 1 - i, h - 1 - i, *c), fill=255)
    return from_img(im)


def rgba(col, alpha):
    return np.dstack([np.clip(col, 0, 1), np.clip(alpha, 0, 1)])


def save(arr, name, size):
    img = Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8), "RGBA")
    if img.size != size:
        img = img.resize(size, Image.LANCZOS)
    img.save(os.path.join(OUT, name + ".png"))
    print("  ", name, size)


C = lambda *v: np.array(v, np.float32)


# ----------------------------------------------------------------- cadres

def frame(name, W, H, *, metal, fill_top, fill_bot, accent, fill_alpha=1.0, cut=18, small=6,
          ring=5, glow=0.0, accent_alpha=0.55, rivets=False, seed=1):
    w, h = W * SS, H * SS
    cuts = (cut, small, cut, small)
    outer = shape_mask(w, h, 0, cuts)
    inner = shape_mask(w, h, ring, (cut - ring // 2, small - 2, cut - ring // 2, small - 2))
    line = shape_mask(w, h, ring + 4, (cut - 4, small - 3, cut - 4, small - 3)) \
        - shape_mask(w, h, ring + 5, (cut - 5, small - 3, cut - 5, small - 3))

    height = ramp(outer, 4 * SS) - 0.7 * ramp(inner, 3 * SS)
    light = np.clip(lighting(blur(height, SS), 10.0), 0.25, 1.9)

    yy = np.linspace(0, 1, h, dtype=np.float32)[:, None, None]
    fill = fill_top * (1 - yy) + fill_bot * yy
    fill = fill * (0.92 + 0.16 * fbm(h, w, 60 * SS, 3, seed)[..., None])

    # Métal brossé : stries horizontales.
    streak = value_noise(h, w, 1, seed + 5)
    streak = from_img(to_img(streak).resize((w // 40 + 1, h), Image.BILINEAR).resize((w, h), Image.BILINEAR))
    metal_col = metal * (0.8 + 0.25 * (1 - yy)) * (0.9 + 0.2 * streak[..., None])

    inn = inner[..., None]
    col = fill * inn + metal_col * (1 - inn)
    col = col * np.where(inn > 0.5, 1.0, light[..., None])
    col += (np.clip(light - 1.15, 0, 1) * 0.6)[..., None] * (1 - inn)  # reflets sur le métal

    # Lueur intérieure (survol / appui).
    if glow > 0:
        g = (1 - ramp(inner, 16 * SS)) * inner
        col += accent * (g * glow)[..., None]

    # Filet intérieur + accents sur les coins coupés.
    la = (line * accent_alpha)[..., None]
    col = col * (1 - la) + accent * la

    acc = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(acc)
    o, k = (ring + 2.5) * SS, cut * SS
    d.line([(o, o + k * 0.75), (o + k * 0.75, o)], fill=255, width=2 * SS)
    d.line([(w - 1 - o, h - 1 - o - k * 0.75), (w - 1 - o - k * 0.75, h - 1 - o)], fill=255, width=2 * SS)
    # Petits traits aux deux autres coins.
    t = 10 * SS
    d.line([(w - 1 - o - t, o), (w - 1 - o, o)], fill=255, width=SS)
    d.line([(o, h - 1 - o), (o + t, h - 1 - o)], fill=255, width=SS)
    if rivets:
        r = 2.2 * SS
        for (cx, cy) in [(o + 16 * SS, ring * SS / 2), (w - o - 16 * SS, h - ring * SS / 2),
                         (w - ring * SS / 2, o + 16 * SS), (ring * SS / 2, h - o - 16 * SS)]:
            d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=255)
    a2 = (from_img(acc) * 0.95)[..., None]
    col = col * (1 - a2) + np.minimum(accent * 1.25, 1) * a2

    alpha = outer * np.where(inner > 0.5, fill_alpha, 1.0)
    save(rgba(col, alpha), name, (W, H))


def wing(name, W, H, color, accent):
    """Ornement latéral (gauche) d'un bouton ; retourné en miroir côté droit."""
    w, h = W * SS, H * SS
    im = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(im)
    s = SS
    cy = h / 2
    # Rail vertical
    d.line([(4 * s, cy - 36 * s), (4 * s, cy + 36 * s)], fill=255, width=2 * s)
    d.line([(4 * s, cy - 36 * s), (12 * s, cy - 44 * s)], fill=255, width=2 * s)
    d.line([(4 * s, cy + 36 * s), (12 * s, cy + 44 * s)], fill=255, width=2 * s)
    # Chevrons pointant vers le bouton
    for dx, size, wd in [(14, 20, 3), (24, 13, 2)]:
        x = dx * s
        d.line([(x, cy - size * s), (x + size * 0.8 * s, cy), (x, cy + size * s)], fill=255, width=wd * s, joint="curve")
    m = from_img(im)

    dia = Image.new("L", (w, h), 0)
    x = (W - 6) * s
    ImageDraw.Draw(dia).polygon([(x - 5 * s, cy), (x, cy - 5 * s), (x + 5 * s, cy), (x, cy + 5 * s)], fill=255)
    dm = from_img(dia)

    light = np.clip(lighting(blur(ramp(m + dm, 2 * SS), SS), 6.0), 0.4, 1.8)
    col = color * light[..., None] * (1 - dm[..., None]) + accent * dm[..., None]
    save(rgba(col, np.clip(m + dm, 0, 1)), name, (W, H))


# ----------------------------------------------------------------- titre en pierre

def stone_texture(h, w, seed):
    n = fbm(h, w, 160, 6, seed)
    turb = fbm(h, w, 110, 5, seed + 3)
    xs = np.arange(w, dtype=np.float32)[None, :]
    ys = np.arange(h, dtype=np.float32)[:, None]
    v1 = 1 - np.clip(np.abs(np.sin(xs * 0.006 + ys * 0.011 + turb * 11)) / 0.05, 0, 1)
    v2 = 1 - np.clip(np.abs(np.sin(xs * 0.013 - ys * 0.004 + turb * 7 + 1.7)) / 0.035, 0, 1)
    grain = fbm(h, w, 3, 2, seed + 9)
    base = 0.13 + 0.11 * n + 0.05 * grain
    col = base[..., None] * C(1.0, 0.98, 0.95)
    col += v1[..., None] * 0.20 * C(0.85, 0.8, 0.72)
    col += v2[..., None] * 0.09 * C(0.8, 0.82, 0.85)
    return col


def text_mask(text, font, tracking):
    widths = [font.getlength(ch) for ch in text]
    total = sum(widths) + tracking * (len(text) - 1)
    asc, desc = font.getmetrics()
    im = Image.new("L", (int(total) + 4, asc + desc + 4), 0)
    d = ImageDraw.Draw(im)
    x = 2.0
    for ch, cw in zip(text, widths):
        d.text((x, 2), ch, font=font, fill=255)
        x += cw + tracking
    return im.crop(im.getbbox())


def title():
    path = os.path.join(FONTS, "Cinzel.ttf")
    big = ImageFont.truetype(path, 190)
    big.set_variation_by_axes([900])
    sub = ImageFont.truetype(path, 50)
    sub.set_variation_by_axes([700])

    l1 = text_mask("GALACTICAL", big, 14)
    l2 = text_mask("TACTICS", big, 30)
    l3 = text_mask("CONQUÊTE SPATIALE", sub, 22)

    pad = 60
    W = max(l1.width, l2.width) + pad * 2
    gap, div_h = 26, 46
    H = pad + l1.height + gap + l2.height + 28 + div_h + 20 + l3.height + pad
    letters = Image.new("L", (W, H), 0)
    y = pad
    letters.paste(l1, ((W - l1.width) // 2, y)); y += l1.height + gap
    letters.paste(l2, ((W - l2.width) // 2, y)); y += l2.height + 28
    div_y = y + div_h // 2; y += div_h + 20
    sub_mask = Image.new("L", (W, H), 0)
    sub_mask.paste(l3, ((W - l3.width) // 2, y))

    m = from_img(letters)
    h, w = m.shape

    # Pierre taillée : biseau marqué, lumière rasante en haut à gauche.
    height = blur(ramp(m, 9), 1.2)
    light = np.clip(lighting(height, 16.0), 0.15, 2.2)
    stone = stone_texture(h, w, 4)
    col = stone * (0.30 + 0.75 * light)[..., None]
    col += (np.clip(light - 1.25, 0, 1) * 0.35)[..., None] * C(0.95, 0.9, 0.8)  # arêtes éclairées
    col *= (1.05 - 0.25 * np.linspace(0, 1, h, dtype=np.float32))[:, None, None]  # plus sombre en bas

    # Liseré de bronze sombre autour des lettres.
    dil = from_img(letters.filter(ImageFilter.MaxFilter(5)))
    rim = np.clip(dil - m, 0, 1)
    bronze = C(0.42, 0.31, 0.17)

    # Séparateur orné : ligne + losange central.
    orn = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(orn)
    cx = W // 2
    half = int(W * 0.36)
    d.line([(cx - half, div_y), (cx - 26, div_y)], fill=255, width=3)
    d.line([(cx + 26, div_y), (cx + half, div_y)], fill=255, width=3)
    d.polygon([(cx - 18, div_y), (cx, div_y - 18), (cx + 18, div_y), (cx, div_y + 18)], fill=255)
    for sx in (-1, 1):
        x = cx + sx * half
        d.polygon([(x, div_y - 7), (x + sx * 10, div_y), (x, div_y + 7), (x - sx * 4, div_y)], fill=255)
    om = from_img(orn)
    ol = np.clip(lighting(blur(ramp(om, 3), 1), 6.0), 0.4, 1.8)
    orn_col = bronze * 1.6 * ol[..., None]

    # Sous-titre gravé, pierre claire.
    sm = from_img(sub_mask)
    sl = np.clip(lighting(blur(ramp(sm, 2), 0.8), 5.0), 0.4, 1.8)
    sub_col = C(0.62, 0.6, 0.56) * sl[..., None]

    # Ombre portée pour détacher le tout du fond spatial.
    shape = np.clip(dil + om + sm, 0, 1)
    shadow = blur(np.roll(np.roll(shape, 10, 0), 6, 1), 9) * 0.85

    out_col = np.zeros((h, w, 3), np.float32)
    out_a = shadow.copy()
    for c, a in [(bronze * (0.6 + 0.5 * light[..., None]), rim), (col, m), (orn_col, om), (sub_col, sm)]:
        a3 = a[..., None]
        out_col = out_col * (1 - a3) + c * a3
        out_a = out_a * (1 - a) + a
    save(rgba(out_col, out_a), "title", (W, H))


# ----------------------------------------------------------------- en-têtes d'écran en pierre

def carve_stone(letters, seed=4, bevel=6, strength=14.0):
    """Applique le rendu pierre taillée + liseré bronze + ombre à un masque de lettres (Image L)."""
    m = from_img(letters)
    h, w = m.shape
    height = blur(ramp(m, bevel), 1.0)
    light = np.clip(lighting(height, strength), 0.15, 2.2)
    col = stone_texture(h, w, seed) * (0.30 + 0.75 * light)[..., None]
    col += (np.clip(light - 1.25, 0, 1) * 0.35)[..., None] * C(0.95, 0.9, 0.8)
    dil = from_img(letters.filter(ImageFilter.MaxFilter(5)))
    rim = np.clip(dil - m, 0, 1)
    bronze = C(0.42, 0.31, 0.17)
    shadow = blur(np.roll(np.roll(dil, 7, 0), 4, 1), 7) * 0.85
    out_col = np.zeros((h, w, 3), np.float32)
    out_a = shadow.copy()
    for c, a in [(bronze * (0.6 + 0.5 * light[..., None]), rim), (col, m)]:
        a3 = a[..., None]
        out_col = out_col * (1 - a3) + c * a3
        out_a = out_a * (1 - a) + a
    return out_col, out_a


def stone_header(name, text, size=96, tracking=10):
    font = ImageFont.truetype(os.path.join(FONTS, "Cinzel.ttf"), size)
    font.set_variation_by_axes([900])
    t = text_mask(text, font, tracking)
    pad = 30
    letters = Image.new("L", (t.width + pad * 2, t.height + pad * 2), 0)
    letters.paste(t, (pad, pad))
    col, a = carve_stone(letters)
    save(rgba(col, a), name, letters.size)


def divider(name, W=640, H=28):
    """Filet orné : ligne bronze + losange central."""
    w, h = W * SS, H * SS
    im = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(im)
    cy, cx = h / 2, w / 2
    d.line([(10 * SS, cy), (cx - 22 * SS, cy)], fill=255, width=2 * SS)
    d.line([(cx + 22 * SS, cy), (w - 10 * SS, cy)], fill=255, width=2 * SS)
    d.polygon([(cx - 14 * SS, cy), (cx, cy - 12 * SS), (cx + 14 * SS, cy), (cx, cy + 12 * SS)], fill=255)
    for x, sx in [(10 * SS, -1), (w - 10 * SS, 1)]:
        d.polygon([(x, cy - 5 * SS), (x + sx * 8 * SS, cy), (x, cy + 5 * SS), (x - sx * 3 * SS, cy)], fill=255)
    m = from_img(im)
    light = np.clip(lighting(blur(ramp(m, 3 * SS), SS), 6.0), 0.4, 1.8)
    # Fondu vers les extrémités.
    fade = 1 - np.abs(np.linspace(-1, 1, w, dtype=np.float32)) ** 3
    col = C(0.62, 0.47, 0.27) * light[..., None]
    save(rgba(col, m * fade[None, :]), name, (W, H))


def pip(name, on):
    S = 32
    w = S * SS
    im = Image.new("L", (w, w), 0)
    c = w / 2
    r = 12 * SS
    ImageDraw.Draw(im).polygon([(c - r, c), (c, c - r), (c + r, c), (c, c + r)], fill=255)
    m = from_img(im)
    light = np.clip(lighting(blur(ramp(m, 3 * SS), SS), 8.0), 0.4, 1.9)
    base = C(1.0, 0.72, 0.35) if on else C(0.22, 0.25, 0.3)
    col = base * light[..., None]
    alpha = m
    if on:  # halo
        g = blur(m, 4 * SS) * 0.6
        alpha = np.clip(m + g, 0, 1)
        col = col * m[..., None] + C(1.0, 0.6, 0.25) * (1 - m[..., None])
    save(rgba(col, alpha), name, (S, S))


def lock(name):
    S = 64
    w = S * SS
    im = Image.new("L", (w, w), 0)
    d = ImageDraw.Draw(im)
    s = SS
    d.rounded_rectangle([14 * s, 28 * s, 50 * s, 56 * s], radius=5 * s, fill=255)
    d.arc([20 * s, 8 * s, 44 * s, 40 * s], start=180, end=360, fill=255, width=6 * s)
    d.line([(20 * s + 3 * s, 24 * s), (20 * s + 3 * s, 30 * s)], fill=255, width=6 * s)
    d.line([(44 * s - 3 * s, 24 * s), (44 * s - 3 * s, 30 * s)], fill=255, width=6 * s)
    hole = Image.new("L", (w, w), 0)
    ImageDraw.Draw(hole).ellipse([29 * s, 36 * s, 35 * s, 42 * s], fill=255)
    ImageDraw.Draw(hole).rectangle([31 * s, 40 * s, 33 * s, 48 * s], fill=255)
    m = np.clip(from_img(im) - from_img(hole), 0, 1)
    light = np.clip(lighting(blur(ramp(m, 3 * SS), SS), 8.0), 0.4, 1.8)
    col = C(0.55, 0.58, 0.64) * light[..., None]
    save(rgba(col, m), name, (S, S))


# ----------------------------------------------------------------- emblèmes des races

def symbol_mask(kind, w):
    """Symbole d'une race, dessiné dans un carré de côté w (déjà suréchantillonné)."""
    im = Image.new("L", (w, w), 0)
    d = ImageDraw.Draw(im)
    c = w / 2
    u = w / 256  # unité : 1 px dans un emblème de 256
    if kind == "euro":
        font = ImageFont.truetype(os.path.join(FONTS, "Rajdhani-Bold.ttf"), int(190 * u))
        d.text((c, c + 6 * u), "€", font=font, fill=255, anchor="mm")
        return from_img(im)
    if kind == "sun":
        d.ellipse([c - 30 * u, c - 30 * u, c + 30 * u, c + 30 * u], fill=255)
        for i in range(12):
            a = i * np.pi / 6
            r0, r1, wd = 40 * u, (74 if i % 2 == 0 else 60) * u, 0.13
            d.polygon([(c + np.cos(a - wd) * r0, c + np.sin(a - wd) * r0),
                       (c + np.cos(a) * r1, c + np.sin(a) * r1),
                       (c + np.cos(a + wd) * r0, c + np.sin(a + wd) * r0)], fill=255)
    elif kind == "claw":
        for i in (-1, 0, 1):
            x = c + i * 30 * u
            d.polygon([(x - 6 * u, c - 62 * u), (x + 10 * u, c - 62 * u), (x + 16 * u + i * 6 * u, c + 10 * u),
                       (x - 2 * u + i * 10 * u, c + 66 * u), (x - 2 * u + i * 4 * u, c + 8 * u)], fill=255)
    elif kind == "eye":
        pts = []
        for t in np.linspace(0, np.pi, 40):
            pts.append((c - 74 * u * np.cos(t), c - 40 * u * np.sin(t)))
        for t in np.linspace(np.pi, 2 * np.pi, 40):
            pts.append((c - 74 * u * np.cos(t), c - 40 * u * np.sin(t)))
        d.polygon(pts, fill=255)
        d.ellipse([c - 30 * u, c - 30 * u, c + 30 * u, c + 30 * u], fill=0)
        d.ellipse([c - 16 * u, c - 16 * u, c + 16 * u, c + 16 * u], fill=255)
    elif kind == "hex":
        def hexa(r):
            return [(c + np.cos(np.pi / 6 + i * np.pi / 3) * r, c + np.sin(np.pi / 6 + i * np.pi / 3) * r) for i in range(6)]
        d.polygon(hexa(72 * u), fill=255)
        d.polygon(hexa(56 * u), fill=0)
        d.polygon(hexa(30 * u), fill=255)
        for i in range(6):
            a = np.pi / 6 + i * np.pi / 3
            d.line([(c + np.cos(a) * 30 * u, c + np.sin(a) * 30 * u), (c + np.cos(a) * 58 * u, c + np.sin(a) * 58 * u)],
                   fill=255, width=int(7 * u))
    elif kind == "mountain":
        d.polygon([(c - 76 * u, c + 50 * u), (c - 18 * u, c - 50 * u), (c + 40 * u, c + 50 * u)], fill=255)
        d.polygon([(c - 10 * u, c + 50 * u), (c + 34 * u, c - 22 * u), (c + 78 * u, c + 50 * u)], fill=255)
        d.polygon([(c - 18 * u, c - 50 * u), (c - 32 * u, c - 26 * u), (c - 4 * u, c - 26 * u)], fill=0)
    elif kind == "star":
        pts = []
        for i in range(16):
            a = i * np.pi / 8 - np.pi / 2
            r = (76 if i % 4 == 0 else 46 if i % 2 == 0 else 22) * u
            pts.append((c + np.cos(a) * r, c + np.sin(a) * r))
        d.polygon(pts, fill=255)
    elif kind == "gear":
        for i in range(8):
            a = i * np.pi / 4
            ca, sa = np.cos(a), np.sin(a)
            hw, r0, r1 = 12 * u, 40 * u, 72 * u
            px, py = -sa * hw, ca * hw
            d.polygon([(c + ca * r0 + px, c + sa * r0 + py), (c + ca * r1 + px * 0.7, c + sa * r1 + py * 0.7),
                       (c + ca * r1 - px * 0.7, c + sa * r1 - py * 0.7), (c + ca * r0 - px, c + sa * r0 - py)], fill=255)
        d.ellipse([c - 56 * u, c - 56 * u, c + 56 * u, c + 56 * u], fill=255)
        d.ellipse([c - 26 * u, c - 26 * u, c + 26 * u, c + 26 * u], fill=0)
        d.rectangle([c - 8 * u, c - 8 * u, c + 8 * u, c + 8 * u], fill=255)
    elif kind == "hammer":
        # Marteau et clé croisés : la production.
        def bar(a, r0, r1, hw):
            ca, sa = np.cos(a), np.sin(a)
            px, py = -sa * hw, ca * hw
            d.polygon([(c + ca * r0 + px, c + sa * r0 + py), (c + ca * r1 + px, c + sa * r1 + py),
                       (c + ca * r1 - px, c + sa * r1 - py), (c + ca * r0 - px, c + sa * r0 - py)], fill=255)
        a1 = np.pi * 0.75   # manche du marteau : bas gauche -> haut droite
        bar(a1, -70 * u, 52 * u, 9 * u)
        hx, hy = c + np.cos(a1 + np.pi) * 52 * u, c + np.sin(a1 + np.pi) * 52 * u
        ca, sa = np.cos(a1 + np.pi / 2), np.sin(a1 + np.pi / 2)
        tx, ty = np.cos(a1) * 18 * u, np.sin(a1) * 18 * u
        d.polygon([(hx + ca * 40 * u - tx, hy + sa * 40 * u - ty), (hx + ca * 40 * u + tx, hy + sa * 40 * u + ty),
                   (hx - ca * 34 * u + tx, hy - sa * 34 * u + ty), (hx - ca * 34 * u - tx, hy - sa * 34 * u - ty)], fill=255)
        a2 = np.pi * 0.25   # clé : bas droite -> haut gauche
        bar(a2, -62 * u, 50 * u, 8 * u)
        kx, ky = c + np.cos(a2 + np.pi) * 62 * u, c + np.sin(a2 + np.pi) * 62 * u
        d.ellipse([kx - 24 * u, ky - 24 * u, kx + 24 * u, ky + 24 * u], fill=255)
        ox, oy = kx + np.cos(a2 + np.pi) * 14 * u, ky + np.sin(a2 + np.pi) * 14 * u
        d.ellipse([ox - 13 * u, oy - 13 * u, ox + 13 * u, oy + 13 * u], fill=0)
    elif kind == "info":
        d.ellipse([c - 14 * u, c - 70 * u, c + 14 * u, c - 42 * u], fill=255)
        d.rounded_rectangle([c - 13 * u, c - 26 * u, c + 13 * u, c + 58 * u], radius=4 * u, fill=255)
        d.rectangle([c - 30 * u, c - 26 * u, c + 13 * u, c - 12 * u], fill=255)
        d.rectangle([c - 30 * u, c + 50 * u, c + 30 * u, c + 64 * u], fill=255)
    elif kind == "target":
        # Viseur : aller sur la planète.
        d.ellipse([c - 62 * u, c - 62 * u, c + 62 * u, c + 62 * u], fill=255)
        d.ellipse([c - 48 * u, c - 48 * u, c + 48 * u, c + 48 * u], fill=0)
        d.ellipse([c - 20 * u, c - 20 * u, c + 20 * u, c + 20 * u], fill=255)
        for a in range(4):
            ca, sa = np.cos(a * np.pi / 2), np.sin(a * np.pi / 2)
            px, py = -sa * 7 * u, ca * 7 * u
            r0, r1 = 34 * u, 80 * u
            d.polygon([(c + ca * r0 + px, c + sa * r0 + py), (c + ca * r1 + px, c + sa * r1 + py),
                       (c + ca * r1 - px, c + sa * r1 - py), (c + ca * r0 - px, c + sa * r0 - py)], fill=255)
    return from_img(im)


def emblem(name, kind, color, S=256, metal_tint=None):
    w = S * SS
    yy, xx = np.mgrid[0:w, 0:w].astype(np.float32)
    r = np.sqrt((xx - w / 2) ** 2 + (yy - w / 2) ** 2) / (w / 2)

    outer = (r < 0.97).astype(np.float32)
    inner = (r < 0.80).astype(np.float32)
    outer, inner = blur(outer, SS * 0.6), blur(inner, SS * 0.6)

    # Anneau de métal biseauté avec 4 crans.
    notch = Image.new("L", (w, w), 0)
    nd = ImageDraw.Draw(notch)
    for i in range(4):
        a = np.pi / 4 + i * np.pi / 2
        cx, cy = w / 2 + np.cos(a) * w * 0.445, w / 2 + np.sin(a) * w * 0.445
        k = 9 * SS
        nd.polygon([(cx - k, cy), (cx, cy - k), (cx + k, cy), (cx, cy + k)], fill=255)
    nm = from_img(notch)
    height = ramp(outer, 5 * SS) - 0.7 * ramp(inner, 3 * SS) + 0.4 * blur(nm, SS)
    light = np.clip(lighting(blur(height, SS), 9.0), 0.25, 1.9)
    metal = (C(0.42, 0.44, 0.5) * 0.55 + (color if metal_tint is None else metal_tint) * 0.45)
    ring_col = metal * light[..., None]
    ring_col += (np.clip(light - 1.2, 0, 1) * 0.5)[..., None]

    # Fond du médaillon : sombre, légèrement teinté, vignetté.
    disc = (C(0.06, 0.07, 0.11) + color * 0.08 * (1 - r)[..., None] * 1.5) * (1.1 - 0.5 * r)[..., None]
    disc *= (0.9 + 0.2 * fbm(w, w, 40 * SS, 3, 11)[..., None])

    # Symbole embossé et lumineux.
    sm = blur(symbol_mask(kind, w), SS * 0.5)
    sl = np.clip(lighting(blur(ramp(sm, 4 * SS), SS), 8.0), 0.35, 1.8)
    sym_col = np.minimum(color * 1.1, 1) * sl[..., None]
    glow = blur(sm, 10 * SS) * 0.55

    col = disc + color * glow[..., None]
    sa = sm[..., None]
    col = col * (1 - sa) + sym_col * sa
    ia = inner[..., None]
    col = col * ia + ring_col * (1 - ia)
    save(rgba(col, outer), name, (S, S))


# ----------------------------------------------------------------- pictogrammes de vitesse

def speed_glyph(name, kind):
    """Pictogramme blanc (teinté dans le jeu) : pause, lecture, avance rapide x2 / x3."""
    S = 64
    w = S * SS
    im = Image.new("L", (w, w), 0)
    d = ImageDraw.Draw(im)
    u = w / 64
    if kind == "pause":
        d.rounded_rectangle([18 * u, 14 * u, 28 * u, 50 * u], radius=2 * u, fill=255)
        d.rounded_rectangle([36 * u, 14 * u, 46 * u, 50 * u], radius=2 * u, fill=255)
    else:
        count = {"play1": 1, "play2": 2, "play3": 3}[kind]
        tw = {1: 26, 2: 20, 3: 15}[count] * u     # largeur d'un triangle
        total = tw * count
        x0 = (w - total) / 2 + (2 * u if count == 1 else 0)
        for i in range(count):
            x = x0 + i * tw
            d.polygon([(x, 15 * u), (x + tw, 32 * u), (x, 49 * u)], fill=255)
    m = from_img(im)
    shadow = blur(m, 2 * SS) * 0.6
    alpha = np.clip(m + shadow * (1 - m), 0, 1)
    col = np.ones((w, w, 3), np.float32) * m[..., None]   # blanc sur ombre noire
    save(rgba(col, alpha), name, (S, S))


# ----------------------------------------------------------------- génération

if __name__ == "__main__":
    print("Génération des visuels UI dans", OUT)
    steel = C(0.36, 0.40, 0.47)
    cyan = C(0.38, 0.66, 0.9)
    gold_metal = C(0.62, 0.47, 0.25)
    gold = C(1.0, 0.78, 0.42)

    common = dict(fill_top=C(0.10, 0.13, 0.20), fill_bot=C(0.035, 0.045, 0.075))
    frame("btn_normal", 200, 110, metal=steel, accent=cyan, **common)
    frame("btn_hover", 200, 110, metal=steel * 1.15, accent=cyan, glow=0.35, accent_alpha=0.9, **common)
    frame("btn_disabled", 200, 110, metal=steel * 0.55, accent=C(0.3, 0.33, 0.38), accent_alpha=0.3,
          fill_top=C(0.06, 0.07, 0.09), fill_bot=C(0.03, 0.035, 0.045))

    warm = dict(fill_top=C(0.17, 0.12, 0.07), fill_bot=C(0.06, 0.04, 0.025))
    frame("btn_primary", 200, 110, metal=gold_metal, accent=gold, **warm)
    frame("btn_primary_hover", 200, 110, metal=gold_metal * 1.15, accent=gold, glow=0.4, accent_alpha=0.95, **warm)

    frame("panel", 256, 256, metal=steel * 0.85, accent=cyan, cut=34, small=10, ring=7, rivets=True,
          fill_top=C(0.05, 0.065, 0.11), fill_bot=C(0.02, 0.025, 0.045), fill_alpha=0.88, accent_alpha=0.35)

    wing("wing", 48, 110, steel * 1.2, cyan)
    wing("wing_primary", 48, 110, gold_metal * 1.2, gold)
    title()

    stone_header("header_new_game", "NOUVELLE PARTIE")
    divider("divider")
    pip("pip_on", True)
    pip("pip_off", False)
    lock("lock")

    # Doit correspondre à RaceCatalog (Id -> symbole, couleur).
    races = [
        ("solarien", "sun", C(1.0, 0.78, 0.35)),
        ("kraal", "claw", C(0.95, 0.32, 0.30)),
        ("ithari", "eye", C(0.30, 0.85, 1.0)),
        ("vex", "hex", C(0.50, 0.95, 0.45)),
        ("orrhun", "mountain", C(0.90, 0.58, 0.32)),
        ("nysseen", "star", C(0.78, 0.55, 1.0)),
        ("synthari", "gear", C(0.78, 0.84, 0.92)),
    ]
    for rid, kind, color in races:
        emblem("emblem_" + rid, kind, color)

    for g in ("pause", "play1", "play2", "play3"):
        speed_glyph("speed_" + g, g)

    # Boutons ronds à icône (menu autour d'une planète).
    for icon, kind in (("production", "hammer"), ("info", "info"), ("goto", "target")):
        emblem("icon_" + icon, kind, cyan, S=160, metal_tint=steel)
        emblem("icon_" + icon + "_hover", kind, C(0.75, 0.92, 1.0), S=160, metal_tint=steel * 1.3)
    # Pièce de la trésorerie (barre du haut).
    emblem("icon_credits", "euro", gold, S=128, metal_tint=gold_metal)
    print("Terminé.")
