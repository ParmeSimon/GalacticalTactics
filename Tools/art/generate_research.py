"""
Montage des visuels de l'écran de recherche à partir des rendus Blender.

Usage (depuis la racine du projet) :
    RECHERCHE_TMP=<dossier> blender -b -P Tools/art/blender_research_frames.py
    RECHERCHE_TMP=<dossier> blender -b -P Tools/art/blender_research.py
    RECHERCHE_TMP=<dossier> python Tools/art/generate_research.py [planche.png]
Sortie : Assets/Resources/UI/recherche_*.png et tech_*.png, avec leurs .meta (créés s'ils manquent).
"""
import hashlib
import os
import re
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
UI = os.path.join(ROOT, "Assets", "Resources", "UI")
RAW = os.environ.get("RECHERCHE_TMP", os.path.join(ROOT, "Temp", "recherche"))
DOMAINS = ("urbain", "spatial", "terrestre")
STATES = ("disponible", "encours", "arretee")
TINT = {"urbain": (70, 190, 205), "spatial": (105, 125, 255), "terrestre": (255, 120, 70)}

BORDER = 72            # bordure 9-slice des cartes, en pixels (36 unités d'écran ; même valeur dans ResearchSkin)
ICON = 256


# ---------------------------------------------------------------- outils

def load(name, size=None):
    im = Image.open(os.path.join(RAW, name)).convert("RGBA")
    if size and im.size != (size, size):
        im = im.resize((size, size), Image.LANCZOS)
    return np.asarray(im, np.float32) / 255


def img(a):
    return Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8))


def blur(a, r):
    if a.ndim == 2:
        return np.asarray(img(a).filter(ImageFilter.GaussianBlur(r)), np.float32) / 255
    return np.dstack([blur(a[..., i], r) for i in range(a.shape[2])])


def write(name, a, size=None):
    """Enregistre l'image et son .meta (guid stable). Les réglages d'import viennent de UISpriteImporter ;
    la découpe en 9 des cartes est faite par ResearchSkin."""
    im = img(a)
    if size and im.size != size:
        im = im.convert("RGBa").resize(size, Image.LANCZOS).convert("RGBA")
    path = os.path.join(UI, name + ".png")
    im.save(path, optimize=True)
    if not os.path.exists(path + ".meta"):
        with open(os.path.join(UI, "panel.png.meta"), encoding="utf8") as f:
            m = f.read()
        m = re.sub(r"guid: \w{32}", "guid: " + hashlib.md5(("galactical-recherche/" + name).encode()).hexdigest(), m, count=1)
        m = re.sub(r"spriteBorder: \{.*?\}", "spriteBorder: {x: %d, y: %d, z: %d, w: %d}" % ((0,) * 4), m)
        with open(path + ".meta", "w", encoding="utf8", newline="\n") as f:
            f.write(m)


# ---------------------------------------------------------------- cadres et emblèmes

def card(dom, state):
    a = load("carte_%s_%s.png" % (dom, state)).copy()
    h, w = a.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    edge = np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy))
    # Centre assombri (texte lisible), un peu plus clair en haut qu'en bas.
    inside = np.clip((edge - 22) / 12, 0, 1)
    dark = 0.66 - 0.2 * yy / h
    a[..., :3] *= (1 - inside * (1 - dark))[..., None]
    write("recherche_carte_%s_%s" % (dom, state), a)


def emblem(dom):
    a = load("embleme_%s.png" % dom).copy()
    a[..., :3] = np.clip(a[..., :3] * 1.12, 0, 1)
    write("recherche_embleme_" + dom, a, (192, 192))


# ---------------------------------------------------------------- vignettes

