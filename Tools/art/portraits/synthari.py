"""
Portrait synthari (« Machines dissidentes ») : androïde d'élite. Les plaques du visage sont taillées dans une tête
humaine CC0 (joints creusés, biseaux, usure), le cou, la mâchoire et les optiques sont de la mécanique apparente.
Les fonctions du début (tête humaine, bruit, courbes, maillage) servent aussi à nysseen.py et orrhun.py.
"""
import math
import os

import bpy
import numpy as np

from common import ROOT, area

PILOTE = os.path.join(ROOT, "Tools", "art", "assets", "mpfb_pilote", "pilote_mpfb.blend")


# ---------------------------------------------------------------- outils partagés

def lisse(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def maillage(nom, co, faces, mats=(), lisser=True):
    """Crée un objet à partir de tableaux numpy (faces toutes de même taille)."""
    me = bpy.data.meshes.new(nom)
    n, k = faces.shape
    me.vertices.add(len(co))
    me.vertices.foreach_set("co", np.asarray(co, np.float32).ravel())
    me.loops.add(n * k)
    me.loops.foreach_set("vertex_index", faces.astype(np.int32).ravel())
    me.polygons.add(n)
    me.polygons.foreach_set("loop_start", np.arange(0, n * k, k, dtype=np.int32))
    me.polygons.foreach_set("use_smooth", np.full(n, lisser))
    me.update(calc_edges=True)
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new(nom, me)
    bpy.context.collection.objects.link(ob)
    return ob


def lire(ob):
    """Sommets, quads et normales d'un objet, modificateurs appliqués."""
    me = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    co = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get("co", co)
    no = np.empty(len(me.vertices) * 3, np.float32)
    me.vertex_normals.foreach_get("vector", no)
    f = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", f)
    return co.reshape(-1, 3), f.reshape(-1, 4), no.reshape(-1, 3)


def compacter(co, faces, *autres):
    """Enlève les sommets qui ne servent plus."""
    used, inv = np.unique(faces, return_inverse=True)
    return (co[used], inv.reshape(faces.shape)) + tuple(a[used] for a in autres)


def subdiviser(co, faces, niveau):
    ob = maillage("tmp", co, faces)
    m = ob.modifiers.new("s", "SUBSURF")
    m.levels = niveau
    out = lire(ob)
    bpy.data.objects.remove(ob)
    return out


def adoucir(co, faces, tours, mobile=None):
    """Lissage : chaque sommet se rapproche de la moyenne de ses voisins (les bords ouverts ne bougent pas)."""
    e = np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 3]], faces[:, [3, 0]]]), 1)
    e, nb = np.unique(e, axis=0, return_counts=True)
    fixe = np.zeros(len(co), bool)
    fixe[e[nb == 1]] = True
    if mobile is not None:
        fixe |= ~mobile
    i, j = np.concatenate([e, e[:, ::-1]]).T
    deg = np.bincount(i, minlength=len(co))[:, None]
    for _ in range(tours):
        moy = np.stack([np.bincount(i, co[j, k], len(co)) for k in range(3)], 1) / deg
        co = np.where(fixe[:, None], co, co * .4 + moy * .6)
    return co.astype(np.float32)


def attribut(ob, nom, val):
    a = ob.data.attributes.new(nom, "FLOAT", "POINT")
    a.data.foreach_set("value", np.asarray(val, np.float32))


def humain():
    """Buste humain CC0 ramené au repère du portrait (yeux à z = 0,18) : sommets et quads, plus les oreilles."""
    with bpy.data.libraries.load(PILOTE) as (_, dst):
        dst.objects = ["pilote", "pilote.body"]
    ob = dst.objects[1]
    for o in dst.objects:
        bpy.context.collection.objects.link(o)
    for m in list(ob.modifiers):
        ob.modifiers.remove(m)
    bpy.context.view_layer.update()
    me = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    co = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    names = {g.index: g.name for g in ob.vertex_groups}
    groups = {n: np.zeros(len(co), bool) for n in ("body", "ears", "joint-l-eye")}
    for v in ob.data.vertices:
        for g in v.groups:
            if names[g.group] in groups and g.weight > 0:
                groups[names[g.group]][v.index] = True
    eye = co[groups["joint-l-eye"]].mean(0)
    faces = np.array([p.vertices[:] for p in me.polygons if len(p.vertices) == 4])
    for o in list(dst.objects):
        bpy.data.objects.remove(o)
    co = (co - np.array([0, eye[1], eye[2]])) * 10.4 + np.array([0, -0.75, 0.18])
    ok = groups["body"][faces].all(1) & (co[faces][:, :, 2] > -4.8).all(1) & (np.abs(co[faces][:, :, 0]) < 4.2).all(1)
    return compacter(co.astype(np.float32), faces[ok], groups["ears"])


