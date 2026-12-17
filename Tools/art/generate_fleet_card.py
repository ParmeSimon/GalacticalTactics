"""
Génère les visuels de la fiche « flotte sélectionnée » (cadre, icônes d'unités, icônes de statut).

Usage : python Tools/art/generate_fleet_card.py <racine du projet Unity> [planche de contrôle.png]
Sortie : Assets/Resources/UI/panel_flotte.png, fiche_*.png, statut_*.png (rien d'autre)
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

sys.dont_write_bytecode = True
from generate_ui import (C, OUT, SS, blur, from_img, lighting, ramp, rgba, save, shape_mask)

STEEL = C(0.70, 0.76, 0.84)
DARK = C(0.36, 0.42, 0.51)
CYAN = C(0.38, 0.80, 1.0)
GOLD = C(1.0, 0.76, 0.34)
GOLD_METAL = C(0.66, 0.50, 0.27)

NAMES = ["fiche_navires", "fiche_chasseurs", "fiche_blindes",
         "statut_orbite", "statut_route", "statut_jonction", "statut_arret", "statut_alerte"]


# ----------------------------------------------------------------- cadre

def over(col, layer, mask):
    m = mask[..., None]
    return col * (1 - m) + layer * m


def card_frame(name, S=256, cut=26, small=9, ring=6):
    """Cadre découpé en 9 (bordures de 64) : tout ornement reste dans les coins, aucun grain étirable."""
    w = S * SS

    def mask(inset):
        # Retrait parallèle : un coin coupé perd ~0.586 px par px de retrait.
        k = [max(2, c - 0.586 * inset) for c in (cut, small, cut, small)]
        return shape_mask(w, w, inset, k)

    outer, inner = mask(0), mask(ring)
    yy = np.linspace(0, 1, w, dtype=np.float32)[:, None, None]

    height = ramp(outer, 3 * SS) - 0.75 * ramp(inner, 2 * SS)
    light = np.clip(lighting(blur(height, SS * 0.7), 9.0), 0.3, 1.8)[..., None]
    metal = C(0.30, 0.34, 0.41) * (1.05 - 0.25 * yy) * light + np.clip(light - 1.15, 0, 1) * 0.45

    fill = C(0.064, 0.092, 0.160) * (1 - yy) + C(0.040, 0.058, 0.108) * yy
    # Ombre du métal sur le fond : donne de la profondeur au bord.
    edge = 1 - ramp(inner, 7 * SS)
    fill = fill * (1 - 0.55 * edge[..., None])
    col = over(metal, fill, inner)

    # Filet d'or au ras du métal, puis filet cyan discret.
    col = over(col, GOLD_METAL * 1.1 * light, (mask(ring - 1) - mask(ring)) * 0.9)
    col = over(col, CYAN * 0.85, (mask(ring + 4) - mask(ring + 5)) * 0.42)

    # Grands coins : plaque d'or biseautée et trait cyan lumineux. Petits coins : équerre d'or.
    plate = Image.new("L", (w, w), 0)
    glow = Image.new("L", (w, w), 0)
    dp, dg = ImageDraw.Draw(plate), ImageDraw.Draw(glow)
    e = S - 1 / SS

    def seg(d, pts, width):
        for flip in (False, True):
            d.line([((e - x if flip else x) * SS, (e - y if flip else y) * SS) for x, y in pts],
                   fill=255, width=int(width * SS), joint="curve")

    seg(dp, [(3, 45), (3, 27.2), (27.2, 3), (45, 3)], 3)
    seg(dg, [(12.5, 27.5), (27.5, 12.5)], 2)
    seg(dp, [(e - 13.5, 27), (e - 13.5, 16.5), (e - 16.5, 13.5), (e - 27, 13.5)], 1.6)
    pm, gm = from_img(plate) * outer, from_img(glow)
    pl = np.clip(lighting(blur(ramp(pm, SS), SS * 0.6), 5.0), 0.45, 1.7)[..., None]
    col = over(col, GOLD_METAL * 1.25 * pl, pm)
    col += CYAN * (blur(gm, 3 * SS) * 0.55 * inner)[..., None]
    col = over(col, C(0.62, 0.92, 1.0), gm)

    alpha = outer * (inner * 0.94 + (1 - inner))
    save(rgba(col, alpha), name, (S, S))


# ----------------------------------------------------------------- icônes

class Icon:
    """Pièces de métal biseautées empilées ; coordonnées dans un carré de 96."""

    def __init__(self):
        self.n = 96 * SS
        self.col = np.zeros((self.n, self.n, 3), np.float32)
        self.a = np.zeros((self.n, self.n), np.float32)
        self.glow = np.zeros_like(self.col)
        self.ga = np.zeros_like(self.a)

    def mask(self, draw):
        im = Image.new("L", (self.n, self.n), 0)
        draw(ImageDraw.Draw(im))
        return from_img(im)

    def add(self, m, color, bevel=3, strength=9.0, gap=1.2, shade=0.22):
        """Pose une pièce ; 'gap' creuse un joint sombre autour, là où elle recouvre une autre."""
        if gap:
            grown = from_img(Image.fromarray((m * 255).astype(np.uint8)).filter(
                ImageFilter.MaxFilter(2 * int(gap * SS) + 1)))
            self.col *= (1 - 0.82 * blur(grown, SS * 0.4))[..., None]
        light = np.clip(lighting(blur(ramp(m, int(bevel * SS)), SS * 0.7), strength), 0.42, 1.55)[..., None]
        yy = np.linspace(1 + shade, 1 - shade, self.n, dtype=np.float32)[:, None, None]
        c = color * light * yy + np.clip(light - 1.12, 0, 1) * 0.55
        self.col = over(self.col, np.clip(c, 0, 1), m)
        self.a = np.maximum(self.a, m)

    def poly(self, pts, color, **k):
        self.add(self.mask(lambda d: d.polygon([(x * SS, y * SS) for x, y in pts], fill=255)), color, **k)

    def sym(self, pts, color, **k):
        """Polygone décrit par sa moitié gauche, symétrique autour de x = 48."""
        self.poly(pts + [(96 - x, y) for x, y in reversed(pts)], color, **k)

    def disc(self, x, y, r, color, **k):
        self.add(self.mask(lambda d: d.ellipse([(x - r) * SS, (y - r) * SS, (x + r) * SS, (y + r) * SS], fill=255)),
                 color, **k)

    def light(self, pts, color, r=3):
        """Élément lumineux (tuyère, verrière) avec halo."""
        m = self.mask(lambda d: d.polygon([(x * SS, y * SS) for x, y in pts], fill=255))
        g = blur(m, r * SS) * 0.8
        self.col = over(self.col, np.minimum(color * 1.15 + 0.12, 1), m)
        self.a = np.maximum(self.a, m)
        self.glow = np.maximum(self.glow, color * np.ones_like(self.col))
        self.ga = np.maximum(self.ga, g)

    def save(self, name):
        # Ombre courte et dense : détache la silhouette du fond sans l'empâter.
        sh = blur(np.roll(self.a, SS, 0), 1.6 * SS) * 0.75
        back_a = np.clip(sh + self.ga * (1 - sh), 0, 1)
        back = self.glow * (self.ga / np.maximum(back_a, 1e-4))[..., None]
        a = self.a + back_a * (1 - self.a)
        num = self.col * self.a[..., None] + back * (back_a * (1 - self.a))[..., None]
        save(rgba(num / np.maximum(a, 1e-4)[..., None], a), name, (96, 96))


def navires():
    """Cuirassé de profil, proue à droite : coque en coin, château en gradins, passerelle en T, tuyères."""
    i = Icon()
    for y in (49, 59, 69):
        i.light([(1, y), (9, y - 4), (9, y + 4)], CYAN)
    i.poly([(22, 70), (56, 66), (44, 80), (28, 82)], DARK, bevel=2)                     # quille
    i.poly([(21, 34), (23, 22), (33, 22), (36, 34)], DARK * 1.3, bevel=2)               # mât de passerelle
    i.poly([(14, 46), (19, 31), (40, 31), (46, 38), (58, 39), (66, 47)], STEEL, bevel=3)  # château
    i.poly([(15, 15), (39, 15), (43, 20), (39, 25), (15, 25)], STEEL * 1.05, bevel=2)   # passerelle
    i.poly([(8, 43), (54, 44), (95, 56), (54, 61), (8, 61)], STEEL, bevel=4)            # flanc supérieur
    i.poly([(8, 60), (54, 60), (91, 56.5), (52, 72), (8, 75)], DARK * 1.25, bevel=3)    # flanc inférieur
    i.light([(29, 18.5), (38, 18.5), (39.5, 20), (38, 21.5), (29, 21.5)], CYAN, r=1)
    i.save("fiche_navires")


def chasseurs():
    """Chasseur vu de dessus, nez en haut : fuselage effilé, ailes en flèche inversée, canons."""
    i = Icon()
    i.light([(40, 80), (46, 80), (43, 93)], CYAN)
    i.light([(50, 80), (56, 80), (53, 93)], CYAN)
    for s in (1, -1):
        f = (lambda p: p) if s > 0 else (lambda p: [(96 - x, y) for x, y in p])
        i.poly(f([(9, 38), (13, 38), (13, 66), (9, 66)]), STEEL, bevel=1.5)        # canon d'aile
        i.poly(f([(43, 44), (43, 70), (8, 79), (8, 64)]), STEEL, bevel=3)          # aile
        i.poly(f([(43, 70), (43, 82), (28, 88), (30, 78)]), DARK * 1.25, bevel=2)   # empennage
    i.sym([(47, 5), (41, 32), (38, 56), (39, 82)], STEEL * 1.05, bevel=4)
    i.light([(48, 29), (44, 41), (44.5, 51), (51.5, 51), (52, 41)], CYAN, r=1.5)
    i.save("fiche_chasseurs")


def blindes():
    """Char de profil, canon à droite."""
    i = Icon()
    i.poly([(50, 31), (84, 28), (84, 33.5), (50, 38)], STEEL, bevel=1.5)           # canon
    i.poly([(82, 26), (92, 25), (92, 35), (82, 36)], STEEL, bevel=1.5)             # frein de bouche
    i.poly([(21, 43), (25, 27), (34, 22), (51, 22), (61, 34), (62, 43)], STEEL, bevel=4)  # tourelle
    i.poly([(5, 44), (79, 44), (91, 54), (86, 60), (8, 60)], STEEL, bevel=3)       # caisse
    i.add(i.mask(lambda d: d.rounded_rectangle([6 * SS, 57 * SS, 90 * SS, 80 * SS], 11 * SS, fill=255)),
          DARK * 0.8, bevel=3)                                                     # chenille
    for x in (18, 33, 48, 63, 78):
        i.disc(x, 68.5, 6.2, STEEL, bevel=2)
    i.save("fiche_blindes")


def orbite():
    i = Icon()
    ang = np.radians(-24)

    def ell(a, b, t0, t1):
        tt = np.linspace(t0, t1, 120)
        x, y = a * np.cos(tt), b * np.sin(tt)
        return [(48 + x * np.cos(ang) - y * np.sin(ang), 48 + x * np.sin(ang) + y * np.cos(ang)) for x, y in zip(x, y)]

    def band(t0, t1):
        return ell(45, 17, t0, t1) + ell(37.5, 10.5, t0, t1)[::-1]

    i.poly(band(np.pi, 2 * np.pi), CYAN * 0.75, bevel=1.5, strength=5)             # arrière de l'anneau
    i.disc(48, 48, 23, C(0.20, 0.58, 0.85), bevel=11, strength=20, gap=2.4)
    i.poly(band(0, np.pi), C(0.55, 0.92, 1.0), bevel=1.5, strength=5, gap=2.4)     # avant
    i.save("statut_orbite")


def chevron(x, half=29, arm=24, th=15):
    return [(x, 48 - half), (x + th, 48 - half), (x + th + arm, 48), (x + th, 48 + half), (x, 48 + half), (x + arm, 48)]


def route():
    i = Icon()
    for x, k in ((7, 0.62), (28, 0.82), (49, 1.0)):
        i.poly(chevron(x, th=13), GOLD * k, bevel=3, gap=0)
    i.save("statut_route")


def jonction():
    """Deux trajets qui fusionnent en une flèche unique."""
    i = Icon()
    c = C(0.56, 0.80, 1.0)
    for s in (1, -1):
        y = lambda v: 48 + s * v
        i.poly([(6, y(38)), (6, y(24)), (19, y(24)), (40, y(6)), (40, y(-6)), (62, y(-6)), (62, y(6)), (46, y(6.5)),
                (25, y(38))], c * 0.92, bevel=3, gap=0)
    i.poly([(40, 41), (62, 41), (62, 26), (92, 48), (62, 70), (62, 55), (40, 55)], c, bevel=3, gap=0)
    i.save("statut_jonction")


def arret():
    """Ancre."""
    i = Icon()

    def draw(d):
        s = SS
        d.ellipse([37 * s, 4 * s, 59 * s, 26 * s], fill=255)
        d.ellipse([43.5 * s, 10.5 * s, 52.5 * s, 19.5 * s], fill=0)
        d.rectangle([43 * s, 24 * s, 53 * s, 86 * s], fill=255)
        d.rounded_rectangle([27 * s, 31 * s, 69 * s, 40 * s], 2 * s, fill=255)
        d.arc([13 * s, 18 * s, 83 * s, 90 * s], 12, 168, fill=255, width=10 * s)
        for m in (1, -1):
            d.polygon([((48 + m * x) * s, y * s) for x, y in ((37, 46), (43, 69), (19, 62))], fill=255)

    i.add(i.mask(draw), C(0.68, 0.73, 0.80), bevel=3, gap=0)
    i.save("statut_arret")


def alerte():
    i = Icon()

    def tri(k):
        """Triangle aux coins arrondis."""
        def draw(d):
            pts = [(48 * SS, (19 + k) * SS), ((14 + k * 0.85) * SS, (77 - k * 0.45) * SS), ((82 - k * 0.85) * SS, (77 - k * 0.45) * SS)]
            r = max(2.0, 8 - k * 0.5) * SS
            d.polygon(pts, fill=255)
            d.line(pts + pts[:2], fill=255, width=int(2 * r), joint="curve")
            for x, y in pts:
                d.ellipse([x - r, y - r, x + r, y + r], fill=255)
        return draw

    i.add(i.mask(tri(0)), C(1.0, 0.36, 0.14), bevel=3, gap=0)
    i.add(i.mask(tri(9)), C(0.20, 0.045, 0.03), bevel=2, strength=5, gap=0)
    c = C(1.0, 0.62, 0.30)
    i.poly([(42.5, 33), (53.5, 33), (51.5, 58), (44.5, 58)], c, bevel=1.5, gap=0)
    i.disc(48, 68, 5.2, c, bevel=1.5, gap=0)
    i.save("statut_alerte")


# ----------------------------------------------------------------- planche de contrôle

def slice9(img, W, H, b=64):
    out = Image.new("RGBA", (W, H))
    s = img.width
    xs, ys = [(0, b), (b, s - b), (s - b, s)], [(0, b), (b, s - b), (s - b, s)]
    xd, yd = [(0, b), (b, W - b), (W - b, W)], [(0, b), (b, H - b), (H - b, H)]
    for (a0, a1), (p0, p1) in zip(xs, xd):
        for (b0, b1), (q0, q1) in zip(ys, yd):
            out.paste(img.crop((a0, b0, a1, b1)).resize((p1 - p0, q1 - q0), Image.BILINEAR), (p0, q0))
    return out


def sheet(path):
    im = Image.new("RGBA", (1000, 640), (13, 18, 32, 255))
    get = lambda n: Image.open(os.path.join(OUT, n + ".png"))
    card = slice9(get("panel_flotte"), 620, 210)
    ImageDraw.Draw(im).rectangle([0, 0, 1000, 250], fill=(52, 48, 78, 255))  # fond clair : contrôle des bords
    im.alpha_composite(card, (20, 20))
    im.alpha_composite(get("panel_flotte"), (690, 0))
    for k, n in enumerate(NAMES):
        im.alpha_composite(get(n).resize((36, 36), Image.LANCZOS), (60 + (k % 4) * 130, 60 + (k // 4) * 70))
        im.alpha_composite(get(n).resize((36, 36), Image.LANCZOS), (40 + k * 120, 275))
        im.alpha_composite(get(n), (15 + k * 120, 335))
        small = get(n).resize((36, 36), Image.LANCZOS).resize((108, 108), Image.NEAREST)
        im.alpha_composite(small, (8 + k * 120, 470))
    im.convert("RGB").save(path)


if __name__ == "__main__":
    print("Génération de la fiche de flotte dans", OUT)
    card_frame("panel_flotte")
    for f in (navires, chasseurs, blindes, orbite, route, jonction, arret, alerte):
        f()
    if len(sys.argv) > 2:
        sheet(sys.argv[2])
    print("Terminé.")
