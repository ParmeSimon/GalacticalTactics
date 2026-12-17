"""
Génère les visuels de l'écran de diplomatie (cadres, médaillons, icônes, jauge, fonds).

Usage : python Tools/art/generate_diplomacy.py <racine du projet Unity> [planche de contrôle.png]
Sortie : Assets/Resources/UI/diplo_*.png (rien d'autre)

Les icônes, pastilles et liserés sont gris clair : leur couleur est donnée dans le jeu (DiplomacyScreen).
Bordures de découpe en 9 : voir Assets/Editor/UISpriteImporter.cs.
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.dont_write_bytecode = True
from generate_ui import (C, FONTS, OUT, SS, blur, fbm, frame, from_img, lighting, ramp, rgba, save,
                         shape_mask, value_noise)

STEEL = C(0.34, 0.38, 0.45)
BRONZE = C(0.52, 0.40, 0.24)
GOLD = C(1.0, 0.78, 0.38)
MADE = []


def out(arr, name, size):
    save(arr, "diplo_" + name, size)
    MADE.append("diplo_" + name)


def cadre(name, W, H, **k):
    frame("diplo_" + name, W, H, **k)
    MADE.append("diplo_" + name)


# ----------------------------------------------------------------- cadres (découpe en 9)

def cadres():
    cadre("panneau", 256, 256, metal=C(0.30, 0.33, 0.39), fill_top=C(0.060, 0.070, 0.095), fill_bot=C(0.030, 0.034, 0.048),
          accent=C(0.62, 0.48, 0.28), fill_alpha=0.94, cut=30, small=10, ring=7, accent_alpha=0.45, rivets=True, seed=3)
    base = dict(W=200, H=110, cut=18, small=6, ring=5)
    cadre("cadre_bulle", metal=C(0.36, 0.38, 0.42), fill_top=C(0.050, 0.058, 0.080), fill_bot=C(0.026, 0.030, 0.044),
          accent=C(0.62, 0.50, 0.32), fill_alpha=0.90, accent_alpha=0.40, seed=5, **base)
    cadre("cadre_offre", metal=C(0.78, 0.58, 0.28), fill_top=C(0.24, 0.165, 0.060), fill_bot=C(0.105, 0.068, 0.026),
          accent=C(1.0, 0.80, 0.42), fill_alpha=0.97, accent_alpha=0.75, glow=0.22, seed=7, **base)
    cadre("cadre_signe", metal=C(0.30, 0.46, 0.36), fill_top=C(0.070, 0.125, 0.095), fill_bot=C(0.034, 0.062, 0.050),
          accent=C(0.48, 0.86, 0.60), accent_alpha=0.45, glow=0.07, seed=9, **base)
    cadre("cadre_possible", metal=C(0.66, 0.50, 0.27), fill_top=C(0.165, 0.118, 0.055), fill_bot=C(0.072, 0.052, 0.028),
          accent=GOLD, accent_alpha=0.65, glow=0.13, seed=11, **base)
    cadre("cadre_verrou", metal=C(0.21, 0.235, 0.28), fill_top=C(0.062, 0.070, 0.090), fill_bot=C(0.036, 0.040, 0.054),
          accent=C(0.36, 0.42, 0.52), accent_alpha=0.30, seed=13, **base)
    cadre("cadre_guerre", metal=C(0.44, 0.20, 0.17), fill_top=C(0.185, 0.048, 0.042), fill_bot=C(0.080, 0.022, 0.022),
          accent=C(0.95, 0.36, 0.28), accent_alpha=0.50, glow=0.08, seed=15, **base)
    cadre("cadre_guerre_appui", metal=C(0.62, 0.27, 0.22), fill_top=C(0.30, 0.075, 0.062), fill_bot=C(0.150, 0.038, 0.034),
          accent=C(1.0, 0.45, 0.35), accent_alpha=0.75, glow=0.30, seed=15, **base)


def pastille():
    """Capsule sombre à bord clair : teintée, seul le bord prend la couleur."""
    W, H = 64, 44
    w, h = W * SS, H * SS
    def cap(i):
        im = Image.new("L", (w, h), 0)
        i *= SS
        ImageDraw.Draw(im).rounded_rectangle([i, i, w - 1 - i, h - 1 - i], radius=(h - 2 * i) // 2, fill=255)
        return from_img(im)
    o, n = cap(0), cap(2.5)
    col = np.ones((h, w, 3), np.float32) * 0.95 * (1 - n[..., None]) + 0.13 * n[..., None]
    out(rgba(col, o * (0.94 * n + (1 - n))), "pastille", (W, H))


def jauge():
    W, H = 64, 32
    w, h = W * SS, H * SS
    def rr(i, r):
        im = Image.new("L", (w, h), 0)
        i *= SS
        ImageDraw.Draw(im).rounded_rectangle([i, i, w - 1 - i, h - 1 - i], radius=r * SS, fill=255)
        return from_img(im)
    o, n = rr(0, 9), rr(4, 6)
    light = np.clip(lighting(blur(ramp(o, 3 * SS) - 0.8 * ramp(n, 3 * SS), SS), 9), 0.3, 1.9)[..., None]
    yy = np.linspace(0, 1, h, dtype=np.float32)[:, None, None]
    trough = C(0.012, 0.014, 0.022) * (1 - yy) + C(0.055, 0.062, 0.082) * yy  # ombre en haut : creusé
    col = C(0.36, 0.40, 0.47) * light * (1 - n[..., None]) + trough * n[..., None]
    out(rgba(col, o), "jauge", (W, H))

    # Remplissage : blanc bombé, teinté dans le jeu.
    f = rr(0, 4)
    y = np.linspace(0, 1, h, dtype=np.float32)
    shade = 0.62 + 0.38 * np.exp(-((y - 0.28) / 0.22) ** 2)
    out(rgba(np.repeat(np.repeat(shade[:, None, None], w, 1), 3, 2), f), "jauge_plein", (W, H))


# ----------------------------------------------------------------- têtes des peuples (colonne de gauche)

def tetes():
    S = 256
    w = S * SS
    cuts = (34, 12, 34, 12)
    def mk(i):
        return shape_mask(w, w, i, tuple(max(3, c - 0.586 * i) for c in cuts))
    o, a, b, n = mk(10), mk(22), mk(24), mk(31)
    height = ramp(o, 4 * SS) - 0.7 * ramp(a, 3 * SS)
    light = np.clip(lighting(blur(height, SS), 10), 0.25, 1.9)[..., None]
    streak = value_noise(w, w, 3, 3)[..., None]
    out(rgba(C(0.33, 0.36, 0.42) * light * (0.9 + 0.2 * streak), o - a), "tete_cadre", (S, S))
    li = np.clip(a - n, 0, 1)
    out(rgba(np.ones((w, w, 3)), li), "tete_lisere", (S, S))
    out(rgba(np.ones((w, w, 3)), b), "tete_masque", (S, S))
    # Halo de sélection, autour du cadre.
    glow = np.clip(blur(o, 6 * SS) * 1.7, 0, 1) * (1 - o) + (o - mk(13))
    out(rgba(np.ones((w, w, 3)), glow), "tete_halo", (S, S))


def silhouette():
    """Buste inconnu, en ombre chinoise avec un liseré froid."""
    S = 512
    im = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(im)
    d.ellipse([166, 84, 346, 318], fill=255)
    d.polygon([(206, 270), (306, 270), (322, 372), (190, 372)], fill=255)
    pts = [(28, 520), (44, 432), (96, 384), (196, 348), (316, 348), (416, 384), (468, 432), (484, 520)]
    d.polygon(pts, fill=255)
    m = np.clip((blur(from_img(im), 9) - 0.5) * 6 + 0.5, 0, 1)
    rim = np.clip(m - np.roll(blur(m, 8), 6, 0), 0, 1) * m
    yy = np.linspace(1, 0.35, S, dtype=np.float32)[:, None]
    col = C(0.085, 0.100, 0.135) * yy[..., None] + C(0.30, 0.36, 0.46) * rim[..., None]
    out(rgba(col, m), "silhouette", (S, S))


# ----------------------------------------------------------------- fonds et transmission

def fonds():
    # Cloison de vaisseau très sombre : plaques, joints et rivets à peine visibles.
    W, H = 1024, 512
    n = fbm(H, W, 220, 4, 21)
    streak = value_noise(H, W, 2, 5) * 0.5 + fbm(H, W, 40, 3, 9) * 0.5
    hgt = np.ones((H, W), np.float32)
    im = Image.new("L", (W, H), 255)
    d = ImageDraw.Draw(im)
    for x in (128, 384, 640, 896):
        d.line([(x, 0), (x, 150), (x + 26, 176), (x + 26, 336), (x, 362), (x, H)], fill=0, width=3)
    for y in (110, 402):
        d.line([(0, y), (W, y)], fill=0, width=3)
    for x in range(32, W, 64):
        for y in (98, 414):
            d.ellipse([x - 2, y - 2, x + 2, y + 2], fill=120)
    hgt = blur(from_img(im), 1.2)
    light = np.clip(lighting(hgt, 2.2), 0.3, 1.8)
    base = (0.052 + 0.036 * n + 0.014 * streak) * light
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    vig = np.clip(1.15 - 0.55 * np.hypot((xx - W / 2) / (W / 2), (yy - H * 0.42) / (H / 2)), 0.3, 1.1)
    col = (base * vig)[..., None] * C(0.84, 0.95, 1.22)
    col += (np.random.default_rng(2).random((H, W, 1)) - 0.5) / 255  # évite les bandes dans les dégradés
    save(rgba(col, np.ones((H, W))), "diplo_fond", (W, H))
    MADE.append("diplo_fond")

    S = 256
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    r = np.hypot(xx - S / 2 + 0.5, yy - S / 2 + 0.5) / (S / 2)
    g = np.clip(1 - r, 0, 1)
    out(rgba(np.ones((S, S, 3)), g * g * (3 - 2 * g)), "halo", (S, S))

    # Dégradé vertical : opaque en bas, transparent en haut.
    t = np.linspace(0, 1, 256, dtype=np.float32)
    out(rgba(np.ones((256, 8, 3)), np.repeat((t * t * (3 - 2 * t))[:, None], 8, 1)), "fondu", (8, 256))

    # Lignes de transmission (répétées et défilantes).
    y = np.arange(64)
    a = 0.5 + 0.5 * np.cos(y * 2 * np.pi / 4)
    out(rgba(np.ones((64, 8, 3)), np.repeat((a ** 2)[:, None], 8, 1)), "lignes", (8, 64))


# ----------------------------------------------------------------- icônes

def icone(name, draw, S=128):
    """draw(d, u, cut) : d dessine la forme, cut creuse. Unités : 0..128. Métal clair embouti, teintable."""
    w = S * SS
    im, hole = Image.new("L", (w, w), 0), Image.new("L", (w, w), 0)
    draw(Pen(im), Pen(hole))
    m = np.clip(from_img(im) - from_img(hole), 0, 1)
    light = np.clip(lighting(blur(ramp(m, 3 * SS), SS), 7), 0.45, 1.5)
    col = np.clip(0.80 * light, 0, 1)[..., None] * np.ones(3)
    shadow = blur(np.roll(m, 3 * SS, 0), 3 * SS) * 0.6
    out(rgba(col * m[..., None], np.clip(m + shadow * (1 - m), 0, 1)), name, (S, S))


class Pen:
    def __init__(self, im):
        self.d, self.k = ImageDraw.Draw(im), im.size[0] / 128

    def s(self, p):
        return [(x * self.k, y * self.k) for x, y in p]

    def poly(self, p, f=255):
        self.d.polygon(self.s(p), fill=f)

    def line(self, p, w, f=255):
        q = self.s(p)
        self.d.line(q, fill=f, width=int(w * self.k), joint="curve")
        r = w * self.k / 2
        for x, y in (q[0], q[-1]):
            self.d.ellipse([x - r, y - r, x + r, y + r], fill=f)

    def disc(self, x, y, r, f=255):
        self.d.ellipse([(x - r) * self.k, (y - r) * self.k, (x + r) * self.k, (y + r) * self.k], fill=f)


def leaf(p, x, y, ang, L=19, W=6.5):
    a = np.radians(ang)
    ux, uy, vx, vy = np.cos(a), np.sin(a), -np.sin(a), np.cos(a)
    pts = []
    for side in (1, -1):
        rng = np.linspace(0, 1, 12) if side == 1 else np.linspace(1, 0, 12)
        for t in rng:
            k = np.sin(np.pi * t ** 0.8) * W * side
            pts.append((x + ux * L * t + vx * k, y + uy * L * t + vy * k))
    p.poly(pts)


def paix(p, cut):
    """Deux rameaux d'olivier en couronne."""
    for s in (1, -1):
        arc = [(64 + s * 40 * np.sin(np.radians(a)), 62 + 42 * np.cos(np.radians(a))) for a in range(-4, 150, 6)]
        p.line(arc, 3.4)
        for a in range(18, 150, 22):
            x, y = 64 + s * 40 * np.sin(np.radians(a)), 62 + 42 * np.cos(np.radians(a))
            tang = np.degrees(np.arctan2(-np.sin(np.radians(a)), s * np.cos(np.radians(a))))
            leaf(p, x, y, tang - s * 38)
            leaf(p, x, y, tang + s * 38)
        x, y = arc[-1]
        leaf(p, x, y, np.degrees(np.arctan2(-0.6, -s * 0.8)), 17, 6)


