"""
Visuels de la surface des planètes (vue isométrique) : sols, obstacles, bâtiments, chantiers, ciel.
Tout est dessiné par programme (aucune image externe).

    python Tools/art/generate_surface.py <racine du projet>

Écrit dans Assets/Resources/UI (préfixes sol_, deco_, bat_, surface_).
Conventions : une case fait 256 x 128 px (affichée à 128 x 64 dans l'interface).
Un bâtiment de N x N cases tient dans une image de N*256 px de large ; le sommet bas de son emprise
est au milieu du bord bas de l'image.
"""
import math
import os
import random
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
OUT = os.path.join(ROOT, "Assets", "Resources", "UI")
FONTS = os.path.join(ROOT, "Assets", "Resources", "Fonts")
os.makedirs(OUT, exist_ok=True)

SS = 2            # suréchantillonnage
TW, TH = 256, 128  # taille d'une case (px de l'image finale)
LIGHT = (-0.6, -0.35)  # lumière venant du haut gauche


def clamp(v, a=0, b=255):
    return max(a, min(b, int(round(v))))


def shade(c, f, a=None):
    r, g, b = c[:3]
    alpha = c[3] if len(c) > 3 else 255
    return (clamp(r * f), clamp(g * f), clamp(b * f), alpha if a is None else a)


def mix(c1, c2, t):
    return tuple(clamp(c1[i] * (1 - t) + c2[i] * t) for i in range(3)) + (255,)


def font(size, bold=True):
    for name in (["Rajdhani-Bold.ttf"] if bold else []) + ["Rajdhani-SemiBold.ttf"]:
        p = os.path.join(FONTS, name)
        if os.path.exists(p):
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