def _hash(ix, iy, iz, graine):
    h = (ix * 374761393 + iy * 668265263 + iz * 1274126177 + graine * 974711) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFFFF).astype(np.float32) / 0xFFFFFF


def bruit(p, graine=0):
    """Bruit de valeur lissé, entre -1 et 1."""
    i = np.floor(p).astype(np.int64)
    f = (p - i).astype(np.float32)
    f = f * f * f * (f * (f * 6 - 15) + 10)
    out = np.zeros(len(p), np.float32)
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                out += w * _hash(i[:, 0] + dx, i[:, 1] + dy, i[:, 2] + dz, graine)
    return out * 2 - 1


def fbm(p, octaves=4, graine=0):
    out, a, tot = 0, 1.0, 0
    for o in range(octaves):
        out = out + a * bruit(p * 2 ** o + o * 17.3, graine + o)
        tot += a
        a *= 0.5
    return out / tot


def courbe(pts, n=10):
    """Courbe de Catmull-Rom passant par les points."""
    p = np.array(pts, float)
    q = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    out = []
    for i in range(len(p) - 1):
        a, b, c, d = q[i:i + 4]
        t = np.linspace(0, 1, n, endpoint=False)[:, None]
        out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3))
    return np.vstack(out + [p[-1:]])


def distance(u, v, ech, ligne):
    """Distance de chaque point (u, v) à une ligne brisée ; ech corrige la largeur réelle de u."""
    best = np.full(len(u), 9.0, np.float32)
    for (ax, ay), (bx, by) in zip(ligne[:-1], ligne[1:]):
        dx, dy = (bx - ax), (by - ay)
        t = np.clip(((u - ax) * dx + (v - ay) * dy) / (dx * dx + dy * dy + 1e-9), 0, 1)
        best = np.minimum(best, np.hypot((u - ax - t * dx) * ech, v - ay - t * dy))
    return best


def dedans(u, v, poly):
    """Vrai si (u, v) est dans le polygone."""
    r = np.zeros(len(u), bool)
    for (ax, ay), (bx, by) in zip(poly, np.roll(poly, -1, 0)):
        r ^= ((ay > v) != (by > v)) & (u < (bx - ax) * (v - ay) / (by - ay + 1e-12) + ax)
    return r


class Mat:
    """Petit raccourci pour écrire un matériau en nœuds."""

    def __init__(self, nom):
        self.m = bpy.data.materials.new(nom)
        self.m.use_nodes = True
        self.t = self.m.node_tree
        self.bsdf = self.t.nodes["Principled BSDF"]
        self.out = self.t.nodes["Material Output"]

    def n(self, kind, _props=None, **inputs):
        nd = self.t.nodes.new("ShaderNode" + kind)
        for k, v in (_props or {}).items():
            setattr(nd, k, v)
        for k, v in inputs.items():
            key = int(k[1:]) if k[0] == "i" and k[1:].isdigit() else k.replace("_", " ")
            self.put(nd.inputs[key], v)
        return nd

    def put(self, sock, v):
        if hasattr(v, "links"):
            self.t.links.new(v, sock)
        elif isinstance(v, bpy.types.Node):
            self.t.links.new(v.outputs[0], sock)
        else:
            sock.default_value = v

    def set(self, **kw):
        for k, v in kw.items():
            self.put(self.bsdf.inputs[k.replace("_", " ")], v)

    def attr(self, nom):
        return self.n("Attribute", {"attribute_name": nom}).outputs["Fac"]

    def pos(self, ech=1.0, sc=(1, 1, 1)):
        c = self.n("TexCoord").outputs["Object"]
        return self.n("Mapping", Vector=c, Scale=tuple(s * ech for s in sc)).outputs[0]

    def bruit(self, ech, detail=5, rug=0.55, sc=(1, 1, 1)):
        return self.n("TexNoise", Vector=self.pos(1, sc), Scale=ech, Detail=detail, Roughness=rug).outputs[0]

    def mth(self, op, a, b=0.0, c=0.0, borne=False):
        return self.n("Math", {"operation": op, "use_clamp": borne}, i0=a, i1=b, i2=c).outputs[0]

    def plage(self, v, a, b, c=0.0, d=1.0):
        return self.n("MapRange", {"interpolation_type": "SMOOTHSTEP"}, Value=v, From_Min=a, From_Max=b, To_Min=c, To_Max=d).outputs[0]

    def mix(self, f, a, b, mode="MIX"):
        nd = self.t.nodes.new("ShaderNodeMix")
        nd.data_type, nd.blend_type = "RGBA", mode
        self.put(nd.inputs[0], f)
        for s, v in ((6, a), (7, b)):
            self.put(nd.inputs[s], v if not isinstance(v, tuple) else tuple(v[:3]) + (1,))
        return nd.outputs[2]

    def relief(self, h, force, dist=0.01, suite=None):
        nd = self.n("Bump", Height=h, Strength=force, Distance=dist)
        if suite is not None:
            self.put(nd.inputs["Normal"], suite)
        return nd.outputs[0]


