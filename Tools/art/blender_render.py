"""
Rendu Blender des visuels de la surface des planètes : sols, eau, décors (forêts, montagnes, rochers),
routes, ponts et bâtiments (version jour et version nuit avec les fenêtres allumées).

Lancement (depuis la racine du projet) :
    blender -b -P Tools/art/blender_render.py -- [filtre]
Le filtre (facultatif) ne rend que les images dont le nom contient l'un de ces textes, séparés par des virgules (ex. : "bat_", "sol_glace,eau_glace").
Les images sont écrites dans Assets/Resources/UI.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blender_kit as K  # noqa: E402
from blender_kit import rgb, mat, rod, crystal, rock  # noqa: E402

OUT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Resources", "UI"))
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FILTER = ARGS[0] if ARGS else ""
SAMPLES = 96
TILE_DEPTH = 40 / (K.PX_PER_UNIT * math.cos(math.radians(30)))  # 40 px d'épaisseur

NIGHT = False


def wanted(name):
    return any(f in name for f in FILTER.split(","))


def out(name):
    return os.path.join(OUT, name + ".png")


# ---------------------------------------------------------------- Matériaux communs

def glass():
    return mat("vitre", rgb(28, 40, 52), rough=0.04, metal=0.0, coat=1.0, grime=0)


EXPORT = False  # export 3D pour Unity : les fenêtres qui s'allument la nuit ont leur propre matériau


def window_lit():
    if EXPORT:
        return mat("vitre_eclairee", rgb(28, 40, 52), rough=0.04, coat=1.0, grime=0)
    return mat("fenetre_on", rgb(255, 196, 120), emit=5.0, grime=0) if NIGHT else glass()


def window_dark():
    return mat("fenetre_off", rgb(30, 40, 55), rough=0.2) if NIGHT else glass()


def lamp(color=(255, 210, 150), strength=12.0):
    if NIGHT:
        return mat("lampe", rgb(*color), emit=strength)
    return mat("lampe_jour", rgb(*[min(255, int(c * 0.9)) for c in color]), rough=0.3)


def light(color, day_color=None, strength=8.0):
    """Élément lumineux (enseigne, néon) : allumé de nuit, coloré de jour."""
    if NIGHT:
        return mat("neon", rgb(*color), emit=strength)
    return mat("neon_jour", rgb(*(day_color or color)), rough=0.35, emit=0.6)


CONCRETE = None


def roof(k, x0, y0, x1, y1, z, rnd, units=2, parapet=0.025):
    """Toit-terrasse réaliste : acrotère, gravillons, climatiseurs et bouches d'aération."""
    edge = mat("acrotere", rgb(150, 150, 148), rough=0.7)
    gravel = mat("gravillons", rgb(110, 108, 104), rough=0.95, noise=0.5, noise_scale=180, color2=rgb(80, 78, 76), bump=0.4)
    t = 0.02
    k.box(gravel, x0 + t, y0 + t, x1 - t, y1 - t, z, z + 0.004)
    for (a0, b0, a1, b1) in ((x0, y0, x1, y0 + t), (x0, y1 - t, x1, y1), (x0, y0, x0 + t, y1), (x1 - t, y0, x1, y1)):
        k.box(edge, a0, b0, a1, b1, z, z + parapet)
    metal = mat("clim", rgb(176, 178, 182), rough=0.4, metal=0.6)
    grille = mat("grille_clim", rgb(40, 42, 46), rough=0.6, metal=0.5)
    w, d = x1 - x0, y1 - y0
    for _ in range(units):
        ux = rnd.uniform(x0 + 0.05, x1 - 0.13)
        uy = rnd.uniform(y0 + 0.05, y1 - 0.11)
        k.box(metal, ux, uy, ux + 0.08, uy + 0.06, z, z + 0.045)
        k.cyl(grille, ux + 0.04, uy + 0.03, z + 0.045, z + 0.048, 0.022, 0.022, 16)
    if w > 0.3 and d > 0.3:
        vx, vy = rnd.uniform(x0 + 0.06, x1 - 0.06), rnd.uniform(y0 + 0.06, y1 - 0.06)
        k.cyl(metal, vx, vy, z, z + 0.05, 0.012, 0.012, 10)
        k.cyl(metal, vx, vy, z + 0.05, z + 0.06, 0.02, 0.0, 10)


def floor_bands(k, m, x0, y0, x1, y1, z0, z1, floors):
    """Bandeaux horizontaux entre les étages (lecture de l'échelle du bâtiment)."""
    for i in range(1, floors):
        z = z0 + (z1 - z0) * i / floors
        k.box(m, x0 - 0.006, y0 - 0.006, x1 + 0.006, y1 + 0.006, z - 0.006, z + 0.006)


def common():
    global CONCRETE
    CONCRETE = mat("dalle", rgb(150, 150, 146), rough=0.85, grime=0.18)


def pad(k, inset=0.04, h=0.03, lamps=False):
    """Parvis : dalle béton avec bordure, joints de dallage et lampadaires aux coins."""
    n = k.n
    k.box(mat("bordure", rgb(120, 120, 116), rough=0.8), inset, inset, n - inset, n - inset, 0, h)
    k.box(CONCRETE, inset + 0.02, inset + 0.02, n - inset - 0.02, n - inset - 0.02, h, h + 0.004)
    joint = mat("joint", rgb(96, 96, 92), rough=0.9, grime=0)
    step = 0.25
    t = inset + 0.02 + step
    while t < n - inset - 0.03:
        k.box(joint, t - 0.003, inset + 0.02, t + 0.003, n - inset - 0.02, h + 0.004, h + 0.005)
        k.box(joint, inset + 0.02, t - 0.003, n - inset - 0.02, t + 0.003, h + 0.004, h + 0.005)
        t += step
    if lamps:
        post = mat("lampadaire", rgb(50, 54, 60), rough=0.4, metal=0.7)
        for (x, y) in ((n - inset - 0.05, n - inset - 0.05), (inset + 0.05, n - inset - 0.05), (n - inset - 0.05, inset + 0.05)):
            rod(k, post, (x, y, h), (x, y, h + 0.2), 0.006, seg=8)
            k.box(post, x - 0.018, y - 0.01, x + 0.018, y + 0.01, h + 0.2, h + 0.212)
            k.box(lamp((255, 214, 160), 30), x - 0.014, y - 0.007, x + 0.014, y + 0.007, h + 0.195, h + 0.2)


# ---------------------------------------------------------------- Biomes

def C(*cols):
    return [rgb(*c) for c in cols]


# ground : 4 teintes du sol (sombre → claire) ; side : flanc de la case ; rock : roches ; water : eau / glace / lave.
BIOMES = {
    "tempere": dict(ground=C((52, 78, 30), (74, 104, 40), (98, 126, 52), (122, 140, 70)), side=(98, 74, 52),
                    rock=C((70, 68, 64), (104, 100, 94), (138, 134, 126)), water="eau", water_cols=C((14, 40, 56), (22, 60, 78), (34, 82, 96)),
                    forest="feuillus", mountain="pic", snow=True, grass=(70, 96, 40)),
    "desert": dict(ground=C((176, 128, 78), (204, 160, 104), (222, 186, 132), (236, 206, 158)), side=(160, 110, 66),
                   rock=C((128, 72, 44), (168, 104, 64), (196, 140, 96)), water="eau", water_cols=C((16, 70, 72), (26, 104, 100), (60, 140, 120)),
                   forest="palmiers", mountain="mesa", snow=False, grass=None),
    "roche": dict(ground=C((78, 72, 66), (104, 96, 88), (128, 120, 110), (150, 142, 130)), side=(84, 76, 68),
                  rock=C((60, 56, 52), (92, 86, 80), (124, 118, 110)), water="eau", water_cols=C((28, 40, 36), (44, 62, 56), (62, 82, 72)),
                  forest="morts", mountain="pic", snow=False, grass=None),
    "glace": dict(ground=C((176, 196, 214), (206, 222, 236), (226, 236, 246), (244, 248, 252)), side=(130, 150, 176),
                  rock=C((70, 78, 92), (104, 112, 126), (140, 148, 160)), water="glace", water_cols=C((110, 170, 210), (150, 200, 230), (196, 228, 244)),
                  forest="sapins", mountain="pic", snow=True, grass=None),
    "cristal": dict(ground=C((58, 42, 82), (82, 62, 112), (108, 84, 140), (132, 108, 162)), side=(62, 48, 84),
                    rock=C((54, 44, 70), (84, 70, 104), (116, 100, 140)), water="eau", water_cols=C((90, 20, 90), (150, 50, 150), (200, 100, 190)),
                    forest="cristaux", mountain="cristal", snow=False, grass=None),
    "ocean": dict(ground=C((70, 100, 40), (98, 128, 54), (150, 150, 92), (204, 190, 140)), side=(140, 118, 84),
                  rock=C((70, 68, 62), (104, 100, 92), (140, 134, 124)), water="ocean", water_cols=C((6, 30, 60), (12, 52, 92), (26, 90, 120)),
                  forest="palmiers", mountain="colline", snow=False, grass=(74, 104, 44)),
    "lave": dict(ground=C((24, 20, 20), (40, 34, 32), (58, 50, 46), (78, 66, 58)), side=(34, 28, 28),
                 rock=C((20, 18, 18), (40, 36, 34), (66, 58, 54)), water="lave", water_cols=C((60, 8, 2), (200, 50, 6), (255, 140, 30)),
                 forest="fumerolles", mountain="volcan", snow=False, grass=None),
}


def ground_mat(b, v=0):
    return K.tile_mat(f"sol_{b}", BIOMES[b]["ground"], rough=0.92, bump=0.55)


def side_mat(b):
    B = BIOMES[b]
    return mat(f"flanc_{b}", rgb(*B["side"]), rough=0.95, noise=0.35, noise_scale=14, color2=rgb(*[int(c * 0.7) for c in B["side"]]), bump=0.5)


def water_mat(b, v=0):
    B = BIOMES[b]
    kind = B["water"]
    if kind == "lave":
        return K.tile_mat("lave", B["water_cols"], rough=0.7, bump=0.8, scales=(0.5, 2.0, 7.0), emit=3.0)
    if kind == "glace":
        return K.tile_mat("glace", B["water_cols"], rough=0.08, bump=0.15, scales=(0.4, 1.6, 5.0))
    return K.tile_mat(f"eau_{b}", B["water_cols"], rough=0.03, bump=0.12, scales=(0.6, 2.2, 8.0))


def rock_mat(b):
    B = BIOMES[b]
    snow = rgb(236, 242, 250) if b == "glace" else None
    return K.terrain_mat(f"roche_{b}", B["rock"], top_col=snow, top_from=0.85)


