"""
Cadres de carte (9-slice), cadre des vignettes et emblèmes de l'écran de recherche, rendus en 3D (pierre et métal).

Lancement : blender -b -P Tools/art/blender_research_frames.py -- [filtre]
Sortie brute : $RECHERCHE_TMP (Tools/art/generate_research.py en fait les images du jeu).
"""
import math
import os
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blender_research_lib as R  # noqa: E402
from blender_research_lib import Shape, rgb, pbr, glow  # noqa: E402

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FILTER = ARGS[0].split(",") if ARGS else [""]

GOLD = (1.0, 0.56, 0.14)


def marble(name, base, vein, scale=0.02):
    """Pierre sombre polie, veines discrètes (le texte doit rester lisible par-dessus)."""
    m, nt, p = R.new_mat(name)
    N, L = nt.nodes.new, nt.links.new
    tc = N("ShaderNodeTexCoord")
    warp = N("ShaderNodeTexNoise")
    warp.inputs["Scale"].default_value = scale
    warp.inputs["Detail"].default_value = 8
    L(tc.outputs["Object"], warp.inputs["Vector"])
    n2 = N("ShaderNodeTexNoise")
    n2.inputs["Scale"].default_value = scale * 0.75
    n2.inputs["Detail"].default_value = 10
    n2.inputs["Distortion"].default_value = 1.6
    L(tc.outputs["Object"], n2.inputs["Vector"])
    v = N("ShaderNodeValToRGB")           # veine fine autour de 0,5
    e = v.color_ramp.elements
    e[0].position, e[0].color = 0.485, (0, 0, 0, 1)
    e[1].position, e[1].color = 0.515, (0, 0, 0, 1)
    e.new(0.5).color = (1, 1, 1, 1)
    L(n2.outputs["Fac"], v.inputs["Fac"])
    b = N("ShaderNodeValToRGB")
    b.color_ramp.elements[0].position, b.color_ramp.elements[1].position = 0.3, 0.75
    b.color_ramp.elements[0].color = tuple(x * 0.55 for x in base) + (1,)
    b.color_ramp.elements[1].color = tuple(base) + (1,)
    L(warp.outputs["Fac"], b.inputs["Fac"])
    mx = N("ShaderNodeMix")
    mx.data_type = "RGBA"
    mul = N("ShaderNodeMath")
    mul.operation = "MULTIPLY"
    fade = N("ShaderNodeMapRange")         # les veines apparaissent et disparaissent
    fade.inputs["From Min"].default_value, fade.inputs["From Max"].default_value = 0.46, 0.68
    L(v.outputs["Color"], mul.inputs[0])
    L(warp.outputs["Fac"], fade.inputs["Value"])
    L(fade.outputs["Result"], mul.inputs[1])
    L(mul.outputs[0], mx.inputs["Factor"])
    L(b.outputs["Color"], mx.inputs[6])
    mx.inputs[7].default_value = tuple(vein) + (1,)
    L(mx.outputs[2], p.inputs["Base Color"])
    p.inputs["Roughness"].default_value = 0.6
    return m


def outline(W, H, c, d):
    """Rectangle à coins coupés (coupe c), rentré de d, centré à l'origine."""
    x, y = W / 2 - d, H / 2 - d
    k = max(0.02, c - d * 0.586)
    return [(-x + k, y), (x - k, y), (x, y - k), (x, -y + k), (x - k, -y), (-x + k, -y), (-x, -y + k), (-x, y - k)]


def ring(S, m, W, H, c, prof):
    """Moulure : profil [(retrait, hauteur)…] qui suit le contour."""
    vs, fs = [], []
    for d, z in prof:
        vs += [(x, y, z) for x, y in outline(W, H, c, d)]
    for i in range(len(prof) - 1):
        for k in range(8):
            a, b = i * 8 + k, i * 8 + (k + 1) % 8
            fs.append((a, b, b + 8, a + 8)[::-1])
    S.mesh(m, vs, fs)


def corners(W, H):
    """(origine, sens x, sens y) des quatre coins, vers l'intérieur."""
    return [(-W / 2, H / 2, 1, -1), (W / 2, H / 2, -1, -1), (W / 2, -H / 2, -1, 1), (-W / 2, -H / 2, 1, 1)]