def tube(nom, pts, rayon, mat, n=14, rayons=None):
    """Câble ou tige : courbe à section ronde passant par les points."""
    cu = bpy.data.curves.new(nom, "CURVE")
    cu.dimensions, cu.bevel_depth, cu.bevel_resolution, cu.use_fill_caps = "3D", rayon, 5, True
    c = courbe(pts, n)
    sp = cu.splines.new("POLY")
    sp.points.add(len(c) - 1)
    for i, (p, q) in enumerate(zip(sp.points, c)):
        p.co = (*q, 1)
        if rayons is not None:
            p.radius = float(np.interp(i / (len(c) - 1), np.linspace(0, 1, len(rayons)), rayons))
    sp.use_smooth = True
    cu.materials.append(mat)
    ob = bpy.data.objects.new(nom, cu)
    bpy.context.collection.objects.link(ob)
    return ob


def tour(nom, profil, mat, seg=96):
    """Pièce tournée : profil (rayon, z) autour de l'axe Z."""
    p = np.array(profil, float)
    a = np.linspace(0, 2 * np.pi, seg, endpoint=False)
    co = np.stack([np.outer(p[:, 0], np.cos(a)), np.outer(p[:, 0], np.sin(a)), np.repeat(p[:, 1:2], seg, 1)], -1).reshape(-1, 3)
    i, j = np.meshgrid(np.arange(len(p) - 1), np.arange(seg), indexing="ij")
    k = (j + 1) % seg
    f = np.stack([i * seg + j, i * seg + k, (i + 1) * seg + k, (i + 1) * seg + j], -1).reshape(-1, 4)
    ob = maillage(nom, co, f, [mat])
    b = ob.modifiers.new("b", "BEVEL")
    b.width, b.segments, b.angle_limit = 0.006, 3, math.radians(25)
    ob.modifiers.new("w", "WEIGHTED_NORMAL")
    return ob


# ---------------------------------------------------------------- matériaux