def commerce(p, cut):
    """Pièce entre deux flèches d'échange."""
    p.disc(64, 64, 26)
    f = ImageFont.truetype(os.path.join(FONTS, "Rajdhani-Bold.ttf"), int(42 * cut.k))
    cut.d.text((64 * cut.k, 65 * cut.k), "€", font=f, fill=255, anchor="mm")
    for s in (1, -1):
        arc = [(64 + s * 44 * np.cos(np.radians(a)), 64 - s * 44 * np.sin(np.radians(a))) for a in range(28, 150, 5)]
        p.line(arc, 8)
        a = np.radians(158)
        x, y = 64 + s * 44 * np.cos(a), 64 - s * 44 * np.sin(a)
        tx, ty = -s * np.sin(a), -s * np.cos(a)
        nx, ny = -ty, tx
        p.poly([(x + tx * 16, y + ty * 16), (x + nx * 14 - tx * 4, y + ny * 14 - ty * 4), (x - nx * 14 - tx * 4, y - ny * 14 - ty * 4)])


def bouclier(cx, cy, k):
    pts = [(0, -46), (14, -38), (36, -34), (36, 0), (28, 24), (0, 46), (-28, 24), (-36, 0), (-36, -34), (-14, -38)]
    return [(cx + x * k, cy + y * k) for x, y in pts]