def metals(state, dom):
    k = dict(scale=0.06, radius=0.7)
    if state == "encours":
        return (pbr("m1", (0.50, 0.31, 0.11), 0.30, 1.0, wear=0.8, wear_col=(1.0, 0.80, 0.45), grime=0.5, bump=0.12, **k),
                pbr("m2", (0.30, 0.18, 0.07), 0.38, 1.0, wear=0.9, wear_col=(1.0, 0.75, 0.4), grime=0.5, bump=0.15, **k))
    if state == "arretee":
        return (pbr("m1", rgb(92, 92, 94), 0.5, 0.95, wear=0.35, wear_col=(0.4, 0.39, 0.38), bump=0.3, hue2=rgb(52, 47, 43), **k),
                pbr("m2", rgb(62, 62, 66), 0.55, 0.9, wear=0.35, wear_col=(0.36, 0.35, 0.34), grime=0.6, bump=0.3, **k))
    t = {"urbain": (128, 146, 152), "spatial": (126, 134, 158), "terrestre": (150, 134, 124)}[dom]
    t2 = {"urbain": (72, 88, 94), "spatial": (70, 76, 100), "terrestre": (96, 78, 68)}[dom]
    return (pbr("m1", rgb(*t), 0.3, 1.0, wear=0.7, wear_col=(0.85, 0.88, 0.92), grime=0.45, bump=0.12, **k),
            pbr("m2", rgb(*t2), 0.38, 1.0, wear=0.8, wear_col=(0.75, 0.78, 0.84), grime=0.5, bump=0.15, **k))


def gem(S, dom, m, setting, x, y, z, r):
    """Pierre taillée sertie : losange (urbain), ronde (spatial), hexagonale (terrestre)."""
    n, a0 = {"urbain": (4, 0), "spatial": (24, 0), "terrestre": (6, 30)}[dom]
    S.lathe(setting, (x, y, z), (0, 0, 1), [(r * 1.5, -0.5), (r * 1.45, 0.9), (r * 1.2, 1.3), (r * 1.02, 0.8), (r, -0.4)], seg=n, a0=a0, a1=a0 + 360)
    S.lathe(m, (x, y, z), (0, 0, 1), [(r * 1.02, -0.3), (r * 0.98, 0.5), (r * 0.6, 1.7), (0.001, 1.9)], seg=n, a0=a0, a1=a0 + 360)


CUT = {"urbain": 7, "spatial": 17, "terrestre": 11}