def mat_plaques():
    """Céramique claire (ton 1) et acier (ton 0), usés sur les arêtes, encrassés dans les joints."""
    m = Mat("Plaques")
    ton, joint = m.attr("ton"), m.attr("joint")
    gros, fin = m.bruit(2.2, 6), m.bruit(26, 6, 0.65)
    brosse = m.bruit(9, 4, 0.6, (1, 1, 22))
    ray = m.n("TexVoronoi", {"feature": "DISTANCE_TO_EDGE"}, Vector=m.pos(1, (1.0, 1.0, 0.16)), Scale=5.5, Randomness=1.0).outputs[0]
    rayure = m.mth("MULTIPLY", m.plage(ray, 0.0, 0.006, 1, 0), m.plage(gros, 0.5, 0.62))
    # Arête mise à nu : près du joint, cassée par un bruit fin.
    arete = m.mth("MULTIPLY", m.plage(joint, 0.006, 0.026, 1, 0), m.plage(m.mth("ADD", m.mth("MULTIPLY", fin, 0.6), m.mth("MULTIPLY", gros, 0.6)), 0.50, 0.78))
    use = m.mth("MAXIMUM", arete, m.mth("MULTIPLY", rayure, 0.7), borne=True)
    sale = m.mth("MULTIPLY", m.plage(joint, 0.0, 0.16, 1, 0), m.plage(gros, 0.3, 0.7, 0.25, 0.8))
    coul = m.mth("MULTIPLY", m.plage(m.bruit(5, 6, 0.7, (1, 1, .12)), 0.52, 0.72), 0.45)   # coulures verticales
    sale = m.mth("MAXIMUM", sale, coul)
    ceram = m.mix(m.plage(gros, 0.35, 0.7), (0.30, 0.345, 0.41), (0.45, 0.50, 0.57))
    acier = m.mix(m.plage(gros, 0.35, 0.7), (0.055, 0.07, 0.095), (0.12, 0.145, 0.18))
    base = m.mix(ton, acier, ceram)
    # Bande peinte des dissidents, écaillée, puis éclats de céramique qui laissent voir le métal sombre.
    ecaille = m.plage(m.bruit(13, 8, 0.68), 0.40, 0.46)
    base = m.mix(m.mth("MULTIPLY", m.attr("bande"), ecaille), base, (0.02, 0.06, 0.13))
    eclat = m.mth("MULTIPLY", m.plage(m.bruit(8, 9, 0.7), 0.66, 0.68), m.plage(ton, 0.3, 0.6))
    base = m.mix(eclat, base, (0.05, 0.055, 0.065))
    base = m.mix(m.mth("MULTIPLY", sale, 0.8), base, (0.02, 0.023, 0.03))
    base = m.mix(use, base, (0.62, 0.66, 0.7))
    creux = m.plage(joint, -0.004, 0.006, 1, 0)
    base = m.mix(creux, base, (0.006, 0.007, 0.01))
    metal = m.mth("MAXIMUM", m.mth("SUBTRACT", 1.0, m.mth("MULTIPLY", ton, 0.65)), use)
    rug = m.mth("ADD", m.mth("ADD", 0.26, m.mth("MULTIPLY", brosse, 0.16)), m.mth("ADD", m.mth("MULTIPLY", sale, 0.3), m.mth("MULTIPLY", fin, 0.1)))
    m.set(Base_Color=base, Metallic=metal, Roughness=rug, Coat_Weight=m.mth("MULTIPLY", ton, 0.35), Coat_Roughness=0.12)
    h = m.mth("SUBTRACT", m.mth("MULTIPLY", fin, 0.12), m.mth("MAXIMUM", m.mth("MULTIPLY", use, 0.5), eclat))
    m.set(Normal=m.relief(h, 0.25, 0.01))
    return m.m


def mat_metal(nom, couleur, rug=0.3, metal=1.0, sale=0.5):
    m = Mat(nom)
    b = m.bruit(7, 6, 0.6)
    ao = m.n("AmbientOcclusion", {"samples": 6}, Distance=0.12).outputs["AO"]
    c = m.mix(m.plage(b, 0.4, 0.75, 0, sale), tuple(couleur), tuple(v * 0.35 for v in couleur))
    c = m.mix(m.plage(ao, 0.25, 0.85, 0.85, 0), c, (0.012, 0.012, 0.014))
    m.set(Base_Color=c, Metallic=metal, Roughness=m.mth("ADD", rug, m.mth("MULTIPLY", b, 0.2)))
    m.set(Normal=m.relief(m.bruit(40, 4), 0.12, 0.01))
    return m.m


def mat_lueur(nom, couleur, force):
    m = Mat(nom)
    m.put(m.out.inputs[0], m.n("Emission", Color=(*couleur, 1), Strength=force).outputs[0])
    return m.m


# ---------------------------------------------------------------- tête