def scatter_details(k, b, rnd, count):
    """Détails sur une case : cailloux, touffes d'herbe, fleurs (n'empêchent pas le raccord des cases)."""
    B = BIOMES[b]
    stone = rock_mat(b)
    for _ in range(count):
        x, y = rnd.uniform(0.08, 0.92), rnd.uniform(0.08, 0.92)
        r = rnd.random()
        if B["grass"] and r < 0.65:
            g = K.foliage_mat(f"herbe_{b}", rgb(*[int(c * 0.6) for c in B["grass"]]), rgb(*B["grass"]))
            for _ in range(5):
                a = rnd.uniform(0, 2 * math.pi)
                rod(k, g, (x, y, -0.005), (x + math.cos(a) * 0.02, y + math.sin(a) * 0.02, rnd.uniform(0.03, 0.05)), 0.006, 0.0, 4)
            if rnd.random() < 0.25:
                fl = mat("fleur", rgb(*rnd.choice([(230, 220, 90), (240, 240, 240), (200, 80, 120)])), rough=0.6, grime=0)
                k.sphere(fl, x, y, 0.045, 0.008, 1, 6)
        else:
            K.blob(k, stone, x, y, 0, rnd.uniform(0.012, 0.03), 0.6, seed=rnd.randint(0, 999), amp=0.4, subdiv=2, flat_bottom=0)


def render_tiles(b):
    for v in range(4):
        name = f"sol_{b}_{v}"
        if not wanted(name):
            continue
        K.reset_scene(SAMPLES)
        k = K.Kit(1)
        k.box(side_mat(b), 0, 0, 1, 1, -TILE_DEPTH, -0.02)
        k.box(ground_mat(b, v), 0, 0, 1, 1, -0.02, 0)
        scatter_details(k, b, random.Random(f"{b}{v}"), 4 + v * 3)
        k.build(bevel=0)
        K.frame(1, 0, 40)
        K.render(out(name))
    for v in range(2):
        name = f"eau_{b}_{v}"
        if not wanted(name):
            continue
        K.reset_scene(SAMPLES)
        k = K.Kit(1)
        k.box(side_mat(b), 0, 0, 1, 1, -TILE_DEPTH, -0.12)
        k.box(water_mat(b, v), 0, 0, 1, 1, -0.12, -0.07)
        k.build(bevel=0)
        K.frame(1, 0, 40)
        K.render(out(name))


# ---------------------------------------------------------------- Végétation et décors

def tree_leafy(k, x, y, s, rnd, col):
    trunk = mat("tronc", rgb(70, 52, 36), rough=0.95, noise=0.4, noise_scale=40, color2=rgb(46, 34, 24))
    rod(k, trunk, (x, y, 0), (x, y, 0.2 * s), 0.022 * s, 0.014 * s, 8)
    leaf = K.foliage_mat(f"feuille_{col}", rgb(*[int(c * 0.45) for c in col]), rgb(*col))
    for _ in range(4):
        K.blob(k, leaf, x + rnd.uniform(-0.05, 0.05) * s, y + rnd.uniform(-0.05, 0.05) * s, (0.24 + rnd.uniform(0, 0.1)) * s,
               rnd.uniform(0.07, 0.1) * s, 0.85, seed=rnd.randint(0, 9999), amp=0.3, freq=3.0, subdiv=3)


def tree_pine(k, x, y, s, col, snow=False, rnd=None):
    rnd = rnd or random.Random(1)
    trunk = mat("tronc", rgb(70, 52, 36), rough=0.95, noise=0.4, noise_scale=40, color2=rgb(46, 34, 24))
    rod(k, trunk, (x, y, 0), (x, y, 0.12 * s), 0.016 * s, 0.012 * s, 8)
    leaf = K.foliage_mat(f"aiguilles_{col}", rgb(*[int(c * 0.4) for c in col]), rgb(*col))
    sn = mat("neige", rgb(236, 242, 250), rough=0.5, grime=0.04)
    tiers = ((0.06, 0.1), (0.15, 0.082), (0.24, 0.062), (0.32, 0.04))
    for (z, r) in tiers:
        rr = r * s * rnd.uniform(0.9, 1.1)
        k.cyl(leaf, x, y, z * s, (z + 0.13) * s, rr, 0.0, 18)
        if snow:
            k.cyl(sn, x, y, (z + 0.065) * s, (z + 0.135) * s, rr * 0.5, 0.0, 18)


def tree_palm(k, x, y, s, rnd):
    trunk = mat("tronc_palmier", rgb(120, 96, 66), rough=0.95, noise=0.5, noise_scale=80, color2=rgb(80, 62, 42))
    lean = (rnd.uniform(-0.07, 0.07), rnd.uniform(-0.07, 0.07))
    pts = [(x + lean[0] * t * t, y + lean[1] * t * t, 0.36 * s * t) for t in (0, 0.25, 0.5, 0.75, 1.0)]
    for a, b2 in zip(pts, pts[1:]):
        rod(k, trunk, a, b2, 0.018 * s, 0.015 * s, 8)
    top = pts[-1]
    leaf = K.foliage_mat("palme", rgb(30, 66, 24), rgb(90, 140, 50))
    for i in range(9):
        a = 2 * math.pi * i / 9 + rnd.uniform(0, 0.3)
        p1 = (top[0] + math.cos(a) * 0.07 * s, top[1] + math.sin(a) * 0.07 * s, top[2] + 0.025 * s)
        p2 = (top[0] + math.cos(a) * 0.14 * s, top[1] + math.sin(a) * 0.14 * s, top[2] + 0.0 * s)
        p3 = (top[0] + math.cos(a) * 0.19 * s, top[1] + math.sin(a) * 0.19 * s, top[2] - 0.06 * s)
        rod(k, leaf, top, p1, 0.012 * s, 0.026 * s, 6)
        rod(k, leaf, p1, p2, 0.026 * s, 0.02 * s, 6)
        rod(k, leaf, p2, p3, 0.02 * s, 0.002 * s, 6)


def cactus(k, x, y, s):
    m = mat("cactus", rgb(64, 104, 62), rough=0.7, noise=0.3, noise_scale=60, color2=rgb(44, 80, 44))
    rod(k, m, (x, y, 0), (x, y, 0.22 * s), 0.028 * s, seg=12)
    k.sphere(m, x, y, 0.22 * s, 0.028 * s, 1, 12)
    rod(k, m, (x, y, 0.1 * s), (x + 0.06 * s, y, 0.1 * s), 0.018 * s, seg=10)
    rod(k, m, (x + 0.06 * s, y, 0.1 * s), (x + 0.06 * s, y, 0.17 * s), 0.018 * s, seg=10)
    k.sphere(m, x + 0.06 * s, y, 0.17 * s, 0.018 * s, 1, 10)


def dead_tree(k, x, y, s, rnd):
    m = mat("bois_mort", rgb(86, 80, 74), rough=0.95, noise=0.5, noise_scale=60, color2=rgb(56, 52, 48))
    rod(k, m, (x, y, 0), (x, y, 0.26 * s), 0.02 * s, 0.01 * s, 8)
    for _ in range(5):
        h = rnd.uniform(0.1, 0.22) * s
        a = rnd.uniform(0, 2 * math.pi)
        e = (x + math.cos(a) * 0.08 * s, y + math.sin(a) * 0.08 * s, h + 0.07 * s)
        rod(k, m, (x, y, h), e, 0.009 * s, 0.003 * s, 6)


def crystal_mat(glow=0.6):
    return mat("cristal", rgb(170, 120, 255), rough=0.05, transmission=0.7, emit=glow, emit_color=rgb(150, 90, 255), grime=0)


def render_decor(b):
    B = BIOMES[b]
    name = f"deco_rocher_{b}"
    if wanted(name):
        K.reset_scene(SAMPLES)
        k = K.Kit(1)
        rm = rock_mat(b)
        K.blob(k, rm, 0.45, 0.5, 0, 0.2, 0.8, seed=3, amp=0.45, freq=1.8, subdiv=4, flat_bottom=0)
        K.blob(k, rm, 0.72, 0.66, 0, 0.1, 0.7, seed=5, amp=0.45, freq=2.0, subdiv=3, flat_bottom=0)
        K.blob(k, rm, 0.28, 0.76, 0, 0.07, 0.6, seed=8, amp=0.45, freq=2.0, subdiv=3, flat_bottom=0)
        k.build(bevel=0)
        K.shadow_catcher(k)
        K.fit_and_render(1, out(name))
    name = f"deco_cratere_{b}"
    if wanted(name):
        K.reset_scene(SAMPLES)
        k = K.Kit(1)
        rim = K.terrain_mat(f"cratere_{b}", [B["ground"][0], B["ground"][1], B["rock"][1]])
        k.lathe(rim, 0.5, 0.5, [(0.46, 0.0), (0.4, 0.04), (0.35, 0.055), (0.3, 0.02), (0.22, -0.03), (0.1, -0.05), (0.0, -0.055)], seg=64)
        K.blob(k, rock_mat(b), 0.36, 0.42, 0.0, 0.03, 0.6, seed=11, subdiv=2, flat_bottom=0)
        k.build(bevel=0)
        K.fit_and_render(1, out(name))
    for v in range(3):
        name = f"deco_foret_{b}_{v}"
        if not wanted(name):
            continue
        K.reset_scene(SAMPLES)
        k = K.Kit(1)
        rnd = random.Random(100 + v)
        n_trees = 9 + 3 * v
        spots = []
        while len(spots) < n_trees:
            p = (rnd.uniform(0.12, 0.88), rnd.uniform(0.12, 0.88))
            if all((p[0] - q[0]) ** 2 + (p[1] - q[1]) ** 2 > 0.02 for q in spots) or rnd.random() < 0.02:
                spots.append(p)
        kind = B["forest"]
        for (x, y) in spots:
            s = rnd.uniform(0.85, 1.3)
            if kind == "feuillus":
                if rnd.random() < 0.6:
                    tree_leafy(k, x, y, s, rnd, rnd.choice([(84, 128, 46), (104, 140, 52), (70, 112, 44), (128, 140, 50)]))
                else:
                    tree_pine(k, x, y, s * 1.1, (46, 86, 50), rnd=rnd)
            elif kind == "sapins":
                tree_pine(k, x, y, s * 1.15, (44, 80, 66), snow=True, rnd=rnd)
            elif kind == "palmiers":
                if b == "desert" and rnd.random() < 0.45:
                    cactus(k, x, y, s)
                else:
                    tree_palm(k, x, y, s, rnd)
            elif kind == "morts":
                dead_tree(k, x, y, s, rnd)
            elif kind == "cristaux":
                cm = crystal_mat()
                for _ in range(3):
                    a = rnd.uniform(0, 2 * math.pi)
                    ln = rnd.uniform(0.15, 0.36) * s
                    tilt = rnd.uniform(0.0, 0.1)
                    crystal(k, cm, (x, y, 0), (x + math.cos(a) * tilt, y + math.sin(a) * tilt, ln), 0.035 * s)
            elif kind == "fumerolles":
                K.heightfield(k, rock_mat(b), x, y, 0.08 * s, 0.1 * s, seed=int(x * 100), res=20, crater=0.25)
                k.cyl(mat("braise", rgb(255, 110, 20), emit=4, grime=0), x, y, 0.06 * s, 0.065 * s, 0.02 * s)
                smoke = mat("fumee", rgb(140, 136, 134), rough=1, alpha=0.35, grime=0)
                for i in range(3):
                    K.blob(k, smoke, x + i * 0.02, y - i * 0.01, (0.15 + i * 0.07) * s, (0.03 + i * 0.012) * s, 1, seed=i, amp=0.3, subdiv=2)
        k.build(bevel=0)
        K.shadow_catcher(k)
        K.fit_and_render(1, out(name))
    for v in range(3):
        name = f"deco_montagne_{b}_{v}"
        if not wanted(name):
            continue
        K.reset_scene(SAMPLES)
        k = K.Kit(1)
        kind = B["mountain"]
        h = 0.55 + v * 0.15
        if kind == "pic":
            m = K.terrain_mat(f"mont_{b}", B["rock"], top_col=rgb(236, 242, 250) if B["snow"] else None, top_from=0.62,
                              height_from=h * 0.55 if B["snow"] else None,
                              grass_col=rgb(*B["grass"]) if B["grass"] else None, grass_to=0.12)
            K.heightfield(k, m, 0.5, 0.5, 0.56, h, seed=20 + v)
        elif kind == "mesa":
            m = K.terrain_mat(f"mesa_{b}", B["rock"], top_col=rgb(*[int(c * 1.0) for c in (206, 160, 110)]), top_from=0.9)
            K.heightfield(k, m, 0.5, 0.5, 0.56, h * 0.9, seed=50 + v, ridged=0.2, plateau=0.45)
        elif kind == "cristal":
            m = K.terrain_mat(f"mont_{b}", B["rock"])
            K.heightfield(k, m, 0.5, 0.5, 0.56, 0.25, seed=60 + v)
            rnd = random.Random(60 + v)
            cm = crystal_mat(0.4)
            for _ in range(9):
                x, y = 0.5 + rnd.uniform(-0.2, 0.2), 0.5 + rnd.uniform(-0.2, 0.2)
                crystal(k, cm, (x, y, 0.05), (x + (x - 0.5) * 0.5, y + (y - 0.5) * 0.5, rnd.uniform(0.3, h + 0.15)), rnd.uniform(0.035, 0.07))
        elif kind == "colline":
            m = K.terrain_mat(f"colline_{b}", B["rock"], grass_col=rgb(*B["grass"]), grass_to=h * 0.75)
            K.heightfield(k, m, 0.5, 0.5, 0.56, h * 0.65, seed=70 + v, ridged=0.4)
        elif kind == "volcan":
            m = K.terrain_mat(f"volcan_{b}", B["rock"])
            K.heightfield(k, m, 0.5, 0.5, 0.56, h, seed=80 + v, ridged=0.3, crater=0.18)
            k.cyl(mat("lave_crat", rgb(255, 100, 20), emit=4.0, emit_color=rgb(255, 90, 20), grime=0), 0.5, 0.5, h * 0.62, h * 0.64, 0.07)
        k.build(bevel=0)
        K.shadow_catcher(k)
        K.fit_and_render(1, out(name))


