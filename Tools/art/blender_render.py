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


def pad(k, inset=0.04, h=0.03, lamps=True):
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

def b_centre_colonie(k, rnd):
    pad(k)
    hull = mat("coque", rgb(214, 210, 200), rough=0.5)
    hull2 = mat("coque2", rgb(160, 168, 180), rough=0.45, metal=0.3)
    accent = mat("accent_or", rgb(200, 160, 70), rough=0.35, metal=0.7)
    k.cyl(hull2, 1, 1, 0.03, 0.2, 0.78, 0.74, 8)
    k.lathe(hull, 1, 1, [(0.62, 0.2), (0.6, 0.34), (0.5, 0.48), (0.34, 0.58), (0.15, 0.63), (0.0, 0.64)], seg=48)
    k.torus(accent, 1, 1, 0.22, 0.66, 0.03)
    # Fenêtres en bandeau.
    for i in range(16):
        a = 2 * math.pi * i / 16
        x, y = 1 + math.cos(a) * 0.765, 1 + math.sin(a) * 0.765
        k.box(window_lit() if rnd.random() < 0.7 else window_dark(), x - 0.04, y - 0.04, x + 0.04, y + 0.04, 0.09, 0.15)
    # Tour de contrôle.
    k.cyl(hull2, 1, 1, 0.6, 1.05, 0.08, 0.07, 16)
    k.cyl(glass() if not NIGHT else window_lit(), 1, 1, 1.05, 1.13, 0.14, 0.16, 16)
    k.cyl(hull, 1, 1, 1.13, 1.17, 0.17, 0.1, 16)
    rod(k, hull2, (1, 1, 1.17), (1, 1, 1.42), 0.012)
    k.sphere(light((255, 60, 50), (200, 40, 40), 15), 1, 1, 1.43, 0.025, 1, 10)
    # Modules autour.
    for (x, y) in ((0.25, 0.25), (1.75, 0.25), (0.25, 1.75), (1.75, 1.75)):
        k.cyl(hull, x, y, 0.03, 0.2, 0.16, 0.16, 16)
        k.sphere(hull2, x, y, 0.2, 0.15, 0.7, 16, half=True)
        k.sphere(lamp(), x, y, 0.31, 0.02, 1, 8)