# Joints dans le visage déroulé : u = angle autour de la tête (0 = nez), v = hauteur.
MASQUE = [(0, .86), (.22, .84), (.46, .70), (.62, .50), (.74, .28), (.86, .06), (.84, -.18), (.70, -.42), (.55, -.62), (.45, -.84), (.37, -1.05), (.34, -1.4)]
JOINTS = [
    (MASQUE, .010, .075),
    ([(.275, -.585), (.25, -.75), (.20, -.92), (.17, -1.15), (.17, -1.5)], .009, .05),          # mâchoire mobile
    ([(.135, .02), (.20, -.12), (.33, -.27), (.52, -.33), (.76, -.30)], .007, .035),             # pommette
    ([(0, .45), (.14, .47), (.34, .50), (.50, .44), (.68, .39)], .007, .035),                   # arcade
    ([(0, .86), (0, 1.1), (0, 1.5)], .010, .05),                                                # arête du crâne
    ([(1.28, .34), (1.02, .56), (.80, .82), (.62, 1.06), (.50, 1.35)], .012, .06),              # crâne
    ([(.74, .28), (.98, .30), (1.28, .34)], .010, .05),
    ([(1.30, -.22), (1.16, -.55), (.92, -.80), (.66, -1.0), (.45, -1.10)], .010, .05),           # mandibule
    ([(1.28, .34), (1.7, .42), (2.3, .45), (3.1, .4)], .012, .06),
    ([(1.75, .42), (1.5, .75), (1.3, 1.0), (1.1, 1.3)], .012, .06),
]
# Joints fins (traits gravés) et vis noyées, mêmes coordonnées.
FINS = [
    [(.20, .47), (.215, .66), (.20, .84)], [(.215, .66), (.40, .655), (.55, .59)],
    [(0, .45), (.095, .33), (.115, .12), (.135, .02)],
    [(0, -.80), (.10, -.82), (.225, -.86)], [(.05, -.82), (.055, -1.0), (.05, -1.3)],
    [(.30, -.27), (.31, -.42), (.275, -.585)],
    [(.50, -.34), (.50, -.50), (.55, -.62)],
    [(.62, .50), (.50, .44)], [(.56, .02), (.68, .06), (.86, .06)],
    [(1.05, .62), (1.5, .78)], [(.34, 1.02), (.62, 1.06)], [(.25, .86), (.34, 1.02), (.26, 1.35)],
]
VIS = [(.27, .77), (.60, .34), (.74, -.02), (.44, -.43), (.30, -.95), (.12, -.95), (.80, .60), (1.12, .42), (1.0, -.78), (1.2, -.30), (.10, .93), (.44, .93)]
FENTES = [((.96, .20 - .045 * i), (1.16 - .02 * i, .20 - .045 * i)) for i in range(4)]
OUVERTURE = [(.90, -.16), (1.14, -.14), (1.16, -.40), (.98, -.66), (.74, -.86), (.60, -.90), (.62, -.72), (.78, -.46)]


