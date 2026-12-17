"""
Portrait de la voix de l'essaim vex : reine insectoïde, tête de chitine segmentée, yeux composés à facettes,
mandibules articulées, antennes, couronne d'épines de carapace et lueurs vertes entre les plaques.
Outils de sculpture : voir kraal.py.
"""
import math

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Vector

from common import area
from kraal import Champ, Mat, affiner, arete, bruit, calc_normales, corne, ecailles, fbm, fusion, objet, rampe, spline, tourner, tube

PIVOT = np.array([0, 0.35, -0.8])
OEIL = np.array([0.50, -0.20, 0.27])
R_OEIL = np.array([0.285, 0.33, 0.49])
DEHORS = np.array([0.60, -0.79, 0.08])   # côté par lequel l'œil sort de son orbite
ROT_OEIL = (-6, 22, 24)   # degrés : œil incliné vers l'extérieur et vers l'avant

VERT = np.array([0.016, 0.040, 0.016])
OLIVE = np.array([0.045, 0.085, 0.022])
AMBRE = np.array([0.170, 0.070, 0.014])
PALE = np.array([0.200, 0.230, 0.060])
NOIR = np.array([0.010, 0.011, 0.008])


def pose(p):
    """Tête légèrement tournée et penchée : une curiosité de prédateur."""
    w = rampe(p[:, 2], -1.7, -0.7)
    q = tourner(p, PIVOT, -11, 3, -5, w)
    return q + (q - PIVOT) * (0.15 * w)[:, None] + w[:, None] * [0.05, 0, 0.17]


# ------------------------------------------------------------------ matériaux

def chitine(nom, rugo=0.22, film=True):
    """Chitine vernie : couleur par sommet, piqûres, reflets irisés, lueur verte dans les sutures."""
    m = Mat(nom, IOR=1.55)
    col, bord, lueur = m.attr("col", True), m.attr("bord"), m.attr("lueur")
    n1, n2 = m.noise(6, 9, 0.68), m.noise(48, 6, 0.7)
    col = m.mix(1.0, col, m.mix(m.map(n1, 0.32, 0.68), (0.45, 0.50, 0.45), (1.45, 1.35, 1.1)), "MULTIPLY")
    col = m.mix(m.map(bord, 0.25, 1.0, 0.0, 0.5), col, tuple(AMBRE * 1.3))
    col = m.mix(m.map(bord, -0.8, -0.1, 0.85, 0.0), col, tuple(NOIR * 0.6))
    ray = m.map(m.noise(1.0, 9, 0.75, m.n("Mapping", {0: m.pos(), "Rotation": (0.5, 0.3, 0.8), "Scale": (4, 70, 8)})), 0.63, 0.70)
    col = m.mix(m.math("MULTIPLY", ray, 0.35), col, (0.28, 0.27, 0.16))
    m.set("Base Color", col)
    r = m.math("ADD", m.map(n2, 0.3, 0.7, rugo - 0.06, rugo + 0.14), m.map(n1, 0.45, 0.75, 0.0, 0.16))
    m.set("Roughness", m.math("ADD", r, m.math("MULTIPLY", ray, 0.15)))
    m.set("Coat Weight", 0.55)
    m.set("Coat Roughness", m.map(n2, 0.3, 0.7, 0.06, 0.20))
    m.set("Subsurface Weight", 0.05)
    m.set("Subsurface Radius", (0.04, 0.05, 0.01))
    if film:
        m.set("Metallic", 0.45)
    pores = m.map(m.n("TexVoronoi", {"Vector": m.pos(), "Scale": 60.0}, 0), 0.0, 0.32)
    m.set("Normal", m.bump(m.noise(150, 4, 0.7), 0.18, 0.004, m.bump(m.noise(26, 8, 0.65), 0.30, 0.010, m.bump(pores, 0.30, 0.005))))
    m.set("Emission Color", m.mix(lueur, (0.05, 0.55, 0.02), (0.45, 1.0, 0.12)))
    m.set("Emission Strength", m.math("MULTIPLY", m.math("POWER", lueur, 2.0), m.map(m.noise(3.5, 4), 0.3, 0.7, 0.2, 3.0)))
    return m.m