def b_maisons(k, rnd):
    pad(k, 0.06, 0.02)
    walls = [rgb(236, 226, 206), rgb(214, 222, 230), rgb(232, 214, 196)]
    roofs = [rgb(170, 70, 55), rgb(70, 90, 130), rgb(90, 110, 80)]
    spots = [(0.12, 0.12, 0.44, 0.4), (0.58, 0.12, 0.88, 0.44), (0.12, 0.58, 0.42, 0.88), (0.58, 0.58, 0.88, 0.88)]
    for i, (x0, y0, x1, y1) in enumerate(spots):
        w = mat(f"mur{i % 3}", walls[i % 3], rough=0.8)
        r = mat(f"toit{i % 3}", roofs[i % 3], rough=0.7)
        h = 0.2 + (i % 2) * 0.05
        k.box(w, x0, y0, x1, y1, 0.02, h)
        k.gable_roof(r, x0 - 0.02, y0 - 0.02, x1 + 0.02, y1 + 0.02, h, 0.12, along_x=(i % 2 == 0))
        k.windows_left(None, x0, x1, y1, 0.06, h - 0.03, 2, 1, lit=window_lit(), dark=window_dark(), rnd=rnd)
        k.windows_right(None, y0, y1, x1, 0.06, h - 0.03, 2, 1, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.box(mat("haie", rgb(70, 120, 55), rough=0.9), 0.48, 0.1, 0.53, 0.9, 0.02, 0.06)


def b_restaurant(k, rnd):
    pad(k)
    wall = mat("mur_resto", rgb(240, 222, 190), rough=0.8)
    k.box(wall, 0.15, 0.12, 0.85, 0.6, 0.03, 0.38)
    roof(k, 0.15, 0.12, 0.85, 0.6, 0.38, rnd, 1)
    k.windows_left(None, 0.15, 0.85, 0.6, 0.08, 0.3, 3, 1, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.windows_right(None, 0.12, 0.6, 0.85, 0.08, 0.3, 2, 1, lit=window_lit(), dark=window_dark(), rnd=rnd)
    # Auvent rayé.
    for i in range(7):
        m = mat("auvent_r", rgb(200, 50, 45), rough=0.7) if i % 2 == 0 else mat("auvent_b", rgb(245, 240, 230), rough=0.7)
        x0 = 0.15 + i * 0.1
        k.poly(m, [(x0, 0.6, 0.32), (x0 + 0.1, 0.6, 0.32), (x0 + 0.1, 0.72, 0.25), (x0, 0.72, 0.25)])
    k.box(light((255, 190, 80), (220, 160, 60)), 0.3, 0.6, 0.7, 0.615, 0.4, 0.5)
    k.text(light((255, 240, 220), (60, 40, 30), 6), "RESTO", 0.5, 0.62, 0.45, 0.085)
    # Terrasse.
    for (x, y) in ((0.28, 0.82), (0.55, 0.85), (0.78, 0.78)):
        k.cyl(mat("table", rgb(220, 220, 215)), x, y, 0.03, 0.09, 0.05, 0.05, 12)
        rod(k, mat("mat", rgb(120, 120, 120)), (x, y, 0.09), (x, y, 0.2), 0.006)
        k.cyl(mat("parasol", rgb(230, 190, 60), rough=0.7), x, y, 0.18, 0.23, 0.11, 0.0, 12)
        if NIGHT:
            k.sphere(lamp(), x, y, 0.17, 0.015, 1, 8)


def b_hopital(k, rnd):
    pad(k)
    white = mat("blanc", rgb(240, 242, 245), rough=0.6)
    blue = mat("bleu_hop", rgb(120, 170, 210), rough=0.5)
    k.box(white, 0.15, 0.2, 1.85, 0.8, 0.03, 0.75)
    k.box(white, 0.2, 0.8, 0.85, 1.8, 0.03, 0.55)
    k.box(white, 1.15, 0.8, 1.8, 1.8, 0.03, 0.55)
    k.box(blue, 0.85, 0.95, 1.15, 1.65, 0.03, 0.3)
    roof(k, 0.15, 0.2, 1.85, 0.8, 0.75, rnd, 2)
    roof(k, 0.2, 0.8, 0.85, 1.8, 0.55, rnd, 2)
    roof(k, 1.15, 0.8, 1.8, 1.8, 0.55, rnd, 2)
    floor_bands(k, mat("bandeau_hop", rgb(200, 204, 210)), 0.15, 0.2, 1.85, 0.8, 0.03, 0.75, 5)
    k.windows_left(None, 0.2, 0.85, 1.8, 0.08, 0.5, 4, 3, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.windows_left(None, 1.15, 1.8, 1.8, 0.08, 0.5, 4, 3, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.windows_right(None, 0.8, 1.8, 1.8, 0.08, 0.5, 6, 3, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.windows_right(None, 0.2, 0.8, 1.85, 0.08, 0.7, 3, 4, lit=window_lit(), dark=window_dark(), rnd=rnd)
    red = light((255, 60, 60), (210, 40, 40), 10)
    # Croix rouge en façade et héliport sur le toit.
    k.box(red, 1.0 - 0.13, 1.8, 1.0 + 0.13, 1.815, 0.38, 0.44)
    k.box(red, 0.97, 1.8, 1.03, 1.815, 0.31, 0.51)
    k.cyl(mat("helipad", rgb(70, 75, 80)), 1.0, 0.5, 0.75, 0.77, 0.24, 0.24, 32)
    k.text(mat("helipad_h", rgb(240, 240, 240)), "H", 1.0, 0.5, 0.775, 0.26, face="top", extrude=0.003)
    for (x, y) in ((0.8, 0.3), (1.2, 0.3), (0.8, 0.7), (1.2, 0.7)):
        k.sphere(lamp((120, 255, 120)), x, y, 0.77, 0.015, 1, 6)


def b_police(k, rnd):
    pad(k)
    wall = mat("mur_police", rgb(225, 230, 238), rough=0.7)
    blue = mat("bleu_police", rgb(40, 70, 150), rough=0.5)
    k.box(wall, 0.12, 0.12, 0.88, 0.7, 0.03, 0.45)
    k.box(blue, 0.12, 0.7, 0.88, 0.705, 0.3, 0.38)
    k.box(blue, 0.88, 0.12, 0.885, 0.7, 0.3, 0.38)
    roof(k, 0.12, 0.12, 0.88, 0.7, 0.45, rnd, 1)
    k.windows_left(None, 0.12, 0.88, 0.7, 0.07, 0.28, 3, 1, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.windows_right(None, 0.12, 0.7, 0.88, 0.07, 0.28, 2, 1, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.text(light((220, 235, 255), (245, 245, 250), 6), "POLICE", 0.5, 0.715, 0.34, 0.07)
    k.box(light((60, 120, 255), (60, 90, 200), 14), 0.45, 0.35, 0.55, 0.45, 0.49, 0.54)
    # Voiture.
    k.box(mat("voiture", rgb(240, 240, 245), rough=0.3, metal=0.4), 0.3, 0.78, 0.62, 0.93, 0.03, 0.1)
    k.box(blue, 0.38, 0.79, 0.54, 0.92, 0.1, 0.15)
    k.box(light((255, 50, 50), (200, 40, 40), 12), 0.44, 0.82, 0.48, 0.89, 0.15, 0.17)


def b_pompiers(k, rnd):
    pad(k)
    red = mat("rouge_pomp", rgb(190, 45, 40), rough=0.6)
    wall = mat("mur_pomp", rgb(230, 220, 205), rough=0.8)
    k.box(wall, 0.12, 0.12, 0.88, 0.75, 0.03, 0.4)
    k.box(red, 0.1, 0.1, 0.9, 0.77, 0.4, 0.45)
    for i in range(2):
        x0 = 0.2 + i * 0.32
        k.box(mat("porte_garage", rgb(170, 40, 35), rough=0.5, metal=0.3), x0, 0.75, x0 + 0.26, 0.76, 0.03, 0.28)
        if NIGHT:
            k.box(lamp(), x0 + 0.1, 0.76, x0 + 0.16, 0.77, 0.3, 0.32)
    k.windows_right(None, 0.12, 0.75, 0.88, 0.1, 0.36, 3, 2, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.box(wall, 0.15, 0.15, 0.35, 0.35, 0.45, 0.85)
    k.box(red, 0.14, 0.14, 0.36, 0.36, 0.85, 0.9)
    k.text(light((255, 230, 200), (250, 245, 235), 6), "POMPIERS", 0.5, 0.765, 0.36, 0.055)
    k.box(light((255, 140, 30), (230, 100, 30), 14), 0.22, 0.22, 0.28, 0.28, 0.9, 0.95)


def b_parc(k, rnd):
    grass = mat("pelouse", rgb(90, 160, 70), rough=0.9, noise=0.3, noise_scale=20)
    k.box(grass, 0.03, 0.03, 0.97, 0.97, 0, 0.02)
    path = mat("allee", rgb(215, 200, 170), rough=0.9)
    k.box(path, 0.45, 0.03, 0.55, 0.97, 0.02, 0.025)
    k.box(path, 0.03, 0.45, 0.97, 0.55, 0.02, 0.025)
    k.cyl(mat("bassin_bord", rgb(200, 200, 195)), 0.5, 0.5, 0.02, 0.05, 0.15, 0.15, 32)
    k.cyl(mat("bassin_eau", rgb(60, 130, 190), rough=0.05), 0.5, 0.5, 0.05, 0.052, 0.13, 0.13, 32)
    k.cyl(mat("bassin_bord", rgb(200, 200, 195)), 0.5, 0.5, 0.05, 0.12, 0.03, 0.02, 12)
    for (x, y) in ((0.22, 0.22), (0.78, 0.22), (0.22, 0.78), (0.78, 0.75), (0.3, 0.65)):
        tree_leafy(k, x, y, 1.0, rnd, rnd.choice([(70, 130, 50), (95, 145, 60), (140, 160, 60)]))
    for (x, y) in ((0.4, 0.4), (0.6, 0.6), (0.6, 0.4), (0.4, 0.6)):
        rod(k, mat("poteau", rgb(60, 60, 60)), (x, y, 0.02), (x, y, 0.16), 0.006)
        k.sphere(lamp(), x, y, 0.17, 0.018, 1, 8)


def b_solaire(k, rnd):
    pad(k, 0.04, 0.02)
    cell = mat("cellule", rgb(30, 50, 110), rough=0.15, metal=0.5)
    frame_m = mat("cadre", rgb(190, 195, 200), metal=0.6, rough=0.4)
    for r in range(3):
        y0 = 0.1 + r * 0.28
        for c in range(2):
            x0 = 0.1 + c * 0.42
            k.poly(cell, [(x0, y0 + 0.2, 0.08), (x0 + 0.36, y0 + 0.2, 0.08), (x0 + 0.36, y0, 0.2), (x0, y0, 0.2)])
            rod(k, frame_m, (x0 + 0.18, y0 + 0.1, 0.02), (x0 + 0.18, y0 + 0.1, 0.14), 0.012)
    k.box(mat("onduleur", rgb(210, 210, 205)), 0.8, 0.82, 0.95, 0.95, 0.02, 0.12)
    k.box(lamp((120, 255, 140)), 0.84, 0.95, 0.88, 0.955, 0.08, 0.1)


def b_nucleaire(k, rnd):
    pad(k)
    concrete = mat("beton", rgb(200, 198, 192), rough=0.85, noise=0.1, noise_scale=20)
    for (x, y) in ((0.55, 0.55), (1.35, 0.5)):
        k.lathe(concrete, x, y, [(0.36, 0.03), (0.3, 0.3), (0.25, 0.55), (0.26, 0.7), (0.29, 0.85)], seg=40)
        k.torus(mat("bande", rgb(200, 60, 50)), x, y, 0.8, 0.28, 0.012)
        steam = mat("vapeur", rgb(245, 245, 248), rough=1, alpha=0.4)
        for (dx, dy, dz, r) in ((0, 0, 0.95, 0.16), (0.06, -0.04, 1.08, 0.13), (0.12, -0.08, 1.2, 0.1)):
            k.sphere(steam, x + dx, y + dy, dz, r, 0.8, 16)
    k.cyl(concrete, 0.7, 1.35, 0.03, 0.4, 0.32, 0.32, 32)
    k.sphere(mat("dome_reacteur", rgb(220, 218, 212), rough=0.5), 0.7, 1.35, 0.4, 0.32, 0.8, 32, half=True)
    k.box(mat("bat_turbines", rgb(170, 175, 185)), 1.1, 1.0, 1.85, 1.8, 0.03, 0.4)
    roof(k, 1.1, 1.0, 1.85, 1.8, 0.4, rnd, 3)
    k.windows_left(None, 1.1, 1.85, 1.8, 0.1, 0.35, 5, 2, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.windows_right(None, 1.0, 1.8, 1.85, 0.1, 0.35, 5, 2, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.box(light((255, 220, 40), (230, 190, 30)), 1.2, 1.8, 1.4, 1.81, 0.2, 0.3)
    k.cyl(light((80, 180, 255), (120, 160, 190), 4), 0.7, 1.35, 0.25, 0.28, 0.325, 0.325, 32)


def b_immeubles(k, rnd):
    pad(k)
    cols = [rgb(200, 205, 215), rgb(225, 215, 195), rgb(170, 185, 200)]
    towers = [(0.15, 0.15, 0.85, 0.85, 1.3), (1.1, 0.15, 1.85, 0.8, 0.95), (0.15, 1.1, 0.8, 1.85, 0.85), (1.1, 1.05, 1.85, 1.85, 0.6)]
    for i, (x0, y0, x1, y1, h) in enumerate(towers):
        m = mat(f"tour{i % 3}", cols[i % 3], rough=0.6)
        k.box(m, x0, y0, x1, y1, 0.03, h)
        rows = int(h / 0.1)
        floor_bands(k, mat("bandeau", rgb(120, 124, 130), rough=0.6), x0, y0, x1, y1, 0.03, h, rows)
        roof(k, x0, y0, x1, y1, h, rnd, units=2 + i % 2)
        k.box(mat("rdc", rgb(60, 64, 70), rough=0.4), x0 - 0.004, y0 - 0.004, x1 + 0.004, y1 + 0.004, 0.03, 0.07)
        k.windows_left(None, x0, x1, y1, 0.06, h - 0.04, 4, rows, lit=window_lit(), dark=window_dark(), rnd=rnd)
        k.windows_right(None, y0, y1, x1, 0.06, h - 0.04, 4, rows, lit=window_lit(), dark=window_dark(), rnd=rnd)
        rod(k, mat("antenne", rgb(150, 150, 150), metal=0.7), (x1 - 0.06, y0 + 0.06, h), (x1 - 0.06, y0 + 0.06, h + 0.12), 0.004)
        k.sphere(light((255, 60, 50), (160, 50, 50), 10), x1 - 0.06, y0 + 0.06, h + 0.125, 0.01, 1, 8)


def b_ferme(k, rnd):
    pad(k)
    frame_m = mat("structure", rgb(220, 225, 230), metal=0.5, rough=0.3)
    gl = mat("serre", rgb(170, 210, 200), rough=0.05, alpha=0.45)
    plant = mat("cultures", rgb(80, 170, 70), rough=0.8, noise=0.4, noise_scale=30)
    glow = light((255, 120, 220), (90, 160, 70), 3)
    for i in range(3):
        y0 = 0.15 + i * 0.58
        k.box(glow if NIGHT else plant, 0.15, y0 + 0.05, 1.85, y0 + 0.4, 0.03, 0.07)
        # Voûte en berceau (demi-cylindres le long de x).
        segs = 10
        for s in range(segs):
            a0, a1 = math.pi * s / segs, math.pi * (s + 1) / segs
            r = 0.22
            yc = y0 + 0.22
            k.poly(gl, [(0.12, yc - math.cos(a0) * r, 0.03 + math.sin(a0) * r), (1.88, yc - math.cos(a0) * r, 0.03 + math.sin(a0) * r),
                        (1.88, yc - math.cos(a1) * r, 0.03 + math.sin(a1) * r), (0.12, yc - math.cos(a1) * r, 0.03 + math.sin(a1) * r)])
        for x in (0.12, 0.7, 1.3, 1.88):
            rod(k, frame_m, (x, y0, 0.03), (x, y0, 0.06), 0.01)
            rod(k, frame_m, (x, y0 + 0.44, 0.03), (x, y0 + 0.44, 0.06), 0.01)


def b_stade(k, rnd):
    pad(k)
    stands = mat("gradins", rgb(200, 200, 205), rough=0.7)
    seats = mat("sieges", rgb(60, 100, 170), rough=0.7)
    field = mat("terrain", rgb(80, 160, 70), rough=0.9)
    k.lathe(stands, 1, 1, [(0.92, 0.03), (0.92, 0.32), (0.88, 0.34), (0.6, 0.12), (0.6, 0.03)], seg=48)
    k.lathe(seats, 1, 1, [(0.87, 0.315), (0.62, 0.13), (0.615, 0.125)], seg=48)
    k.cyl(field, 1, 1, 0.03, 0.05, 0.6, 0.6, 48)
    k.box(mat("lignes", rgb(240, 240, 240)), 0.99, 0.55, 1.01, 1.45, 0.05, 0.053)
    k.torus(mat("lignes", rgb(240, 240, 240)), 1, 1, 0.051, 0.12, 0.006, 32, 6)
    for (x, y) in ((0.3, 0.3), (1.7, 0.3), (0.3, 1.7), (1.7, 1.7)):
        rod(k, mat("mat_proj", rgb(150, 150, 155), metal=0.6), (x, y, 0.03), (x, y, 0.75), 0.02)
        k.box(lamp((240, 250, 255), 25), x - 0.06, y - 0.06, x + 0.06, y + 0.06, 0.75, 0.8)
    if NIGHT:
        k.cyl(mat("terrain_eclaire", rgb(90, 180, 80), emit=0.6), 1, 1, 0.05, 0.051, 0.58, 0.58, 48)


def b_fusion(k, rnd):
    pad(k)
    metal = mat("metal_fusion", rgb(170, 178, 192), rough=0.35, metal=0.7)
    dark = mat("metal_sombre", rgb(70, 76, 90), rough=0.4, metal=0.6)
    k.cyl(dark, 1, 1, 0.03, 0.18, 0.8, 0.8, 8)
    k.torus(metal, 1, 1, 0.42, 0.5, 0.18, 48, 20)
    for i in range(12):
        a = 2 * math.pi * i / 12
        x, y = 1 + math.cos(a) * 0.5, 1 + math.sin(a) * 0.5
        k.box(dark, x - 0.06, y - 0.06, x + 0.06, y + 0.06, 0.24, 0.6)
    core = light((120, 210, 255), (110, 170, 220), 14)
    k.sphere(core, 1, 1, 0.42, 0.18, 1, 24)
    k.cyl(metal, 1, 1, 0.6, 0.66, 0.2, 0.1, 24)
    for (x, y) in ((0.2, 0.2), (1.8, 0.2), (0.2, 1.8), (1.8, 1.8)):
        k.cyl(metal, x, y, 0.03, 0.35, 0.1, 0.1, 16)
        k.sphere(core, x, y, 0.37, 0.04, 1, 10)


def b_labo(k, rnd, color, kind):
    pad(k)
    wall = mat("mur_labo", rgb(225, 228, 232), rough=0.6)
    acc = mat(f"acc_{kind}", rgb(*color), rough=0.4, metal=0.3)
    if kind == "militaire":
        wall = mat("mur_bunker", rgb(120, 125, 105), rough=0.85, noise=0.3, noise_scale=8, color2=rgb(90, 96, 78))
        k.box(wall, 0.12, 0.12, 0.88, 0.85, 0.03, 0.3)
        k.box(acc, 0.1, 0.1, 0.9, 0.87, 0.3, 0.34)
        k.box(mat("porte_bunker", rgb(60, 62, 58), metal=0.6), 0.35, 0.85, 0.65, 0.86, 0.03, 0.22)
        k.windows_right(None, 0.12, 0.85, 0.88, 0.18, 0.26, 4, 1, lit=window_lit(), dark=window_dark(), rnd=rnd, gap=0.5)
        rod(k, mat("antenne", rgb(160, 160, 160), metal=0.7), (0.25, 0.25, 0.34), (0.25, 0.25, 0.9), 0.012)
        k.sphere(light((255, 60, 50), (170, 50, 50), 12), 0.25, 0.25, 0.9, 0.02, 1, 8)
        k.cyl(acc, 0.65, 0.4, 0.34, 0.44, 0.13, 0.11, 16)
        rod(k, mat("canon", rgb(60, 66, 60), metal=0.6), (0.65, 0.4, 0.4), (0.65, 0.75, 0.43), 0.02)
        return
    k.box(wall, 0.12, 0.12, 0.88, 0.8, 0.03, 0.42)
    roof(k, 0.12, 0.12, 0.88, 0.8, 0.42, rnd, 1)
    k.box(acc, 0.12, 0.8, 0.88, 0.805, 0.36, 0.42)
    k.box(acc, 0.88, 0.12, 0.885, 0.8, 0.36, 0.42)
    k.windows_left(None, 0.12, 0.88, 0.8, 0.06, 0.32, 4, 2, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.windows_right(None, 0.12, 0.8, 0.88, 0.06, 0.32, 4, 2, lit=window_lit(), dark=window_dark(), rnd=rnd)
    if kind == "civil":
        k.cyl(wall, 0.5, 0.45, 0.42, 0.5, 0.25, 0.25, 32)
        k.sphere(mat("dome_obs", rgb(190, 200, 210), metal=0.6, rough=0.3), 0.5, 0.45, 0.5, 0.24, 1, 32, half=True)
        k.box(window_dark() if not NIGHT else window_lit(), 0.46, 0.65, 0.54, 0.68, 0.52, 0.68)
    else:
        # Antenne parabolique et maquette de fusée.
        k.lathe(mat("parabole", rgb(230, 232, 236), metal=0.3, rough=0.3), 0.35, 0.4, [(0.0, 0.62), (0.1, 0.63), (0.18, 0.67), (0.22, 0.72)], seg=32)
        rod(k, acc, (0.35, 0.4, 0.42), (0.35, 0.4, 0.62), 0.025)
        rod(k, acc, (0.35, 0.4, 0.63), (0.35, 0.4, 0.8), 0.006)
        k.cyl(mat("fusee", rgb(240, 240, 245), metal=0.2), 0.7, 0.3, 0.42, 0.8, 0.05, 0.05, 16)
        k.cyl(acc, 0.7, 0.3, 0.8, 0.92, 0.05, 0.0, 16)
    k.sphere(light((120, 255, 160) if kind == "civil" else (120, 180, 255), (200, 200, 200), 10), 0.8, 0.2, 0.45, 0.02, 1, 8)


def b_affaires(k, rnd):
    pad(k)
    glassy = mat("verre_or", rgb(190, 150, 80), rough=0.1, metal=0.8)
    frame_m = mat("structure_tour", rgb(60, 60, 70), metal=0.6, rough=0.3)
    k.box(frame_m, 0.15, 0.15, 0.85, 0.85, 0.03, 0.15)
    k.box(glassy, 0.2, 0.2, 0.8, 0.8, 0.15, 1.15)
    k.box(glassy, 0.28, 0.28, 0.72, 0.72, 1.15, 1.35)
    for z in [0.15 + i * 0.1 for i in range(11)]:
        k.box(frame_m, 0.195, 0.195, 0.805, 0.805, z, z + 0.012)
    if NIGHT:
        k.windows_left(None, 0.2, 0.8, 0.8, 0.17, 1.13, 5, 10, lit=window_lit(), dark=window_dark(), rnd=rnd, gap=0.25)
        k.windows_right(None, 0.2, 0.8, 0.8, 0.17, 1.13, 5, 10, lit=window_lit(), dark=window_dark(), rnd=rnd, gap=0.25)
    rod(k, frame_m, (0.5, 0.5, 1.35), (0.5, 0.5, 1.6), 0.01)
    k.sphere(light((255, 60, 50), (170, 50, 50), 12), 0.5, 0.5, 1.6, 0.02, 1, 8)


def b_chantier_spatial(k, rnd):
    pad(k)
    concrete = mat("beton", rgb(200, 198, 192), rough=0.85, noise=0.1, noise_scale=20)
    steel = mat("acier_rouge", rgb(180, 70, 50), rough=0.5, metal=0.5)
    hull = mat("coque_vaisseau", rgb(225, 228, 235), rough=0.35, metal=0.4)
    k.cyl(concrete, 1.05, 1.0, 0.03, 0.08, 0.6, 0.6, 8)
    k.cyl(mat("marquage_pad", rgb(230, 190, 40)), 1.05, 1.0, 0.08, 0.085, 0.45, 0.45, 8)
    # Portique.
    for (x, y) in ((0.45, 0.45), (0.45, 0.75)):
        rod(k, steel, (x, y, 0.08), (x, y, 1.1), 0.03)
    for z in (0.3, 0.6, 0.9, 1.1):
        rod(k, steel, (0.45, 0.45, z), (0.45, 0.75, z), 0.02)
        if z in (0.6, 0.9):
            rod(k, steel, (0.45, 0.6, z), (0.85, 0.85, z), 0.015)
    # Vaisseau.
    k.lathe(hull, 1.05, 1.0, [(0.0, 0.18), (0.15, 0.2), (0.17, 0.5), (0.16, 0.8), (0.11, 1.0), (0.0, 1.15)], seg=32)
    for a in range(3):
        ang = 2 * math.pi * a / 3 + 0.4
        x, y = 1.05 + math.cos(ang) * 0.17, 1.0 + math.sin(ang) * 0.17
        x2, y2 = 1.05 + math.cos(ang) * 0.32, 1.0 + math.sin(ang) * 0.32
        k.poly(mat("aileron", rgb(60, 80, 140), metal=0.4), [(x, y, 0.2), (x2, y2, 0.1), (x2, y2, 0.22), (x, y, 0.5)])
    k.cyl(mat("tuyere", rgb(60, 60, 65), metal=0.7), 1.05, 1.0, 0.1, 0.2, 0.12, 0.08, 16)
    k.box(mat("hangar", rgb(160, 168, 180)), 1.3, 1.45, 1.9, 1.9, 0.03, 0.45)
    roof(k, 1.3, 1.45, 1.9, 1.9, 0.45, rnd, 2)
    k.windows_left(None, 1.3, 1.9, 1.9, 0.08, 0.4, 4, 2, lit=window_lit(), dark=window_dark(), rnd=rnd)
    k.windows_right(None, 1.45, 1.9, 1.9, 0.08, 0.4, 3, 2, lit=window_lit(), dark=window_dark(), rnd=rnd)
    for (x, y) in ((0.5, 1.55), (1.6, 0.45)):
        k.sphere(light((255, 180, 60), (200, 140, 50), 12), x, y, 0.1, 0.03, 1, 8)


def b_usine(k, rnd):
    pad(k)
    wall = mat("mur_usine", rgb(170, 160, 145), rough=0.8)
    roof = mat("toit_usine", rgb(110, 115, 125), rough=0.6, metal=0.3)
    k.box(wall, 0.15, 0.15, 1.85, 1.3, 0.03, 0.4)
    for i in range(5):
        x0 = 0.15 + i * 0.34
        k.poly(roof, [(x0, 0.15, 0.4), (x0, 1.3, 0.4), (x0 + 0.34, 1.3, 0.58), (x0 + 0.34, 0.15, 0.58)])
        k.poly(glass() if not NIGHT else window_lit(), [(x0 + 0.34, 0.15, 0.4), (x0 + 0.34, 1.3, 0.4), (x0 + 0.34, 1.3, 0.58), (x0 + 0.34, 0.15, 0.58)])
    for (x, y) in ((0.4, 0.4), (0.7, 0.4)):
        k.cyl(mat("cheminee", rgb(140, 70, 60), rough=0.8), x, y, 0.4, 1.0, 0.06, 0.05, 16)
        smoke = mat("fumee", rgb(150, 145, 145), rough=1, alpha=0.35)
        for (dx, dz, r) in ((0, 1.06, 0.07), (0.05, 1.16, 0.09), (0.11, 1.27, 0.1)):
            k.sphere(smoke, x + dx, y - dx, dz, r, 1, 12)
    for i in range(3):
        x0 = 0.35 + i * 0.5
        k.box(mat("porte_usine", rgb(90, 95, 100), metal=0.5), x0, 1.3, x0 + 0.3, 1.31, 0.03, 0.3)
    k.windows_right(None, 0.15, 1.3, 1.85, 0.2, 0.36, 5, 1, lit=window_lit(), dark=window_dark(), rnd=rnd)
    # Char devant l'usine.
    tank = mat("char", rgb(96, 110, 80), rough=0.7)
    k.box(mat("chenilles", rgb(40, 40, 40)), 0.6, 1.5, 1.2, 1.85, 0.03, 0.1)
    k.box(tank, 0.62, 1.52, 1.18, 1.83, 0.1, 0.18)
    k.cyl(tank, 0.9, 1.67, 0.18, 0.26, 0.12, 0.1, 16)
    rod(k, tank, (0.9, 1.67, 0.22), (1.35, 1.67, 0.24), 0.02)
    for x in (1.5, 1.75):
        k.sphere(lamp(), x, 1.5, 0.25, 0.02, 1, 8)
        rod(k, mat("poteau", rgb(60, 60, 60)), (x, 1.5, 0.03), (x, 1.5, 0.24), 0.008)


def b_bouclier(k, rnd):
    pad(k)
    metal = mat("metal_bouclier", rgb(150, 160, 180), metal=0.7, rough=0.3)
    k.cyl(metal, 0.5, 0.5, 0.03, 0.22, 0.38, 0.32, 8)
    for i in range(4):
        a = math.pi / 4 + i * math.pi / 2
        x, y = 0.5 + math.cos(a) * 0.3, 0.5 + math.sin(a) * 0.3
        rod(k, metal, (x, y, 0.2), (0.5 + math.cos(a) * 0.14, 0.5 + math.sin(a) * 0.14, 0.65), 0.025)
    k.sphere(light((90, 200, 255), (110, 180, 230), 10), 0.5, 0.5, 0.55, 0.14, 1, 24)
    k.sphere(mat("champ", rgb(120, 210, 255), alpha=0.18, emit=0.5 if NIGHT else 0.0), 0.5, 0.5, 0.2, 0.45, 1.3, 32, half=True)


def b_construction(k, rnd):
    n = k.n
    k.box(mat("terre", rgb(150, 120, 85), rough=1, noise=0.3, noise_scale=10), 0.05, 0.05, n - 0.05, n - 0.05, 0, 0.03)
    k.box(CONCRETE, 0.15, 0.15, n - 0.15, n - 0.15, 0.03, 0.08)
    scaf = mat("echafaudage", rgb(230, 170, 40), metal=0.4, rough=0.5)
    h = 0.35 * n
    for x in (0.2, n - 0.2):
        for y in (0.2, n - 0.2):
            rod(k, scaf, (x, y, 0.08), (x, y, h), 0.012)
    for z in (h * 0.5, h):
        rod(k, scaf, (0.2, 0.2, z), (n - 0.2, 0.2, z), 0.01)
        rod(k, scaf, (0.2, 0.2, z), (0.2, n - 0.2, z), 0.01)
        rod(k, scaf, (n - 0.2, 0.2, z), (n - 0.2, n - 0.2, z), 0.01)
        rod(k, scaf, (0.2, n - 0.2, z), (n - 0.2, n - 0.2, z), 0.01)
    k.box(mat("mur_brut", rgb(185, 180, 170), rough=0.9), 0.3, 0.3, n * 0.55, n - 0.3, 0.08, h * 0.6)
    # Grue.
    cx, cy = n - 0.3, 0.3
    rod(k, scaf, (cx, cy, 0), (cx, cy, h + 0.45 * n), 0.025)
    rod(k, scaf, (cx + 0.12, cy, h + 0.45 * n), (0.25, cy + 0.0, h + 0.45 * n), 0.018)
    rod(k, mat("cable", rgb(40, 40, 40)), (0.45, cy, h + 0.45 * n), (0.45, cy, h * 0.7), 0.004)
    k.box(mat("charge", rgb(120, 120, 125)), 0.4, cy - 0.05, 0.5, cy + 0.05, h * 0.62, h * 0.7)
    k.sphere(light((255, 60, 50), (190, 50, 40), 12), cx, cy, h + 0.47 * n, 0.02, 1, 8)
    for i in range(3):
        x = 0.3 + i * 0.15
        k.box(mat("palette", rgb(150, 110, 70)), x, n - 0.25, x + 0.12, n - 0.13, 0.03, 0.08)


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