def tete(plaques, sombre):
    co, f, oreilles = humain()
    # Proportions : crâne un peu plus haut, mâchoire fine, paupières plus ouvertes, pommettes marquées.
    x, y, z = co.T.copy()
    ax = np.abs(x)
    cou = lisse(-1.15, -0.6, z)
    oeil = np.exp(-(((ax - .311) / .17) ** 2 + ((z - .18) / .11) ** 2 + ((y + .8) / .35) ** 2))
    z = z + oeil * np.sign(z - .172) * np.where(z > .172, .010, .010)
    dur = np.exp(-(((ax - .20) / .16) ** 2 + ((z - .36) / .10) ** 2)) * (y < -.3)
    z = z - dur * .055
    y = y - dur * .035
    z = np.where(z > .3, .3 + (z - .3) * 1.06, z)
    joue = np.exp(-(((ax - .50) / .16) ** 2 + ((z + .48) / .20) ** 2))
    pom = np.exp(-(((ax - .52) / .16) ** 2 + ((z + .10) / .11) ** 2)) * (y < .1)
    x = x * (1 - .05 * cou - .10 * joue * (y < 0)) + np.sign(x) * .035 * pom
    y = y - .03 * pom + .05 * joue * (y < 0)
    co = np.stack([x, y, z], 1).astype(np.float32)

    # Tête seule, coupée sous la mâchoire.
    c = co[f].mean(1)
    garde = c[:, 2] > -1.16 + np.clip(c[:, 1] + .75, 0, 2) * .42
    hco, hf = compacter(co, f[garde])
    hco, hf, hn = subdiviser(hco, hf, 5)
    x, y, z = hco.T
    r = np.hypot(x, y - .15)
    u = np.arctan2(np.abs(x), -(y - .15))
    ech = np.maximum(r, .25)
    front = lisse(.55, .9, ech)

    joint = np.full(len(x), 9.0, np.float32)
    prof = np.zeros(len(x), np.float32)
    for pts, larg, fond in JOINTS:
        d = distance(u, z, ech, courbe(pts))
        larg *= .8
        prof = np.maximum(prof, fond * lisse(larg + .006, larg - .002, d) + .007 * lisse(larg + .022, larg, d))
        joint = np.minimum(joint, d - larg)
    for pts in FINS:
        d = distance(u, z, ech, courbe(pts))
        prof = np.maximum(prof, .012 * lisse(.0055, .002, d) + .003 * lisse(.015, .004, d))
        joint = np.minimum(joint, d - .002)
    for a, b in FENTES:
        d = distance(u, z, ech, [a, b])
        prof = np.maximum(prof, .05 * lisse(.013, .008, d) + .005 * lisse(.024, .01, d))
        joint = np.minimum(joint, d - .009)
    for a, b in VIS:
        d = np.hypot((u - a) * ech, z - b)
        vis = np.maximum(lisse(.0045, .002, np.abs(d - .020)), lisse(.005, .002, np.abs((u - a) * ech * .8 + (z - b) * .6)) * (d < .017))
        prof = np.maximum(prof, .012 * vis)
        joint = np.where(d < .026, np.minimum(joint, .006 - vis * .012), joint)
    ouv = courbe(OUVERTURE + OUVERTURE[:1])
    d = distance(u, z, ech, ouv)
    ins = dedans(u, z, ouv[:-1])
    d = np.where(ins, -d, d)
    prof = np.maximum(prof, .16 * lisse(.008, -.03, d) + .012 * lisse(.05, 0, d))
    joint = np.minimum(joint, d)
    # Le masque facial est posé 2 cm au-dessus du crâne d'acier.
    mq = courbe(MASQUE)
    poly = np.vstack([mq, [(-.5, -1.4), (-.5, .86)]])
    masque = dedans(u, z, poly)
    # Conduits auditifs remplacés par un logement rond.
    do = np.hypot(y - .10, z - .02)
    cote = np.abs(x) > .45
    trou = cote & (do < .30)
    p = hco + hn * (np.where(masque, .016, 0) - prof)[:, None]
    ob = maillage("Tete", p, hf[~(trou[hf].any(1) | (d[hf] < -.028).any(1))], [plaques])
    attribut(ob, "joint", joint)
    attribut(ob, "ton", masque.astype(float))
    xb = x - .33 - .05 * z
    attribut(ob, "bande", masque * np.maximum(lisse(.066, .060, np.abs(xb)), lisse(.013, .008, np.abs(xb - .105))) * lisse(-.62, -.60, z))

    # Crâne intérieur, vu par les ouvertures.
    q = hco - hn * .20
    maillage("Interieur", q, hf[((u > .62) & (z > -.95))[hf].all(1)], [sombre])
    return co, f


def optiques(sombre, acier):
    """Yeux : globe noir laqué, iris usiné en anneaux, anneau et pupille lumineux."""
    noir = Mat("Globe")
    noir.set(Base_Color=(.006, .007, .01, 1), Roughness=.08, Coat_Weight=1.0)
    lum = mat_lueur("Optique", (.25, .62, 1.0), 7)
    blanc = mat_lueur("Pupille", (.7, .9, 1.0), 14)
    for s in (-1, 1):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=64, ring_count=32, radius=.166, location=(0, 0, 0))
        g = bpy.context.object
        bpy.ops.object.shade_smooth()
        g.data.materials.append(noir.m)
        pieces = [g]
        pieces.append(tour("Iris", [(.074, .146), (.078, .156), (.084, .156), (.088, .138)], acier))
        pieces.append(tour("Anneau", [(.050, .156), (.053, .162), (.060, .162), (.063, .154)], lum))
        pieces.append(tour("Pupille", [(.0, .1675), (.013, .1675), (.016, .163)], blanc))
        for o in pieces:
            o.rotation_euler = (math.radians(90), 0, 0)
            o.location = (s * .311, -.752, .178)


def oreille(acier, sombre, lum):
    for s in (-1, 1):
        pieces = [
            tour("Audio", [(.0, .02), (.07, .02), (.075, .05), (.13, .05), (.14, .02), (.19, .02), (.20, .07), (.262, .07), (.285, .04), (.285, -.2)], acier),
            tour("AudioCreux", [(.0, .0), (.29, .0)], sombre),
            tour("AudioLueur", [(.148, .024), (.152, .032), (.176, .032), (.180, .024)], lum),
        ]
        for o in pieces:
            o.rotation_euler = (0, s * math.radians(86), 0)
            o.location = (s * .735, .10, .02)