def chair():
    """Membrane entre les plaques : translucide, veinée, éclairée de l'intérieur."""
    m = Mat("Membrane", Roughness=0.22, Coat_Weight=0.6)
    v = m.n("TexVoronoi", {"Vector": m.n("VectorMath", {0: m.pos(), 1: m.n("VectorMath", {0: m.n("TexNoise", {"Scale": 5.0}, 1), "Scale": 0.15}, 0, operation="SCALE")}, 0, operation="ADD"), "Scale": 9.0}, 0, feature="DISTANCE_TO_EDGE")
    veine = m.map(v, 0.0, 0.09, 1.0, 0.0)
    m.set("Base Color", m.mix(veine, (0.035, 0.075, 0.015), (0.015, 0.03, 0.008)))
    m.set("Emission Color", m.mix(m.noise(4), (0.06, 0.55, 0.02), (0.30, 0.9, 0.08)))
    m.set("Emission Strength", m.math("MULTIPLY", m.map(veine, 0.0, 1.0, 0.35, 0.8), m.map(m.noise(3.5, 5), 0.35, 0.65, 0.15, 1.8)))
    m.set("Normal", m.bump(m.noise(20, 8, 0.65), 0.5, 0.02, m.bump(veine, 0.6, 0.02)))
    return m.m


# ------------------------------------------------------------------ outils propres à l'insecte

def sutures(u, w, traits, masque):
    """Distance (dans le plan de face) aux lignes de suture ; rend le creux et la lueur, entre 0 et 1."""
    creux, lueur = np.zeros(len(u)), np.zeros(len(u))
    idx = np.where(masque)[0]
    for pts, large, force in traits:
        d = np.full(len(idx), 9.0)
        for qx, qz in spline(pts, 140):
            d = np.minimum(d, np.hypot(u[idx] - qx, w[idx] - qz))
        creux[idx] = np.maximum(creux[idx], np.exp(-(d / large) ** 2))
        lueur[idx] = np.maximum(lueur[idx], force * np.exp(-(d / (large * 0.42)) ** 2))
    return creux, lueur


def poils(nom, v, n, poids, nombre, longueur, seed, rayon=0.0032, couche=0.45, vers=(0, 0, -1)):
    """Soies raides plantées dans la chitine (courbes effilées)."""
    rng = np.random.default_rng(seed)
    p = np.clip(poids, 0, None)
    ids = rng.choice(len(v), nombre, p=p / p.sum())
    cu = bpy.data.curves.new(nom, "CURVE")
    cu.dimensions = "3D"
    cu.bevel_depth = 1.0
    cu.bevel_resolution = 1
    for i in ids:
        lg = longueur * rng.uniform(0.4, 1.25)
        d = n[i] + couche * np.array(vers) + rng.normal(0, 0.22, 3)
        d /= np.linalg.norm(d)
        c = d * 0.8 + 0.5 * np.array(vers)
        sp = cu.splines.new("POLY")
        sp.points.add(3)
        for k, t in enumerate((0, 0.35, 0.7, 1.0)):
            q = v[i] - n[i] * 0.004 + lg * (d * t + (c - d) * t * t * 0.5)
            sp.points[k].co = (*q, 1)
            sp.points[k].radius = rayon * (1 - 0.92 * t)
    ob = bpy.data.objects.new(nom, cu)
    bpy.context.collection.objects.link(ob)
    m = Mat(nom, Base_Color=(0.12, 0.10, 0.035), Roughness=0.35, Transmission_Weight=0.25)
    cu.materials.append(m.m)


def mat_rot(deg):
    return np.array(Euler([math.radians(a) for a in deg]).to_matrix())