# ---------------------------------------------------------------- Routes et ponts

DIRS = {1: ((0.5, 0.0), (0, -1)), 2: ((1.0, 0.5), (1, 0)), 4: ((0.5, 1.0), (0, 1)), 8: ((0.0, 0.5), (-1, 0))}
ROAD_W = 0.36


def render_roads():
    for bridge in (False, True):
        for mask in range(16):
            for night in (False, True):
                base = ("pont" if bridge else "route") + f"_{mask}" + ("_nuit" if night else "")
                if not wanted(base):
                    continue
                global NIGHT
                NIGHT = night
                K.reset_scene(SAMPLES)
                K.set_night(night)
                k = K.Kit(1)
                asphalt = mat("asphalte", rgb(62, 64, 70), rough=0.8, noise=0.15, noise_scale=40)
                curb = mat("trottoir", rgb(170, 168, 160), rough=0.85)
                paint = mat("marquage", rgb(235, 225, 190), rough=0.6)
                stud = light((110, 220, 255), (190, 200, 205), 10)
                hw = ROAD_W / 2
                z = 0.02
                lo, hi = 0.5 - hw, 0.5 + hw
                deck_z0 = -0.05 if bridge else 0
                # Centre.
                k.box(asphalt, lo, lo, hi, hi, deck_z0, z)
                for bit, ((ex, ey), (dx, dy)) in DIRS.items():
                    if not mask & bit:
                        continue
                    if dx != 0:
                        x0, x1 = (hi, 1.0) if dx > 0 else (0.0, lo)
                        k.box(asphalt, x0, lo, x1, hi, deck_z0, z)
                        for xx in [x0 + 0.04 + i * 0.12 for i in range(int((x1 - x0) / 0.12))]:
                            k.box(paint, xx, 0.49, xx + 0.06, 0.51, z, z + 0.003)
                    else:
                        y0, y1 = (hi, 1.0) if dy > 0 else (0.0, lo)
                        k.box(asphalt, lo, y0, hi, y1, deck_z0, z)
                        for yy in [y0 + 0.04 + i * 0.12 for i in range(int((y1 - y0) / 0.12))]:
                            k.box(paint, 0.49, yy, 0.51, yy + 0.06, z, z + 0.003)
                # Bordures et lumières le long des bords sans route.
                edges = []
                for bit, ((ex, ey), (dx, dy)) in DIRS.items():
                    if mask & bit:
                        if dx != 0:
                            x0, x1 = (hi, 1.0) if dx > 0 else (0.0, lo)
                            edges += [("x", x0, x1, lo - 0.03), ("x", x0, x1, hi)]
                        else:
                            y0, y1 = (hi, 1.0) if dy > 0 else (0.0, lo)
                            edges += [("y", y0, y1, lo - 0.03), ("y", y0, y1, hi)]
                    else:
                        if dx != 0:
                            xx = hi if dx > 0 else lo - 0.03
                            edges.append(("y", lo - 0.03, hi + 0.03, xx))
                        else:
                            yy = hi if dy > 0 else lo - 0.03
                            edges.append(("x", lo - 0.03, hi + 0.03, yy))
                rail = mat("garde_corps", rgb(150, 156, 166), rough=0.4, metal=0.6)
                for (axis, a0, a1, c) in edges:
                    hgt = 0.05 if bridge else 0.03
                    m_edge = rail if bridge else curb
                    if axis == "x":
                        k.box(m_edge, a0, c, a1, c + 0.03, deck_z0, z + hgt)
                        for t in range(2):
                            xx = a0 + (a1 - a0) * (0.3 + 0.4 * t)
                            k.box(stud, xx - 0.012, c + 0.005, xx + 0.012, c + 0.025, z + hgt, z + hgt + 0.008)
                    else:
                        k.box(m_edge, c, a0, c + 0.03, a1, deck_z0, z + hgt)
                        for t in range(2):
                            yy = a0 + (a1 - a0) * (0.3 + 0.4 * t)
                            k.box(stud, c + 0.005, yy - 0.012, c + 0.025, yy + 0.012, z + hgt, z + hgt + 0.008)
                if bridge:
                    pillar = mat("pilier", rgb(130, 130, 128), rough=0.8)
                    k.box(pillar, 0.42, 0.42, 0.58, 0.58, -0.2, deck_z0)
                k.build()
                if not bridge:
                    K.shadow_catcher(k)
                K.fit_and_render(1, out(base), margin=2, below=0)
    NIGHT = False


# ---------------------------------------------------------------- Bâtiments

# ---------------------------------------------------------------- Bâtiments
# Échelle : une case ≈ 16 m, un étage = FLOOR (≈ 3,2 m). Les bâtiments remplissent leur parcelle
# et ont des fenêtres sur les quatre faces (la caméra de la colonie tourne tout autour).

FLOOR = 0.2
EMITTERS = []  # (nature, point) : fumée faite par le jeu (particules), exportée comme repère dans le FBX


def smoke(k, kind, gx, gy, z, r=0.1, color=(150, 145, 145)):
    """Panache de fumée (kind : "vapeur" ou "fumee") : un repère pour les particules du jeu ;
    dans les icônes, quelques volutes translucides."""
    if EXPORT:
        EMITTERS.append((kind, k.W(gx, gy, z)))
        return
    m = mat(kind, rgb(*color), rough=1, alpha=0.4)
    for i, (dx, dz, rr) in enumerate(((0, 0.12, 1.0), (0.06, 0.3, 1.25), (0.13, 0.5, 1.45))):
        k.sphere(m, gx + dx, gy - dx * 0.6, z + dz, r * rr, 0.85, 16)
for _n in ("vitre", "vitre_eclairee", "fenetre_on", "fenetre_off", "cadre_fenetre", "appui", "bandeau", "vitrine"):
    K.NO_BEVEL.add(_n)


def facade(k, x0, y0, x1, y1, z0, z1, rnd, floor=FLOOR, step=0.15, wf=0.55, hf=0.55, lit_ratio=0.55, sides="nsew",
           sill=False, dark=None):
    """Fenêtres sur les faces d'un bloc (n/s : faces gy = y0 / y1 ; w/e : faces gx = x0 / x1), un rang par étage."""
    lit, dk = window_lit(), dark or window_dark()
    sm = mat("appui", rgb(196, 194, 188), rough=0.7, grime=0) if sill else None
    floors = max(1, int(round((z1 - z0) / floor)))
    fh = (z1 - z0) / floors
    d = 0.007
    for f in range(floors):
        v0 = z0 + f * fh + fh * (1 - hf) * 0.6
        v1 = v0 + fh * hf
        for side in sides:
            a0, a1 = (x0, x1) if side in "ns" else (y0, y1)
            n = max(1, int((a1 - a0) / step))
            cw = (a1 - a0) / n
            for c in range(n):
                u0 = a0 + c * cw + cw * (1 - wf) / 2
                u1 = u0 + cw * wf
                m = lit if rnd.random() < lit_ratio else dk
                if side == "s":
                    k.box(m, u0, y1 - 0.002, u1, y1 + d, v0, v1)
                    if sm: k.box(sm, u0 - 0.006, y1 - 0.002, u1 + 0.006, y1 + d + 0.008, v0 - 0.012, v0 - 0.002)
                elif side == "n":
                    k.box(m, u0, y0 - d, u1, y0 + 0.002, v0, v1)
                    if sm: k.box(sm, u0 - 0.006, y0 - d - 0.008, u1 + 0.006, y0 + 0.002, v0 - 0.012, v0 - 0.002)
                elif side == "e":
                    k.box(m, x1 - 0.002, u0, x1 + d, u1, v0, v1)
                    if sm: k.box(sm, x1 - 0.002, u0 - 0.006, x1 + d + 0.008, u1 + 0.006, v0 - 0.012, v0 - 0.002)
                else:
                    k.box(m, x0 - d, u0, x0 + 0.002, u1, v0, v1)
                    if sm: k.box(sm, x0 - d - 0.008, u0 - 0.006, x0 + 0.002, u1 + 0.006, v0 - 0.012, v0 - 0.002)