def cou_et_buste(co, f, plaques, acier, sombre, gaine, cuivre, lum):
    # Buste : torse humain, plaques d'armure, ouverture ronde à la base du cou.
    c = co[f].mean(1)
    t = c[:, 2] < -1.52 + (c[:, 1] + .5) * .5
    tco, tf = compacter(co, f[t])
    tco = adoucir(tco, tf, 14)
    tco, tf, tn = subdiviser(tco, tf, 5)
    tco = tco * np.array([.90, 1, 1]) + np.array([0, .05, -.28])
    x, y, z = tco.T
    ax = np.abs(x)
    un = np.ones(len(x))
    joint = np.full(len(x), 9.0, np.float32)
    prof = np.zeros(len(x), np.float32)
    lignes = [
        ([(0, -1.4), (0, -4.5)], .009, .05),
        ([(0, -2.30), (.42, -2.14), (.95, -1.93), (1.45, -1.90), (1.72, -2.2), (1.80, -3.0), (1.75, -4)], .012, .07),
        ([(.80, -1.2), (.92, -1.55), (.95, -1.93)], .010, .06),
        ([(.42, -2.14), (.50, -2.6), (.80, -3.0), (.85, -4)], .010, .06),
        ([(1.42, -1.1), (1.50, -1.5), (1.45, -1.90)], .010, .06),
    ]
    fins = [[(.0, -1.95), (.40, -1.84), (.93, -1.66)], [(.95, -2.0), (1.0, -2.45), (1.35, -2.75), (1.78, -2.72)], [(1.0, -2.45), (.50, -2.58)],
            [(1.0, -1.40), (1.48, -1.36)], [(.16, -2.30), (.2, -2.7), (.16, -3.2)], [(1.95, -1.2), (2.0, -1.8), (2.1, -2.6)]]
    for pts, larg, fond in lignes:
        d = distance(ax, z, un, courbe(pts))
        prof = np.maximum(prof, fond * lisse(larg + .008, larg - .002, d) + .009 * lisse(larg + .028, larg, d))
        joint = np.minimum(joint, d - larg)
    for pts in fins:
        d = distance(ax, z, un, courbe(pts))
        prof = np.maximum(prof, .014 * lisse(.007, .003, d) + .003 * lisse(.018, .004, d))
        joint = np.minimum(joint, d - .003)
    for i in range(5):
        d = distance(ax, z, un, [(1.10 + .012 * i, -2.08 - .06 * i), (1.42 + .012 * i, -2.06 - .06 * i)])
        prof = np.maximum(prof, .06 * lisse(.018, .012, d) + .006 * lisse(.034, .016, d))
        joint = np.minimum(joint, d - .012)
    for a, b in [(.07, -2.20), (.37, -2.06), (.87, -1.86), (1.02, -1.84), (1.38, -1.82), (1.57, -1.50), (.50, -2.22), (.88, -2.06), (.57, -2.50), (.07, -2.42), (.36, -2.26)]:
        d = np.hypot(ax - a, z - b)
        vis = np.maximum(lisse(.006, .003, np.abs(d - .019)), lisse(.0165, .0125, d) * (d < .017))
        prof = np.maximum(prof, .015 * vis)
        joint = np.where(d < .025, np.minimum(joint, .006 - vis * .012), joint)
    # Épaulières et plastron posés par-dessus le reste.
    q = courbe(lignes[1][0])
    plastron = dedans(ax, z, np.vstack([q, [(-.5, -4), (-.5, -2.30)]]))
    q = courbe(lignes[4][0])
    epaule = dedans(ax, z, np.vstack([q, courbe(lignes[1][0][3:]), [(6, -4), (6, -1.1)]]))
    prof = prof - .045 * plastron - .06 * epaule
    ob = maillage("Buste", tco - tn * prof[:, None], tf, [plaques])
    attribut(ob, "joint", joint)
    attribut(ob, "ton", epaule * .55 + plastron * .12)

    # Collerette, vertèbres, vérins et câbles.
    for nom, r, h, m in (("Collerette", 0, 0, acier), ("Collerette2", -.07, .05, sombre)):
        col = tour(nom, [(.50 + r, .0 + h), (.52 + r, .05 + h), (.60 + r, .06 + h), (.645 + r, .035 + h), (.67 + r, -.03 + h), (.69 + r, -.16 + h)], m)
        col.location, col.rotation_euler, col.scale = (0, .16, -1.46), (math.radians(26), 0, 0), (1, 1.12, 1)
    for i in range(9):
        k = i / 8
        o = tour("Vertebre", [(.0, -.05), (.25, -.05), (.30, -.03), (.30, .02), (.26, .035), (.22, .04), (.20, .055), (0, .055)], sombre if i % 2 else acier)
        o.location = (0, .10 + .14 * k, -.80 - 1.0 * k)
        o.scale = (1 + .12 * k, 1 + .12 * k, 1)
    for s in (-1, 1):
        a, b = np.array([s * .50, .0, -.62]), np.array([s * .26, -.24, -1.62])
        tube("VerinCorps", [a, (a + b) / 2 * 1.0, a + (b - a) * .58], .075, acier)
        tube("VerinTige", [a + (b - a) * .5, a + (b - a) * .8, b], .040, cuivre)
        tube("VerinBague", [a + (b - a) * .54, a + (b - a) * .57, a + (b - a) * .60], .088, sombre)
        for j, (da, r) in enumerate([(0, .034), (.09, .028), (.17, .036), (.26, .03), (.36, .04), (.47, .034)]):
            tube("Cable", [(s * (.40 + .25 * da), -.02 + da, -.60), (s * (.46 + .34 * da), -.10 + da * 1.15, -1.02),
                           (s * (.50 + .42 * da), -.12 + da * 1.3, -1.36), (s * (.54 + .30 * da), -.06 + da * 1.4, -1.78)], r, gaine if j % 3 else cuivre)
        # Vérin de mâchoire, visible dans l'ouverture de la joue.
        tube("Machoire", [(s * .66, -.12, -.10), (s * .58, -.32, -.42), (s * .46, -.50, -.74)], .040, cuivre)
        tube("MachoireCorps", [(s * .67, -.10, -.06), (s * .635, -.20, -.23), (s * .60, -.28, -.36)], .062, acier)
        tube("MachoireCable", [(s * .70, .02, -.16), (s * .62, -.16, -.50), (s * .46, -.40, -.82)], .026, gaine)
    tube("Trachee", [(0, -.42, -.95), (0, -.36, -1.2), (0, -.34, -1.45), (0, -.36, -1.75)], .11, gaine)
    # Témoin d'alimentation encastré dans le plastron.
    tube("Temoin", [(0, -.745, -2.42), (0, -.765, -2.52), (0, -.78, -2.62)], .012, lum)
    for i in range(7):
        k = i / 6
        o = tour("Anneau", [(.112, -.018), (.132, -.012), (.132, .012), (.112, .018)], acier)
        o.location = (0, -.385 + .035 * math.sin(k * 3), -1.02 - .62 * k)


def build():
    plaques = mat_plaques()
    acier = mat_metal("Acier", (.42, .47, .54), .22)
    sombre = mat_metal("Sombre", (.045, .05, .06), .38)
    gaine = mat_metal("Gaine", (.02, .022, .027), .42, 0.0)
    cuivre = mat_metal("Laiton", (.55, .50, .42), .18)
    lum = mat_lueur("Temoin", (.35, .75, 1.0), 5)
    co, f = tete(plaques, sombre)
    optiques(sombre, acier)
    oreille(acier, sombre, lum)
    pivot = bpy.data.objects.new("Pivot", None)
    bpy.context.collection.objects.link(pivot)
    for o in bpy.data.objects:
        if o.type == "MESH" and o.name != "Fond":
            o.parent = pivot
    pivot.rotation_euler = (math.radians(3), math.radians(1.5), math.radians(-9))
    cou_et_buste(co, f, plaques, acier, sombre, gaine, cuivre, lum)
    # Le métal a besoin de grandes surfaces claires à refléter.
    area("Reflet_g", (-6.5, -2.5, 1.0), 4.0, 230, (.75, .87, 1.0))
    area("Reflet_h", (1.0, -4.5, 6.5), 3.0, 200, (.85, .93, 1.0))