def icon(tech, dom):
    S = 512
    frame = load("vignette_%s.png" % dom, S)
    obj = load(tech + ".png", S)
    lum = load(tech + "_lum.png", S)
    t = np.array(TINT[dom], np.float32) / 255
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32) / S
    # Niche de pierre : lumière douce derrière l'objet, coins sombres.
    r = np.hypot((xx - 0.5) * 1.05, (yy - 0.46))
    halo = np.clip(1 - r / 0.62, 0, 1) ** 1.5
    col = frame[..., :3] * (0.5 + 0.35 * halo[..., None])
    grey = np.array([0.30, 0.33, 0.39], np.float32)
    col = col + (grey * 0.62 + t * 0.2) * halo[..., None] * 0.62

    # L'objet occupe l'intérieur du cadre.
    k = 0.87
    n = int(S * k)
    o = (S - n) // 2

    def place(a):
        out = np.zeros_like(frame)
        out[o:o + n, o:o + n] = np.asarray(img(a).convert("RGBa").resize((n, n), Image.LANCZOS).convert("RGBA"), np.float32) / 255
        return out
    ghost = os.path.join(RAW, tech + "_fantome.png")
    if os.path.exists(ghost):
        g = load(tech + "_fantome.png", S)
        rgbm = obj[..., :3] * obj[..., 3:]
        gm = g[..., :3] * g[..., 3:] * 1.1
        n2 = np.sin(xx * 60 + yy * 25) * 0.02 + np.sin(yy * 90) * 0.015
        f = np.clip((xx + n2 - 0.40) / 0.2, 0, 1)            # 0 : réel (à gauche), 1 : spectre
        al = obj[..., 3] * (1 - f) + g[..., 3] * f * 0.95
        pm = rgbm * (1 - f)[..., None] + gm * f[..., None]
        band = np.exp(-((f - 0.5) / 0.28) ** 2) * obj[..., 3]
        pm = pm + band[..., None] * np.array([0.10, 0.22, 0.42], np.float32)
        obj = np.dstack([np.clip(pm / np.maximum(al, 1e-3)[..., None], 0, 1), al])
    obj, lum = place(obj), place(lum)
    a = obj[..., 3:]
    sh = np.roll(blur(obj[..., 3], 14), (14, 8), (0, 1))
    col *= 1 - 0.6 * sh[..., None]
    col = col * (1 - a) + obj[..., :3] * a
    glow = lum[..., :3] * lum[..., 3:]
    col = 1 - (1 - np.clip(col, 0, 1)) * (1 - np.clip(blur(glow, 7) * 0.45 + blur(glow, 26) * 0.6, 0, 0.9))

    # Cadre par-dessus : tout ce qui est à moins de 6,6 unités (sur 128) du bord.
    cut = {"urbain": 7, "spatial": 17, "terrestre": 11}[dom] * 0.75
    d, u = 6.5, S / 128
    c = cut - d * 0.586
    m = Image.new("L", (S, S), 0)
    p = [(d + c, d), (128 - d - c, d), (128 - d, d + c), (128 - d, 128 - d - c), (128 - d - c, 128 - d), (d + c, 128 - d), (d, 128 - d - c), (d, d + c)]
    ImageDraw.Draw(m).polygon([(x * u, y * u) for x, y in p], fill=255)
    m = np.asarray(m.filter(ImageFilter.GaussianBlur(0.8)), np.float32)[..., None] / 255
    inner_shadow = blur(m[..., 0], 12)[..., None]
    col = col * (0.45 + 0.55 * np.clip(inner_shadow * 2 - 1, 0, 1))
    col = col * m + frame[..., :3] * (1 - m)
    write("tech_" + tech, np.dstack([col, np.maximum(frame[..., 3], m[..., 0])]), (ICON, ICON))


# ---------------------------------------------------------------- planche de contrôle

def techs():
    """(id, domaine, nom) dans l'ordre de Research.Techs."""
    with open(os.path.join(ROOT, "Assets", "Scripts", "Core", "Research.cs"), encoding="utf8") as f:
        s = f.read()
    return [(i, c.lower(), n) for i, n, c in re.findall(r'Id = "(\w+)", Name = "([^"]+)", Category = TechCategory\.(\w+)', s)]


def sliced(im, w, h, b, k):
    """Étire comme Unity : coins de b pixels ramenés à b*k."""
    W, H = im.size
    c = int(b * k)
    out = Image.new("RGBA", (w, h))
    xs, ys = ((0, b, 0, c), (b, W - b, c, w - c), (W - b, W, w - c, w)), ((0, b, 0, c), (b, H - b, c, h - c), (H - b, H, h - c, h))
    for x0, x1, u0, u1 in xs:
        for y0, y1, v0, v1 in ys:
            out.paste(im.crop((x0, y0, x1, y1)).resize((u1 - u0, v1 - v0), Image.LANCZOS), (u0, v0))
    return out