def bands(k, m, x0, y0, x1, y1, z0, z1, floor=FLOOR):
    floors = max(1, int(round((z1 - z0) / floor)))
    for i in range(1, floors):
        z = z0 + (z1 - z0) * i / floors
        k.box(m, x0 - 0.005, y0 - 0.005, x1 + 0.005, y1 + 0.005, z - 0.005, z + 0.005)


def shopfront(k, x0, y0, x1, y1, z0, rnd, floor=FLOOR, sides="nsew"):
    """Rez-de-chaussée commercial : grandes vitrines éclairées et marquise."""
    facade(k, x0, y0, x1, y1, z0 + 0.01, z0 + floor, rnd, floor=floor, step=0.24, wf=0.86, hf=0.72, lit_ratio=0.85, sides=sides)
    k.box(mat("marquise", rgb(54, 56, 60), rough=0.5, metal=0.4), x0 - 0.025, y0 - 0.025, x1 + 0.025, y1 + 0.025,
          z0 + floor - 0.012, z0 + floor + 0.008)


def block(k, wall, x0, y0, x1, y1, h, rnd, z0=0.03, shop=False, band=None, roof_units=2, step=0.15, wf=0.55, hf=0.55,
          lit_ratio=0.55, sill=False, top=True, floor=FLOOR):
    """Immeuble : volume, fenêtres sur les quatre faces, bandeaux d'étage, commerces en bas, toit technique."""
    k.box(wall, x0, y0, x1, y1, z0, h)
    zs = z0
    if shop:
        shopfront(k, x0, y0, x1, y1, z0, rnd, floor)
        zs = z0 + floor
    facade(k, x0, y0, x1, y1, zs, h - 0.01, rnd, floor=floor, step=step, wf=wf, hf=hf, lit_ratio=lit_ratio, sill=sill)
    if band is not None:
        bands(k, band, x0, y0, x1, y1, zs, h, floor)
    if top:
        roof(k, x0, y0, x1, y1, h, rnd, roof_units)


def house(k, x0, y0, x1, y1, floors, wall, roofm, rnd, along_x=True, chimney=True):
    h = 0.03 + floors * FLOOR
    k.box(wall, x0, y0, x1, y1, 0.03, h)
    facade(k, x0, y0, x1, y1, 0.03, h - 0.01, rnd, step=0.11, wf=0.5, hf=0.55, lit_ratio=0.5, sill=True)
    rh = 0.45 * ((y1 - y0) if along_x else (x1 - x0))
    k.gable_roof(roofm, x0 - 0.015, y0 - 0.015, x1 + 0.015, y1 + 0.015, h, rh, along_x=along_x)
    if chimney:
        cx = x0 + (x1 - x0) * 0.72
        cy = y0 + (y1 - y0) * 0.3
        k.box(mat("cheminee_brique", rgb(150, 80, 60), rough=0.9), cx - 0.02, cy - 0.02, cx + 0.02, cy + 0.02, h, h + rh + 0.04)
    k.box(mat("porte", rgb(90, 60, 40), rough=0.6), (x0 + x1) / 2 - 0.025, y1 - 0.002, (x0 + x1) / 2 + 0.025, y1 + 0.006, 0.03, 0.15)


def car(k, x, y, along_x=True, color=(200, 200, 205)):
    body = mat(f"voiture_{color}", rgb(*color), rough=0.25, metal=0.5, coat=0.6, grime=0.04)
    tyre = mat("pneu", rgb(25, 25, 25), rough=0.9, grime=0)
    L, W = (0.13, 0.06) if along_x else (0.06, 0.13)
    k.box(tyre, x - L / 2 + 0.01, y - W / 2 + 0.004, x + L / 2 - 0.01, y + W / 2 - 0.004, 0.03, 0.045)
    k.box(body, x - L / 2, y - W / 2, x + L / 2, y + W / 2, 0.042, 0.072)
    cl, cw = (L * 0.5, W - 0.01) if along_x else (L - 0.01, W * 0.5)
    k.box(glass(), x - cl / 2, y - cw / 2, x + cl / 2, y + cw / 2, 0.072, 0.098)


def street_tree(k, x, y, rnd, s=1.0):
    tree_leafy(k, x, y, s, rnd, rnd.choice([(70, 120, 48), (88, 132, 54), (104, 140, 60)]))


def b_centre_colonie(k, rnd):
    """Siège du gouvernement de la colonie : grande tour de verre sur un socle de prestige, couronne et flèche."""
    pad(k, 0.02)
    stone = mat("pierre_centre", rgb(214, 208, 196), rough=0.6)
    steel = mat("acier_centre", rgb(170, 178, 190), rough=0.3, metal=0.75)
    dark = mat("acier_sombre", rgb(52, 56, 66), rough=0.35, metal=0.6)
    gold = mat("accent_or", rgb(200, 160, 70), rough=0.3, metal=0.8)
    band = mat("bandeau", rgb(150, 156, 166))
    # Socle de trois étages sur toute la parcelle, avec parvis à colonnes.
    base_h = 0.03 + 3 * FLOOR
    block(k, stone, 0.06, 0.06, 1.94, 1.94, base_h, rnd, shop=True, band=band, roof_units=0, step=0.16, wf=0.6)
    for i in range(7):
        x = 0.25 + i * 0.25
        k.cyl(stone, x, 1.97, 0.03, base_h - 0.02, 0.025, 0.025, 12)
    k.box(stone, 0.12, 1.94, 1.88, 2.0, base_h - 0.04, base_h)
    k.box(mat("dalle_toit", rgb(120, 122, 124), rough=0.8), 0.06, 0.06, 1.94, 1.94, base_h, base_h + 0.01)
    # Jardins sur le socle.
    for (x, y) in ((0.25, 0.25), (1.75, 0.25), (0.25, 1.75), (1.75, 1.75), (0.25, 1.0), (1.75, 1.0)):
        street_tree(k, x, y, rnd, 1.0)
        k.box(mat("bac", rgb(90, 92, 96)), x - 0.08, y - 0.08, x + 0.08, y + 0.08, base_h, base_h + 0.04)
    # Fût : tour carrée aux angles coupés, qui s'affine en trois étages de verre.
    sections = [(0.42, base_h, base_h + 7 * FLOOR), (0.36, base_h + 7 * FLOOR, base_h + 12 * FLOOR), (0.29, base_h + 12 * FLOOR, base_h + 16 * FLOOR)]
    for (r, z0, z1) in sections:
        c = r * 0.35
        pts = [(1 - r + c, 1 - r), (1 + r - c, 1 - r), (1 + r, 1 - r + c), (1 + r, 1 + r - c),
               (1 + r - c, 1 + r), (1 - r + c, 1 + r), (1 - r, 1 + r - c), (1 - r, 1 - r + c)]
        k.prism(dark, pts, z0, z1)
        facade(k, 1 - r, 1 - r, 1 + r, 1 + r, z0, z1 - 0.01, rnd, step=0.085, wf=0.86, hf=0.8, lit_ratio=0.6)
        # Arêtes d'acier aux angles coupés.
        for (x, y) in pts[::2]:
            rod(k, steel, (x, y, z0), (x, y, z1), 0.012, seg=6)
        k.prism(steel, pts, z1 - 0.025, z1 + 0.015)
    top = sections[-1][2]
    # Couronne : anneau lumineux, plate-forme et flèche.
    k.cyl(steel, 1, 1, top, top + 0.06, 0.34, 0.34, 32)
    k.cyl(light((140, 200, 255), (170, 190, 210), 8), 1, 1, top + 0.06, top + 0.14, 0.3, 0.3, 32)
    k.cyl(dark, 1, 1, top + 0.14, top + 0.34, 0.26, 0.18, 32)
    k.torus(gold, 1, 1, top + 0.15, 0.3, 0.018)
    rod(k, steel, (1, 1, top + 0.34), (1, 1, top + 0.9), 0.045, 0.008, seg=16)
    k.sphere(light((255, 60, 50), (200, 40, 40), 15), 1, 1, top + 0.91, 0.03, 1, 10)
    # Drapeaux et projecteurs devant l'entrée.
    for x in (0.7, 1.3):
        rod(k, steel, (x, 1.98, 0.03), (x, 1.98, 0.75), 0.008, seg=8)
        k.box(mat("drapeau", rgb(40, 80, 160), rough=0.8), x + 0.008, 1.975, x + 0.16, 1.985, 0.6, 0.72)
    k.text(light((255, 235, 200), (230, 200, 120), 6), "COLONIE", 1.0, 2.005, base_h - 0.09, 0.07)


def b_maisons(k, rnd):
    """Lotissement dense : trois rangées de maisons mitoyennes à deux ou trois étages."""
    pad(k, 0.02, 0.02, lamps=False)
    walls = [rgb(236, 226, 206), rgb(214, 222, 230), rgb(232, 214, 196), rgb(220, 206, 186), rgb(244, 238, 226)]
    roofs = [rgb(150, 64, 50), rgb(70, 80, 100), rgb(110, 84, 70), rgb(96, 100, 104)]
    rows = [(0.05, 0.31), (0.37, 0.63), (0.69, 0.95)]
    cols = [(0.05, 0.35), (0.35, 0.65), (0.65, 0.95)]
    for r, (y0, y1) in enumerate(rows):
        for c, (x0, x1) in enumerate(cols):
            w = mat(f"mur{(r * 3 + c) % 5}", walls[(r * 3 + c) % 5], rough=0.85)
            rf = mat(f"toit{(r + c) % 4}", roofs[(r + c) % 4], rough=0.7)
            floors = 2 + (1 if rnd.random() < 0.35 else 0)
            house(k, x0 + 0.004, y0, x1 - 0.004, y1, floors, w, rf, rnd, along_x=True, chimney=rnd.random() < 0.6)
    hedge = mat("haie", rgb(64, 110, 50), rough=0.9)
    for y in (0.335, 0.655):
        k.box(hedge, 0.05, y - 0.012, 0.95, y + 0.012, 0.02, 0.07)