def alliance(p, cut):
    """Deux boucliers unis."""
    p.poly(bouclier(43, 62, 0.92))
    cut.poly(bouclier(43, 62, 0.70))
    p.poly(bouclier(43, 62, 0.50))
    cut.poly(bouclier(84, 66, 1.06))


def alliance_icone():
    # Le second bouclier passe devant le premier : dessiné en deux temps.
    S = 128
    w = S * SS
    def layer(f):
        im, hole = Image.new("L", (w, w), 0), Image.new("L", (w, w), 0)
        f(Pen(im), Pen(hole))
        return np.clip(from_img(im) - from_img(hole), 0, 1)
    def front(p, cut):
        p.poly(bouclier(84, 66, 0.92))
        cut.poly(bouclier(84, 66, 0.72))
        # étoile
        pts = [(84 + (17 if i % 2 == 0 else 7) * np.sin(i * np.pi / 5), 63 - (17 if i % 2 == 0 else 7) * np.cos(i * np.pi / 5)) for i in range(10)]
        p.poly(pts)
        cut.d.polygon(cut.s(pts), fill=0)
    m = np.clip(layer(alliance) + layer(front), 0, 1)
    light = np.clip(lighting(blur(ramp(m, 3 * SS), SS), 7), 0.45, 1.5)
    shadow = blur(np.roll(m, 3 * SS, 0), 3 * SS) * 0.6
    out(rgba(np.clip(0.8 * light, 0, 1)[..., None] * m[..., None] * np.ones(3), np.clip(m + shadow * (1 - m), 0, 1)), "alliance", (S, S))


