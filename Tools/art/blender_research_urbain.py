"""Illustrations des technologies urbaines (voir blender_research.py). Repère : x à droite, -y vers la caméra, z en haut."""
import math
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

import blender_kit as K
import blender_render as BR
import blender_research_lib as R
from blender_research_lib import Shape, pbr, glow, glass, rgb

BAT_VIEW = (0.9, -1.12, 0.78)
FL = BR.FLOOR


def text(S, m, body, size, mt, extrude=0.03):
    """Texte en relief ajouté à la forme, placé par la matrice mt."""
    cu = bpy.data.curves.new("T", "FONT")
    cu.body, cu.size, cu.extrude, cu.align_x, cu.align_y = body, size, extrude, "CENTER", "CENTER"
    ob = bpy.data.objects.new("T", cu)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(ob)
    b = bmesh.new()
    b.from_mesh(me)
    bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-5)
    b.transform(mt)
    S._add(m, b)


def building(n, fn, seed):
    """Bâtiment construit avec les outils de la carte, fenêtres allumées."""
    K._mats.clear()
    BR.NIGHT = True
    BR.common()
    k = K.Kit(n)
    fn(k, random.Random(seed))
    k.build(bevel=0.006)
    for m in bpy.data.materials:       # de jour sous studio : fenêtres ambrées, sans éblouir
        for p in (n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"):
            if m.name.startswith("fenetre_on"):
                p.inputs["Emission Color"].default_value = (1.0, 0.42, 0.11, 1)
                p.inputs["Emission Strength"].default_value = 0.42
                p.inputs["Base Color"].default_value = (0.10, 0.06, 0.03, 1)
            elif m.name.startswith("hop_croix") and "bord" not in m.name:
                p.inputs["Base Color"].default_value = (0.35, 0.0, 0.0, 1)
                p.inputs["Emission Color"].default_value = (1.0, 0.0, 0.0, 1)
                p.inputs["Emission Strength"].default_value = 0.55
            else:
                p.inputs["Emission Strength"].default_value *= 0.3
    return [o for o in bpy.data.objects if o.type == "MESH"]


def bat(n, fn, seed, **kw):
    return lambda: dict(obs=building(n, fn, seed), view=BAT_VIEW, power=0.8, **kw)


# ---------------------------------------------------------------- Bâtiments

def f_habitat(k, r):
    """Résidence : barre de sept étages à balcons et deux ailes plus basses autour d'une cour."""
    BR.pad(k, 0.02)
    wall = K.mat("res_mur", rgb(196, 178, 150), rough=0.7)
    wall2 = K.mat("res_brique", rgb(150, 92, 70), rough=0.8)
    band = K.mat("res_bandeau", rgb(90, 84, 78), rough=0.6)
    BR.block(k, wall, 0.08, 0.08, 1.3, 0.52, 0.03 + 8 * FL, r, band=band, step=0.13, hf=0.6, roof_units=3)
    BR.block(k, wall2, 0.08, 0.52, 0.5, 1.3, 0.03 + 5 * FL, r, band=band, step=0.13, hf=0.6)
    BR.block(k, wall2, 0.9, 0.52, 1.3, 0.95, 0.03 + 4 * FL, r, band=band, step=0.13, hf=0.6)
    rail = K.mat("res_balcon", rgb(60, 62, 68), rough=0.4, metal=0.7)
    slab = K.mat("res_dalle", rgb(214, 208, 198), rough=0.7)
    for f in range(1, 8):
        for x in (0.6, 0.82):
            z = 0.03 + f * FL
            k.box(slab, x - 0.08, 0.52, x + 0.08, 0.6, z, z + 0.012)
            k.box(rail, x - 0.08, 0.594, x + 0.08, 0.6, z + 0.012, z + 0.06)
    for f in range(1, 5):
        for y in (0.7, 0.92, 1.14):
            z = 0.03 + f * FL
            k.box(slab, 0.5, y - 0.07, 0.57, y + 0.07, z, z + 0.012)
            k.box(rail, 0.564, y - 0.07, 0.57, y + 0.07, z + 0.012, z + 0.06)
    for x, y in ((0.72, 0.85), (0.72, 1.18), (1.1, 1.2), (0.95, 1.18)):
        BR.street_tree(k, x, y, r, 0.75)


def f_medecine(k, r):
    """Hôpital moderne : tour blanche portant une grande croix lumineuse, ailes basses et héliport."""
    BR.pad(k, 0.02)
    white = K.mat("hop_blanc", rgb(226, 230, 234), rough=0.5)
    band = K.mat("hop_bandeau", rgb(120, 156, 184), rough=0.4, metal=0.3)
    BR.block(k, white, 0.1, 0.1, 1.5, 0.62, 0.03 + 7 * FL, r, band=band, step=0.13, wf=0.7, hf=0.5, roof_units=2)
    BR.block(k, white, 0.1, 0.62, 0.66, 1.5, 0.03 + 3 * FL, r, band=band, step=0.13, wf=0.7, hf=0.5)
    BR.block(k, white, 0.94, 0.62, 1.5, 1.5, 0.03 + 3 * FL, r, band=band, step=0.13, wf=0.7, hf=0.5)
    red = K.mat("hop_croix", (1.0, 0.03, 0.02), emit=3.2, grime=0)
    rim = K.mat("hop_croix_bord", rgb(236, 238, 240), rough=0.3, metal=0.4)
    z, x, w, h = 0.03 + 4.9 * FL, 0.8, 0.085, 0.27
    for m, g, y1 in ((rim, 0.03, 0.70), (red, 0.0, 0.72)):
        k.box(m, x - w - g, 0.61, x + w + g, y1, z - h - g, z + h + g)
        k.box(m, x - h - g, 0.61, x + h + g, y1 + 0.001, z - w - g, z + w + g)
    top = 0.03 + 3 * FL
    k.cyl(K.mat("hop_piste", rgb(60, 66, 74)), 0.38, 1.15, top + 0.004, top + 0.03, 0.22, 0.22, 40)
    k.text(K.mat("hop_h", rgb(240, 240, 240), emit=0.8), "H", 0.38, 1.15, top + 0.032, 0.24, face="top", extrude=0.002)
    k.box(K.mat("hop_auvent", rgb(90, 130, 160), metal=0.5, rough=0.3), 0.64, 0.66, 0.96, 1.52, 0.03 + 1.15 * FL, 0.03 + 1.3 * FL)
    k.box(K.mat("hop_hall", rgb(255, 214, 150), emit=2.0), 0.68, 0.7, 0.92, 1.3, 0.03, 0.03 + 1.1 * FL)


def solaire():
    M = R.palette()
    cell = pbr("cellule", rgb(16, 44, 120), 0.35, 0.2, wear=0, grime=0.35, coat=0.25, bump=0, hue2=rgb(8, 18, 54))
    S = Shape()
    for (x, y, s) in ((0, 0, 1.0), (1.9, 1.9, 0.82)):
        S.xf = Matrix.Translation((x, y, 0)) @ Matrix.Scale(s, 4)
        S.lathe(M["sombre"], (0, 0, 0), (0, 0, 1), [(0, 0), (0.55, 0), (0.55, 0.12), (0.3, 0.22), (0, 0.22)])
        S.cyl(M["acier"], (0, 0, 0.1), (0, 0, 1.5), 0.13)
        S.cyl(M["canon"], (-0.45, 0, 1.55), (0.45, 0, 1.55), 0.17)
        S.xf = S.xf @ Matrix.Translation((0, 0, 1.62)) @ Matrix.Rotation(math.radians(38), 4, "X")
        S.box(M["acier"], (0, 0, 0.12), (3.5, 2.5, 0.07))
        for i in range(3):
            S.box(M["sombre"], (-1.1 + i * 1.1, 0, 0.02), (0.1, 2.3, 0.14))
        for i in range(6):
            for j in range(4):
                S.box(cell, (-1.43 + i * 0.572, -0.9 + j * 0.6, 0.165), (0.53, 0.555, 0.03))
        for i in range(6):
            for dx in (-0.12, 0.12):
                S.box(M["acier"], (-1.43 + i * 0.572 + dx, 0, 0.182), (0.014, 2.36, 0.004))
    S.xf = Matrix.Identity(4)
    return dict(obs=S.build(0.015), view=(0.8, -1.3, 0.5))


def steam(S, c, r, h, seed):
    """Panache de vapeur volumétrique au-dessus d'une tour."""
    m = bpy.data.materials.new("plume_vapeur%d" % seed)
    if m.node_tree is None:
        m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    N, L = nt.nodes.new, nt.links.new
    out, vol, tc = N("ShaderNodeOutputMaterial"), N("ShaderNodeVolumePrincipled"), N("ShaderNodeTexCoord")
    n = N("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value, n.inputs["Detail"].default_value = 2.6, 6
    mp = N("ShaderNodeMapping")
    mp.inputs["Location"].default_value = (seed * 3.1, 0, 0)
    L(tc.outputs["Object"], mp.inputs["Vector"])
    L(mp.outputs["Vector"], n.inputs["Vector"])
    gen = N("ShaderNodeSeparateXYZ")
    L(tc.outputs["Generated"], gen.inputs[0])
    d = N("ShaderNodeMapRange")
    d.inputs["From Min"].default_value, d.inputs["From Max"].default_value = 0.42, 0.62
    d.inputs["To Max"].default_value = 26.0
    L(n.outputs["Fac"], d.inputs["Value"])
    f = N("ShaderNodeMapRange")
    f.inputs["From Min"].default_value, f.inputs["From Max"].default_value = 1.0, 0.35
    L(gen.outputs["Z"], f.inputs["Value"])
    mu = N("ShaderNodeMath")
    mu.operation = "MULTIPLY"
    L(d.outputs["Result"], mu.inputs[0])
    rad = N("ShaderNodeVectorMath")        # bords du panache dissous
    rad.operation = "DISTANCE"
    flat = N("ShaderNodeCombineXYZ")
    L(gen.outputs["X"], flat.inputs["X"])
    L(gen.outputs["Y"], flat.inputs["Y"])
    rad.inputs[1].default_value = (0.5, 0.5, 0)
    L(flat.outputs[0], rad.inputs[0])
    soft = N("ShaderNodeMapRange")
    soft.inputs["From Min"].default_value, soft.inputs["From Max"].default_value = 0.46, 0.2
    L(rad.outputs["Value"], soft.inputs["Value"])
    both = N("ShaderNodeMath")
    both.operation = "MULTIPLY"
    L(soft.outputs["Result"], both.inputs[0])
    L(f.outputs["Result"], both.inputs[1])
    L(both.outputs[0], mu.inputs[1])
    L(mu.outputs[0], vol.inputs["Density"])
    vol.inputs["Color"].default_value = (0.95, 0.96, 0.98, 1)
    vol.inputs["Emission Strength"].default_value = 0.0
    em = N("ShaderNodeMath")
    em.operation = "MULTIPLY"
    em.inputs[1].default_value = 0.035
    L(mu.outputs[0], em.inputs[0])
    L(em.outputs[0], vol.inputs["Emission Strength"])
    vol.inputs["Emission Color"].default_value = (0.75, 0.82, 0.92, 1)
    L(vol.outputs[0], out.inputs["Volume"])
    x, y, z = c
    S.lathe(m, c, (0.12, 0, 1), [(0, 0), (r * 0.9, 0), (r * 1.05, h * 0.3), (r * 1.5, h * 0.7), (r * 1.2, h), (0, h * 1.1)], seg=32)


def fission():
    M = R.palette()
    S = Shape()
    S.box(M["pierre"], (0, 0, -0.1), (5.4, 4.2, 0.2))
    for i, (x, y) in enumerate(((-1.2, 0.9), (1.35, 1.0))):
        prof = [(1.2, 0.35), (1.0, 1.0), (0.84, 1.8), (0.79, 2.4), (0.82, 3.0), (0.92, 3.5), (0.86, 3.52), (0.74, 2.5), (0.95, 0.9), (1.1, 0.36), (1.2, 0.35)]
        S.lathe(M["beton"], (x, y, 0), (0, 0, 1), prof, seg=96)
        for q in range(28):
            a = 2 * math.pi * q / 28
            b = a + 2 * math.pi / 56
            for e in (b, a - 2 * math.pi / 56):
                S.cyl(M["beton"], (x + 1.25 * math.cos(a), y + 1.25 * math.sin(a), 0), (x + 1.16 * math.cos(e), y + 1.16 * math.sin(e), 0.4), 0.03, seg=8)
        S.lathe(M["rouge"], (x, y, 0), (0, 0, 1), [(0.885, 3.2), (0.935, 3.22), (0.965, 3.42), (0.92, 3.44)], seg=96)
        for q in range(8):
            a = 2 * math.pi * q / 8
            S.sphere(M["rougelum"], (x + 0.96 * math.cos(a), y + 0.96 * math.sin(a), 3.34), 0.035, seg=12)
        steam(S, (x, y, 3.3), 0.72, 1.5, i + 1)
    # Réacteur : cylindre, dôme, anneau lumineux, turbines.
    S.lathe(M["blanc"], (-0.3, -0.9, 0), (0, 0, 1), [(0.92, 0), (0.92, 1.15), (0.96, 1.16), (0.96, 1.24), (0.9, 1.25), (0.82, 1.55), (0.6, 1.82), (0.3, 1.97), (0.0, 2.0)], seg=72)
    S.lathe(M["cyan"], (-0.3, -0.9, 0), (0, 0, 1), [(0.925, 0.86), (0.94, 0.88), (0.94, 0.94), (0.925, 0.96)], seg=72)
    for q in range(12):
        a = 2 * math.pi * q / 12
        S.box(M["acier"], (-0.3 + 0.95 * math.cos(a), -0.9 + 0.95 * math.sin(a), 0.42), (0.06, 0.1, 0.84), rz=math.degrees(a))
    S.box(M["acier"], (1.65, -1.05, 0.4), (1.5, 1.3, 0.8))
    for q in range(5):
        S.box(M["sombre"], (1.05 + q * 0.3, -1.05, 0.84), (0.12, 1.1, 0.12))
        S.box(M["feu"], (1.05 + q * 0.3, -1.71, 0.42), (0.16, 0.03, 0.2))
    for y in (-1.25, -0.8):
        S.tube(M["cuivre"], [(0.5, y, 0.5), (0.8, y, 0.5), (0.95, y, 0.5)], 0.09)
    return dict(obs=S.build(0.015), view=(0.6, -1.3, 0.5), fill=0.8)


def fusion():
    """Tokamak : bobines en D autour d'un anneau de plasma."""
    M = R.palette()
    S = Shape()
    S.lathe(M["sombre"], (0, 0, -1.55), (0, 0, 1), [(0, 0), (2.75, 0), (2.75, 0.14), (2.5, 0.26), (2.5, 0.34), (0, 0.34)], seg=96)
    S.torus(M["acier"], (0, 0, -1.2), (0, 0, 1), 2.25, 0.1)
    pl = glow("plasma_coeur", (1.0, 0.36, 0.82), 9)
    S.torus(pl, (0, 0, 0), (0, 0, 1), 1.42, 0.3, seg=96, flat=1.25)
    S.torus(glass("champ_plasma", (0.8, 0.2, 1.0), alpha=0.06, rim=0.5, emit=3.0), (0, 0, 0), (0, 0, 1), 1.42, 0.47, seg=96, flat=1.25)
    S.lathe(M["cuivre"], (0, 0, 0), (0, 0, 1), [(0.36, -1.3), (0.36, 1.3)], seg=48)
    for i in range(14):
        S.torus(M["laiton"], (0, 0, -1.2 + i * 0.185), (0, 0, 1), 0.36, 0.06, seg=48, seg2=10)
    for i in range(12):
        a = 2 * math.pi * (i + 0.5) / 12
        S.xf = Matrix.Rotation(a, 4, "Z")
        out, inn = [], []
        for k in range(33):
            t = -math.pi / 2 + math.pi * k / 32
            out.append((1.35 + 1.05 * math.cos(t), 1.32 * math.sin(t)))
            inn.append((1.35 + 0.76 * math.cos(t), 1.02 * math.sin(t)))
        pts = out + [(0.52, 1.32), (0.52, -1.32)]
        hole = inn + [(0.78, 1.02), (0.78, -1.02)]
        n = len(pts)
        w = 0.13
        vs = [(x, -w, z) for x, z in pts] + [(x, -w, z) for x, z in hole] + [(x, w, z) for x, z in pts] + [(x, w, z) for x, z in hole]
        fs = []
        for k in range(n):
            j = (k + 1) % n
            fs += [(k, j, n + j, n + k), (2 * n + k, 3 * n + k, 3 * n + j, 2 * n + j), (k, 2 * n + k, 2 * n + j, j), (n + k, n + j, 3 * n + j, 3 * n + k)]
        S.mesh(M["acier"], vs, fs)
        S.box(M["bleu"], (2.42, 0, 0), (0.16, 0.34, 0.9))
        S.box(M["cyan"], (2.51, 0, 0.2), (0.02, 0.12, 0.2))
        S.cyl(M["canon"], (2.0, 0, -1.3), (2.0, 0, -0.8), 0.07)
    S.xf = Matrix.Identity(4)
    S.lathe(M["acier"], (0, 0, 1.3), (0, 0, 1), [(0, 0.28), (0.3, 0.28), (0.75, 0.1), (0.8, 0), (0.0, 0)], seg=64)
    return dict(obs=S.build(0.02), view=(0.4, -1.3, 0.72))


def loisirs():
    """Stade ovale éclairé : gradins, pelouse, toit en couronne et projecteurs."""
    M = R.palette()
    S = Shape()
    grass = pbr("pelouse", (0.10, 0.42, 0.06), 0.8, 0, wear=0, grime=0.3, bump=0.1, scale=2)
    seats = pbr("sieges", rgb(40, 96, 168), 0.5, 0, wear=0, grime=0.5, scale=6)
    E = Matrix.Diagonal((1.3, 1, 1, 1))
    S.xf = E
    S.lathe(M["pierre"], (0, 0, 0), (0, 0, 1), [(0, -0.16), (2.5, -0.16), (2.5, 0), (0, 0)], seg=96)
    S.lathe(M["blanc"], (0, 0, 0), (0, 0, 1), [(2.05, 0), (2.3, 0.95), (2.3, 1.1), (2.18, 1.12)], seg=96)
    prof = []
    for i in range(9):
        r0, z0 = 1.22 + i * 0.108, 0.16 + i * 0.112
        prof += [(r0, z0), (r0 + 0.108, z0)]
    S.lathe(seats, (0, 0, 0), (0, 0, 1), [(1.22, 0)] + prof + [(2.19, 1.12)], seg=96)
    S.lathe(grass, (0, 0, 0), (0, 0, 1), [(0, 0.03), (1.22, 0.03)], seg=96)
    for i in range(28):                        # façade nervurée
        a = 2 * math.pi * i / 28
        c, s = math.cos(a), math.sin(a)
        S.cyl(M["acier"], (2.1 * c, 2.1 * s, 0), (2.4 * c, 2.4 * s, 1.2), 0.045, seg=10)
        S.cyl(M["acier"], (2.4 * c, 2.4 * s, 1.2), (1.75 * c, 1.75 * s, 1.5), 0.03, seg=10)
    S.lathe(M["acier"], (0, 0, 0), (0, 0, 1), [(2.46, 1.2), (2.46, 1.26), (1.72, 1.54), (1.7, 1.48), (2.4, 1.2)], seg=96)
    S.lathe(M["blanclum"], (0, 0, 0), (0, 0, 1), [(1.705, 1.46), (1.76, 1.455)], seg=96)
    S.lathe(M["feu"], (0, 0, 0), (0, 0, 1), [(2.13, 0.2), (2.16, 0.34)], seg=96)
    S.xf = Matrix.Identity(4)
    w = glow("lignes", (0.9, 1.0, 0.9), 0.9)
    for (x, y, sx, sy) in ((0, 0, 0.03, 1.5), (-1.05, 0, 0.03, 1.5), (1.05, 0, 0.03, 1.5), (0, 0.75, 2.1, 0.03), (0, -0.75, 2.1, 0.03),
                           (0.82, 0, 0.03, 0.7), (-0.82, 0, 0.03, 0.7)):
        S.box(w, (x, y, 0.035), (sx, sy, 0.012))
    S.torus(w, (0, 0, 0.035), (0, 0, 1), 0.26, 0.014, seg2=8)
    for x, y in ((-2.75, -1.6), (2.75, -1.6), (-2.75, 1.6), (2.75, 1.6)):
        S.cyl(M["acier"], (x, y, -0.1), (x, y, 2.3), 0.07, 0.05)
        S.xf = Matrix.Translation((x, y, 2.45)) @ Matrix.Rotation(math.atan2(-y, -x) + math.pi / 2, 4, "Z") @ Matrix.Rotation(math.radians(28), 4, "X")
        S.box(M["sombre"], (0, 0, 0), (0.8, 0.1, 0.5))
        for i in range(4):
            for j in range(2):
                S.cyl(M["blanclum"], (-0.28 + i * 0.19, -0.04, -0.11 + j * 0.22), (-0.28 + i * 0.19, -0.075, -0.11 + j * 0.22), 0.07, seg=16)
        S.xf = Matrix.Identity(4)
    return dict(obs=S.build(0.012), view=(0.45, -1.3, 1.0))


# ---------------------------------------------------------------- Vie et santé

def restauration():
    M = R.palette()
    S = Shape()
    S.lathe(M["acier"], (0, 0, 0), (0, 0, 1), [(0, 0), (1.95, 0.02), (2.25, 0.16), (2.3, 0.16), (2.3, 0.2), (2.2, 0.21), (1.92, 0.09), (0, 0.07)], seg=96)
    S.lathe(M["blanc"], (0, 0, 0.08), (0, 0, 1), [(0, 0), (1.2, 0), (1.65, 0.16), (1.66, 0.2), (1.2, 0.07), (0, 0.06)], seg=96)
    S.lathe(M["chrome"], (0, 0, 0.2), (0, 0, 1), [(1.42, 0), (1.5, 0.02), (1.5, 0.07), (1.4, 0.1), (1.38, 0.3), (1.3, 0.62), (1.1, 0.95), (0.8, 1.2), (0.42, 1.34), (0, 1.38)], seg=128)
    S.lathe(M["or"], (0, 0, 0.2), (0, 0, 1), [(1.405, 0.1), (1.43, 0.13), (1.4, 0.18)], seg=128)
    S.lathe(M["or"], (0, 0, 1.56), (0, 0, 1), [(0.22, 0), (0.1, 0.06), (0.07, 0.16), (0.16, 0.24), (0.2, 0.36), (0.14, 0.47), (0, 0.5)], seg=48)
    # Couverts posés devant le plateau.
    S.xf = Matrix.Translation((1.0, -2.25, 0.05)) @ Matrix.Rotation(math.radians(14), 4, "Z")
    S.prism(M["acier"], [(-1.5, -0.07), (0.2, -0.05), (0.2, 0.05), (-1.5, 0.07)], 0, 0.07)
    S.prism(M["chrome"], [(0.2, -0.1), (1.5, -0.12), (1.72, 0.04), (1.6, 0.1), (0.2, 0.08)], 0.01, 0.05)
    S.xf = Matrix.Translation((-0.6, -2.7, 0.05)) @ Matrix.Rotation(math.radians(14), 4, "Z")
    S.prism(M["acier"], [(-1.5, -0.07), (0.3, -0.045), (0.3, 0.045), (-1.5, 0.07)], 0, 0.07)
    S.prism(M["chrome"], [(0.3, -0.05), (0.6, -0.19), (0.95, -0.19), (0.95, 0.19), (0.6, 0.19), (0.3, 0.05)], 0.01, 0.06)
    for i in range(4):
        S.box(M["chrome"], (1.25, -0.16 + i * 0.107, 0.035), (0.65, 0.05, 0.045))
    S.xf = Matrix.Identity(4)
    return dict(obs=S.build(0.02), view=(0.35, -1.3, 0.6))


def plant(S, mats, c, s, rnd):
    """Salade : rosette de feuilles courbes."""
    for layer, (n, tilt, ln) in enumerate(((9, 28, 1.0), (8, 50, 0.85), (6, 72, 0.6))):
        for i in range(n):
            a = 2 * math.pi * (i + rnd.random() * 0.5 + layer * 0.3) / n
            el = math.radians(tilt + rnd.uniform(-8, 8))
            L = s * ln * rnd.uniform(0.85, 1.12)
            vs, fs = [], []
            for k in range(6):
                t = k / 5
                r = L * t * math.cos(el * (1 - 0.35 * t))
                z = L * t * math.sin(el) * (1 - 0.35 * t * t) + 0.02
                w = L * 0.34 * math.sin(math.pi * min(1, 0.12 + t * 0.88) ** 0.8) + 0.004
                for q in (-1, -0.5, 0, 0.5, 1):
                    wz = -0.05 * L * (1 - abs(q)) + 0.03 * L * math.sin(q * 7 + k * 2)
                    x, y = r, w * q
                    vs.append((c[0] + x * math.cos(a) - y * math.sin(a), c[1] + x * math.sin(a) + y * math.cos(a), c[2] + z + wz))
            for k in range(5):
                for q in range(4):
                    p = k * 5 + q
                    fs.append((p, p + 1, p + 6, p + 5))
            S.mesh(mats[(i + layer) % len(mats)], vs, fs)


def hydroponie():
    M = R.palette()
    rnd = random.Random(4)
    leaf = []
    for i, c in enumerate(((0.10, 0.36, 0.04), (0.20, 0.50, 0.07), (0.06, 0.26, 0.05))):
        m = pbr("feuille%d" % i, c, 0.42, 0, wear=0, grime=0.5, scale=3, bump=0.3)
        next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Subsurface Weight"].default_value = 0.2
        leaf.append(m)
    led = glow("led_culture", (1.0, 0.50, 0.86), 7)
    S = Shape()
    for x in (-1.75, 1.75):
        for y in (-0.55, 0.55):
            S.box(M["acier"], (x, y, 1.7), (0.11, 0.11, 3.5))
    S.box(M["sombre"], (0, 0, 0.0), (3.8, 1.4, 0.16))
    for lv in range(3):
        z = 0.22 + lv * 1.12
        S.box(M["blanc"], (0, 0, z), (3.4, 1.25, 0.2))
        S.box(M["noir"], (0, 0, z + 0.1), (3.2, 1.05, 0.03))
        S.box(M["sombre"], (0, 0, z + 0.98), (3.4, 1.0, 0.07))
        for y in (-0.3, 0.3):
            S.box(led, (0, y, z + 0.935), (3.1, 0.08, 0.03))
        S.box(M["cyan"], (-1.4, -0.64, z), (0.3, 0.02, 0.05))
        for i in range(5):
            for y in (-0.28, 0.3):
                plant(S, leaf, (-1.3 + i * 0.65, y, z + 0.11), 0.46 + 0.08 * rnd.random(), rnd)
    S.box(M["acier"], (0, 0, 3.42), (3.7, 1.3, 0.1))
    S.tube(M["bleu"], [(1.95, -0.3, 0.2), (1.98, -0.3, 1.2), (1.98, -0.3, 2.6)], 0.06)
    return dict(obs=S.build(0.012), view=(0.5, -1.3, 0.38))


def genetique():
    M = R.palette()
    S = Shape()
    cols = [glow("base%d" % i, c, 1.6) for i, c in enumerate(((1.0, 0.16, 0.10), (0.10, 0.5, 1.0), (1.0, 0.6, 0.08), (0.12, 0.9, 0.35)))]
    H, T = 4.6, 1.55
    a, b = [], []
    for i in range(61):
        t = i / 60
        an = 2 * math.pi * T * t
        a.append((0.82 * math.cos(an), 0.82 * math.sin(an), -H / 2 + H * t))
        b.append((0.82 * math.cos(an + 2.5), 0.82 * math.sin(an + 2.5), -H / 2 + H * t))
    S.tube(M["chrome"], a, 0.13, seg=16)
    S.tube(M["or"], b, 0.13, seg=16)
    for i in range(1, 60, 3):
        p, q = Vector(a[i]), Vector(b[i])
        mid = (p + q) / 2
        S.cyl(cols[(i // 3) % 4], p, mid, 0.062, seg=14)
        S.cyl(cols[(i // 3 + 2) % 4 if i % 2 else (i // 3 + 1) % 4], mid, q, 0.062, seg=14)
        for v, m in ((p, "chrome"), (q, "or")):
            S.sphere(M[m], v, 0.18, seg=20)
    for s in (-1, 1):
        S.lathe(M["canon"], (0, 0, s * 2.35), (0, 0, s), [(1.2, -0.05), (1.3, 0), (1.3, 0.2), (1.12, 0.3), (1.05, 0.46), (0, 0.46)], seg=72)
        S.lathe(M["cyan"], (0, 0, s * 2.35), (0, 0, s), [(1.31, 0.07), (1.31, 0.13)], seg=72)
        S.bolts(M["acier"], (0, 0, s * 2.64), (0, 0, s), 1.17, 10, r=0.05, h=0.06)
    S.lathe(glass("verre_tube", (0.75, 0.9, 1.0), alpha=0.03, rim=0.55), (0, 0, 0), (0, 0, 1), [(1.16, -2.35), (1.16, 2.35)], seg=96)
    obs = S.build(0.012)
    tilt = Matrix.Rotation(math.radians(24), 4, "Y") @ Matrix.Rotation(math.radians(8), 4, "X")
    for o in obs:
        o.matrix_world = tilt
    return dict(obs=obs, view=(0.2, -1.3, 0.2))


# ---------------------------------------------------------------- Économie et sciences

def coin(S, M, c, r=0.62, rx=0.0, rz=0.0, face=False):
    mt = Matrix.Translation(Vector(c)) @ Matrix.Rotation(math.radians(rz), 4, "Z") @ Matrix.Rotation(math.radians(rx), 4, "X")
    S.xf = mt
    h = 0.13
    S.lathe(M["or"], (0, 0, 0), (0, 0, 1), [(0, 0.02), (r * 0.8, 0.02), (r * 0.84, 0), (r * 0.97, 0), (r, 0.025), (r, h - 0.025), (r * 0.97, h), (r * 0.84, h), (r * 0.8, h - 0.035), (0, h - 0.035)], seg=64)
    S.xf = Matrix.Identity(4)
    if face:
        text(S, M["or"], "€", r * 1.25, mt @ Matrix.Translation((0, 0, h - 0.03)), 0.035)


def stack(S, M, x, y, n, rnd, r=0.62):
    for i in range(n):
        coin(S, M, (x + rnd.uniform(-0.04, 0.04), y + rnd.uniform(-0.04, 0.04), i * 0.135), r, rz=rnd.uniform(-30, 30), face=i == n - 1)


def marble_base(S, M, w, d, z=-0.28, h=0.26):
    S.box(M["pierre"], (0, 0, z + h / 2), (w, d, h))
    S.box(M["laiton"], (0, 0, z + h * 0.5), (w + 0.03, d + 0.03, 0.05))


def commerce():
    M = R.palette()
    S, rnd = Shape(), random.Random(3)
    stack(S, M, -0.75, 0.35, 8, rnd)
    stack(S, M, 0.62, 0.6, 5, rnd)
    stack(S, M, 0.05, -0.75, 3, rnd)
    coin(S, M, (1.42, -0.62, 0.6), 0.62, rx=76, rz=24, face=True)
    coin(S, M, (-1.35, -0.95, 0), rz=20, face=True)
    return dict(obs=S.build(0.008), view=(0.3, -1.3, 0.62))


def ingot(S, M, c, rz=0.0):
    S.xf = Matrix.Translation(Vector(c)) @ Matrix.Rotation(math.radians(rz), 4, "Z")
    a, b, h = (0.95, 0.40), (0.82, 0.28), 0.42
    vs = [(sx * a[0], sy * a[1], 0) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))] + [(sx * b[0], sy * b[1], h) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    S.mesh(M["or"], vs, [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    S.box(M["laiton"], (0, 0, h), (0.9, 0.28, 0.02))
    S.xf = Matrix.Identity(4)


def finance():
    M = R.palette()
    S, rnd = Shape(), random.Random(5)
    for j in range(3):
        ingot(S, M, (0, -0.86 + j * 0.86, 0))
    for j in range(2):
        ingot(S, M, (0, -0.43 + j * 0.86, 0.43))
    ingot(S, M, (0, 0, 0.86))
    stack(S, M, 1.65, -0.75, 4, rnd, 0.55)
    stack(S, M, 1.7, 0.45, 7, rnd, 0.55)
    coin(S, M, (-0.35, -1.72, 0), 0.55, rz=15, face=True)
    coin(S, M, (0.75, -1.75, 0), 0.55, rz=-20, face=True)
    return dict(obs=S.build(0.035), view=(0.75, -1.3, 0.62))


def bourse():
    M = R.palette()
    S, rnd = Shape(), random.Random(5)
    marble_base(S, M, 5.0, 1.9)
    hs = (0.9, 1.5, 1.25, 2.2, 3.1)
    xs = [-1.9 + i * 0.95 for i in range(5)]
    for x, h in zip(xs, hs):
        S.box(M["or"], (x, 0.1, h / 2), (0.62, 0.62, h))
        S.box(M["laiton"], (x, 0.1, 0.08), (0.74, 0.74, 0.16))
        S.box(M["laiton"], (x, 0.1, h), (0.7, 0.7, 0.09))
    pts = [(x, -0.42, h + 0.42) for x, h in zip(xs, hs)]
    line = glow("courbe", (0.30, 0.95, 1.0), 4.0)
    S.tube(line, pts, 0.06, smooth=False)
    for p in pts[:-1]:
        S.sphere(M["chrome"], p, 0.13)
    d = (Vector(pts[-1]) - Vector(pts[-2])).normalized()
    S.cyl(line, pts[-1], Vector(pts[-1]) + d * 0.55, 0.24, 0.0)
    for x in (-1.5, -0.2, 1.1):
        coin(S, M, (x, -0.65, 0), 0.4, face=True, rz=rnd.uniform(-20, 20))
    return dict(obs=S.build(0.03), view=(0.45, -1.3, 0.35))


def sciences():
    """Microscope de laboratoire et fiole."""
    M = R.palette()
    S = Shape()
    S.prism(M["sombre"], [(-0.9, -1.1), (0.9, -1.1), (0.9, 1.0), (0.55, 1.35), (-0.55, 1.35), (-0.9, 1.0)], 0, 0.26)
    S.prism(M["acier"], [(-0.75, -0.95), (0.75, -0.95), (0.75, 0.85), (-0.75, 0.85)], 0.24, 0.31)
    # Bras en arc (extrudé en x), vu de côté grâce à l'angle de caméra.
    out = [(0.65, 0.3), (1.2, 0.3), (1.35, 1.1), (1.3, 2.0), (0.95, 2.75), (0.4, 3.2), (-0.1, 3.3), (-0.15, 2.85), (0.3, 2.7), (0.65, 2.3), (0.85, 1.7), (0.85, 1.0)]
    S.prism(M["blanc"], out, -0.24, 0.24, plane="yz")
    S.box(M["canon"], (0, -0.25, 1.22), (1.35, 1.2, 0.12))                                # platine
    S.box(glass("verre_lame", (0.6, 0.9, 1.0), alpha=0.5), (0, -0.3, 1.3), (0.9, 0.3, 0.03))
    S.cyl(M["cyan"], (0, -0.3, 1.31), (0, -0.3, 1.33), 0.1)
    S.lathe(M["acier"], (0, -0.3, 0.3), (0, 0, 1), [(0.38, 0), (0.36, 0.25), (0.22, 0.45), (0.2, 0.8)], seg=48)
    S.cyl(M["blanclum"], (0, -0.3, 0.7), (0, -0.3, 1.0), 0.12)
    S.lathe(M["canon"], (0, -0.3, 2.35), (0, 0, 1), [(0, -0.14), (0.4, -0.14), (0.46, 0), (0.4, 0.16), (0, 0.16)], seg=48)
    for a, ln in ((0, 0.72), (125, 0.5), (235, 0.42)):
        x, y = 0.2 * math.sin(math.radians(a)), -0.3 - 0.2 * math.cos(math.radians(a)) + 0.2
        e = (x * 2.4, -0.3 + (y + 0.3) * 1.8 if a else -0.3, 2.3 - ln)
        S.cyl(M["chrome"], (x, y, 2.3), e, 0.16, 0.1)
        S.cyl(M["or"], Vector((x, y, 2.3)).lerp(Vector(e), 0.45), Vector((x, y, 2.3)).lerp(Vector(e), 0.58), 0.165)
    S.lathe(M["blanc"], (0, -0.3, 2.45), (0, 0, 1), [(0.3, 0), (0.34, 0.1), (0.34, 0.9), (0.28, 1.0), (0, 1.0)], seg=48)
    for s in (-1, 1):                                                                      # oculaires
        S.cyl(M["sombre"], (s * 0.17, -0.35, 3.25), (s * 0.24, -1.15, 3.78), 0.15)
        S.cyl(M["noir"], (s * 0.24, -1.12, 3.76), (s * 0.255, -1.35, 3.91), 0.19)
        S.cyl(M["optique"], (s * 0.255, -1.35, 3.91), (s * 0.2555, -1.355, 3.914), 0.13)
    for s in (-1, 1):
        S.lathe(M["canon"], (s * 0.24, 1.05, 1.15), (s, 0, 0), [(0.36, 0), (0.36, 0.16), (0.3, 0.2), (0.22, 0.2), (0.22, 0.34), (0, 0.34)], seg=40)
    # Fiole au liquide lumineux.
    x, y = 1.75, -0.6
    S.lathe(glow("liquide", (0.06, 0.75, 0.85), 1.3), (x, y, 0.03), (0, 0, 1), [(0, 0), (0.6, 0), (0.64, 0.06), (0.4, 0.62), (0, 0.62)], seg=48)
    S.lathe(glass("verre_fiole", (0.8, 0.95, 1.0), alpha=0.12, rim=0.8), (x, y, 0), (0, 0, 1), [(0, 0), (0.66, 0), (0.7, 0.08), (0.2, 1.15), (0.2, 1.6), (0.26, 1.64)], seg=64)
    obs = S.build(0.025)
    return dict(obs=obs, view=(1.3, -0.9, 0.4))


# ---------------------------------------------------------------- Industrie

def arm(S, M, base, yaw, a1, a2, a3, s=1.0, paint="orange", tool=None):
    """Bras robotisé à trois articulations ; renvoie la position de l'outil."""
    W = Matrix.Translation(Vector(base)) @ Matrix.Rotation(math.radians(yaw), 4, "Z") @ Matrix.Scale(s, 4)
    S.xf = W
    S.lathe(M["sombre"], (0, 0, 0), (0, 0, 1), [(0, 0), (0.72, 0), (0.72, 0.14), (0.6, 0.2), (0, 0.2)], seg=48)
    S.bolts(M["acier"], (0, 0, 0.14), (0, 0, 1), 0.66, 8, r=0.05, h=0.05)
    S.lathe(M[paint], (0, 0, 0.2), (0, 0, 1), [(0.55, 0), (0.55, 0.3), (0.46, 0.42), (0, 0.42)], seg=48)
    for q in (-1, 1):
        S.box(M[paint], (q * 0.32, 0, 0.82), (0.16, 0.56, 0.6))
        S.cyl(M["canon"], (q * 0.38, 0, 0.95), (q * 0.47, 0, 0.95), 0.25)
    p = Vector((0, 0, 0.95))

    def seg(p, ang, ln, w0, w1, m):
        d = Vector((0, -math.sin(math.radians(ang)), math.cos(math.radians(ang))))
        n = Vector((0, d.z, -d.y))
        q = p + d * ln
        pts = [p + n * w0 - d * w0 * 0.5, p - n * w0 - d * w0 * 0.5, q - n * w1 + d * w1 * 0.5, q + n * w1 + d * w1 * 0.5]
        S.prism(M[m], [(v.y, v.z) for v in pts], -0.17, 0.17, plane="yz")
        S.prism(M["sombre"], [(v.y, v.z) for v in (p.lerp(q, 0.25) + n * w0 * 0.4, p.lerp(q, 0.25) - n * w0 * 0.4, p.lerp(q, 0.75) - n * w1 * 0.4, p.lerp(q, 0.75) + n * w1 * 0.4)], -0.185, 0.185, plane="yz")
        S.cyl(M["canon"], (-0.27, q.y, q.z), (0.27, q.y, q.z), w1 * 1.25)
        S.cyl(M["acier"], (-0.3, q.y, q.z), (0.3, q.y, q.z), w1 * 0.7)
        return q
    p1 = seg(p, a1, 1.75, 0.3, 0.22, paint)
    p2 = seg(p1, a2, 1.45, 0.24, 0.16, paint)
    S.tube(M["noir"], [p + Vector((0.2, 0.2, 0.3)), p1 + Vector((0.24, 0.32, -0.3)), p1 + Vector((0.24, 0.1, 0.36)), p1.lerp(p2, 0.6) + Vector((0.2, 0, 0.3)), p2 + Vector((0.16, 0, 0.1))], 0.05)
    d = Vector((0, -math.sin(math.radians(a3)), math.cos(math.radians(a3))))
    S.cyl(M["acier"], p2, p2 + d * 0.34, 0.15)
    S.cyl(M["sombre"], p2 + d * 0.34, p2 + d * 0.46, 0.21)
    tip = p2 + d * 0.95
    if tool == "pince":
        n = Vector((0, d.z, -d.y))
        for q in (-1, 1):
            b = p2 + d * 0.46 + n * q * 0.17
            S.cyl(M["canon"], b, b + d * 0.25 + n * q * 0.12, 0.06)
            S.cyl(M["acier"], b + d * 0.25 + n * q * 0.12, b + d * 0.55 - n * q * 0.02, 0.055, 0.035)
    else:
        S.cyl(M["cuivre"], p2 + d * 0.46, p2 + d * 0.72, 0.09, 0.06)
        S.cyl(M["acier"], p2 + d * 0.72, tip, 0.045, 0.02)
    S.xf = Matrix.Identity(4)
    return W @ tip


def sparks(S, M, c, n, r, rnd, m="feu"):
    """Gerbe d'étincelles de soudure."""
    c = Vector(c)
    S.sphere(M["blanclum"], c, r * 0.09, seg=16)
    for _ in range(n):
        d = Vector((rnd.gauss(0, 1), rnd.gauss(0, 1) - 0.3, abs(rnd.gauss(0, 1)) * 0.9)).normalized()
        a, ln = rnd.uniform(0.1, 0.55) * r, rnd.uniform(0.12, 0.45) * r
        e = c + d * (a + ln) - Vector((0, 0, 0.25 * (a + ln) ** 2 / r))
        S.cyl(M[m], c + d * a, e, 0.009 * r, 0.003 * r, seg=6)


def conveyor(S, M, w=4.5, d=1.25, z=0.75):
    S.box(M["canon"], (0, 0, z - 0.14), (w, d, 0.2))
    for s in (-1, 1):
        S.box(M["jaune"], (0, s * (d / 2 + 0.05), z - 0.08), (w, 0.1, 0.3))
        for i in range(4):
            S.box(M["sombre"], (-w / 2 + 0.5 + i * (w - 1) / 3, s * (d / 2 - 0.05), (z - 0.2) / 2), (0.16, 0.12, z - 0.2))
    n = int(w / 0.2)
    for i in range(n):
        S.box(M["caout"], (-w / 2 + 0.1 + i * 0.2, 0, z), (0.185, d - 0.04, 0.06))
    S.box(M["sombre"], (0, 0, 0.03), (w + 0.3, d + 0.8, 0.08))


def hull_part(S, M, x, stage):
    """Caisse de blindé de plus en plus complète."""
    z = 0.78
    S.prism(M["vert"], [(x - 0.55, z + 0.06), (x + 0.42, z + 0.06), (x + 0.62, z + 0.22), (x + 0.36, z + 0.42), (x - 0.5, z + 0.42), (x - 0.6, z + 0.28)], -0.42, 0.42, plane="xz")
    if stage > 0:
        for s in (-1, 1):
            S.box(M["noir"], (x, s * 0.46, z + 0.14), (1.2, 0.16, 0.24))
            for i in range(4):
                S.cyl(M["acier"], (x - 0.42 + i * 0.28, s * 0.5, z + 0.12), (x - 0.42 + i * 0.28, s * 0.56, z + 0.12), 0.1, seg=20)
    if stage > 1:
        S.prism(M["vert"], [(-0.3 + x, -0.24), (0.2 + x, -0.24), (0.32 + x, 0), (0.2 + x, 0.24), (-0.3 + x, 0.24)], z + 0.42, z + 0.64)
        S.cyl(M["canon"], (x + 0.25, 0, z + 0.54), (x + 1.0, 0, z + 0.56), 0.05)


def chaines():
    """Chaîne de montage classique : tapis, pièces et portique de presse."""
    M = R.palette()
    S = Shape()
    conveyor(S, M)
    for x, st in ((-1.5, 0), (0.0, 1), (1.45, 2)):
        hull_part(S, M, x, st)
    for s in (-1, 1):
        S.box(M["jaune"], (-0.0, s * 1.0, 1.25), (0.3, 0.24, 2.5))
        S.box(M["sombre"], (0, s * 1.0, 0.12), (0.6, 0.45, 0.2))
    S.box(M["jaune"], (0, 0, 2.55), (0.5, 2.4, 0.36))
    S.box(M["sombre"], (0.26, 0, 2.55), (0.02, 1.8, 0.16))
    S.cyl(M["chrome"], (0, 0, 1.75), (0, 0, 2.45), 0.13)
    S.box(M["acier"], (0, 0, 1.66), (0.8, 0.8, 0.2))
    S.sphere(M["ambre"], (0, -0.95, 2.82), 0.1)
    return dict(obs=S.build(0.02), view=(0.55, -1.3, 0.6))


def robotique():
    M = R.palette()
    S = Shape()
    arm(S, M, (0, 0, 0), 62, -22, 78, 150, tool="pince")
    return dict(obs=S.build(0.025), view=(0.75, -1.3, 0.35))


def automatisation():
    """Même chaîne, sans ouvriers : deux robots soudeurs en plein travail."""
    M = R.palette()
    rnd = random.Random(8)
    S = Shape()
    conveyor(S, M)
    for x, st in ((-1.5, 1), (0.0, 2), (1.5, 2)):
        hull_part(S, M, x, st)
    t = arm(S, M, (-1.15, 1.35, 0.05), -30, -8, 82, 150, s=0.92)
    sparks(S, M, t, 60, 1.1, rnd)
    t = arm(S, M, (1.2, 1.35, 0.05), 24, -14, 80, 150, s=0.92)
    sparks(S, M, t, 60, 1.1, rnd)
    return dict(obs=S.build(0.02), view=(0.3, -1.3, 0.6))


def nanofabrication():
    """Molécule de carbone assemblée au-dessus d'une galette de silicium par des micro-pointes."""
    M = R.palette()
    S = Shape()
    wafer = pbr("galette", rgb(70, 84, 120), 0.1, 1.0, wear=0, grime=0.3, coat=1.0, bump=0)
    chip = pbr("puce", rgb(120, 90, 170), 0.15, 1.0, wear=0, grime=0.5, scale=3, bump=0, hue2=rgb(40, 110, 130))
    S.lathe(M["sombre"], (0, 0, -0.35), (0, 0, 1), [(0, 0), (2.35, 0), (2.45, 0.1), (2.45, 0.24), (2.2, 0.32), (0, 0.32)], seg=96)
    S.cyl(wafer, (0, 0, -0.03), (0, 0, 0.05), 2.1, seg=96)
    for i in range(-6, 7):
        for j in range(-6, 7):
            if math.hypot(i, j) * 0.3 < 1.85:
                S.box(chip, (i * 0.3, j * 0.3, 0.055), (0.26, 0.26, 0.02))
    b = bmesh.new()
    bmesh.ops.create_icosphere(b, subdivisions=1, radius=1.0)
    pts = []
    for e in b.edges:
        p, q = e.verts[0].co, e.verts[1].co
        pts += [p.lerp(q, 1 / 3), p.lerp(q, 2 / 3)]
    b.free()
    c = Vector((0, 0, 1.75))
    pts = [c + p.normalized() * 1.12 for p in pts]
    ln = min((p - q).length for p in pts[:1] for q in pts if p is not q)
    for i, p in enumerate(pts):
        S.sphere(M["chrome"], p, 0.14, seg=24)
        for q in pts[i + 1:]:
            if (p - q).length < ln * 1.25:
                S.cyl(M["or"], p, q, 0.05, seg=12)
    S.sphere(glow("noyau_nano", (0.10, 0.72, 0.85), 5), c, 0.42)
    S.sphere(glass("champ_nano", (0.2, 0.8, 0.9), alpha=0.0, rim=0.3, emit=0.8), c, 0.95)
    S.lathe(R.plume("plume_nano", (0.1, 0.65, 0.9), (0.4, 0.95, 1.0), 2.2, axis=2, y0=0.05, y1=1.5, power=1.0), (0, 0, 0.08), (0, 0, 1), [(0.75, 0), (0.2, 1.3)], seg=48)
    for a in (35, 155, 275):
        d = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
        S.box(M["blanc"], d * 2.2 + Vector((0, 0, 0.3)), (0.5, 0.5, 0.62), rz=a)
        S.cyl(M["canon"], d * 2.2 + Vector((0, 0, 0.5)), d * 1.9 + Vector((0, 0, 1.75)), 0.12)
        S.cyl(M["acier"], d * 1.9 + Vector((0, 0, 1.75)), d * 1.22 + Vector((0, 0, 1.75)), 0.09, 0.015)
        S.sphere(M["acier"], d * 1.9 + Vector((0, 0, 1.75)), 0.16)
    return dict(obs=S.build(0.015), view=(0.5, -1.3, 0.55))


TECHS = {
    "urbanisme": bat(1, BR.b_maisons, "maisons"),
    "habitat": bat(1.38, f_habitat, "res"),
    "architecture": bat(2, BR.b_immeubles, "immeubles"),
    "loisirs": loisirs,
    "restauration": restauration,
    "hydroponie": hydroponie,
    "medecine": bat(1.6, f_medecine, "hop"),
    "genetique": genetique,
    "solaire": solaire,
    "fission": fission,
    "fusion": fusion,
    "commerce": commerce,
    "finance": finance,
    "bourse": bourse,
    "sciences": sciences,
    "robotique": robotique,
    "chaines": chaines,
    "automatisation": automatisation,
    "nanofabrication": nanofabrication,
}