def build_frame(W, H, dom, state, small=False):
    acc = R.ACCENT[dom]
    m1, m2 = metals(state, dom)
    cut = CUT[dom] * (0.75 if small else 1)
    S = Shape("cadre")
    warm = state == "encours"
    tint = {"urbain": (0.013, 0.021, 0.026), "spatial": (0.014, 0.017, 0.032), "terrestre": (0.026, 0.018, 0.016)}[dom]
    if warm:
        tint = (0.030, 0.021, 0.012)
    if state == "arretee":
        tint = (0.016, 0.016, 0.018)
    stone = marble("pierre", tint, [0.03 + v * 3.2 for v in tint])
    inlay_col = GOLD if warm else acc
    inlay = glow("filet", [v * 0.9 for v in inlay_col], {"disponible": 4.3, "encours": 10.5, "arretee": 0.4}[state])
    k = 0.62 if small else 1.0

    def P(*pts):
        return [(d * k, z * k) for d, z in pts]
    S.prism(stone, outline(W, H, cut, 3 * k), -2.0, -0.6)
    ring(S, m2, W, H, cut, P((0, -2), (0, 0.6), (1.1, 2.2), (2.2, 2.4), (2.7, 1.7)))
    ring(S, m1, W, H, cut, P((2.7, 1.7), (3.3, 2.8), (4.4, 3.3), (6.0, 3.3), (7.1, 2.7), (7.5, 1.5)))
    ring(S, inlay, W, H, cut, P((7.4, 1.35), (8.5, 1.35)))
    ring(S, m2, W, H, cut, P((8.4, 1.4), (8.7, 2.0), (9.6, 2.1), (10.3, 1.2), (10.7, -0.7)))
    if small:
        return S.build(bevel=0)
    gm, _, p = R.new_mat("gemme")
    p.inputs["Base Color"].default_value = tuple(v * 0.55 for v in acc) + (1,)
    p.inputs["Roughness"].default_value = 0.06
    p.inputs["Coat Weight"].default_value = 1.0
    p.inputs["Emission Color"].default_value = tuple(acc) + (1,)
    p.inputs["Emission Strength"].default_value = {"disponible": 0.5, "encours": 1.0, "arretee": 0.04}[state]
    for ox, oy, sx, sy in corners(W, H):
        def q(pts):
            return [(ox + sx * u, oy + sy * v) for u, v in pts]
        if dom == "urbain":       # équerres en gradins, style immeuble
            S.prism(m2, q([(5.5, -0.8), (34, -0.8), (34, 4.2), (27, 4.2), (27, 9.5), (16, 9.5), (16, 16), (9.5, 16), (9.5, 27),
                           (4.2, 27), (4.2, 34), (-0.8, 34), (-0.8, 5.5)]), 1.5, 4.4)
            S.prism(m1, q([(6.5, 1.0), (25, 1.0), (25, 6.8), (14.5, 6.8), (14.5, 14.5), (6.8, 14.5), (6.8, 25), (1.0, 25), (1.0, 6.5)]), 4.0, 5.8)
            for t in (18, 21.5):
                S.prism(m2, q([(t, 2.2), (t + 1.4, 2.2), (t + 1.4, 5.6), (t, 5.6)]), 5.5, 6.5)
                S.prism(m2, q([(2.2, t), (5.6, t), (5.6, t + 1.4), (2.2, t + 1.4)]), 5.5, 6.5)
            gem(S, dom, gm, m1, ox + sx * 9.3, oy + sy * 9.3, 5.8, 2.9)
        elif dom == "spatial":    # lames effilées qui suivent l'angle coupé
            S.prism(m2, q([(16.2, -0.8), (35, 1.6), (35, 3.4), (22, 8.6), (17.5, 13), (13, 17.5), (8.6, 22), (3.4, 35), (1.6, 35), (-0.8, 16.2)]), 1.5, 4.2)
            S.prism(m1, q([(16.6, 1.2), (30, 2.4), (20, 6.4), (6.4, 20), (2.4, 30), (1.2, 16.6)]), 3.9, 5.6)
            gem(S, dom, gm, m1, ox + sx * 11.4, oy + sy * 11.4, 5.4, 2.7)
        else:                     # plaque de blindage boulonnée
            S.prism(m2, q([(10.6, -0.8), (33, -0.8), (33, 8), (29, 12), (20, 12), (12, 20), (12, 29), (8, 33), (-0.8, 33), (-0.8, 10.6)]), 1.5, 4.4)
            S.prism(m1, q([(11.2, 1.0), (24, 1.0), (24, 7), (18, 10), (10, 18), (7, 24), (1.0, 24), (1.0, 11.2)]), 4.0, 5.6)
            for u, v in ((28.4, 5), (5, 28.4)):
                S.cyl(m1, (ox + sx * u, oy + sy * v, 4.2), (ox + sx * u, oy + sy * v, 6.2), 2.4, seg=6)
                S.cyl(m2, (ox + sx * u, oy + sy * v, 6.0), (ox + sx * u, oy + sy * v, 6.5), 1.3, seg=16)
            gem(S, dom, gm, m1, ox + sx * 10.2, oy + sy * 10.2, 5.4, 2.8)
    return S.build(bevel=0.45, segs=3, angle=30)