def b_restaurant(k, rnd):
    """Immeuble de trois étages avec restaurant au rez-de-chaussée et terrasse."""
    pad(k, 0.02)
    wall = mat("mur_resto", rgb(232, 214, 184), rough=0.85)
    block(k, wall, 0.05, 0.05, 0.95, 0.64, 0.03 + 4 * FLOOR, rnd, shop=True, band=mat("bandeau", rgb(190, 176, 150)), sill=True, roof_units=2)
    # Auvent rayé côté terrasse.
    for i in range(9):
        m = mat("auvent_r", rgb(200, 50, 45), rough=0.7) if i % 2 == 0 else mat("auvent_b", rgb(245, 240, 230), rough=0.7)
        x0 = 0.05 + i * 0.1
        k.poly(m, [(x0, 0.64, 0.2), (x0 + 0.1, 0.64, 0.2), (x0 + 0.1, 0.76, 0.15), (x0, 0.76, 0.15)])
    k.box(light((255, 190, 80), (220, 160, 60)), 0.3, 0.64, 0.7, 0.655, 0.25, 0.33)
    k.text(light((255, 240, 220), (60, 40, 30), 6), "RESTO", 0.5, 0.66, 0.29, 0.07)
    for (x, y) in ((0.18, 0.84), (0.4, 0.86), (0.62, 0.84), (0.84, 0.86)):
        k.cyl(mat("table", rgb(220, 220, 215)), x, y, 0.03, 0.085, 0.04, 0.04, 12)
        rod(k, mat("mat", rgb(120, 120, 120)), (x, y, 0.085), (x, y, 0.2), 0.005)
        k.cyl(mat("parasol", rgb(230, 190, 60), rough=0.7), x, y, 0.18, 0.22, 0.09, 0.0, 12)
        k.sphere(lamp(), x, y, 0.175, 0.012, 1, 8)


def b_hopital(k, rnd):
    pad(k, 0.02)
    white = mat("blanc", rgb(238, 240, 244), rough=0.6)
    blue = mat("bleu_hop", rgb(120, 170, 210), rough=0.5)
    band = mat("bandeau_hop", rgb(150, 180, 205))
    block(k, white, 0.06, 0.06, 1.94, 0.78, 0.03 + 8 * FLOOR, rnd, band=band, roof_units=4, step=0.14, wf=0.62)
    block(k, white, 0.08, 0.78, 0.86, 1.94, 0.03 + 5 * FLOOR, rnd, band=band, roof_units=2, step=0.14, wf=0.62)
    block(k, white, 1.14, 0.78, 1.92, 1.94, 0.03 + 5 * FLOOR, rnd, band=band, roof_units=2, step=0.14, wf=0.62)
    # Hall d'entrée vitré entre les ailes.
    k.box(blue, 0.86, 1.0, 1.14, 1.9, 0.03, 0.03 + 2 * FLOOR)
    facade(k, 0.86, 1.0, 1.14, 1.9, 0.04, 0.03 + 2 * FLOOR, rnd, step=0.1, wf=0.85, hf=0.8, lit_ratio=0.9, sides="s")
    k.box(mat("auvent_hop", rgb(200, 205, 210), metal=0.3), 0.82, 1.9, 1.18, 1.98, 0.03 + FLOOR - 0.01, 0.03 + FLOOR + 0.01)
    red = light((255, 60, 60), (210, 40, 40), 10)
    zc = 0.03 + 6.5 * FLOOR
    k.box(red, 1.0 - 0.15, 0.775, 1.0 + 0.15, 0.79, zc - 0.035, zc + 0.035)
    k.box(red, 0.965, 0.775, 1.035, 0.79, zc - 0.15, zc + 0.15)
    top = 0.03 + 8 * FLOOR
    k.cyl(mat("helipad", rgb(70, 75, 80)), 1.0, 0.42, top + 0.004, top + 0.024, 0.26, 0.26, 32)
    k.text(mat("helipad_h", rgb(240, 240, 240)), "H", 1.0, 0.42, top + 0.026, 0.26, face="top", extrude=0.003)
    for (x, y) in ((0.78, 0.2), (1.22, 0.2), (0.78, 0.64), (1.22, 0.64)):
        k.sphere(lamp((120, 255, 120)), x, y, top + 0.03, 0.015, 1, 6)
    for i, x in enumerate((0.3, 0.5, 1.5, 1.7)):
        car(k, x, 1.97 if i % 2 else 1.96, along_x=False, color=rnd.choice([(200, 200, 205), (60, 70, 90), (150, 30, 30), (40, 40, 45)]))


def b_police(k, rnd):
    pad(k, 0.02)
    wall = mat("mur_police", rgb(222, 228, 236), rough=0.7)
    blue = mat("bleu_police", rgb(40, 70, 150), rough=0.5)
    block(k, wall, 0.05, 0.05, 0.95, 0.7, 0.03 + 4 * FLOOR, rnd, band=blue, roof_units=2, step=0.14)
    k.box(blue, 0.04, 0.04, 0.96, 0.71, 0.03 + FLOOR - 0.03, 0.03 + FLOOR + 0.01)
    k.text(light((220, 235, 255), (245, 245, 250), 6), "POLICE", 0.5, 0.715, 0.03 + FLOOR - 0.01, 0.065)
    top = 0.03 + 4 * FLOOR
    rod(k, mat("antenne", rgb(160, 160, 160), metal=0.7), (0.2, 0.2, top), (0.2, 0.2, top + 0.35), 0.008)
    k.sphere(light((60, 120, 255), (60, 90, 200), 14), 0.2, 0.2, top + 0.36, 0.02, 1, 8)
    for i, x in enumerate((0.2, 0.42, 0.64, 0.86)):
        car(k, x, 0.86, along_x=False, color=(240, 240, 245) if i % 2 == 0 else (40, 60, 130))
    k.box(mat("marquage_parking", rgb(230, 230, 230), grime=0), 0.08, 0.76, 0.92, 0.77, 0.034, 0.036)


def b_pompiers(k, rnd):
    pad(k, 0.02)
    red = mat("rouge_pomp", rgb(186, 44, 38), rough=0.6)
    wall = mat("mur_pomp", rgb(226, 216, 200), rough=0.85)
    h = 0.03 + 3 * FLOOR
    k.box(wall, 0.05, 0.05, 0.95, 0.74, 0.03, h)
    facade(k, 0.05, 0.05, 0.95, 0.74, 0.03 + 1.5 * FLOOR, h - 0.01, rnd, floor=1.5 * FLOOR, step=0.14, sides="nsew")
    k.box(red, 0.04, 0.04, 0.96, 0.75, h - 0.04, h + 0.02)
    roof(k, 0.05, 0.05, 0.95, 0.74, h + 0.02, rnd, 2)
    for i in range(3):
        x0 = 0.1 + i * 0.28
        k.box(mat("porte_garage", rgb(168, 40, 34), rough=0.45, metal=0.3), x0, 0.74, x0 + 0.24, 0.75, 0.03, 0.03 + 1.3 * FLOOR)
        k.box(lamp(), x0 + 0.09, 0.75, x0 + 0.15, 0.76, 0.03 + 1.38 * FLOOR, 0.03 + 1.45 * FLOOR)
    k.text(light((255, 230, 200), (250, 245, 235), 6), "POMPIERS", 0.5, 0.755, h - 0.07, 0.06)
    # Tour d'exercice.
    block(k, wall, 0.06, 0.06, 0.3, 0.3, 0.03 + 7 * FLOOR, rnd, roof_units=0, step=0.12)
    k.box(red, 0.05, 0.05, 0.31, 0.31, 0.03 + 7 * FLOOR, 0.03 + 7 * FLOOR + 0.05)
    k.box(light((255, 140, 30), (230, 100, 30), 14), 0.15, 0.15, 0.21, 0.21, 0.03 + 7 * FLOOR + 0.05, 0.03 + 7 * FLOOR + 0.1)
    # Camion.
    truck = mat("camion", rgb(200, 40, 34), rough=0.35, metal=0.4, coat=0.5)
    k.box(mat("pneu", rgb(25, 25, 25), rough=0.9, grime=0), 0.42, 0.8, 0.58, 0.96, 0.03, 0.05)
    k.box(truck, 0.41, 0.79, 0.59, 0.97, 0.05, 0.13)
    k.box(glass(), 0.42, 0.95, 0.58, 0.975, 0.09, 0.125)
    k.box(mat("echelle", rgb(200, 200, 205), metal=0.7), 0.47, 0.8, 0.53, 0.94, 0.13, 0.15)


def b_parc(k, rnd):
    grass = mat("pelouse", rgb(84, 150, 64), rough=0.9, noise=0.3, noise_scale=20)
    k.box(grass, 0.02, 0.02, 0.98, 0.98, 0, 0.02)
    path = mat("allee", rgb(212, 198, 168), rough=0.9)
    k.box(path, 0.46, 0.02, 0.54, 0.98, 0.02, 0.024)
    k.box(path, 0.02, 0.46, 0.98, 0.54, 0.02, 0.024)
    k.cyl(mat("bassin_bord", rgb(200, 200, 195)), 0.5, 0.5, 0.02, 0.05, 0.16, 0.16, 32)
    k.cyl(mat("bassin_eau", rgb(60, 130, 190), rough=0.05), 0.5, 0.5, 0.05, 0.052, 0.14, 0.14, 32)
    k.cyl(mat("bassin_bord", rgb(200, 200, 195)), 0.5, 0.5, 0.05, 0.16, 0.03, 0.02, 12)
    spots = [(0.14, 0.14), (0.32, 0.12), (0.12, 0.32), (0.3, 0.3), (0.7, 0.14), (0.86, 0.3), (0.86, 0.12), (0.68, 0.32),
             (0.14, 0.7), (0.3, 0.86), (0.12, 0.88), (0.32, 0.68), (0.7, 0.7), (0.88, 0.86), (0.86, 0.68), (0.68, 0.88)]
    for (x, y) in spots:
        street_tree(k, x + rnd.uniform(-0.02, 0.02), y + rnd.uniform(-0.02, 0.02), rnd, rnd.uniform(1.3, 1.8))
    bench = mat("banc", rgb(120, 86, 56), rough=0.8)
    for (x, y, ax) in ((0.4, 0.6, True), (0.6, 0.4, True), (0.6, 0.6, False), (0.4, 0.4, False)):
        k.box(bench, x - (0.04 if ax else 0.012), y - (0.012 if ax else 0.04), x + (0.04 if ax else 0.012), y + (0.012 if ax else 0.04), 0.03, 0.05)
    for (x, y) in ((0.42, 0.2), (0.58, 0.8), (0.2, 0.58), (0.8, 0.42)):
        rod(k, mat("poteau", rgb(60, 60, 60)), (x, y, 0.02), (x, y, 0.2), 0.006)
        k.sphere(lamp(), x, y, 0.21, 0.016, 1, 8)


def b_solaire(k, rnd):
    pad(k, 0.02, 0.02, lamps=False)
    cell = mat("cellule", rgb(28, 46, 104), rough=0.12, metal=0.5, coat=0.8)
    frame_m = mat("cadre", rgb(190, 195, 200), metal=0.6, rough=0.4)
    for r in range(4):
        y0 = 0.05 + r * 0.225
        for c in range(3):
            x0 = 0.05 + c * 0.305
            k.poly(cell, [(x0, y0 + 0.17, 0.1), (x0 + 0.28, y0 + 0.17, 0.1), (x0 + 0.28, y0, 0.24), (x0, y0, 0.24)])
            for xx in (x0 + 0.04, x0 + 0.24):
                rod(k, frame_m, (xx, y0 + 0.085, 0.02), (xx, y0 + 0.085, 0.17), 0.008)