def oeil_compose(s, cam):
    """Œil composé : ellipsoïde pavé de facettes hexagonales bombées, avec une fausse pupille tournée vers la caméra."""
    def ico(n):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=n, radius=1)
        v = np.array([p.co for p in bm.verts])
        f = np.array([[q.index for q in p.verts] for p in bm.faces])
        bm.free()
        return v / np.linalg.norm(v, axis=1, keepdims=True), f

    germes, _ = ico(5)
    v, f = ico(8)
    f1, f2 = np.empty(len(v)), np.empty(len(v))
    ident = np.empty(len(v), int)
    for a in range(0, len(v), 8000):
        d = v[a:a + 8000] @ germes.T
        k = np.argpartition(-d, 1, axis=1)[:, :2]
        dd = np.arccos(np.clip(np.take_along_axis(d, k, 1), -1, 1))
        o = np.argsort(dd, axis=1)
        dd, k = np.take_along_axis(dd, o, 1), np.take_along_axis(k, o, 1)
        f1[a:a + 8000], f2[a:a + 8000], ident[a:a + 8000] = dd[:, 0], dd[:, 1], k[:, 0]
    pas = 0.0385
    dome = 1 - np.clip(f1 / pas, 0, 1.2) ** 2
    joint = 1 - rampe(f2 - f1, 0.0, 0.014)
    R = mat_rot((ROT_OEIL[0], ROT_OEIL[1] * s, ROT_OEIL[2] * s))
    no = v / R_OEIL
    no /= np.linalg.norm(no, axis=1, keepdims=True)
    p = v * R_OEIL + no * (0.0085 * dome - 0.004 * joint)[:, None]
    p = p @ R.T + OEIL * [s, 1, 1]
    no = no @ R.T
    p2 = pose(p)
    no = pose(p + no * 1e-3) - p2
    no /= np.linalg.norm(no, axis=1, keepdims=True)
    vue = cam - p2
    vue /= np.linalg.norm(vue, axis=1, keepdims=True)
    face = (no * vue).sum(1)
    # la fausse pupille regarde la caméra, un peu ramenée vers l'avant de la tête
    vise = vue + np.array([-0.22 * s, 0, 0.0])
    vise /= np.linalg.norm(vise, axis=1, keepdims=True)
    pup = rampe((no * vise).sum(1), 0.90, 0.985)
    lum = np.random.default_rng(3).uniform(0.6, 1.4, len(germes))[ident]
    bandes = 0.5 + 0.5 * np.sin(15 * (v[:, 2] + 0.45 * v[:, 0]) + 0.8 * fbm(v, 2.5, 2, 4))
    c1, c2, c3 = np.array([0.004, 0.038, 0.016]), np.array([0.045, 0.115, 0.006]), np.array([0.13, 0.030, 0.006])
    col = c1 + (c2 - c1) * rampe(bandes, 0.15, 1.0)[:, None]
    col = col + (c3 - col) * (rampe(face, 0.55, 0.15) * 0.7)[:, None]
    col = col * (lum * (0.25 + 0.75 * rampe(face, 0.0, 0.7)))[:, None]
    col = col * (1 - 0.97 * pup[:, None]) * (1 - 0.9 * joint[:, None])
    col = col * (1 - 0.85 * rampe(v[:, 2], 0.30, 0.95))[:, None]      # ombre sous l'arcade
    m = Mat(f"OeilCompose{s}", Roughness=0.20, IOR=1.6, Coat_Weight=1.0, Coat_Roughness=0.05)
    c = m.attr("col", True)
    m.set("Base Color", c)
    m.set("Metallic", 0.75)
    m.set("Emission Color", c)
    m.set("Emission Strength", 0.7)
    objet(f"OeilCompose{s}", p2, f, m.m, {"col": col})


# ------------------------------------------------------------------ tête

def sculpter_tete():
    c = Champ((0, -0.95, -1.1), (1.1, 1.1, 1.05), 0.0105)
    c.ell((0, 0.28, 0.40), (0.60, 0.56, 0.42), 0)                                   # occiput
    c.ell((0, -0.08, 0.12), (0.40, 0.44, 0.60), 0.12)                               # front
    c.cone((0.16, -0.30, 0.62), (0.10, -0.50, 0.10), 0.10, 0.075, 0.10)             # carènes du front
    c.ell((0, -0.27, -0.36), (0.29, 0.24, 0.28), 0.10)
    c.ligne([(0, -0.42, -0.12), (0, -0.50, -0.38), (0, -0.46, -0.58)], [0.05, 0.055, 0.05], 0.12)                              # clypéus
    c.ell((0, -0.40, -0.68), (0.20, 0.13, 0.15), 0.015, (-12, 0, 0))                # labre
    c.ligne([(0.52, 0.02, -0.12), (0.43, -0.10, -0.38), (0.34, -0.16, -0.56)], [0.20, 0.17, 0.15], 0.07)   # joues
    c.ell((0.36, -0.20, -0.56), (0.17, 0.16, 0.13), 0.03)                           # articulation des mandibules
    # arête au-dessus des yeux, prolongée en pointe
    rot = ROT_OEIL
    c.ell(OEIL, R_OEIL + 0.055, 0.05, rot)                                          # bourrelet de l'orbite

    def ouvrir(x, y, z):
        px, py, pz = x - OEIL[0], y - OEIL[1], z - OEIL[2]
        boule = np.sqrt(px ** 2 + py ** 2 + pz ** 2) - 0.75
        return np.maximum(np.maximum(boule, -(px * DEHORS[0] + py * DEHORS[1] + pz * DEHORS[2] - 0.045)), _dans(px, py, pz))

    def _dans(px, py, pz):   # seulement le bourrelet, pas le front ni la joue
        R = mat_rot(rot)
        q = [R[0, i] * px + R[1, i] * py + R[2, i] * pz for i in range(3)]
        return (np.sqrt(sum((a / b) ** 2 for a, b in zip(q, R_OEIL + 0.09))) - 1) * 0.3

    c.formule(ouvrir, 0.03, "-")
    c.ligne([(0.20, -0.47, 0.50), (0.34, -0.50, 0.66), (0.55, -0.42, 0.79), (0.72, -0.18, 0.84), (0.70, 0.10, 0.80)], [0.045, 0.065, 0.075, 0.075, 0.09], 0.05)
    c.ell(OEIL, R_OEIL + 0.010, 0.012, rot, "-")
    c.ell((0.175, -0.475, 0.36), (0.085, 0.07, 0.085), 0.03)                        # socle des antennes
    c.ell((0.18, -0.55, 0.37), (0.055, 0.05, 0.055), 0.02, None, "-")
    c.miroir()
    c.lisser(1)
    return c