class Iso:
    """Toile isométrique pour un objet de n x n cases avec `extra` px de hauteur au-dessus de l'emprise."""

    def __init__(self, n, extra):
        self.n = n
        self.W = n * TW
        self.H = n * TH + extra
        self.top0 = self.H - n * TH
        self.img = Image.new("RGBA", (self.W * SS, self.H * SS), (0, 0, 0, 0))

    # monde (x, y en cases, z en px) -> pixels de la toile suréchantillonnée
    def P(self, x, y, z=0.0):
        sx = self.W / 2 + (x - y) * TW / 2
        sy = self.top0 + (x + y) * TH / 2 - z
        return (sx * SS, sy * SS)

    def layer(self):
        return Image.new("RGBA", self.img.size, (0, 0, 0, 0))

    def poly(self, pts, fill, outline=None, width=1):
        lay = self.layer()
        d = ImageDraw.Draw(lay)
        xy = [self.P(*p) for p in pts]
        d.polygon(xy, fill=fill)
        if outline:
            d.line(xy + [xy[0]], fill=outline, width=width * SS, joint="curve")
        self.img.alpha_composite(lay)

    def line(self, a, b, fill, width=1):
        lay = self.layer()
        ImageDraw.Draw(lay).line([self.P(*a), self.P(*b)], fill=fill, width=max(1, int(width * SS)))
        self.img.alpha_composite(lay)

    def ellipse(self, x, y, z, rx, ry, fill, blur=0):
        """Ellipse à l'écran (rayons en px) centrée sur le point du monde (x, y, z)."""
        lay = self.layer()
        cx, cy = self.P(x, y, z)
        ImageDraw.Draw(lay).ellipse([cx - rx * SS, cy - ry * SS, cx + rx * SS, cy + ry * SS], fill=fill)
        if blur:
            lay = lay.filter(ImageFilter.GaussianBlur(blur * SS))
        self.img.alpha_composite(lay)

    # ---- Primitives ----

    def shadow(self, x0, y0, x1, y1, h, strength=90):
        """Ombre portée vers le bas droite (sol)."""
        off = h / 90.0
        lay = self.layer()
        d = ImageDraw.Draw(lay)
        pts = [(x0, y0), (x1, y0), (x1 + off, y0 + off * 0.3), (x1 + off, y1 + off * 0.3), (x0 + off, y1 + off * 0.3), (x0, y1)]
        d.polygon([self.P(px, py, 0) for px, py in pts], fill=(0, 0, 0, strength))
        lay = lay.filter(ImageFilter.GaussianBlur(5 * SS))
        # l'ombre reste sur l'emprise du bâtiment (sinon elle serait coupée net au bord de l'image)
        m = Image.new("L", self.img.size, 0)
        n = self.n
        ImageDraw.Draw(m).polygon([self.P(0, 0), self.P(n, 0), self.P(n, n), self.P(0, n)], fill=255)
        r, g, bb, al = lay.split()
        al = Image.fromarray((np.array(al, np.float32) * np.array(m, np.float32) / 255).astype(np.uint8))
        self.img.alpha_composite(Image.merge("RGBA", (r, g, bb, al)))

    def box(self, x0, y0, x1, y1, z0, z1, col, top=None, edge=True):
        left = [(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)]
        right = [(x1, y1, z0), (x1, y0, z0), (x1, y0, z1), (x1, y1, z1)]
        topf = [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
        ol = shade(col, 0.55, 120) if edge else None
        self.poly(left, shade(col, 0.86), ol)
        self.poly(right, shade(col, 0.62), ol)
        self.poly(topf, top or shade(col, 1.08), ol)

    def face_left(self, x0, x1, y, z0, z1):
        """Repère de la face avant gauche (y constant) : u le long de x, v vers le haut."""
        return lambda u, v: (x0 + (x1 - x0) * u, y, z0 + (z1 - z0) * v)

    def face_right(self, y0, y1, x, z0, z1):
        """Repère de la face avant droite (x constant) : u du coin avant vers l'arrière."""
        return lambda u, v: (x, y1 - (y1 - y0) * u, z0 + (z1 - z0) * v)

    def rect_on(self, face, u0, v0, u1, v1, fill):
        self.poly([face(u0, v0), face(u1, v0), face(u1, v1), face(u0, v1)], fill)

    def windows(self, face, cols, rows, fill, dark, margin=0.12, gap=0.35, seed=0, lit=0.55, v0=0.12, v1=0.9):
        rnd = random.Random(seed)
        cw = (1 - 2 * margin) / cols
        rh = (v1 - v0) / rows
        for c in range(cols):
            for r in range(rows):
                u = margin + c * cw
                v = v0 + r * rh
                col = fill if rnd.random() < lit else dark
                self.rect_on(face, u + cw * gap / 2, v + rh * gap / 2, u + cw * (1 - gap / 2), v + rh * (1 - gap / 2), col)

    def text_on(self, face, text, size, color, u0=0.1, v0=0.55, u1=0.9, v1=0.85):
        """Texte plaqué sur une face (déformation affine)."""
        f = font(size * SS)
        bbox = f.getbbox(text)
        tw, th = bbox[2] - bbox[0] + 8, bbox[3] - bbox[1] + 8
        tex = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
        ImageDraw.Draw(tex).text((4 - bbox[0], 4 - bbox[1]), text, font=f, fill=color)
        # Parallélogramme cible, en gardant les proportions du texte.
        o = np.array(self.P(*face(u0, v1)))
        pu = np.array(self.P(*face(u1, v1))) - o
        pv = np.array(self.P(*face(u0, v0))) - o
        lu = np.linalg.norm(pu)
        lv = np.linalg.norm(pv)
        sc = min(lu / tw, lv / th)
        pu = pu / lu * tw * sc
        pv = pv / lv * th * sc
        o = o + (np.array(self.P(*face(u1, v1))) - np.array(self.P(*face(u0, v1))) - pu) / 2
        M = np.array([[pu[0] / tw, pv[0] / th], [pu[1] / tw, pv[1] / th]])
        inv = np.linalg.inv(M)
        a, b = inv[0]
        d, e = inv[1]
        c = -(a * o[0] + b * o[1])
        f2 = -(d * o[0] + e * o[1])
        warped = tex.transform(self.img.size, Image.AFFINE, (a, b, c, d, e, f2), resample=Image.BICUBIC)
        self.img.alpha_composite(warped)

    def pitched_roof(self, x0, y0, x1, y1, z, rh, roof, wall):
        ym = (y0 + y1) / 2
        self.poly([(x0, y0, z), (x1, y0, z), (x1, ym, z + rh), (x0, ym, z + rh)], shade(roof, 0.7))
        self.poly([(x1, y1, z), (x1, y0, z), (x1, ym, z + rh)], shade(wall, 0.62), shade(wall, 0.45, 120))
        self.poly([(x0, y1, z), (x1, y1, z), (x1, ym, z + rh), (x0, ym, z + rh)], shade(roof, 1.0), shade(roof, 0.5, 140))
        # tuiles : quelques lignes
        for k in range(1, 4):
            t = k / 4
            self.line((x0, y1 - (y1 - ym) * t, z + rh * t), (x1, y1 - (y1 - ym) * t, z + rh * t), shade(roof, 0.8, 150), 1)

    def revolve(self, cx, cy, z0, z1, rfun, col, top=None, gloss=0.0, alpha=255):
        """Solide de révolution vertical (rayon en cases selon la hauteur), ombré par la lumière."""
        W, H = self.img.size
        arr = np.zeros((H, W, 4), np.float32)
        steps = int((z1 - z0) * SS) + 1
        X = np.arange(W, dtype=np.float32)[None, :]
        Y = np.arange(H, dtype=np.float32)[:, None]
        base = np.array(col[:3], np.float32)
        for k in range(steps):
            z = z0 + (z1 - z0) * k / max(1, steps - 1)
            r = rfun(z)
            if r <= 0:
                continue
            ex, ey = self.P(cx, cy, z)
            rx = r * math.sqrt(2) * TW / 2 * SS
            ry = r * math.sqrt(2) * TH / 2 * SS
            y0i, y1i = int(max(0, ey - ry - 1)), int(min(H, ey + ry + 2))
            x0i, x1i = int(max(0, ex - rx - 1)), int(min(W, ex + rx + 2))
            if y1i <= y0i or x1i <= x0i:
                continue
            xs = X[:, x0i:x1i]
            ys = Y[y0i:y1i, :]
            nx = (xs - ex) / rx
            ny = (ys - ey) / ry
            inside = (nx * nx + ny * ny) <= 1.0
            nxc = np.clip(nx, -1, 1)
            lam = 0.45 + 0.55 * np.clip(-nxc * 0.75 + np.sqrt(np.clip(1 - nxc * nxc, 0, 1)) * 0.6, 0, 1)
            spec = gloss * np.clip(1 - ((nxc + 0.45) / 0.18) ** 2, 0, 1)
            c = base[None, None, :] * lam[..., None] + 255 * spec[..., None]
            sub = arr[y0i:y1i, x0i:x1i]
            m = np.broadcast_to(inside, sub.shape[:2])
            sub[m, :3] = np.broadcast_to(c, sub.shape[:2] + (3,))[m]
            sub[m, 3] = alpha
        if top is not None:
            r = rfun(z1)
            ex, ey = self.P(cx, cy, z1)
            rx = r * math.sqrt(2) * TW / 2 * SS
            ry = r * math.sqrt(2) * TH / 2 * SS
            lay = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA")
            ImageDraw.Draw(lay).ellipse([ex - rx, ey - ry, ex + rx, ey + ry], fill=top)
            self.img.alpha_composite(lay)
            return
        self.img.alpha_composite(Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA"))

    def sphere(self, cx, cy, zc, R, col, gloss=0.25, alpha=255):
        Rz = R * math.sqrt(2) * TH / 2  # hauteur écran du rayon (en px) pour garder une forme ronde
        Rpx = R * math.sqrt(2) * TW / 2
        self.revolve(cx, cy, zc - Rpx * 0.85, zc + Rpx * 0.85,
                     lambda z: R * math.sqrt(max(0, 1 - ((z - zc) / (Rpx * 0.85)) ** 2)), col, gloss=gloss, alpha=alpha)

    def tree(self, x, y, size=1.0, col=(70, 140, 60), trunk=(95, 70, 45)):
        h = 26 * size
        self.ellipse(x + 0.04, y + 0.04, 0, 20 * size, 9 * size, (0, 0, 0, 70), blur=2)
        self.line((x, y, 0), (x, y, h * 0.6), trunk + (255,), 4 * size)
        cx, cy = self.P(x, y, h)
        lay = self.layer()
        d = ImageDraw.Draw(lay)
        r = 19 * size * SS
        for (ox, oy, rr, f) in ((0, 0, 1.0, 0.75), (-0.35, -0.3, 0.7, 0.95), (0.3, -0.45, 0.6, 1.05), (-0.1, -0.7, 0.45, 1.2)):
            c = shade(col, f)
            d.ellipse([cx + ox * r - rr * r, cy + oy * r - rr * r, cx + ox * r + rr * r, cy + oy * r + rr * r], fill=c)
        self.img.alpha_composite(lay)

    def pad(self, col=(128, 132, 140), inset=0.04, border=(90, 94, 102)):
        n = self.n
        self.poly([(inset, inset, 0), (n - inset, inset, 0), (n - inset, n - inset, 0), (inset, n - inset, 0)], col + (255,),
                  border + (255,), 2)

    def save(self, name):
        out = self.img.resize((self.W, self.H), Image.LANCZOS)
        out.save(os.path.join(OUT, name + ".png"))
        print("écrit", name)


# ---------------------------------------------------------------- Sols

BIOMES = {
    "tempere": dict(a=(78, 132, 58), b=(118, 168, 78), side=(112, 84, 58), speck=(150, 190, 100)),
    "desert": dict(a=(196, 158, 98), b=(226, 194, 132), side=(160, 112, 66), speck=(240, 214, 160)),
    "roche": dict(a=(138, 70, 52), b=(176, 102, 72), side=(98, 50, 40), speck=(200, 130, 95)),
    "glace": dict(a=(178, 204, 224), b=(228, 240, 250), side=(120, 150, 186), speck=(255, 255, 255)),
    "cristal": dict(a=(96, 78, 140), b=(136, 114, 180), side=(70, 52, 100), speck=(190, 160, 240)),
}
THICK = 40


def tile(biome, variant):
    p = BIOMES[biome]
    W, H = TW, TH + THICK
    rng = np.random.default_rng(hash((biome, variant)) % 2**32)
    # bruit doux
    small = rng.random((10, 20)).astype(np.float32)
    n1 = np.array(Image.fromarray((small * 255).astype(np.uint8)).resize((W * SS, H * SS), Image.BICUBIC), np.float32) / 255
    fine = rng.random((H * SS // 3, W * SS // 3)).astype(np.float32)
    n2 = np.array(Image.fromarray((fine * 255).astype(np.uint8)).resize((W * SS, H * SS), Image.BICUBIC), np.float32) / 255
    noise = n1 * 0.7 + n2 * 0.3
    a = np.array(p["a"], np.float32)
    b = np.array(p["b"], np.float32)
    col = a[None, None] * (1 - noise[..., None]) + b[None, None] * noise[..., None]
    img = np.zeros((H * SS, W * SS, 4), np.float32)
    img[..., :3] = col
    Y, X = np.mgrid[0:H * SS, 0:W * SS].astype(np.float32)
    cx, cy = W * SS / 2, TH * SS / 2
    dx = np.abs(X - cx) / (TW * SS / 2)
    dy = np.abs(Y - cy) / (TH * SS / 2)
    top = (dx + dy) <= 1.0
    # faces latérales
    edgeL = cy + X * 0.5
    edgeR = cy + (W * SS - X) * 0.5
    sideL = (X < cx) & (Y >= edgeL - 1) & (Y <= edgeL + THICK * SS) & ~top
    sideR = (X >= cx) & (Y >= edgeR - 1) & (Y <= edgeR + THICK * SS) & ~top
    side = np.array(p["side"], np.float32)
    strata = 0.85 + 0.15 * np.sin((Y / SS) * 0.6 + noise * 6)
    img[sideL, :3] = side * 0.95 * strata[sideL, None]
    img[sideR, :3] = side * 0.7 * strata[sideR, None]
    img[..., 3] = (top | sideL | sideR) * 255
    # bord clair en haut à gauche, liseré de case discret
    edge = top & ((dx + dy) > 0.965)
    img[edge, :3] *= 0.82
    # taches (cailloux, herbe, cristaux)
    im = Image.fromarray(np.clip(img, 0, 255).astype(np.uint8), "RGBA")
    d = ImageDraw.Draw(im)
    rnd = random.Random(variant * 31 + len(biome))
    for _ in range(26):
        u, v = rnd.uniform(-0.8, 0.8), rnd.uniform(-0.8, 0.8)
        if abs(u) + abs(v) > 0.85:
            continue
        x = cx + u * TW * SS / 2
        y = cy + v * TH * SS / 2
        r = rnd.uniform(1.5, 3.5) * SS
        c = p["speck"] if rnd.random() < 0.6 else shade(p["a"], 0.75)
        d.ellipse([x - r, y - r * 0.6, x + r, y + r * 0.6], fill=tuple(c[:3]) + (170,))
    im = im.resize((W, H), Image.LANCZOS)
    im.save(os.path.join(OUT, f"sol_{biome}_{variant}.png"))


def selection():
    W, H = TW, TH
    im = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    pts = [(W * SS / 2, 3 * SS), (W * SS - 3 * SS, H * SS / 2), (W * SS / 2, H * SS - 3 * SS), (3 * SS, H * SS / 2)]
    d.polygon(pts, fill=(255, 255, 255, 70))
    d.line(pts + [pts[0]], fill=(255, 255, 255, 255), width=4 * SS, joint="curve")
    im.resize((W, H), Image.LANCZOS).save(os.path.join(OUT, "sol_selection.png"))


# ---------------------------------------------------------------- Obstacles

def rocks(biome):
    p = BIOMES[biome]
    c = Iso(1, 90)
    base = shade(p["side"], 1.15)
    rnd = random.Random(len(biome) * 7)
    for (x, y, s) in ((0.38, 0.42, 1.25), (0.66, 0.5, 0.9), (0.46, 0.7, 0.75)):
        c.ellipse(x + 0.05, y + 0.05, 0, 34 * s, 14 * s, (0, 0, 0, 80), blur=3)
        cx, cy = c.P(x, y, 0)
        lay = c.layer()
        d = ImageDraw.Draw(lay)
        r = 30 * s * SS
        pts = []
        for k in range(9):
            a = math.pi * (1 + k / 8)
            rr = r * rnd.uniform(0.75, 1.05)
            pts.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr * 1.25))
        pts.append((cx + r, cy))
        pts.append((cx + r * 0.9, cy + r * 0.25))
        pts.append((cx - r * 0.9, cy + r * 0.25))
        d.polygon(pts, fill=shade(base, 0.75))
        hl = [(px * 0.8 + (cx - r * 0.2) * 0.2, py * 0.85 + (cy - r * 0.35) * 0.15) for px, py in pts[:7]]
        d.polygon(hl + [(cx - r * 0.1, cy)], fill=shade(base, 1.05))
        d.polygon([(cx - r * 0.45, cy - r * 0.6), (cx - r * 0.05, cy - r * 0.85), (cx + r * 0.1, cy - r * 0.45)], fill=shade(base, 1.3))
        c.img.alpha_composite(lay)
    c.save(f"deco_rocher_{biome}")


def crater(biome):
    p = BIOMES[biome]
    c = Iso(1, 10)
    c.ellipse(0.5, 0.5, 0, 92, 40, shade(p["a"], 0.62))
    c.ellipse(0.52, 0.52, 0, 74, 31, shade(p["a"], 0.42))
    c.ellipse(0.47, 0.47, 0, 60, 24, shade(p["side"], 0.55))
    c.ellipse(0.6, 0.62, 0, 30, 10, shade(p["b"], 0.8, 120), blur=3)
    c.save(f"deco_cratere_{biome}")


# ---------------------------------------------------------------- Bâtiments

STEEL = (176, 184, 196)
WHITE = (232, 236, 242)
GLASS_LIT = (255, 226, 150, 255)
GLASS_DARK = (52, 72, 104, 255)
CYAN = (90, 210, 255, 255)


def centre_colonie():
    c = Iso(2, 260)
    c.pad((120, 126, 136))
    # aire d'atterrissage
    c.poly([(0.15, 1.25, 0.5), (0.75, 1.25, 0.5), (0.75, 1.85, 0.5), (0.15, 1.85, 0.5)], (70, 74, 82, 255), (240, 200, 70, 255), 2)
    c.text_on(lambda u, v: (0.2 + 0.5 * u, 1.8 - 0.5 * v, 1), "H", 40, (240, 200, 70, 255), 0.25, 0.2, 0.75, 0.8)
    c.shadow(0.55, 0.35, 1.75, 1.15, 120)
    # bâtiment principal
    c.box(0.55, 0.35, 1.8, 1.2, 0, 70, WHITE)
    f = c.face_left(0.55, 1.8, 1.2, 0, 70)
    c.windows(f, 7, 2, (150, 220, 255, 255), GLASS_DARK, seed=1, lit=0.7)
    fr = c.face_right(0.35, 1.2, 1.8, 0, 70)
    c.windows(fr, 4, 2, (150, 220, 255, 255), GLASS_DARK, seed=2, lit=0.6)
    c.rect_on(f, 0.42, 0.0, 0.58, 0.42, (40, 50, 64, 255))
    # bande bleue
    c.rect_on(f, 0, 0.9, 1, 1, (60, 120, 220, 255))
    c.rect_on(fr, 0, 0.9, 1, 1, (40, 90, 180, 255))
    # dôme de verre
    c.revolve(1.18, 0.78, 70, 74, lambda z: 0.45, (150, 156, 168))
    c.sphere(1.18, 0.78, 74, 0.4, (110, 180, 230), gloss=0.5, alpha=235)
    # antenne
    c.line((1.7, 0.45, 70), (1.7, 0.45, 210), (200, 206, 214, 255), 3)
    c.line((1.7, 0.45, 150), (1.62, 0.45, 130), (200, 206, 214, 255), 2)
    c.ellipse(1.7, 0.45, 212, 5, 5, (255, 80, 80, 255))
    c.ellipse(1.7, 0.45, 212, 12, 12, (255, 80, 80, 90), blur=3)
    c.save("bat_centre_colonie")


def maisons():
    c = Iso(1, 120)
    c.pad((118, 150, 92), border=(90, 120, 70))
    roofs = [(196, 80, 60), (70, 110, 170), (200, 150, 70)]
    walls = [(236, 226, 206), (226, 232, 238), (240, 220, 196)]
    spots = [(0.1, 0.12, 0.48, 0.44), (0.55, 0.15, 0.9, 0.47), (0.2, 0.56, 0.6, 0.9)]
    for k, (x0, y0, x1, y1) in enumerate(spots):
        c.shadow(x0, y0, x1, y1, 50, 70)
        c.box(x0, y0, x1, y1, 0, 30, walls[k], edge=True)
        f = c.face_left(x0, x1, y1, 0, 30)
        c.rect_on(f, 0.15, 0.0, 0.32, 0.55, (110, 72, 50, 255))
        c.rect_on(f, 0.5, 0.35, 0.72, 0.72, (150, 210, 250, 255))
        fr = c.face_right(y0, y1, x1, 0, 30)
        c.rect_on(fr, 0.3, 0.35, 0.6, 0.72, (150, 210, 250, 255))
        c.pitched_roof(x0 - 0.03, y0 - 0.03, x1 + 0.03, y1 + 0.03, 30, 22, roofs[k], walls[k])
    c.tree(0.82, 0.78, 0.8)
    c.save("bat_maisons")


def restaurant():
    c = Iso(1, 120)
    c.pad((150, 140, 130), border=(110, 100, 92))
    c.shadow(0.12, 0.1, 0.9, 0.55, 60)
    wall = (246, 232, 210)
    c.box(0.12, 0.1, 0.9, 0.55, 0, 44, wall)
    f = c.face_left(0.12, 0.9, 0.55, 0, 44)
    c.rect_on(f, 0.08, 0.05, 0.6, 0.62, (255, 210, 130, 255))
    c.rect_on(f, 0.7, 0.0, 0.9, 0.62, (120, 70, 50, 255))
    fr = c.face_right(0.1, 0.55, 0.9, 0, 44)
    c.rect_on(fr, 0.15, 0.25, 0.85, 0.62, (255, 210, 130, 255))
    # store rayé
    for k in range(8):
        col = (210, 50, 50, 255) if k % 2 == 0 else (250, 250, 250, 255)
        u0, u1 = k / 8, (k + 1) / 8
        c.poly([(0.12 + 0.78 * u0, 0.55, 40), (0.12 + 0.78 * u1, 0.55, 40), (0.12 + 0.78 * u1, 0.7, 30), (0.12 + 0.78 * u0, 0.7, 30)], col)
    # enseigne
    c.box(0.3, 0.3, 0.72, 0.36, 44, 62, (60, 40, 30))
    c.text_on(c.face_left(0.3, 0.72, 0.36, 44, 62), "RESTO", 30, (255, 220, 120, 255), 0.05, 0.1, 0.95, 0.9)
    # terrasse
    for (x, y, col) in ((0.25, 0.82, (60, 150, 90)), (0.62, 0.84, (220, 160, 40)), (0.45, 0.95, (60, 120, 200))):
        c.ellipse(x, y, 0, 10, 5, (0, 0, 0, 80), blur=1)
        c.line((x, y, 0), (x, y, 26), (90, 90, 90, 255), 2)
        cx, cy = c.P(x, y, 28)
        lay = c.layer()
        ImageDraw.Draw(lay).pieslice([cx - 20 * SS, cy - 10 * SS, cx + 20 * SS, cy + 10 * SS], 180, 360, fill=col + (255,))
        c.img.alpha_composite(lay)
        c.ellipse(x, y, 12, 9, 4, (240, 240, 240, 255))
    c.save("bat_restaurant")


def hopital():
    c = Iso(2, 200)
    c.pad((150, 156, 166))
    c.shadow(0.2, 0.2, 1.8, 1.4, 120)
    c.box(0.2, 0.2, 1.8, 1.4, 0, 60, WHITE)
    c.box(0.55, 0.35, 1.55, 1.1, 60, 120, WHITE)
    f = c.face_left(0.2, 1.8, 1.4, 0, 60)
    c.windows(f, 9, 2, (170, 220, 250, 255), (90, 130, 170, 255), seed=4, lit=0.8)
    c.rect_on(f, 0.44, 0, 0.56, 0.45, (60, 140, 200, 255))
    fr = c.face_right(0.2, 1.4, 1.8, 0, 60)
    c.windows(fr, 6, 2, (170, 220, 250, 255), (90, 130, 170, 255), seed=5, lit=0.8)
    f2 = c.face_left(0.55, 1.55, 1.1, 60, 120)
    c.windows(f2, 6, 2, (170, 220, 250, 255), (90, 130, 170, 255), seed=6, lit=0.8)
    f2r = c.face_right(0.35, 1.1, 1.55, 60, 120)
    # croix rouge sur la façade
    c.rect_on(f2r, 0.35, 0.2, 0.65, 0.85, (220, 40, 40, 255))
    c.rect_on(f2r, 0.2, 0.4, 0.8, 0.65, (220, 40, 40, 255))
    # héliport sur le toit
    c.ellipse(1.05, 0.72, 120, 42, 20, (220, 40, 40, 255))
    c.ellipse(1.05, 0.72, 120, 34, 16, (240, 240, 240, 255))
    c.text_on(lambda u, v: (0.88 + 0.34 * u, 0.88 - 0.34 * v, 120), "H", 34, (220, 40, 40, 255), 0.2, 0.15, 0.8, 0.85)
    c.save("bat_hopital")


def police():
    c = Iso(1, 150)
    c.pad((120, 126, 136))
    c.shadow(0.1, 0.1, 0.8, 0.62, 80)
    wall = (210, 220, 236)
    c.box(0.1, 0.1, 0.8, 0.62, 0, 66, wall)
    f = c.face_left(0.1, 0.8, 0.62, 0, 66)
    c.rect_on(f, 0, 0.62, 1, 0.82, (40, 80, 170, 255))
    c.text_on(f, "POLICE", 26, (255, 255, 255, 255), 0.05, 0.62, 0.95, 0.82)
    c.windows(f, 3, 1, (170, 210, 250, 255), GLASS_DARK, v0=0.28, v1=0.56, seed=7, lit=0.7)
    c.rect_on(f, 0.4, 0, 0.6, 0.3, (40, 60, 90, 255))
    fr = c.face_right(0.1, 0.62, 0.8, 0, 66)
    c.rect_on(fr, 0, 0.62, 1, 0.82, (30, 64, 140, 255))
    c.windows(fr, 2, 2, (170, 210, 250, 255), GLASS_DARK, v0=0.1, v1=0.58, seed=8, lit=0.6)
    # gyrophares
    c.box(0.35, 0.3, 0.55, 0.4, 66, 72, (60, 60, 70))
    c.ellipse(0.4, 0.35, 76, 6, 5, (60, 120, 255, 255))
    c.ellipse(0.4, 0.35, 76, 14, 12, (60, 120, 255, 90), blur=3)
    c.ellipse(0.5, 0.35, 76, 6, 5, (255, 60, 60, 255))
    c.ellipse(0.5, 0.35, 76, 14, 12, (255, 60, 60, 90), blur=3)
    # voiture de patrouille
    c.shadow(0.62, 0.72, 0.92, 0.88, 20, 80)
    c.box(0.62, 0.72, 0.92, 0.88, 3, 13, (240, 240, 246))
    c.box(0.68, 0.74, 0.86, 0.86, 13, 20, (40, 70, 150))
    c.box(0.75, 0.77, 0.79, 0.83, 20, 23, (255, 60, 60))
    c.save("bat_police")


def pompiers():
    c = Iso(1, 170)
    c.pad((120, 126, 136))
    c.shadow(0.1, 0.1, 0.78, 0.62, 80)
    brick = (178, 64, 48)
    c.box(0.1, 0.1, 0.78, 0.62, 0, 56, brick)
    f = c.face_left(0.1, 0.78, 0.62, 0, 56)
    for k, u in enumerate((0.08, 0.54)):
        c.rect_on(f, u, 0.0, u + 0.38, 0.66, (220, 220, 225, 255))
        for s in range(4):
            c.rect_on(f, u, 0.66 * s / 4, u + 0.38, 0.66 * s / 4 + 0.03, (160, 160, 170, 255))
    c.rect_on(f, 0.05, 0.75, 0.95, 0.95, (250, 236, 210, 255))
    c.text_on(f, "POMPIERS", 22, (180, 30, 30, 255), 0.06, 0.75, 0.94, 0.95)
    # tour de séchage
    c.box(0.12, 0.12, 0.32, 0.32, 56, 130, brick)
    c.box(0.1, 0.1, 0.34, 0.34, 130, 138, (90, 40, 30))
    ft = c.face_left(0.12, 0.32, 0.32, 56, 130)
    c.windows(ft, 1, 3, (40, 30, 30, 255), (40, 30, 30, 255), margin=0.3, seed=9)
    # camion
    c.shadow(0.55, 0.7, 0.95, 0.9, 20, 80)
    c.box(0.55, 0.7, 0.95, 0.9, 3, 18, (215, 30, 30))
    c.box(0.85, 0.72, 0.95, 0.88, 18, 26, (215, 30, 30))
    c.line((0.58, 0.8, 20), (0.82, 0.8, 24), (230, 230, 230, 255), 2)
    c.line((0.58, 0.76, 20), (0.82, 0.76, 24), (230, 230, 230, 255), 2)
    c.ellipse(0.9, 0.8, 30, 4, 3, (80, 140, 255, 255))
    c.save("bat_pompiers")


def parc():
    c = Iso(1, 80)
    c.poly([(0.03, 0.03, 0), (0.97, 0.03, 0), (0.97, 0.97, 0), (0.03, 0.97, 0)], (84, 156, 72, 255), (60, 120, 50, 255), 2)
    # allées
    c.poly([(0.45, 0.03, 0.5), (0.55, 0.03, 0.5), (0.55, 0.97, 0.5), (0.45, 0.97, 0.5)], (214, 196, 156, 255))
    c.poly([(0.03, 0.45, 0.5), (0.97, 0.45, 0.5), (0.97, 0.55, 0.5), (0.03, 0.55, 0.5)], (214, 196, 156, 255))
    # fontaine
    c.ellipse(0.5, 0.5, 1, 30, 14, (170, 170, 176, 255))
    c.ellipse(0.5, 0.5, 2, 24, 11, (90, 170, 230, 255))
    c.line((0.5, 0.5, 2), (0.5, 0.5, 14), (220, 240, 255, 255), 3)
    c.ellipse(0.5, 0.5, 15, 8, 4, (220, 240, 255, 200), blur=1)
    # fleurs
    rnd = random.Random(3)
    for _ in range(16):
        x, y = rnd.uniform(0.1, 0.9), rnd.uniform(0.1, 0.9)
        if abs(x - 0.5) < 0.1 or abs(y - 0.5) < 0.1:
            continue
        col = rnd.choice([(250, 220, 80), (250, 120, 160), (240, 240, 250)])
        c.ellipse(x, y, 1, 3, 2, col + (255,))
    for (x, y, s) in ((0.22, 0.22, 1.1), (0.78, 0.2, 0.9), (0.2, 0.78, 0.95), (0.8, 0.8, 1.15), (0.3, 0.35, 0.7)):
        c.tree(x, y, s, col=(60 + int(s * 10), 130 + int(s * 12), 56))
    # bancs
    c.box(0.62, 0.58, 0.78, 0.62, 3, 7, (130, 90, 60))
    c.save("bat_parc")


def solaire():
    c = Iso(1, 70)
    c.pad((150, 146, 136))
    for r in range(3):
        for k in range(2):
            x0 = 0.1 + k * 0.42
            y0 = 0.12 + r * 0.28
            c.line((x0 + 0.17, y0 + 0.1, 0), (x0 + 0.17, y0 + 0.1, 12), (90, 90, 96, 255), 2)
            pts = [(x0, y0, 22), (x0 + 0.36, y0, 22), (x0 + 0.36, y0 + 0.2, 8), (x0, y0 + 0.2, 8)]
            c.poly(pts, (36, 62, 130, 255), (180, 190, 210, 255), 1)
            for g in range(1, 4):
                t = g / 4
                c.line((x0 + 0.36 * t, y0, 22), (x0 + 0.36 * t, y0 + 0.2, 8), (90, 130, 200, 200), 1)
            c.line((x0, y0 + 0.1, 15), (x0 + 0.36, y0 + 0.1, 15), (90, 130, 200, 200), 1)
            c.poly([(x0 + 0.04, y0 + 0.02, 21), (x0 + 0.14, y0 + 0.02, 21), (x0 + 0.12, y0 + 0.08, 17), (x0 + 0.02, y0 + 0.08, 17)], (200, 225, 255, 120))
    c.save("bat_solaire")


def nucleaire():
    c = Iso(2, 300)
    c.pad((132, 136, 144))
    # tours de refroidissement
    hyper = lambda z: 0.36 * (0.72 + 0.28 * ((z - 110) / 110) ** 2)
    for (x, y) in ((0.55, 0.55), (1.35, 0.42)):
        c.ellipse(x + 0.1, y + 0.1, 0, 110, 50, (0, 0, 0, 70), blur=6)
        c.revolve(x, y, 0, 190, hyper, (214, 210, 204), top=(70, 66, 64, 255))
        c.ellipse(x, y, 188, 6 + 0 * 1, 3, (0, 0, 0, 0))
    # bâtiment réacteur
    c.shadow(0.9, 1.05, 1.75, 1.75, 80)
    c.box(0.9, 1.05, 1.75, 1.75, 0, 48, (196, 200, 208))
    f = c.face_left(0.9, 1.75, 1.75, 0, 48)
    c.rect_on(f, 0, 0.75, 1, 0.9, (240, 190, 40, 255))
    c.windows(f, 5, 1, (180, 210, 240, 255), GLASS_DARK, v0=0.25, v1=0.6, seed=11, lit=0.7)
    fr = c.face_right(1.05, 1.75, 1.75, 0, 48)
    c.rect_on(fr, 0, 0.75, 1, 0.9, (200, 150, 30, 255))
    c.revolve(1.3, 1.4, 48, 60, lambda z: 0.26, (190, 194, 202))
    c.sphere(1.3, 1.4, 62, 0.25, (205, 208, 214), gloss=0.2)
    # symbole sur le dôme
    c.ellipse(1.3, 1.4, 72, 10, 10, (240, 190, 40, 255))
    c.ellipse(1.3, 1.4, 72, 3, 3, (40, 40, 40, 255))
    # vapeur
    for (x, y) in ((0.55, 0.55), (1.35, 0.42)):
        for k, (dx, dz, r, a) in enumerate(((0, 200, 34, 200), (-0.08, 232, 40, 160), (0.06, 262, 44, 110), (-0.02, 290, 40, 60))):
            c.ellipse(x + dx, y - dx, dz, r, r * 0.8, (246, 246, 250, a), blur=4)
    c.save("bat_nucleaire")


def affaires():
    c = Iso(1, 260)
    c.pad((110, 116, 128))
    glass = (70, 110, 160)
    for (x0, y0, x1, y1, h, s) in ((0.12, 0.12, 0.5, 0.5, 230, 12), (0.56, 0.2, 0.88, 0.52, 160, 13), (0.2, 0.6, 0.58, 0.9, 110, 14)):
        c.shadow(x0, y0, x1, y1, h * 0.6)
        c.box(x0, y0, x1, y1, 0, h, glass, top=(120, 140, 170, 255))
        f = c.face_left(x0, x1, y1, 0, h)
        c.windows(f, 4, int(h / 14), (255, 228, 160, 255), (40, 66, 104, 255), margin=0.06, gap=0.3, seed=s, lit=0.4)
        fr = c.face_right(y0, y1, x1, 0, h)
        c.windows(fr, 4, int(h / 14), (230, 200, 140, 255), (30, 50, 84, 255), margin=0.06, gap=0.3, seed=s + 50, lit=0.35)
    c.line((0.31, 0.31, 230), (0.31, 0.31, 255), (200, 200, 210, 255), 2)
    c.ellipse(0.31, 0.31, 256, 4, 4, (255, 80, 80, 255))
    c.save("bat_affaires")


def chantier_spatial():
    c = Iso(2, 280)
    c.pad((112, 116, 124))
    # aire de lancement
    c.ellipse(1.0, 1.05, 1, 150, 66, (80, 84, 92, 255))
    c.ellipse(1.0, 1.05, 2, 120, 52, (240, 190, 40, 255))
    c.ellipse(1.0, 1.05, 3, 112, 48, (80, 84, 92, 255))
    # hangar
    c.shadow(1.35, 0.15, 1.85, 0.75, 90)
    c.box(1.35, 0.15, 1.85, 0.75, 0, 70, (150, 160, 176))
    f = c.face_left(1.35, 1.85, 0.75, 0, 70)
    c.rect_on(f, 0.1, 0, 0.9, 0.75, (60, 64, 74, 255))
    # portique
    for x, y in ((0.6, 0.65), (0.6, 1.4)):
        c.box(x, y, x + 0.08, y + 0.08, 0, 220, (200, 80, 40))
    c.box(0.6, 0.65, 0.68, 1.48, 212, 222, (200, 80, 40))
    for k in range(1, 9):
        z = k * 24
        c.line((0.64, 0.69, z), (0.64, 1.44, z + 12), (230, 120, 60, 255), 2)
    # vaisseau
    c.ellipse(1.05, 1.05, 0, 60, 26, (0, 0, 0, 90), blur=4)
    c.revolve(1.05, 1.05, 10, 150, lambda z: 0.16 if z < 120 else 0.16 * max(0.0, (150 - z) / 30), (226, 230, 238))
    for a in (0, 1, 2):
        ang = a * 2 * math.pi / 3 + 0.4
        dx, dy = math.cos(ang) * 0.22, math.sin(ang) * 0.22
        c.poly([(1.05, 1.05, 60), (1.05 + dx, 1.05 + dy, 10), (1.05 + dx * 0.6, 1.05 + dy * 0.6, 10), (1.05, 1.05, 40)], (60, 110, 200, 255))
    c.revolve(1.05, 1.05, 100, 112, lambda z: 0.165, (60, 110, 200))
    c.save("bat_chantier_spatial")


def usine():
    c = Iso(2, 220)
    c.pad((120, 124, 130))
    c.shadow(0.15, 0.2, 1.8, 1.25, 80)
    wall = (150, 140, 128)
    c.box(0.15, 0.2, 1.8, 1.25, 0, 60, wall)
    # toit en dents de scie
    for k in range(5):
        x0 = 0.15 + k * 0.33
        x1 = x0 + 0.33
        c.poly([(x0, 0.2, 60), (x0, 1.25, 60), (x0, 1.25, 85), (x0, 0.2, 85)], (120, 170, 210, 255))
        c.poly([(x0, 1.25, 85), (x1, 1.25, 60), (x1, 0.2, 60), (x0, 0.2, 85)], (110, 104, 96, 255), (80, 76, 70, 255), 1)
    f = c.face_left(0.15, 1.8, 1.25, 0, 60)
    for u in (0.1, 0.4, 0.7):
        c.rect_on(f, u, 0, u + 0.2, 0.6, (70, 66, 62, 255))
        c.rect_on(f, u, 0.6, u + 0.2, 0.66, (240, 190, 40, 255))
    # cheminée
    c.revolve(1.6, 0.35, 0, 180, lambda z: 0.07, (170, 90, 70))
    c.ellipse(1.6, 0.35, 200, 22, 18, (90, 90, 96, 150), blur=5)
    c.ellipse(1.55, 0.3, 230, 30, 24, (90, 90, 96, 90), blur=7)
    # blindés garés
    for x in (0.4, 0.85, 1.3):
        y = 1.55
        c.shadow(x, y, x + 0.3, y + 0.2, 20, 80)
        c.box(x, y, x + 0.3, y + 0.2, 2, 14, (90, 104, 70))
        c.box(x + 0.08, y + 0.04, x + 0.22, y + 0.16, 14, 22, (100, 116, 78))
        c.line((x + 0.15, y + 0.1, 19), (x + 0.38, y + 0.1, 21), (60, 70, 50, 255), 3)
    c.save("bat_usine")


def bouclier():
    c = Iso(1, 200)
    c.pad((110, 116, 128))
    c.revolve(0.5, 0.5, 0, 30, lambda z: 0.32 - z / 300, (130, 140, 160))
    c.revolve(0.5, 0.5, 30, 120, lambda z: 0.08, (160, 170, 190))
    for z in (50, 80, 110):
        c.revolve(0.5, 0.5, z, z + 4, lambda zz: 0.14, (90, 200, 255))
    c.sphere(0.5, 0.5, 150, 0.15, (120, 220, 255), gloss=0.6)
    c.ellipse(0.5, 0.5, 150, 60, 60, (90, 200, 255, 70), blur=8)
    c.save("bat_bouclier")


def construction(n):
    c = Iso(n, 160 if n == 1 else 220)
    c.pad((150, 132, 104), border=(120, 104, 80))
    h = 70 if n == 1 else 100
    x0, y0, x1, y1 = 0.15, 0.15, n - 0.15, n - 0.15
    c.box(x0 + 0.05, y0 + 0.05, x1 - 0.05, y1 - 0.05, 0, h * 0.35, (170, 170, 168))
    pole = (210, 170, 60, 255)
    for (x, y) in ((x0, y0), (x1, y0), (x0, y1), (x1, y1)):
        c.line((x, y, 0), (x, y, h), pole, 2)
    for z in (h * 0.33, h * 0.66, h):
        for a, b in (((x0, y1), (x1, y1)), ((x1, y0), (x1, y1)), ((x0, y0), (x1, y0)), ((x0, y0), (x0, y1))):
            c.line((a[0], a[1], z), (b[0], b[1], z), pole, 2)
    c.line((x0, y1, 0), (x1, y1, h * 0.66), pole, 1)
    # grue
    cx, cy = x1 - 0.1, y0 + 0.1
    top = h + (90 if n == 1 else 130)
    c.line((cx, cy, 0), (cx, cy, top), (240, 190, 40, 255), 4)
    c.line((cx + 0.1, cy, top), (cx - (0.8 * n), cy + 0.1, top), (240, 190, 40, 255), 4)
    c.line((cx - (0.6 * n), cy + 0.08, top), (cx - (0.6 * n), cy + 0.08, top - 50), (60, 60, 60, 255), 1)
    c.box(cx - 0.6 * n - 0.05, cy + 0.03, cx - 0.6 * n + 0.05, cy + 0.13, top - 62, top - 50, (120, 120, 130))
    c.save(f"bat_construction{n}")


def sky():
    W, H = 1440, 810
    Y, X = np.mgrid[0:H, 0:W].astype(np.float32)
    t = Y / H
    top = np.array([6, 8, 22], np.float32)
    mid = np.array([22, 18, 48], np.float32)
    bot = np.array([48, 34, 70], np.float32)
    col = np.where(t[..., None] < 0.6, top + (mid - top) * (t[..., None] / 0.6), mid + (bot - mid) * ((t[..., None] - 0.6) / 0.4))
    glow = np.exp(-(((X - W * 0.5) / (W * 0.6)) ** 2 + ((Y - H * 1.05) / (H * 0.45)) ** 2))
    col += glow[..., None] * np.array([60, 50, 90], np.float32)
    img = Image.fromarray(np.clip(col, 0, 255).astype(np.uint8), "RGB").convert("RGBA")
    d = ImageDraw.Draw(img)
    rnd = random.Random(5)
    for _ in range(420):
        x, y = rnd.uniform(0, W), rnd.uniform(0, H * 0.8)
        r = rnd.choice([0.6, 0.8, 1.0, 1.4])
        a = int(rnd.uniform(90, 255) * (1 - y / H))
        d.ellipse([x - r, y - r, x + r, y + r], fill=(230, 235, 255, a))
    img.save(os.path.join(OUT, "surface_ciel.png"))


def labo_civil():
    c = Iso(1, 170)
    c.pad((130, 136, 146))
    c.shadow(0.12, 0.12, 0.88, 0.7, 80)
    c.box(0.12, 0.3, 0.88, 0.7, 0, 58, WHITE)
    f = c.face_left(0.12, 0.88, 0.7, 0, 58)
    c.windows(f, 5, 2, (140, 230, 220, 255), (60, 100, 110, 255), seed=21, lit=0.8)
    c.rect_on(f, 0, 0.86, 1, 0.96, (40, 170, 160, 255))
    fr = c.face_right(0.3, 0.7, 0.88, 0, 58)
    c.windows(fr, 3, 2, (140, 230, 220, 255), (60, 100, 110, 255), seed=22, lit=0.7)
    # observatoire
    c.revolve(0.36, 0.22, 0, 80, lambda z: 0.17, (220, 224, 232))
    c.sphere(0.36, 0.22, 84, 0.17, (200, 206, 216), gloss=0.35)
    c.poly([(0.33, 0.12, 96), (0.4, 0.12, 96), (0.4, 0.32, 70), (0.33, 0.32, 70)], (40, 50, 70, 255))
    # antenne parabolique
    c.line((0.72, 0.45, 58), (0.72, 0.45, 82), (150, 156, 166, 255), 3)
    c.ellipse(0.72, 0.45, 92, 20, 11, (236, 240, 246, 255))
    c.ellipse(0.73, 0.46, 92, 14, 7, (190, 198, 210, 255))
    c.save("bat_labo_civil")


def labo_militaire():
    c = Iso(1, 170)
    c.pad((96, 102, 92), border=(70, 76, 66))
    c.shadow(0.12, 0.12, 0.88, 0.75, 70)
    olive = (88, 98, 80)
    c.box(0.12, 0.2, 0.88, 0.75, 0, 46, olive)
    f = c.face_left(0.12, 0.88, 0.75, 0, 46)
    c.rect_on(f, 0, 0.0, 1, 0.12, (220, 180, 40, 255))
    for u in range(8):
        c.rect_on(f, u / 8, 0.0, u / 8 + 0.06, 0.12, (30, 30, 30, 255))
    c.rect_on(f, 0.38, 0.12, 0.62, 0.7, (50, 56, 48, 255))
    c.windows(f, 4, 1, (255, 110, 90, 255), (40, 44, 40, 255), v0=0.72, v1=0.92, seed=23, lit=0.6)
    # radar tournant
    c.revolve(0.62, 0.38, 46, 90, lambda z: 0.05, (110, 118, 104))
    c.poly([(0.5, 0.3, 120), (0.76, 0.48, 120), (0.76, 0.48, 92), (0.5, 0.3, 92)], (200, 206, 196, 255), (90, 96, 86, 255), 1)
    c.ellipse(0.62, 0.38, 124, 4, 4, (255, 70, 60, 255))
    c.ellipse(0.62, 0.38, 124, 10, 10, (255, 70, 60, 90), blur=3)
    # antennes
    for x, y in ((0.22, 0.28), (0.3, 0.26)):
        c.line((x, y, 46), (x, y, 110), (170, 176, 166, 255), 2)
    c.save("bat_labo_militaire")


def immeubles():
    c = Iso(2, 300)
    c.pad((120, 126, 136))
    cols = [(214, 196, 170), (190, 200, 214), (226, 214, 190)]
    for k, (x0, y0, x1, y1, h) in enumerate(((0.2, 0.2, 0.85, 0.85, 250), (1.15, 0.25, 1.8, 0.9, 190), (0.3, 1.15, 0.95, 1.8, 150), (1.15, 1.15, 1.8, 1.8, 110))):
        col = cols[k % 3]
        c.shadow(x0, y0, x1, y1, h * 0.5)
        c.box(x0, y0, x1, y1, 0, h, col, top=shade(col, 0.95))
        f = c.face_left(x0, x1, y1, 0, h)
        c.windows(f, 4, int(h / 20), (255, 226, 160, 255), (70, 90, 120, 255), margin=0.08, gap=0.4, seed=30 + k, lit=0.5, v0=0.04, v1=0.96)
        fr = c.face_right(y0, y1, x1, 0, h)
        c.windows(fr, 4, int(h / 20), (240, 210, 150, 255), (60, 76, 104, 255), margin=0.08, gap=0.4, seed=40 + k, lit=0.45, v0=0.04, v1=0.96)
        # balcons
        for r in range(1, int(h / 20)):
            v = r / int(h / 20)
            c.rect_on(f, 0.04, v - 0.008, 0.96, v + 0.008, shade(col, 0.7))
        c.box(x0 + 0.15, y0 + 0.15, x0 + 0.3, y0 + 0.3, h, h + 12, (150, 150, 156))
    c.tree(1.0, 1.0, 0.9)
    c.save("bat_immeubles")


def ferme():
    c = Iso(2, 120)
    c.pad((150, 140, 120), border=(110, 100, 84))
    for (x0, y0) in ((0.15, 0.15), (1.05, 0.15), (0.15, 1.05), (1.05, 1.05)):
        x1, y1 = x0 + 0.8, y0 + 0.8
        c.shadow(x0, y0, x1, y1, 30)
        c.box(x0, y0, x1, y1, 0, 10, (180, 186, 196))
        # rangées de cultures
        for r in range(5):
            yy = y0 + 0.1 + r * 0.14
            c.poly([(x0 + 0.06, yy, 10.5), (x1 - 0.06, yy, 10.5), (x1 - 0.06, yy + 0.07, 10.5), (x0 + 0.06, yy + 0.07, 10.5)], (70, 160, 70, 255))
        # serre vitrée (arrondie)
        for k in range(8):
            t0, t1 = k / 8, (k + 1) / 8
            z0 = 10 + 40 * math.sin(math.pi * t0)
            z1 = 10 + 40 * math.sin(math.pi * t1)
            ya, yb = y0 + 0.8 * t0, y0 + 0.8 * t1
            c.poly([(x0, ya, z0), (x1, ya, z0), (x1, yb, z1), (x0, yb, z1)], (170, 220, 240, 70 + k * 8), (230, 240, 250, 160), 1)
        c.poly([(x1, y0, 10)] + [(x1, y0 + 0.8 * (k / 8), 10 + 40 * math.sin(math.pi * k / 8)) for k in range(9)], (190, 230, 245, 90), (230, 240, 250, 180), 1)
    c.save("bat_ferme")


def fusion():
    c = Iso(2, 230)
    c.pad((110, 116, 130))
    c.shadow(0.3, 0.3, 1.7, 1.7, 120)
    c.box(0.3, 0.3, 1.7, 1.7, 0, 30, (150, 158, 176))
    f = c.face_left(0.3, 1.7, 1.7, 0, 30)
    c.windows(f, 8, 1, (120, 220, 255, 255), (50, 60, 80, 255), seed=51, lit=0.9, v0=0.3, v1=0.75)
    # tore
    ring = []
    for k in range(48):
        a = 2 * math.pi * k / 48
        ring.append((1.0 + math.cos(a) * 0.55, 1.0 + math.sin(a) * 0.55))
    for k in range(48):
        x, y = ring[k]
        c.revolve(x, y, 30, 70, lambda z: 0.13 * math.sqrt(max(0, 1 - ((z - 50) / 20) ** 2)) + 0.02, (176, 186, 206))
    c.ellipse(1.0, 1.0, 80, 120, 52, (120, 220, 255, 90), blur=10)
    c.sphere(1.0, 1.0, 95, 0.22, (150, 235, 255), gloss=0.8, alpha=235)
    c.ellipse(1.0, 1.0, 95, 70, 70, (120, 220, 255, 80), blur=12)
    for a in (0.3, 2.4, 4.4):
        x, y = 1.0 + math.cos(a) * 0.55, 1.0 + math.sin(a) * 0.55
        c.line((x, y, 70), (1.0, 1.0, 95), (120, 220, 255, 200), 3)
    c.save("bat_fusion")


def stade():
    c = Iso(2, 140)
    c.pad((120, 126, 136))
    c.ellipse(1.05, 1.05, 0, 230, 104, (0, 0, 0, 80), blur=6)
    def projector(x, y):
        c.line((x, y, 0), (x, y, 120), (150, 156, 166, 255), 3)
        c.box(x - 0.05, y - 0.05, x + 0.05, y + 0.05, 120, 130, (230, 230, 210))
        c.ellipse(x, y, 126, 14, 10, (255, 250, 200, 120), blur=4)
    projector(0.2, 0.2)  # derrière le stade
    c.revolve(1.0, 1.0, 0, 50, lambda z: 0.85 - z / 400, (196, 200, 210), top=(120, 124, 134, 255))
    c.ellipse(1.0, 1.0, 50, 200, 88, (170, 60, 60, 255))
    c.ellipse(1.0, 1.0, 50, 170, 74, (200, 90, 80, 255))
    c.ellipse(1.0, 1.0, 50, 148, 64, (70, 160, 70, 255))
    # lignes du terrain
    c.ellipse(1.0, 1.0, 50.5, 30, 13, (230, 240, 230, 255))
    c.ellipse(1.0, 1.0, 50.5, 26, 11, (70, 160, 70, 255))
    c.line((0.6, 1.4, 50.5), (1.4, 0.6, 50.5), (230, 240, 230, 255), 2)
    # projecteurs
    for (x, y) in ((1.8, 0.2), (0.2, 1.8), (1.8, 1.8)):
        projector(x, y)
    c.save("bat_stade")


def labo_vaisseaux():
    c = Iso(1, 190)
    c.pad((120, 126, 140))
    c.shadow(0.12, 0.3, 0.85, 0.8, 80)
    c.box(0.12, 0.4, 0.85, 0.8, 0, 52, (200, 208, 226))
    f = c.face_left(0.12, 0.85, 0.8, 0, 52)
    c.windows(f, 5, 2, (150, 190, 255, 255), (50, 64, 100, 255), seed=61, lit=0.8)
    c.rect_on(f, 0, 0.86, 1, 0.96, (70, 100, 220, 255))
    fr = c.face_right(0.4, 0.8, 0.85, 0, 52)
    c.windows(fr, 3, 2, (150, 190, 255, 255), (50, 64, 100, 255), seed=62, lit=0.7)
    # maquette de fusée sur son pas de tir
    c.ellipse(0.3, 0.22, 0, 22, 10, (60, 64, 72, 255))
    c.revolve(0.3, 0.22, 2, 120, lambda z: 0.07 if z < 95 else 0.07 * max(0.0, (120 - z) / 25), (236, 238, 244))
    c.revolve(0.3, 0.22, 70, 78, lambda z: 0.072, (70, 100, 220))
    for a in (0, 2.1, 4.2):
        dx, dy = math.cos(a) * 0.1, math.sin(a) * 0.1
        c.poly([(0.3, 0.22, 30), (0.3 + dx, 0.22 + dy, 2), (0.3 + dx * 0.6, 0.22 + dy * 0.6, 2)], (200, 60, 50, 255))
    # antenne parabolique
    c.line((0.66, 0.58, 52), (0.66, 0.58, 76), (150, 156, 166, 255), 3)
    c.ellipse(0.66, 0.58, 86, 22, 12, (236, 240, 246, 255))
    c.ellipse(0.67, 0.59, 86, 15, 8, (190, 198, 210, 255))
    c.save("bat_labo_vaisseaux")


if __name__ == "__main__":
    # Les sols, décors et bâtiments sont désormais rendus en 3D par Tools/art/blender_render.py.
    # Ce script ne produit plus que le repère de sélection et le ciel de la vue planète.
    selection()
    sky()