def top_studio(W, H, power=1.0):
    """Vue de dessus, lumière rasante en haut à gauche ; le ciel en dégradé donne les reflets des biseaux."""
    sc = R.studio(samples=160)
    nt = sc.world.node_tree
    nt.nodes.clear()
    N, L = nt.nodes.new, nt.links.new
    out, bg, tc = N("ShaderNodeOutputWorld"), N("ShaderNodeBackground"), N("ShaderNodeTexCoord")
    dot = N("ShaderNodeVectorMath")
    dot.operation = "DOT_PRODUCT"
    dot.inputs[1].default_value = Vector((-0.45, 0.8, 0.4)).normalized()
    L(tc.outputs["Generated"], dot.inputs[0])
    rp = N("ShaderNodeValToRGB")
    e = rp.color_ramp.elements
    e[0].position, e[0].color = 0.0, (0.02, 0.025, 0.04, 1)
    e[1].position, e[1].color = 1.0, (1.5, 1.45, 1.35, 1)
    e.new(0.3).color = (0.12, 0.14, 0.18, 1)
    e.new(0.45).color = (0.62, 0.64, 0.68, 1)
    e.new(0.72).color = (0.95, 0.95, 0.96, 1)
    L(dot.outputs["Value"], rp.inputs["Fac"])
    L(rp.outputs["Color"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = 1.0 * power
    L(bg.outputs[0], out.inputs["Surface"])
    ld = bpy.data.lights.new("soleil", "SUN")
    ld.energy, ld.angle, ld.color = 3.0 * power, math.radians(8), (1.0, 0.95, 0.88)
    ob = bpy.data.objects.new("soleil", ld)
    ob.rotation_euler = Vector((-0.55, 0.8, 0.75)).to_track_quat("Z", "Y").to_euler()
    sc.collection.objects.link(ob)
    cd = bpy.data.cameras.new("cam")
    cd.type, cd.ortho_scale, cd.clip_end = "ORTHO", max(W, H), 1000
    cam = bpy.data.objects.new("cam", cd)
    cam.location = (0, 0, 200)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc


def card(dom, state):
    R.reset()
    build_frame(360, 180, dom, state)
    top_studio(360, 180)
    R.render(os.path.join(R.TEMP, "carte_%s_%s.png" % (dom, state)), 720, 360)


def tile(dom):
    """Cadre des vignettes : même moulure, plus fine ; la pierre du centre est retirée au montage."""
    R.reset()
    build_frame(128, 128, dom, "disponible", small=True)
    top_studio(128, 128)
    R.render(os.path.join(R.TEMP, "vignette_%s.png" % dom), 512, 512)


def emblem(dom):
    R.reset()
    acc = R.ACCENT[dom]
    m1, m2 = metals("disponible", dom)
    k = dict(scale=0.08, radius=0.8)
    bright = pbr("sym", [0.42 + 0.58 * v for v in acc], 0.24, 1.0, wear=0.8, wear_col=(1, 1, 1), grime=0.25, bump=0.08, **k)
    dark = pbr("symd", [0.06 + 0.2 * v for v in acc], 0.4, 1.0, wear=0.6, grime=0.3, **k)
    stone = marble("pierre", [0.012 + 0.03 * v for v in acc], [0.05 + 0.15 * v for v in acc], 0.04)
    inlay = glow("filet", acc, 5.3)
    S = Shape("embleme")
    S.lathe(m2, (0, 0, 0), (0, 0, 1), [(50, -2), (50, 1), (48.4, 3), (46.4, 3.4), (45.8, 2.6)], seg=128)
    S.lathe(m1, (0, 0, 0), (0, 0, 1), [(45.8, 2.6), (45, 4), (43, 4.8), (39.6, 4.8), (38, 4), (37.4, 2)], seg=128)
    S.lathe(inlay, (0, 0, 0), (0, 0, 1), [(37.5, 1.8), (36, 1.8)], seg=128)
    S.lathe(m2, (0, 0, 0), (0, 0, 1), [(36.1, 1.8), (35.6, 2.6), (34.4, 2.6), (33.6, -0.6)], seg=128)
    S.cyl(stone, (0, 0, -2), (0, 0, -0.5), 36, seg=96)
    S.bolts(m2, (0, 0, 4.6), (0, 0, 1), 41.3, 8, r=1.7, h=1.0, a0=22.5)
    z0, z1 = -0.5, 4.0
    if dom == "urbain":
        for x0, x1, h, cut in ((-21, -9, 6, 3), (-7, 7, 24, 5), (9, 21, 13, 3)):
            S.prism(bright, [(x0, -20), (x1, -20), (x1, h - cut), (x1 - cut, h), (x0 + cut, h), (x0, h - cut)], z0, z1)
            n = int((h + 14) / 6)
            for i in range(n):
                y = -15 + i * 6
                for cx in ((x0 * 0.68 + x1 * 0.32), (x0 * 0.32 + x1 * 0.68)):
                    S.box(dark, (cx, y, z1), (2.4, 3.2, 1.0))
        S.box(bright, (0, 26, 1.5), (1.6, 7, 3))
        S.prism(bright, [(-25, -24.5), (25, -24.5), (25, -21.5), (-25, -21.5)], z0, z1 - 0.6)
    elif dom == "spatial":
        a = math.radians(38)

        def rot(pts):
            return [(x * math.cos(a) + y * math.sin(a), -x * math.sin(a) + y * math.cos(a)) for x, y in pts]
        S.prism(bright, rot([(0, 29), (3.4, 21), (5, 10), (5.4, -4), (17, -15), (17, -20), (5.5, -16), (4.2, -21), (-4.2, -21),
                             (-5.5, -16), (-17, -20), (-17, -15), (-5.4, -4), (-5, 10), (-3.4, 21)]), z0, z1)
        S.prism(dark, rot([(0, 19), (2, 13), (1.8, 7), (-1.8, 7), (-2, 13)]), z1 - 0.5, z1 + 0.8)
        S.prism(inlay, rot([(3.2, -21.5), (2.4, -25), (0, -30), (-2.4, -25), (-3.2, -21.5)]), z0, z1 - 1)
        e0, e1 = [], []          # orbite en ellipse, coupée derrière la coque
        b = math.radians(-20)
        for i in range(97):
            t = 2 * math.pi * i / 96
            for lst, rx, ry in ((e0, 30, 11), (e1, 27.4, 8.8)):
                x, y = math.cos(t) * rx, math.sin(t) * ry
                lst.append((x * math.cos(b) - y * math.sin(b), x * math.sin(b) + y * math.cos(b)))
        idx = list(range(43, 97)) + list(range(1, 7))
        S.prism(bright, [e0[i] for i in idx] + [e1[i] for i in reversed(idx)], z0 + 3, z1 + 1.6)
    else:
        S.prism(bright, [(-25, -12), (-21, -19), (19, -19), (25, -12), (24, -8), (-24, -8)], z0, z1)      # chenilles
        for i in range(5):
            S.cyl(dark, (-16 + i * 8, -13.6, z1 - 1), (-16 + i * 8, -13.6, z1 + 0.7), 3.1, seg=24)
        S.prism(bright, [(-23, -6.5), (25, -6.5), (19, 1), (-21, 1)], z0, z1)                                # caisse
        S.prism(bright, [(-13, 2.5), (9, 2.5), (11, 7), (6, 12), (-10, 12), (-14, 8)], z0, z1)              # tourelle
        S.prism(bright, [(11, 5), (30, 9.5), (30, 12.5), (10, 8.4)], z0, z1 - 0.8)                           # canon
        S.prism(bright, [(-7, 13), (0, 13), (0, 15.5), (-7, 15.5)], z0, z1 - 1)
    S.build(bevel=0.9, segs=4, angle=30)
    top_studio(104, 104, 1.1)
    R.render(os.path.join(R.TEMP, "embleme_%s.png" % dom), 512, 512)


if __name__ == "__main__":
    os.makedirs(R.TEMP, exist_ok=True)
    jobs = [("carte_%s_%s" % (d, s), lambda d=d, s=s: card(d, s)) for d in R.ACCENT for s in ("disponible", "encours", "arretee")]
    jobs += [("vignette_" + d, lambda d=d: tile(d)) for d in R.ACCENT] + [("embleme_" + d, lambda d=d: emblem(d)) for d in R.ACCENT]
    for name, fn in jobs:
        if any(f in name for f in FILTER):
            fn()
            print("FAIT", name)
    print("TERMINÉ")