TRAITS = [   # (tracé dans le plan |x|, z ; largeur ; force de la lueur)
    ([(0.0, 0.80), (0.0, 0.45), (0.0, 0.16)], 0.016, 0.8),
    ([(0.0, 0.16), (0.10, 0.02), (0.22, -0.06), (0.31, -0.10)], 0.017, 0.9),
    ([(0.0, -0.135), (0.13, -0.17), (0.235, -0.27), (0.27, -0.42), (0.24, -0.55)], 0.018, 1.0),
    ([(0.46, -0.28), (0.40, -0.38), (0.30, -0.42)], 0.014, 0.8),
    ([(0.05, 0.66), (0.22, 0.60), (0.33, 0.50)], 0.013, 0.6),
]


def tete(mat):
    v, f, n = affiner(*sculpter_tete().mailler())
    x, y, z = v.T
    ax = np.abs(x)
    s = np.column_stack([ax, y, z])          # détails symétriques, avec un soupçon d'irrégularité
    sb = s + 0.02 * np.column_stack([bruit(v, 2, 1), bruit(v, 2, 2), bruit(v, 2, 3)])
    creux, lueur = sutures(ax, z, TRAITS, (n[:, 1] < -0.05) & (y < 0.2))
    q = (s - OEIL) @ mat_rot(ROT_OEIL)
    bord_oeil = np.sqrt(((q / R_OEIL) ** 2).sum(1))
    anneau = np.exp(-((bord_oeil - 1.30) / 0.035) ** 2) * (bord_oeil > 1.05)
    f1, f2, ident, ctr, rs = ecailles(v, n, 0.022 + 0.016 * rampe(bruit(sb, 2.5, 7), -0.3, 0.5), (), 4, n[:, 1] < 0.6, 1.0)
    fosse = 0.6 * np.exp(-(f1 / 0.36) ** 2) * (1 - creux) * rampe(bord_oeil, 1.12, 1.3)
    clyp = rampe(0.27 - ax, 0, 0.08) * rampe(z, -0.62, -0.5) * rampe(-0.18 - z, 0, 0.08) * rampe(-n[:, 1], 0.1, 0.5)
    stries = np.sin(ax * 95 + 5 * bruit(sb, 4, 11)) * clyp
    rides = np.abs(bruit(sb * [1, 1, 1.6], 7, 12)) * (1 - clyp)
    h = -0.024 * creux - 0.0055 * fosse + 0.0045 * stries - 0.006 * rides + 0.018 * fbm(sb, 2.6, 3, 14) - 0.010 * anneau
    vv = v + n * h[:, None]
    # couleurs : masque pâle sur la face, plaques olive, bords ambrés
    motif = fbm(sb, 2.2, 4, 21)
    col = VERT + (OLIVE - VERT) * rampe(motif, -0.25, 0.35)[:, None]
    masque = clyp * 0.85 + rampe(-((ax - 0.30) ** 2 * 18 + (z + 0.0) ** 2 * 7), -0.45, -0.1) * rampe(-n[:, 1], 0.2, 0.6) * 0.8
    masque = np.clip(masque + 0.7 * np.exp(-((bord_oeil - 1.17) / 0.06) ** 2), 0, 1) * rampe(motif, -0.55, -0.05)
    col = col + (PALE - col) * (0.8 * masque)[:, None]
    col = col + (AMBRE - col) * (0.65 * rampe(z + 0.2 * motif, 0.55, 0.95))[:, None]
    col = col + (NOIR - col) * (0.7 * rampe(-z, 0.58, 0.72))[:, None]
    col = col * (1 - 0.75 * np.clip(creux + 0.5 * fosse + 0.4 * rides, 0, 1))[:, None]
    col = col * (0.3 + 0.7 * rampe(bord_oeil, 1.03, 1.12))[:, None]
    vp = pose(vv)
    nn = calc_normales(vp, f)
    objet("Tete", vp, f, mat, {"col": col, "bord": arete(vp, f, nn, 0.0012), "lueur": lueur * rampe(bruit(v, 4, 33) + 0.4 * bruit(v, 11, 34), -0.45, 0.6)})
    dens = rampe(bord_oeil, 1.15, 1.35) * (1 - creux) * (0.25 + rampe(-z, 0.1, 0.5) + 0.5 * rampe(z, 0.55, 0.7) * rampe(0.9 - z, 0, 0.1)) * rampe(0.3 - y, 0, 0.2)
    poils("Soies", vp, nn, dens, 2600, 0.085, 2)
    # cornes des arcades, et une petite rangée d'épines sur le crâne
    cornes = []
    for c in (-1, 1):
        for pts, ray in (([(0.56, -0.10, 0.74), (0.76, 0.02, 0.84), (0.93, 0.14, 0.95), (1.02, 0.18, 1.12)], [0.085, 0.066, 0.040, 0.002]),
                         ([(0.24, -0.02, 0.70), (0.29, 0.04, 0.87), (0.31, 0.14, 1.03)], [0.070, 0.042, 0.002]),
                         ([(0.46, 0.02, 0.70), (0.54, 0.10, 0.89), (0.58, 0.20, 1.04)], [0.065, 0.038, 0.002])):
            cv, cf, ct, cs = corne([np.array(q) * [c, 1, 1] for q in pts], ray, 120, 48, 0.035, 9, 5)
            cornes.append((cv, cf, VERT * 1.2 + (AMBRE * 1.3 - VERT) * rampe(ct, 0.1, 0.5)[:, None] * (1 - rampe(ct, 0.6, 1.0))[:, None]))
    cv, cf, cc = fusion(cornes)
    objet("CornesTete", pose(cv), cf, mat, {"col": cc, "bord": np.zeros(len(cv)), "lueur": np.zeros(len(cv))})
    # ocelles : trois petits yeux simples sur le front
    oc = Mat("Ocelle", Base_Color=(0.02, 0.06, 0.01), Roughness=0.05, Coat_Weight=1.0)
    oc.set("Emission Color", (0.35, 1.0, 0.08))
    oc.set("Emission Strength", 0.7)
    for p in ((0, 0.50), (0.085, 0.60), (-0.085, 0.60)):
        i = np.argmin(np.hypot(x - p[0], z - p[1]) + 10 * (n[:, 1] > -0.1))
        bpy.ops.mesh.primitive_uv_sphere_add(segments=48, ring_count=24, radius=0.034, location=vp[i] + nn[i] * 0.004)
        bpy.context.object.data.shade_smooth()
        bpy.context.object.data.materials.append(oc.m)