def sheet(path, scale=1.0):
    T = techs()
    f = lambda s, b=False: ImageFont.truetype(os.path.join(ROOT, "Assets", "Resources", "Fonts", "Rajdhani-%s.ttf" % ("Bold" if b else "SemiBold")), int(s))
    cols = 8
    c = 232
    rows = sum((len([t for t in T if t[1] == d]) + cols - 1) // cols for d in DOMAINS)
    W = cols * c + 20
    H = rows * (c + 24) + 3 * 250 + 190
    im = Image.new("RGB", (W, H), (16, 18, 27))
    d = ImageDraw.Draw(im)
    y = 10
    for dom in DOMAINS:
        for i, (tid, _, name) in enumerate(t for t in T if t[1] == dom):
            x, yy = 10 + i % cols * c, y + i // cols * (c + 24)
            p = os.path.join(UI, "tech_%s.png" % tid)
            if os.path.exists(p):
                a = Image.open(p)
                im.paste(a.resize((222, 222), Image.LANCZOS), (x, yy), a.resize((222, 222), Image.LANCZOS))
            d.text((x + 4, yy + 223), tid, fill=(220, 225, 235), font=f(18))
        y += (len([t for t in T if t[1] == dom]) + cols - 1) // cols * (c + 24)
    y += 10
    for dom in DOMAINS:                                  # cartes complètes à la taille réelle
        ts = [t for t in T if t[1] == dom][2:5]
        for j, st in enumerate(STATES):
            x = 10 + j * 440
            p = os.path.join(UI, "recherche_carte_%s_%s.png" % (dom, st))
            if not os.path.exists(p):
                continue
            s = sliced(Image.open(p), 420, 200, BORDER, 0.5)
            im.paste(s, (x, y), s)
            a = Image.open(os.path.join(UI, "tech_%s.png" % ts[j][0])).resize((110, 110), Image.LANCZOS)
            im.paste(a, (x + 22, y + 24), a)
            d.text((x + 146, y + 24), ts[j][2], fill=(255, 255, 255), font=f(26, True))
            d.text((x + 146, y + 56), "Débloque la grande maison\n(logement 16 M hab.).", fill=(214, 227, 242), font=f(18))
            d.text((x + 24, y + 150), "15 000 €     50 s     " + st, fill=(255, 230, 184), font=f(20))
        s = sliced(Image.open(os.path.join(UI, "recherche_carte_%s_disponible.png" % dom)), 300, 120, BORDER, 0.5)
        im.paste(s, (1340, y), s)
        for k, z in enumerate((128, 64, 44)):
            a = Image.open(os.path.join(UI, "recherche_embleme_%s.png" % dom)).resize((z, z), Image.LANCZOS)
            im.paste(a, (1660 + [0, 135, 135][k], y + [0, 0, 70][k]), a)
        y += 215
    for i, (tid, dom, _) in enumerate(T):                # toutes les vignettes en petit (64 px)
        a = Image.open(os.path.join(UI, "tech_%s.png" % tid)).resize((60, 60), Image.LANCZOS) if os.path.exists(os.path.join(UI, "tech_%s.png" % tid)) else None
        if a:
            im.paste(a, (10 + i % 29 * 64, y + i // 29 * 64), a)
    im.save(path)


if __name__ == "__main__":
    for dom in DOMAINS:
        emblem(dom)
        for st in STATES:
            card(dom, st)
    missing = []
    for tid, dom, _ in techs():
        if os.path.exists(os.path.join(RAW, tid + "_lum.png")):
            icon(tid, dom)
        if not os.path.exists(os.path.join(UI, "tech_%s.png" % tid)):
            missing.append(tid)
    print("%d technologies, images manquantes : %s" % (len(techs()), ", ".join(missing) or "aucune"))
    if len(sys.argv) > 1:
        sheet(sys.argv[1])