def b_nucleaire(k, rnd):
    pad(k, 0.02)
    concrete = mat("beton", rgb(198, 196, 190), rough=0.85, noise=0.1, noise_scale=20)
    inner = mat("beton_interieur", rgb(120, 118, 114), rough=0.95)
    for (x, y) in ((0.5, 0.5), (1.45, 0.5)):
        # Coque épaisse : paroi extérieure, rebord, paroi intérieure (on ne voit plus à travers).
        outer = [(0.44, 0.03), (0.37, 0.6), (0.3, 1.15), (0.31, 1.45), (0.35, 1.75)]
        k.lathe(concrete, x, y, outer + [(0.32, 1.76)], seg=48)
        k.lathe(inner, x, y, [(0.32, 1.76), (0.28, 1.45), (0.27, 1.15), (0.34, 0.6), (0.41, 0.1)], seg=48)
        k.cyl(mat("eau_tour", rgb(60, 70, 72), rough=0.3), x, y, 0.1, 0.12, 0.41, 0.41, 48)
        k.torus(mat("bande", rgb(200, 60, 50)), x, y, 1.6, 0.336, 0.016)
        # Pieds en treillis à la base.
        for i in range(16):
            a = 2 * math.pi * i / 16
            rod(k, concrete, (x + math.cos(a) * 0.45, y + math.sin(a) * 0.45, 0.03),
                (x + math.cos(a + 0.2) * 0.43, y + math.sin(a + 0.2) * 0.43, 0.12), 0.012, seg=6)
        smoke(k, "vapeur", x, y, 1.78, 0.26, (245, 245, 248))
    k.cyl(concrete, 0.6, 1.4, 0.03, 0.7, 0.4, 0.4, 48)
    k.sphere(mat("dome_reacteur", rgb(220, 218, 212), rough=0.5), 0.6, 1.4, 0.7, 0.4, 0.85, 48, half=True)
    block(k, mat("bat_turbines", rgb(168, 174, 184)), 1.08, 1.0, 1.95, 1.95, 0.03 + 4 * FLOOR, rnd, roof_units=3, step=0.18,
          band=mat("bandeau", rgb(130, 136, 146)))
    k.box(light((255, 220, 40), (230, 190, 30)), 1.2, 1.95, 1.4, 1.96, 0.5, 0.6)
    k.cyl(light((80, 180, 255), (120, 160, 190), 4), 0.6, 1.4, 0.5, 0.54, 0.405, 0.405, 48)


def b_immeubles(k, rnd):
    """Quartier de six tours de hauteurs variées, commerces en pied d'immeuble."""
    pad(k, 0.02)
    cols = [rgb(206, 196, 178), rgb(168, 98, 76), rgb(214, 216, 220), rgb(190, 160, 128), rgb(150, 158, 168)]
    band = mat("bandeau", rgb(110, 114, 120), rough=0.6)
    towers = [(0.05, 0.05, 0.64, 0.9, 14), (0.7, 0.05, 1.3, 0.78, 10), (1.36, 0.05, 1.95, 0.9, 16),
              (0.05, 1.0, 0.64, 1.95, 8), (0.7, 0.88, 1.3, 1.95, 12), (1.36, 1.0, 1.95, 1.95, 6)]
    for i, (x0, y0, x1, y1, floors) in enumerate(towers):
        m = mat(f"tour{i % 5}", cols[i % 5], rough=0.6)
        h = 0.03 + floors * FLOOR
        block(k, m, x0, y0, x1, y1, h, rnd, shop=True, band=band, roof_units=2 + i % 2, step=0.14, wf=0.58, hf=0.6)
        rod(k, mat("antenne", rgb(150, 150, 150), metal=0.7), (x1 - 0.06, y0 + 0.06, h), (x1 - 0.06, y0 + 0.06, h + 0.2), 0.005)
        k.sphere(light((255, 60, 50), (160, 50, 50), 10), x1 - 0.06, y0 + 0.06, h + 0.205, 0.012, 1, 8)


def b_ferme(k, rnd):
    pad(k, 0.02)
    frame_m = mat("structure", rgb(220, 225, 230), metal=0.5, rough=0.3)
    gl = mat("serre", rgb(170, 210, 200), rough=0.05, alpha=0.45)
    plant = mat("cultures", rgb(80, 170, 70), rough=0.8, noise=0.4, noise_scale=30)
    glow = light((255, 120, 220), (90, 160, 70), 3)
    for i in range(3):
        y0 = 0.05 + i * 0.64
        r = 0.3
        yc = y0 + r
        k.box(glow if NIGHT else plant, 0.06, y0 + 0.04, 1.94, y0 + 2 * r - 0.04, 0.03, 0.08)
        segs = 12
        for s in range(segs):
            a0, a1 = math.pi * s / segs, math.pi * (s + 1) / segs
            k.poly(gl, [(0.05, yc - math.cos(a0) * r, 0.03 + math.sin(a0) * r * 1.4), (1.95, yc - math.cos(a0) * r, 0.03 + math.sin(a0) * r * 1.4),
                        (1.95, yc - math.cos(a1) * r, 0.03 + math.sin(a1) * r * 1.4), (0.05, yc - math.cos(a1) * r, 0.03 + math.sin(a1) * r * 1.4)])
        for x in (0.05, 0.43, 0.81, 1.19, 1.57, 1.95):
            for s in range(segs):
                a0, a1 = math.pi * s / segs, math.pi * (s + 1) / segs
                rod(k, frame_m, (x, yc - math.cos(a0) * r, 0.03 + math.sin(a0) * r * 1.4),
                    (x, yc - math.cos(a1) * r, 0.03 + math.sin(a1) * r * 1.4), 0.006, seg=6)


def b_stade(k, rnd):
    pad(k, 0.02)
    stands = mat("gradins", rgb(200, 200, 205), rough=0.7)
    seats = mat("sieges", rgb(60, 100, 170), rough=0.7)
    field = mat("terrain", rgb(80, 160, 70), rough=0.9)
    k.lathe(stands, 1, 1, [(0.96, 0.03), (0.96, 0.72), (0.9, 0.75), (0.58, 0.16), (0.58, 0.03)], seg=64)
    k.lathe(seats, 1, 1, [(0.89, 0.735), (0.6, 0.175), (0.595, 0.17)], seg=64)
    # Toit en anneau.
    k.lathe(mat("toit_stade", rgb(230, 232, 236), metal=0.3, rough=0.35), 1, 1, [(0.98, 0.8), (0.72, 0.86), (0.7, 0.84), (0.96, 0.77)], seg=64)
    k.cyl(field, 1, 1, 0.03, 0.05, 0.58, 0.58, 64)
    k.box(mat("lignes", rgb(240, 240, 240)), 0.99, 0.55, 1.01, 1.45, 0.05, 0.053)
    k.torus(mat("lignes", rgb(240, 240, 240)), 1, 1, 0.051, 0.12, 0.006, 32, 6)
    for (x, y) in ((0.25, 0.25), (1.75, 0.25), (0.25, 1.75), (1.75, 1.75)):
        rod(k, mat("mat_proj", rgb(150, 150, 155), metal=0.6), (x, y, 0.03), (x, y, 1.3), 0.025)
        k.box(lamp((240, 250, 255), 25), x - 0.08, y - 0.08, x + 0.08, y + 0.08, 1.3, 1.36)
    if NIGHT:
        k.cyl(mat("terrain_eclaire", rgb(90, 180, 80), emit=0.6), 1, 1, 0.05, 0.051, 0.56, 0.56, 48)


def b_fusion(k, rnd):
    pad(k, 0.02)
    metal = mat("metal_fusion", rgb(170, 178, 192), rough=0.35, metal=0.7)
    dark = mat("metal_sombre", rgb(70, 76, 90), rough=0.4, metal=0.6)
    k.cyl(dark, 1, 1, 0.03, 0.3, 0.92, 0.9, 8)
    k.torus(metal, 1, 1, 0.68, 0.6, 0.26, 64, 24)
    for i in range(16):
        a = 2 * math.pi * i / 16
        x, y = 1 + math.cos(a) * 0.6, 1 + math.sin(a) * 0.6
        k.box(dark, x - 0.07, y - 0.07, x + 0.07, y + 0.07, 0.3, 1.0)
    core = light((120, 210, 255), (110, 170, 220), 14)
    k.sphere(core, 1, 1, 0.68, 0.24, 1, 32)
    k.cyl(metal, 1, 1, 1.0, 1.1, 0.3, 0.14, 32)
    rod(k, metal, (1, 1, 1.1), (1, 1, 1.5), 0.03)
    for (x, y) in ((0.18, 0.18), (1.82, 0.18), (0.18, 1.82), (1.82, 1.82)):
        k.cyl(metal, x, y, 0.03, 0.7, 0.13, 0.13, 24)
        k.sphere(core, x, y, 0.73, 0.05, 1, 12)


def b_labo(k, rnd, color, kind):
    pad(k, 0.02)
    acc = mat(f"acc_{kind}", rgb(*color), rough=0.4, metal=0.3)
    if kind == "militaire":
        wall = mat("mur_bunker", rgb(120, 125, 105), rough=0.85, noise=0.3, noise_scale=8, color2=rgb(90, 96, 78))
        h = 0.03 + 3 * FLOOR
        k.box(wall, 0.05, 0.05, 0.95, 0.9, 0.03, h)
        facade(k, 0.05, 0.05, 0.95, 0.9, 0.03 + FLOOR, h - 0.01, rnd, step=0.2, wf=0.6, hf=0.3, lit_ratio=0.5)
        k.box(acc, 0.04, 0.04, 0.96, 0.91, h, h + 0.05)
        k.box(mat("porte_bunker", rgb(60, 62, 58), metal=0.6), 0.32, 0.9, 0.68, 0.91, 0.03, 0.03 + 1.2 * FLOOR)
        rod(k, mat("antenne", rgb(160, 160, 160), metal=0.7), (0.2, 0.2, h), (0.2, 0.2, h + 0.9), 0.014)
        k.sphere(light((255, 60, 50), (170, 50, 50), 12), 0.2, 0.2, h + 0.9, 0.025, 1, 8)
        k.cyl(acc, 0.62, 0.45, h + 0.05, h + 0.18, 0.18, 0.15, 24)
        rod(k, mat("canon", rgb(60, 66, 60), metal=0.6), (0.62, 0.45, h + 0.12), (0.62, 0.9, h + 0.16), 0.03)
        return
    wall = mat("mur_labo", rgb(226, 229, 233), rough=0.6)
    h = 0.03 + 5 * FLOOR
    block(k, wall, 0.05, 0.05, 0.95, 0.86, h, rnd, roof_units=2, step=0.12, wf=0.7, hf=0.55, band=acc)
    if kind == "civil":
        k.cyl(wall, 0.5, 0.45, h, h + 0.1, 0.3, 0.3, 32)
        k.sphere(mat("dome_obs", rgb(190, 200, 210), metal=0.6, rough=0.3), 0.5, 0.45, h + 0.1, 0.29, 1, 32, half=True)
        k.box(window_lit(), 0.45, 0.72, 0.55, 0.75, h + 0.12, h + 0.32)
    else:
        k.lathe(mat("parabole", rgb(230, 232, 236), metal=0.3, rough=0.3), 0.32, 0.4,
                [(0.0, h + 0.3), (0.12, h + 0.31), (0.22, h + 0.36), (0.27, h + 0.43)], seg=32)
        rod(k, acc, (0.32, 0.4, h), (0.32, 0.4, h + 0.3), 0.03)
        rod(k, acc, (0.32, 0.4, h + 0.31), (0.32, 0.4, h + 0.52), 0.007)
        k.cyl(mat("fusee", rgb(240, 240, 245), metal=0.2), 0.72, 0.3, h, h + 0.55, 0.06, 0.06, 16)
        k.cyl(acc, 0.72, 0.3, h + 0.55, h + 0.7, 0.06, 0.0, 16)
    k.sphere(light((120, 255, 160) if kind == "civil" else (120, 180, 255), (200, 200, 200), 10), 0.85, 0.15, h + 0.05, 0.025, 1, 8)