def piece(nom, c, mat, couleur, tours_bord=0.0012, relief=0.010, seed=0, soies=0, transfo=pose, lueur=None):
    """Maille un champ, ajoute le grain de chitine et les couleurs. couleur(v, n) -> (N, 3)."""
    c.lisser(1)
    v, f, n = affiner(*c.mailler())
    s = np.column_stack([np.abs(v[:, 0]), v[:, 1], v[:, 2]]) + 0.02 * bruit(v, 2, seed)[:, None]
    h = relief * (fbm(s, 4, 4, seed + 2) - 1.0 * np.abs(bruit(s, 6.5, seed + 5)))
    vv = transfo(v + n * h[:, None])
    nn = calc_normales(vv, f)
    ob = objet(nom, vv, f, mat, {"col": couleur(v, n) * (0.75 + 0.5 * rampe(bruit(s, 5, seed + 8), -0.6, 0.6))[:, None],
                                 "bord": arete(vv, f, nn, tours_bord), "lueur": lueur(v) if lueur else np.zeros(len(v))})
    if soies:
        poils(nom + "_soies", vv, nn, (nn[:, 1] < 0.5) * 1.0, soies, 0.07, seed + 1)
    return ob


def bouche(mat, membrane):
    # mandibules en faucille, dentées à l'intérieur
    c = Champ((0, -1.05, -1.5), (0.95, 0.2, -0.3), 0.0085)
    c.ligne([(0.37, -0.22, -0.58), (0.54, -0.38, -0.74), (0.57, -0.54, -0.97), (0.40, -0.66, -1.16), (0.10, -0.72, -1.25)], [0.145, 0.145, 0.115, 0.075, 0.005], 0.05)
    for a, b, r in (((0.50, -0.50, -0.90), (0.27, -0.58, -0.93), 0.065), ((0.45, -0.58, -1.05), (0.24, -0.66, -1.06), 0.055), ((0.35, -0.64, -1.14), (0.18, -0.69, -1.12), 0.04)):
        c.cone(a, b, r, 0.004, 0.03)
    c.ligne([(0.60, -0.46, -0.74), (0.665, -0.58, -0.96), (0.50, -0.70, -1.18)], [0.030, 0.034, 0.008], 0.04)   # arête extérieure

    def couleur(v, n):
        t = rampe(-v[:, 2], 0.80, 1.15)[:, None]
        return (OLIVE * 1.2 + (AMBRE * 2.0 - OLIVE * 1.2) * rampe(-v[:, 2], 0.55, 0.75)[:, None]) * (1 - t) + NOIR * 1.6 * t

    piece("Mandibules", c, mat, couleur, relief=0.008, seed=50, soies=260)

    # palpes articulés et pièces buccales sombres derrière les mandibules
    c = Champ((0, -0.9, -1.4), (0.5, 0.2, -0.4), 0.0085)
    for pts, r in (([(0.16, -0.30, -0.72), (0.22, -0.50, -0.88), (0.20, -0.56, -1.04), (0.13, -0.58, -1.20)], 0.042),
                   ([(0.07, -0.30, -0.76), (0.09, -0.46, -0.92), (0.065, -0.50, -1.06)], 0.036)):
        p = spline(pts, 5)
        for i in range(4):
            c.cone(p[i], p[i] * 0.12 + p[i + 1] * 0.88, r * (0.72 - 0.08 * i), r * (1.0 - 0.1 * i), 0.006)
    c.ell((0, -0.22, -0.80), (0.16, 0.16, 0.20), 0.03)
    piece("Palpes", c, mat, lambda v, n: np.tile(AMBRE * 0.55, (len(v), 1)), relief=0.005, seed=60, soies=200)
    c = Champ((0, -0.4, -0.95), (0.45, 0.5, -0.35), 0.012)
    c.ell((0, -0.05, -0.65), (0.36, 0.28, 0.20), 0.05)
    c.lisser(1)
    v, f, n = affiner(*c.mailler())
    objet("Gorge", pose(v), f, membrane)