def guerre(p, cut):
    """Deux épées croisées."""
    for s in (1, -1):
        def q(a, b):  # a le long de la lame (0 pommeau), b en travers
            d, e = np.sqrt(0.5), np.sqrt(0.5)
            x, y = 22 + a * d + b * e, 106 - a * e + b * d
            return (x if s == 1 else 128 - x, y)
        p.poly([q(30, -6), q(104, -5), q(120, 0), q(104, 5), q(30, 6)])
        p.poly([q(24, -20), q(31, -20), q(31, 20), q(24, 20)])
        p.poly([q(2, -4), q(26, -4), q(26, 4), q(2, 4)])
        p.disc(*q(-1, 0), 6.5)


def coche(p, cut):
    p.line([(24, 68), (52, 96), (104, 34)], 17)


def tendance(p, cut):
    p.poly([(64, 20), (108, 100), (20, 100)])


def alerte():
    """Pastille dorée « ! » : une proposition attend une réponse."""
    S = 64
    w = S * SS
    im = Image.new("L", (w, w), 0)
    ImageDraw.Draw(im).ellipse([8 * SS, 8 * SS, 56 * SS, 56 * SS], fill=255)
    m = from_img(im)
    ex = Image.new("L", (w, w), 0)
    Pen(ex).poly([(55, 34), (73, 34), (69, 72), (59, 72)])
    Pen(ex).disc(64, 86, 7.5)
    e = from_img(ex)[..., None]
    light = np.clip(lighting(blur(ramp(m, 5 * SS), SS), 8), 0.5, 1.6)[..., None]
    col = C(1.0, 0.72, 0.28) * light * (1 - e) + C(0.16, 0.09, 0.02) * e
    halo = blur(m, 4 * SS)
    col = col * m[..., None] + C(0.10, 0.06, 0.02) * (1 - m[..., None])
    out(rgba(col, np.clip(m + halo * 0.9, 0, 1)), "alerte", (S, S))


def planche(path):
    ims = [(n, Image.open(os.path.join(OUT, n + ".png")).convert("RGBA")) for n in MADE]
    sheet = Image.new("RGBA", (6 * 270, (len(ims) + 5) // 6 * 270), (70, 60, 80, 255))
    for i, (n, im) in enumerate(ims):
        im.thumbnail((256, 256))
        sheet.alpha_composite(im, (i % 6 * 270, i // 6 * 270))
        ImageDraw.Draw(sheet).text((i % 6 * 270 + 4, i // 6 * 270 + 256), n, fill="white")
    sheet.save(path)


if __name__ == "__main__":
    cadres()
    pastille()
    jauge()
    tetes()
    silhouette()
    fonds()
    for n, f in [("paix", paix), ("commerce", commerce), ("guerre", guerre), ("coche", coche), ("tendance", tendance)]:
        icone(n, f)
    alliance_icone()
    alerte()
    if len(sys.argv) > 2:
        planche(sys.argv[2])