def b_affaires(k, rnd):
    """Tour de bureaux : socle commercial, mur-rideau vitré, couronnement."""
    pad(k, 0.02)
    frame_m = mat("structure_tour", rgb(150, 158, 170), metal=0.7, rough=0.3)
    stone = mat("pierre_tour", rgb(196, 190, 178), rough=0.7)
    # Socle.
    k.box(stone, 0.04, 0.04, 0.96, 0.96, 0.03, 0.03 + 2 * FLOOR)
    shopfront(k, 0.04, 0.04, 0.96, 0.96, 0.03, rnd)
    roof(k, 0.04, 0.04, 0.96, 0.96, 0.03 + 2 * FLOOR, rnd, 2)
    # Fût vitré (fenêtres serrées : effet mur-rideau, allumées la nuit).
    z0, h = 0.03 + 2 * FLOOR, 0.03 + 17 * FLOOR
    k.box(frame_m, 0.16, 0.16, 0.84, 0.84, z0, h)
    facade(k, 0.16, 0.16, 0.84, 0.84, z0, h, rnd, step=0.085, wf=0.86, hf=0.78, lit_ratio=0.5)
    # Couronnement en retrait.
    k.box(frame_m, 0.26, 0.26, 0.74, 0.74, h, h + 0.3)
    facade(k, 0.26, 0.26, 0.74, 0.74, h, h + 0.28, rnd, floor=0.14, step=0.08, wf=0.86, hf=0.78, lit_ratio=0.7)
    roof(k, 0.26, 0.26, 0.74, 0.74, h + 0.3, rnd, 1)
    rod(k, frame_m, (0.5, 0.5, h + 0.3), (0.5, 0.5, h + 0.75), 0.012)
    k.sphere(light((255, 60, 50), (170, 50, 50), 12), 0.5, 0.5, h + 0.76, 0.025, 1, 8)


def b_chantier_spatial(k, rnd):
    """Chantier naval spatial : grande halle d'assemblage, portique roulant au-dessus d'une coque en construction."""
    pad(k, 0.02)
    clad = mat("bardage_chantier", rgb(150, 158, 168), rough=0.55, metal=0.4)
    roofm = mat("toit_chantier", rgb(96, 102, 112), rough=0.5, metal=0.5)
    steel = mat("acier_jaune", rgb(226, 170, 40), rough=0.45, metal=0.5)
    hullm = mat("coque_vaisseau", rgb(200, 205, 212), rough=0.35, metal=0.6)
    rib = mat("membrure", rgb(110, 116, 126), rough=0.4, metal=0.7)
    concrete = mat("beton", rgb(198, 196, 190), rough=0.85, noise=0.1, noise_scale=20)
    # Halle d'assemblage (côté gy faible), toit voûté, grande porte ouverte vers la cour.
    x0, x1, y0, y1, h = 0.06, 1.94, 0.06, 0.86, 0.03 + 6 * FLOOR
    k.box(clad, x0, y0, x1, y1, 0.03, h)
    facade(k, x0, y0, x1, y1, h - 0.42, h - 0.08, rnd, floor=0.3, step=0.13, wf=0.8, hf=0.6, lit_ratio=0.8, sides="nwe")
    segs = 12
    for sgm in range(segs):
        a0, a1 = math.pi * sgm / segs, math.pi * (sgm + 1) / segs
        r = (y1 - y0) / 2
        yc = (y0 + y1) / 2
        k.poly(roofm, [(x0, yc - math.cos(a0) * r, h + math.sin(a0) * 0.28), (x1, yc - math.cos(a0) * r, h + math.sin(a0) * 0.28),
                       (x1, yc - math.cos(a1) * r, h + math.sin(a1) * 0.28), (x0, yc - math.cos(a1) * r, h + math.sin(a1) * 0.28)][::-1])
        for xe in (x0, x1):
            k.poly(clad, [(xe, yc, h), (xe, yc - math.cos(a0) * r, h + math.sin(a0) * 0.28), (xe, yc - math.cos(a1) * r, h + math.sin(a1) * 0.28)])
    # Lanterneaux vitrés sur le toit.
    for i in range(5):
        xa = 0.25 + i * 0.36
        k.box(window_lit(), xa, 0.4, xa + 0.2, 0.52, h + 0.24, h + 0.3)
    # Grande porte d'atelier ouverte (intérieur éclairé) et bandes de sécurité.
    k.box(mat("interieur_halle", rgb(60, 62, 66), rough=0.8), 0.3, y1 - 0.02, 1.7, y1 + 0.002, 0.03, h - 0.15)
    k.box(window_lit(), 0.32, y1 - 0.004, 1.68, y1 + 0.004, h - 0.45, h - 0.17)
    for x in (0.28, 1.7):
        k.box(steel, x - 0.02, y1, x + 0.02, y1 + 0.02, 0.03, h - 0.13)
    k.box(steel, 0.28, y1, 1.72, y1 + 0.02, h - 0.17, h - 0.13)
    # Cour : rails, portique roulant, coque en construction posée sur des tins.
    k.box(concrete, 0.06, 0.9, 1.94, 1.94, 0.03, 0.04)
    for y in (0.96, 1.88):
        k.box(mat("rail", rgb(70, 72, 78), metal=0.8, rough=0.3), 0.08, y - 0.01, 1.92, y + 0.01, 0.04, 0.05)
    gx = 1.05
    for y in (0.96, 1.88):
        rod(k, steel, (gx - 0.08, y, 0.05), (gx, y, 1.15), 0.03, seg=8)
        rod(k, steel, (gx + 0.08, y, 0.05), (gx, y, 1.15), 0.03, seg=8)
        k.box(steel, gx - 0.12, y - 0.03, gx + 0.12, y + 0.03, 0.04, 0.1)
    k.box(steel, gx - 0.06, 0.9, gx + 0.06, 1.94, 1.12, 1.24)
    k.box(mat("chariot_pont", rgb(60, 64, 70), metal=0.6), gx - 0.09, 1.3, gx + 0.09, 1.45, 1.03, 1.12)
    rod(k, mat("cable", rgb(40, 40, 40)), (gx, 1.37, 1.03), (gx, 1.37, 0.68), 0.004)
    k.box(hullm, gx - 0.12, 1.3, gx + 0.12, 1.44, 0.6, 0.68)
    # Coque : moitié bordée, moitié en membrures.
    cy, zc, R = 1.42, 0.38, 0.27
    for i in range(14):
        x = 0.2 + i * 0.12
        t = i / 13
        rr = R * (0.55 + 0.45 * math.sin(math.pi * min(1, t * 1.25)))
        if i < 8:
            k.cyl(hullm, x + 0.06, cy, zc - 0.06, zc + 0.06, rr, rr, 20) if False else None
            pts = []
        for j in range(12):
            a0, a1 = 2 * math.pi * j / 12, 2 * math.pi * (j + 1) / 12
            p0 = (x, cy + math.cos(a0) * rr, zc + math.sin(a0) * rr * 0.75)
            p1 = (x, cy + math.cos(a1) * rr, zc + math.sin(a1) * rr * 0.75)
            if i < 7:
                q0 = (x + 0.12, cy + math.cos(a0) * rr, zc + math.sin(a0) * rr * 0.75)
                q1 = (x + 0.12, cy + math.cos(a1) * rr, zc + math.sin(a1) * rr * 0.75)
                k.poly(hullm, [p0, q0, q1, p1])
            rod(k, rib, p0, p1, 0.008, seg=5)
    for x in (0.35, 0.75, 1.15, 1.55):
        k.box(mat("tin", rgb(90, 80, 70), rough=0.9), x - 0.05, cy - 0.12, x + 0.05, cy + 0.12, 0.04, zc - 0.17)
    # Bureaux du chantier et cuves.
    block(k, mat("bureaux_chantier", rgb(200, 204, 210)), 1.6, 1.62, 1.94, 1.94, 0.03 + 3 * FLOOR, rnd, roof_units=1, step=0.11)
    for (x, y) in ((0.15, 1.75), (0.15, 1.55)):
        k.cyl(mat("cuve", rgb(220, 222, 226), metal=0.5, rough=0.3), x, y, 0.04, 0.35, 0.08, 0.08, 20)
        k.sphere(mat("cuve", rgb(220, 222, 226), metal=0.5, rough=0.3), x, y, 0.35, 0.08, 0.6, 20, half=True)
    for (x, y) in ((0.1, 0.94), (1.9, 0.94)):
        k.sphere(light((255, 180, 60), (200, 140, 50), 12), x, y, 0.1, 0.03, 1, 8)