def antennes(mat):
    morceaux = []
    for s in (-1, 1):
        m = np.array([s, 1, 1])
        a = [np.array(p) * m for p in ((0.18, -0.50, 0.37), (0.24, -0.68, 0.50), (0.33, -0.82, 0.67))]
        v, f, t, w = tube(a, [0.036, 0.046, 0.056], 70, 40)
        morceaux.append((v, f, np.tile(AMBRE * 0.7, (len(v), 1))))
        b = [np.array(p) * m for p in ((0.33, -0.82, 0.66), (0.46, -0.82, 0.86), (0.67, -0.70, 1.00), (0.90, -0.52, 1.02), (1.03, -0.40, 0.87), (1.03, -0.36, 0.68))]
        v, f, t, w = tube(b, [0.042, 0.042, 0.038, 0.032, 0.025, 0.010], 620, 32)
        k = t * 27
        u = k % 1
        anneau = 0.80 + 0.26 * u ** 0.8 - 0.34 * np.exp(-((1 - u) / 0.07) ** 2) - 0.20 * np.exp(-(u / 0.06) ** 2)
        c = np.repeat(np.column_stack([v[:, i].reshape(620, 32).mean(1) for i in range(3)]), 32, 0)
        v = c + (v - c) * anneau[:, None]
        morceaux.append((v, f, NOIR * 1.5 + (AMBRE * 0.8 - NOIR) * ((1 - u) ** 2)[:, None]))
    v, f, col = fusion(morceaux)
    v = pose(v)
    n = calc_normales(v, f)
    objet("Antennes", v, f, mat, {"col": col, "bord": np.zeros(len(v)), "lueur": np.zeros(len(v))})
    poils("Antennes_soies", v, n, np.ones(len(v)), 2200, 0.034, 9, 0.0018, 0.0, (0, 0, 0.2))


# ------------------------------------------------------------------ corps

def cou_et_corps(mat, membrane):
    # noyau lumineux visible entre les plaques
    c = Champ((0, -1.2, -3.2), (1.9, 1.4, -0.35), 0.018)
    c.cone((0, 0.28, -0.45), (0, 0.40, -1.7), 0.33, 0.44, 0.1)
    c.ell((0, 0.40, -2.5), (1.35, 0.85, 1.0), 0.25)
    c.lisser(1)
    v, f, n = affiner(*c.mailler())
    v = v + n * (0.02 * fbm(v, 6, 3, 2))[:, None]
    objet("Noyau", pose(v), f, membrane)

    # anneaux du cou : chaque plaque recouvre la suivante
    for k in range(5):
        z0 = -0.80 - 0.215 * k
        r = 0.40 + 0.045 * k + 0.018 * k * k
        c = Champ((0, -1.1, z0 - 0.45), (1.1, 1.4, z0 + 0.3), 0.0125)

        def anneau(x, y, z):
            th = np.abs(np.arctan2(x, -(y - 0.34)))
            zz = z - z0 - 0.10 * np.cos(th) * -1 - 0.05 * np.exp(-(th / 0.22) ** 2) * -1
            R = r + 0.055 * np.clip(-zz / 0.12, -1, 1) + 0.05 * np.exp(-(th / 0.13) ** 2)
            d = np.sqrt(x ** 2 + ((y - 0.34) * 1.05) ** 2) - R
            return np.maximum(np.abs(d) - 0.030, np.abs(zz) - 0.098) * 0.85

        c.formule(anneau)
        piece(f"Anneau{k}", c, mat, lambda v, n: VERT + (OLIVE - VERT) * rampe(-v[:, 2] + z0, -0.1, 0.1)[:, None], 0.0016, 0.010, 70 + k, 120)

    # carapace des épaules : lames bombées, carénées, bord en pointe
    for s in (-1, 1):
        for k in range(4):
            cx, cz = s * (0.98 + 0.30 * k), -2.36 - 0.16 * k
            R = (0.86 + 0.03 * k, 0.92, 0.78)
            c = Champ((cx - 1.1, -0.95, cz - 0.7), (cx + 1.1, 1.2, cz + 1.05), 0.0155, False)

            def lame(x, y, z):
                px, py, pz = x - cx, y - 0.28, z - cz
                car = 0.07 * np.exp(-((py + 0.30 + 0.1 * px * s) / 0.07) ** 2)
                d = (np.sqrt((px / R[0]) ** 2 + (py / R[1]) ** 2 + (pz / R[2]) ** 2) - 1) * 0.80 - car
                h = pz * 0.80 - s * px * 0.62 + 0.06 + 0.035 * np.abs(np.sin(py * 8.0))
                ep = 0.026 + 0.018 * np.clip(1 - np.abs(h - 0.03) / 0.05, 0, 1)
                return np.maximum(np.maximum(np.abs(d) - ep, -h), -(s * px + (0.80, 0.62, 0.45, 0.40)[k] + 0.25 * py))

            c.formule(lame)

            def coul(v, n):
                h = (v[:, 2] - cz) * 0.80 - s * (v[:, 0] - cx) * 0.62 + 0.06
                col = VERT + (OLIVE * 1.1 - VERT) * rampe(fbm(v * [s, 1, 1], 2.4, 4, 41 + k), -0.3, 0.35)[:, None]
                col = col + (PALE * 0.8 - col) * (0.35 * np.exp(-((h - 0.30) / 0.06) ** 2) * rampe(bruit(v * [s, 1, 1], 3, 5), -0.3, 0.2))[:, None]
                return col + (AMBRE - col) * (0.8 * rampe(0.12 - h, 0, 0.10))[:, None]

            piece(f"Lame{s}_{k}", c, mat, coul, 0.0022, 0.006, 90 + k, 160, lambda p: p)

    # plastron : plaque centrale en écusson, avec une suture lumineuse
    c = Champ((0, -1.3, -3.3), (1.2, 0.6, -1.55), 0.0155)

    def plastron(x, y, z):
        d = (np.sqrt((x / 1.15) ** 2 + ((y - 0.35) / 1.02) ** 2 + ((z + 2.75) / 1.05) ** 2) - 1) * 0.9 - 0.06 * np.exp(-(x / 0.09) ** 2)
        larg = x - (0.74 + 0.22 * np.clip(-1.95 - z, -0.3, 1))
        return np.maximum(np.maximum(np.abs(d) - 0.035, larg), y - 0.2)

    c.formule(plastron)
    piece("Plastron", c, mat, lambda v, n: VERT + (PALE * 0.5 - VERT) * (rampe(0.30 - np.abs(v[:, 0]), 0, 0.2) * rampe(bruit(v, 2.5, 6), -0.6, 0.3))[:, None],
          0.0022, 0.006, 120, 200, lambda p: p)