def b_usine(k, rnd):
    pad(k, 0.02)
    wall = mat("mur_usine", rgb(168, 158, 144), rough=0.85)
    roofm = mat("toit_usine", rgb(108, 114, 124), rough=0.6, metal=0.3)
    h = 0.03 + 4 * FLOOR
    k.box(wall, 0.05, 0.05, 1.95, 1.4, 0.03, h)
    facade(k, 0.05, 0.05, 1.95, 1.4, 0.03 + 2 * FLOOR, h - 0.02, rnd, floor=2 * FLOOR, step=0.18, wf=0.7, hf=0.4, lit_ratio=0.7)
    for i in range(6):
        x0 = 0.05 + i * (1.9 / 6)
        x1 = x0 + 1.9 / 6
        k.poly(roofm, [(x0, 0.05, h), (x0, 1.4, h), (x1, 1.4, h + 0.24), (x1, 0.05, h + 0.24)])
        k.poly(window_lit(), [(x1, 0.05, h), (x1, 1.4, h), (x1, 1.4, h + 0.24), (x1, 0.05, h + 0.24)])
        k.poly(wall, [(x0, 0.05, h), (x1, 0.05, h + 0.24), (x1, 0.05, h)])
        k.poly(wall, [(x0, 1.4, h), (x1, 1.4, h), (x1, 1.4, h + 0.24)])
    for (x, y) in ((0.35, 0.3), (0.7, 0.3)):
        k.cyl(mat("cheminee", rgb(140, 70, 60), rough=0.8), x, y, h, 2.1, 0.08, 0.065, 20)
        k.cyl(mat("bande", rgb(230, 230, 230)), x, y, 1.9, 1.96, 0.068, 0.067, 20)
        smoke(k, "fumee", x, y, 2.12, 0.1)
    for i in range(4):
        x0 = 0.2 + i * 0.43
        k.box(mat("porte_usine", rgb(90, 95, 100), metal=0.5), x0, 1.4, x0 + 0.3, 1.41, 0.03, 0.03 + 1.6 * FLOOR)
    tank = mat("char", rgb(96, 110, 80), rough=0.7)
    for x in (0.55, 1.35):
        k.box(mat("chenilles", rgb(40, 40, 40)), x - 0.22, 1.58, x + 0.22, 1.9, 0.03, 0.1)
        k.box(tank, x - 0.2, 1.6, x + 0.2, 1.88, 0.1, 0.19)
        k.cyl(tank, x, 1.74, 0.19, 0.28, 0.11, 0.09, 16)
        rod(k, tank, (x, 1.74, 0.24), (x + 0.38, 1.74, 0.26), 0.018)
    for x in (1.0, 1.9):
        rod(k, mat("poteau", rgb(60, 60, 60)), (x, 1.5, 0.03), (x, 1.5, 0.3), 0.008)
        k.sphere(lamp(), x, 1.5, 0.31, 0.02, 1, 8)


def b_bouclier(k, rnd):
    pad(k, 0.02)
    metal = mat("metal_bouclier", rgb(150, 160, 180), metal=0.7, rough=0.3)
    k.cyl(metal, 0.5, 0.5, 0.03, 0.35, 0.44, 0.36, 8)
    for i in range(4):
        a = math.pi / 4 + i * math.pi / 2
        x, y = 0.5 + math.cos(a) * 0.34, 0.5 + math.sin(a) * 0.34
        rod(k, metal, (x, y, 0.3), (0.5 + math.cos(a) * 0.12, 0.5 + math.sin(a) * 0.12, 1.15), 0.03)
    rod(k, metal, (0.5, 0.5, 0.35), (0.5, 0.5, 1.0), 0.06)
    k.sphere(light((90, 200, 255), (110, 180, 230), 10), 0.5, 0.5, 1.12, 0.16, 1, 24)
    k.sphere(mat("champ", rgb(120, 210, 255), alpha=0.18, emit=0.5 if NIGHT else 0.0), 0.5, 0.5, 0.03, 0.48, 2.6, 32, half=True)


def b_defense(k, rnd):
    """Station de défense : bunker octogonal en béton armé, couronne d'acier où pivote la tourelle double.
    La tourelle est un modèle à part dans le jeu (Tools/art/blender_tanks.py, pivot à z = 0.3) : elle n'est
    dessinée ici que pour l'image de la liste de construction."""
    pad(k, 0.02, lamps=True)
    beton = mat("beton_arme", rgb(128, 128, 122), rough=0.9, grime=0.25)
    acier = mat("acier_couronne", rgb(70, 74, 80), rough=0.4, metal=0.85)
    sombre = mat("acier_sombre", rgb(42, 44, 48), rough=0.5, metal=0.7)
    rayure = mat("rayure_danger", rgb(214, 170, 40), rough=0.6)
    k.cyl(beton, 0.5, 0.5, 0.03, 0.2, 0.41, 0.33, 8)
    k.cyl(rayure, 0.5, 0.5, 0.055, 0.075, 0.401, 0.385, 8)
    k.cyl(beton, 0.5, 0.5, 0.2, 0.24, 0.33, 0.31, 8)
    k.cyl(acier, 0.5, 0.5, 0.24, 0.275, 0.3, 0.29, 40)
    k.cyl(sombre, 0.5, 0.5, 0.275, 0.3, 0.24, 0.24, 40)
    # Meurtrières et grilles de ventilation sur les pans du bunker.
    for i in range(8):
        a = math.pi / 8 + i * math.pi / 4
        x, y = 0.5 + math.cos(a) * 0.36, 0.5 + math.sin(a) * 0.36
        if i % 2 == 0:
            k.box(sombre, x - 0.035, y - 0.035, x + 0.035, y + 0.035, 0.12, 0.15)
        else:
            k.sphere(light((255, 70, 50), (190, 60, 50), 10), 0.5 + math.cos(a) * 0.3, 0.5 + math.sin(a) * 0.3, 0.245, 0.012, 1, 8)
    # Caisses de munitions et sacs de sable.
    caisse = mat("caisse_munitions", rgb(82, 92, 64), rough=0.8)
    for (x, y) in ((0.1, 0.12), (0.17, 0.1), (0.12, 0.19)):
        k.box(caisse, x - 0.03, y - 0.02, x + 0.03, y + 0.02, 0.03, 0.065)
    sable = mat("sacs_sable", rgb(150, 132, 98), rough=1.0, grime=0.3)
    for i in range(5):
        k.sphere(sable, 0.82 + i * 0.03, 0.86 - i * 0.04, 0.045, 0.03, 0.55, 10)
    rod(k, sombre, (0.86, 0.14, 0.03), (0.86, 0.14, 0.5), 0.006, seg=8)
    k.sphere(light((255, 60, 50), (190, 50, 40), 12), 0.86, 0.14, 0.505, 0.012, 1, 8)
    if not EXPORT:
        peinture = mat("tourelle_peinture", rgb(78, 86, 72), rough=0.55, metal=0.3)
        k.cyl(acier, 0.5, 0.5, 0.3, 0.32, 0.2, 0.2, 40)
        k.box(peinture, 0.32, 0.36, 0.68, 0.7, 0.32, 0.42)
        k.box(peinture, 0.36, 0.3, 0.64, 0.4, 0.33, 0.41)
        for x in (0.44, 0.56):
            rod(k, sombre, (x, 0.32, 0.38), (x, -0.05, 0.38), 0.017, seg=12)
            rod(k, sombre, (x, -0.02, 0.38), (x, -0.07, 0.38), 0.024, seg=12)
        rod(k, sombre, (0.5, 0.62, 0.42), (0.5, 0.62, 0.5), 0.01, seg=8)
        k.cyl(acier, 0.5, 0.64, 0.5, 0.505, 0.06, 0.05, 20)


def b_construction(k, rnd):
    n = k.n
    k.box(mat("terre", rgb(150, 120, 85), rough=1, noise=0.3, noise_scale=10), 0.03, 0.03, n - 0.03, n - 0.03, 0, 0.03)
    k.box(CONCRETE, 0.1, 0.1, n - 0.1, n - 0.1, 0.03, 0.08)
    scaf = mat("echafaudage", rgb(230, 170, 40), metal=0.4, rough=0.5)
    h = 0.03 + 4 * FLOOR if n == 1 else 0.03 + 6 * FLOOR
    # Structure de béton en cours (poteaux et planchers) dans un échafaudage.
    raw = mat("mur_brut", rgb(185, 180, 170), rough=0.9)
    floors = int(round((h - 0.08) / FLOOR))
    for f in range(1, floors):
        z = 0.08 + f * FLOOR
        k.box(raw, 0.18, 0.18, n * 0.62, n - 0.18, z - 0.015, z)
    for x in (0.2, n * 0.4, n * 0.6):
        for y in (0.2, n / 2, n - 0.2):
            k.box(raw, x - 0.015, y - 0.015, x + 0.015, y + 0.015, 0.08, h - FLOOR)
    for x in (0.14, n - 0.14):
        for y in (0.14, n - 0.14):
            rod(k, scaf, (x, y, 0.08), (x, y, h), 0.01)
    z = 0.08 + FLOOR
    while z <= h + 1e-6:
        rod(k, scaf, (0.14, 0.14, z), (n - 0.14, 0.14, z), 0.008)
        rod(k, scaf, (0.14, 0.14, z), (0.14, n - 0.14, z), 0.008)
        rod(k, scaf, (n - 0.14, 0.14, z), (n - 0.14, n - 0.14, z), 0.008)
        rod(k, scaf, (0.14, n - 0.14, z), (n - 0.14, n - 0.14, z), 0.008)
        z += FLOOR
    # Grue.
    gx, gy = n - 0.22, 0.22
    top = h + 0.6 * n
    rod(k, scaf, (gx, gy, 0), (gx, gy, top), 0.025)
    rod(k, scaf, (gx + 0.15, gy, top), (0.15, gy, top), 0.018)
    rod(k, mat("cable", rgb(40, 40, 40)), (0.4, gy, top), (0.4, gy, h * 0.75), 0.004)
    k.box(mat("charge", rgb(120, 120, 125)), 0.35, gy - 0.05, 0.45, gy + 0.05, h * 0.67, h * 0.75)
    k.sphere(light((255, 60, 50), (190, 50, 40), 12), gx, gy, top + 0.03, 0.025, 1, 8)
    for i in range(3):
        x = 0.25 + i * 0.15
        k.box(mat("palette", rgb(150, 110, 70)), x, n - 0.12, x + 0.12, n - 0.04, 0.03, 0.09)


BUILDINGS = {
    "centre_colonie": (2, b_centre_colonie),
    "maisons": (1, b_maisons),
    "restaurant": (1, b_restaurant),
    "hopital": (2, b_hopital),
    "police": (1, b_police),
    "pompiers": (1, b_pompiers),
    "parc": (1, b_parc),
    "solaire": (1, b_solaire),
    "nucleaire": (2, b_nucleaire),
    "immeubles": (2, b_immeubles),
    "ferme": (2, b_ferme),
    "stade": (2, b_stade),
    "fusion": (2, b_fusion),
    "labo_civil": (1, lambda k, r: b_labo(k, r, (60, 170, 110), "civil")),
    "labo_vaisseaux": (1, lambda k, r: b_labo(k, r, (60, 110, 200), "vaisseaux")),
    "labo_militaire": (1, lambda k, r: b_labo(k, r, (110, 120, 90), "militaire")),
    "affaires": (1, b_affaires),
    "chantier_spatial": (2, b_chantier_spatial),
    "usine": (2, b_usine),
    "bouclier": (1, b_bouclier),
    "defense": (1, b_defense),
    "construction1": (1, b_construction),
    "construction2": (2, b_construction),
}


def render_buildings():
    global NIGHT
    for name, (n, fn) in BUILDINGS.items():
        for night in (False, True):
            full = f"bat_{name}" + ("_nuit" if night else "")
            if not wanted(full):
                continue
            NIGHT = night
            K.reset_scene(SAMPLES)
            K.set_night(night)
            common()
            k = K.Kit(n)
            fn(k, random.Random(name))
            k.build()
            K.shadow_catcher(k)
            K.fit_and_render(n, out(full))
    NIGHT = False


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for b in BIOMES:
        render_tiles(b)
        render_decor(b)
    render_roads()
    render_buildings()
    print("TERMINÉ")