def eventail_royal(mat):
    """Couronne de longues épines de carapace derrière la tête (signe de la reine)."""
    base = np.array([0, 0.85, -1.15])
    for k, ang in enumerate((-92, -72, -53, -36, 36, 53, 72, 92)):
        a = math.radians(ang)
        lg = (2.45 if abs(ang) in (36, 72) else 1.95)
        u = np.array([math.sin(a), 0, math.cos(a)])
        w = np.array([math.cos(a), 0, -math.sin(a)])
        dy = 0.07 * (abs(ang) // 20) + 0.02 * (ang > 0)
        lo = np.minimum(base, base + u * lg) - [0.5, 0.55, 0.5]
        hi = np.maximum(base, base + u * lg) + [0.5, 0.45, 0.5]
        c = Champ(lo, hi, 0.0155, False)

        def coord(x, y, z):
            px, py, pz = x - base[0], y - base[1] - dy, z - base[2]
            t = (px * u[0] + pz * u[2]) / lg
            return t, px * w[0] + pz * w[2], py

        def petale(x, y, z):
            t, l, py = coord(x, y, z)
            tc = np.clip(t, 0, 1)
            larg = 0.26 * (1 - tc) ** 0.7 * (0.75 + 0.25 * np.cos(tc * 9)) + 0.004
            ep = np.maximum(0.14 * (1 - tc) ** 0.6 * (1 - np.abs(l) / (larg + 0.01)), 0.012)
            creux = py + 0.42 * tc ** 2.2 
            d = np.maximum(np.abs(creux) - ep, (np.abs(l) - larg) * 0.75)
            return np.maximum(d, np.maximum(-t, t - 1) * lg) * 0.85

        c.formule(petale)

        def coul(v, n):
            t, l, _ = coord(*v.T)
            col = VERT * 0.9 + (OLIVE - VERT) * rampe(fbm(v, 2.4, 4, 15 + k), -0.3, 0.4)[:, None]
            return col + (AMBRE * 0.5 - col) * (rampe(t, 0.60, 1.0) * 0.8)[:, None]

        piece(f"Petale{k}", c, mat, coul, 0.0022, 0.012, 140 + k, 0, lambda p: tourner(p, PIVOT, -5, 0, -2, np.ones(len(p))))


def build():
    ch, ch_sombre, mb = chitine("Chitine"), chitine("ChitineMate", 0.34), chair()
    tete(ch)
    cam = np.array(bpy.context.scene.camera.location)
    for s in (-1, 1):
        oeil_compose(s, cam)
    bouche(ch, mb)
    antennes(ch)
    cou_et_corps(ch, mb)
    eventail_royal(ch_sombre)
    # longue bande de lumière : reflets étirés sur la chitine ; lueur de ruche venue d'en bas
    area("Bande", (2.8, -7.0, 3.2), 1.2, 260, (0.85, 1.0, 0.92), (0, -0.3, 0.1))
    area("Ruche", (0.6, -4.5, -3.4), 1.6, 60, (0.35, 1.0, 0.25), (0, -0.2, -0.5))
