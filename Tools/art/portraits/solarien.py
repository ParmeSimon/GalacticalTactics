"""
Portrait du dirigeant solarien : un maître de guilde marchande (humain), barbe soignée, cheveux poivre et sel
ramenés en arrière, col montant et habit sombre brodés d'or, collier de guilde.

Base : l'humain MakeHuman/MPFB (CC0) de Tools/art/assets/mpfb_pilote. La tête est vieillie et remodelée par
déplacement de sommets (numpy), les cheveux sont de vraies mèches (courbes), l'habit est construit par code.
Les fonctions générales (charger la tête, sculpter, peau, yeux, mèches) servent aussi au portrait ithari.
"""
import math
import os

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
BLEND = os.path.normpath(os.path.join(HERE, "..", "assets", "mpfb_pilote", "pilote_mpfb.blend"))
ECHELLE = 10.2                                   # mètres du modèle -> unités du portrait
CENTRE = np.array([0.0, -0.055, 1.672])          # centre de la tête dans le modèle
OEIL = np.array([0.312, -0.79, 0.063])           # centre de l'oeil (côté x > 0) dans le portrait
R_OEIL = 0.16


# ------------------------------------------------------------------ outils numpy
def lisse(a, b, x):
    """Passage doux de 0 (x <= a) à 1 (x >= b) ; marche aussi avec a > b."""
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def coords(me):
    a = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get("co", a)
    return a.reshape(-1, 3).astype(np.float64)


def set_coords(me, v):
    me.vertices.foreach_set("co", np.asarray(v, np.float32).ravel())
    me.update()


def normales(me):
    a = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get("normal", a)
    return a.reshape(-1, 3).astype(np.float64)


def aretes(me):
    a = np.empty(len(me.edges) * 2, np.int32)
    me.edges.foreach_get("vertices", a)
    return a.reshape(-1, 2)


def lisser(v, e, poids, tours, pas=0.5):
    """Lissage laplacien ; poids par sommet (0 = fixe)."""
    n = len(v)
    deg = np.maximum(np.bincount(e.ravel(), minlength=n), 1)[:, None]
    v = v.copy()
    for _ in range(tours):
        s = np.stack([np.bincount(e[:, 0], v[e[:, 1], k], n) + np.bincount(e[:, 1], v[e[:, 0], k], n) for k in range(3)], 1)
        v += (s / deg - v) * (poids[:, None] * pas)
    return v


def distance_ligne(p, pts):
    """Distance de chaque point (n,2 ou n,3) à une ligne brisée, et position le long de la ligne (0..1)."""
    pts = np.asarray(pts, float)
    seg = np.linalg.norm(np.diff(pts, axis=0), axis=1)
    cum = np.concatenate([[0], np.cumsum(seg)]) / seg.sum()
    best, pos = np.full(len(p), 1e9), np.zeros(len(p))
    for i in range(len(pts) - 1):
        d = pts[i + 1] - pts[i]
        t = np.clip(((p - pts[i]) @ d) / (d @ d), 0, 1)
        q = np.linalg.norm(p - pts[i] - t[:, None] * d, axis=1)
        m = q < best
        best[m], pos[m] = q[m], (cum[i] + t * (cum[i + 1] - cum[i]))[m]
    return best, pos


def spline(pts, n):
    """Courbe de Catmull-Rom passant par les points, rééchantillonnée en n points."""
    p = np.asarray(pts, float)
    p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    t = np.linspace(0, len(p) - 3 - 1e-9, n)
    i = t.astype(int)
    u = (t - i)[:, None]
    a, b, c, d = p[i], p[i + 1], p[i + 2], p[i + 3]
    return 0.5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u ** 2 + (3 * b - a - 3 * c + d) * u ** 3)


def bruit(p, graine=0):
    """Bruit lisse 3D (valeurs aléatoires interpolées), entre -1 et 1."""
    rng = np.random.default_rng(graine)
    tab = rng.uniform(-1, 1, (32, 32, 32))
    i = np.floor(p).astype(int)
    f = p - i
    f = f * f * (3 - 2 * f)
    r = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                r = r + w * tab[(i[:, 0] + dx) % 32, (i[:, 1] + dy) % 32, (i[:, 2] + dz) % 32]
    return r


# ------------------------------------------------------------------ objets et matériaux
def ajouter(nom, data, mat=None):
    ob = bpy.data.objects.new(nom, data)
    bpy.context.collection.objects.link(ob)
    if mat is not None:
        data.materials.append(mat)
    return ob


def maillage(nom, v, f, mat=None, lisse_=True, uv=None):
    me = bpy.data.meshes.new(nom)
    me.from_pydata(np.asarray(v, float).tolist(), [], [tuple(int(i) for i in q) for q in f])
    if lisse_:
        me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
    if uv is not None:
        couche = me.uv_layers.new(name="UV")
        idx = np.empty(len(me.loops), np.int32)
        me.loops.foreach_get("vertex_index", idx)
        couche.data.foreach_set("uv", np.asarray(uv, np.float32)[idx].ravel())
    me.update()
    return ajouter(nom, me, mat)


def grille(nu, nv, ferme_u=False):
    """Faces d'une grille nu x nv (indice = i * nv + j)."""
    f = []
    for i in range(nu if ferme_u else nu - 1):
        k = (i + 1) % nu
        for j in range(nv - 1):
            f.append((i * nv + j, i * nv + j + 1, k * nv + j + 1, k * nv + j))
    return f


def tube(nom, lignes, rayon, mat, ferme=False, resol=3):
    """Cordons : une courbe épaisse par ligne de points ; rayon = nombre ou liste par ligne."""
    cu = bpy.data.curves.new(nom, "CURVE")
    cu.dimensions = "3D"
    cu.bevel_depth = 1.0
    cu.bevel_resolution = resol
    cu.use_fill_caps = True
    for k, l in enumerate(lignes):
        s = cu.splines.new("POLY")
        s.points.add(len(l) - 1)
        l = np.asarray(l, float)
        s.points.foreach_set("co", np.hstack([l, np.ones((len(l), 1))]).ravel())
        r = rayon[k] if isinstance(rayon, (list, tuple)) else rayon
        s.points.foreach_set("radius", np.broadcast_to(np.asarray(r, float), (len(l),)).copy())
        s.use_cyclic_u = ferme
        s.use_smooth = True
    return ajouter(nom, cu, mat)


class Noeuds:
    """Raccourcis pour écrire un matériau à noeuds."""

    def __init__(self, nom):
        self.mat = bpy.data.materials.new(nom)
        self.mat.use_nodes = True
        self.nt = self.mat.node_tree
        self.nt.nodes.clear()
        self.sortie = self.nt.nodes.new("ShaderNodeOutputMaterial")

    def lie(self, a, b):
        if hasattr(a, "is_output"):
            self.nt.links.new(a, b)
        else:
            b.default_value = a

    def n(self, kind, entrees=None, sortie=0, **props):
        nd = self.nt.nodes.new("ShaderNode" + kind)
        for k, v in props.items():
            setattr(nd, k, v)
        for k, v in (entrees or {}).items():
            self.lie(v, nd.inputs[k])
        return nd.outputs[sortie] if sortie is not None else nd

    def math(self, op, a, b=0.0, c=0.0):
        return self.n("Math", {0: a, 1: b, 2: c}, operation=op)

    def plage(self, x, a, b, c=0.0, d=1.0):
        return self.n("MapRange", {"Value": x, "From Min": a, "From Max": b, "To Min": c, "To Max": d}, interpolation_type="SMOOTHSTEP")

    def mix(self, f, a, b, mode="MIX"):
        nd = self.nt.nodes.new("ShaderNodeMix")
        nd.data_type, nd.blend_type = "RGBA", mode
        for s, v in ((nd.inputs[0], f), (nd.inputs[6], a), (nd.inputs[7], b)):
            self.lie(v, s)
        return nd.outputs[2]

    def rampe(self, f, stops, interp="LINEAR"):
        nd = self.nt.nodes.new("ShaderNodeValToRGB")
        r = nd.color_ramp
        r.interpolation = interp
        while len(r.elements) < len(stops):
            r.elements.new(0.5)
        for el, (p, c) in zip(r.elements, stops):
            el.position, el.color = p, (c if len(c) == 4 else tuple(c) + (1,))
        self.lie(f, nd.inputs[0])
        return nd.outputs[0]

    def attr(self, nom, sortie="Fac"):
        return self.n("Attribute", sortie=sortie, attribute_name=nom)

    def bump(self, h, dist, force=1.0, normale=None):
        e = {"Height": h, "Distance": dist, "Strength": force}
        if normale is not None:
            e["Normal"] = normale
        return self.n("Bump", e)

    def fin(self, surface):
        self.nt.links.new(surface, self.sortie.inputs["Surface"])
        return self.mat


def attribut(me, nom, valeurs):
    a = me.attributes.new(nom, "FLOAT", "POINT")
    a.data.foreach_set("value", np.asarray(valeurs, np.float32))


def or_(nom="Or", couleur=(0.83, 0.52, 0.17), rugosite=0.27, relief=0.0):
    k = Noeuds(nom)
    pos = k.n("TexCoord", sortie="Object")
    b1 = k.n("TexNoise", {"Vector": pos, "Scale": 9.0, "Detail": 5.0})
    ent = {"Base Color": k.mix(k.plage(b1, 0.35, 0.7), tuple(c * 0.72 for c in couleur) + (1,), couleur + (1,)), "Metallic": 1.0,
           "Roughness": k.plage(b1, 0.3, 0.75, rugosite - 0.07, rugosite + 0.12)}
    if relief:
        ent["Normal"] = k.bump(k.n("TexNoise", {"Vector": pos, "Scale": 45.0, "Detail": 3.0}), relief)
    return k.fin(k.n("BsdfPrincipled", ent))


# ------------------------------------------------------------------ tête humaine de base
def charger_humain(vieux=0.2, bras=-32.0, subdiv=3, bas=-4.6):
    """Charge l'humain CC0, règle l'âge (0 jeune .. 1 vieux), baisse les bras, fige le maillage et le met au repère
    du portrait. Renvoie l'objet « Peau » (tête, cou, épaules), symétrique, sans pose."""
    with bpy.data.libraries.load(BLEND, link=False) as (src, dst):
        dst.objects = [n for n in src.objects]
    obs = [o for o in dst.objects if o is not None]
    for o in obs:
        bpy.context.collection.objects.link(o)
    corps = next(o for o in obs if o.name.startswith("pilote.body"))
    rig = next(o for o in obs if o.type == "ARMATURE")
    cles = corps.data.shape_keys.key_blocks
    for k in cles:
        if "-$yn" in k.name:
            autre = cles.get(k.name.replace("-$yn", "-old"))
            if autre is not None:
                total = k.value + autre.value
                k.value, autre.value = total * (1 - vieux), total * vieux
    # globe oculaire de référence (sommets « helper ») après réglage de l'âge
    base = np.array([x.co for x in cles[0].data])
    forme = base + sum(k.value * (np.array([x.co for x in k.data]) - base) for k in cles[1:])
    gi = corps.vertex_groups["helper-l-eye"].index
    ids = [x.index for x in corps.data.vertices if any(g.group == gi and g.weight > 0.5 for g in x.groups)]
    g = (np.c_[forme[ids], np.ones(len(ids))] @ np.array(corps.matrix_world).T)[:, :3]
    g = (g - CENTRE) * ECHELLE
    decal = OEIL - (g.min(0) + g.max(0)) / 2     # l'âge change la taille : on recale les yeux toujours au même endroit
    for m in list(corps.modifiers):
        if "worksuit" in m.name:
            corps.modifiers.remove(m)
    from mathutils import Matrix
    bpy.context.view_layer.update()
    for cote, s in (("l", 1), ("r", -1)):
        pb = rig.pose.bones["upperarm_" + cote]
        pivot = Matrix.Translation(pb.matrix.translation)
        pb.matrix = pivot @ Matrix.Rotation(math.radians(-bras * s), 4, "Y") @ pivot.inverted() @ pb.matrix
    bpy.context.view_layer.update()
    ev = corps.evaluated_get(bpy.context.evaluated_depsgraph_get())
    me = bpy.data.meshes.new_from_object(ev)
    v = (np.c_[coords(me), np.ones(len(me.vertices))] @ np.array(corps.matrix_world).T)[:, :3]
    v = (v - CENTRE) * ECHELLE + decal
    set_coords(me, v)
    for o in obs:
        bpy.data.objects.remove(o, do_unlink=True)
    me.materials.clear()
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.delete(bm, geom=[x for x in bm.verts if x.co.z < bas or abs(x.co.x) > 4.2], context="VERTS")
    bm.to_mesh(me)
    bm.free()
    while me.vertex_colors:
        me.vertex_colors.remove(me.vertex_colors[0])
    ob = ajouter("Peau", me)
    ob["subdiv"] = subdiv
    me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
    return ob


def subdiviser(ob, niveaux):
    m = ob.modifiers.new("S", "SUBSURF")
    m.levels = m.render_levels = niveaux
    m.uv_smooth = "PRESERVE_BOUNDARIES"
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    ob.modifiers.clear()
    vieux, ob.data = ob.data, me
    bpy.data.meshes.remove(vieux)
    return me


def bosse(v, centre, rayons, deplacement, miroir=True):
    """Déplace en douceur les sommets autour d'un centre (gaussienne), des deux côtés du visage si miroir."""
    r = v.copy()
    for s in ((1, -1) if miroir else (1,)):
        c = np.array([centre[0] * s, centre[1], centre[2]])
        w = np.exp(-(((v - c) / np.asarray(rayons, float)) ** 2).sum(1))
        r += w[:, None] * np.array([deplacement[0] * s, deplacement[1], deplacement[2]])
    return r


def sillon(v, n, ligne, largeur, profondeur, bourrelet=0.4, miroir=True, devant=0.0):
    """Creuse une ride le long d'une ligne vue de face (x, z) ; un léger bourrelet la borde."""
    r = np.zeros(len(v))
    ligne = spline(ligne, 24)
    for s in ((1, -1) if miroir else (1,)):
        d, t = distance_ligne(v[:, [0, 2]] * np.array([s, 1.0]), ligne)
        env = np.sin(np.pi * np.clip(t * 0.94 + 0.03, 0, 1)) ** 0.6
        x = d / largeur
        r += env * profondeur * (-np.exp(-x ** 2) + bourrelet * np.exp(-((x - 1.9) / 0.9) ** 2))
    r *= (v[:, 1] < devant) * lisse(0.15, -0.35, n[:, 1])
    return v + n * r[:, None]


def pose_tete(angle_z, angle_x=0.0, angle_y=0.0, bas=-2.3, haut=-1.0, pivot=(0, 0.25, -1.2)):
    """Fonction de pose : tourne la tête (degrés) en répartissant la torsion sur le cou."""
    piv = np.array(pivot, float)

    def f(p):
        p = np.asarray(p, float)
        w = lisse(bas, haut, p[:, 2])
        q = p - piv
        for axe, ang in ((1, angle_y), (0, angle_x), (2, angle_z)):
            a = np.radians(ang) * w
            i, j = [(1, 2), (2, 0), (0, 1)][axe]
            c, s = np.cos(a), np.sin(a)
            q = q.copy()
            q[:, i], q[:, j] = c * q[:, i] - s * q[:, j], s * q[:, i] + c * q[:, j]
        return q + piv
    return f


# ------------------------------------------------------------------ yeux
def oeil(nom, centre, rayon, regard, mat_globe, mat_cornee, ouverture=0.5, creux=0.12, bombe=0.17):
    """Globe oculaire (iris en creux) et cornée bombée. Le sommet pointe vers `regard`. Attribut « r » : distance à l'axe."""
    nu, nv = 96, 110
    a = np.linspace(0, 2 * np.pi, nu, endpoint=False)
    t = np.linspace(0, 1, nv) ** 1.35 * np.pi * 0.62 + 1e-4
    T, A = np.meshgrid(t, a)
    s, c = np.sin(T), np.cos(T)

    def corps(prof):
        return np.stack([np.sin(T) * np.cos(A), np.sin(T) * np.sin(A), prof], -1).reshape(-1, 3)
    plan = math.sqrt(1 - ouverture ** 2)
    k = lisse(ouverture * 1.04, ouverture * 0.93, s) * (c > 0)
    globe = corps(c * (1 - k) + k * (plan - creux * (1 - (s / ouverture) ** 2) * 0.6 - 0.02))
    dome = np.where((c > 0) & (s < ouverture * 1.16), bombe * np.clip(1 - (s / (ouverture * 1.16)) ** 2, 0, 1) ** 1.25, 0)
    corn = corps(c + dome) * 1.006
    q = (Vector(regard) - Vector(centre)).to_track_quat("Z", "Y").to_matrix()
    R = np.array(q)
    f = grille(nu, nv, True)
    g = maillage(nom, (globe * rayon) @ R.T + centre, f, mat_globe)
    attribut(g.data, "r", s.ravel() + (c.ravel() < 0) * 2)
    attribut(g.data, "ang", (np.abs(A / np.pi - 1)).ravel())
    attribut(g.data, "cx", (s * np.cos(A)).ravel())
    attribut(g.data, "cy", (s * np.sin(A)).ravel())
    h = maillage(nom + "_cornee", (corn * rayon) @ R.T + centre, f, mat_cornee)
    h.visible_shadow = False
    return g, h


def mat_cornee(nom="Cornee", rug=0.015):
    k = Noeuds(nom)
    fr = k.n("Fresnel", {"IOR": 1.45})
    return k.fin(k.n("MixShader", {0: fr, 1: k.n("BsdfTransparent"), 2: k.n("BsdfGlossy", {"Roughness": rug})}))


def mat_oeil_humain(ouverture=0.5):
    k = Noeuds("Oeil")
    r = k.math("DIVIDE", k.attr("r"), ouverture)
    v = k.n("CombineXYZ", {0: k.attr("cx"), 1: k.attr("cy"), 2: 0.0})
    # fibres radiales de l'iris : bruit étiré le long du rayon
    dir_ = k.n("VectorMath", {0: v}, operation="NORMALIZE")
    fib = k.n("TexNoise", {"Vector": k.n("VectorMath", {0: dir_, 1: (r_ := k.n("CombineXYZ", {2: k.math("MULTIPLY", r, 0.35)}))}, operation="ADD"),
                           "Scale": 13.0, "Detail": 6.0, "Roughness": 0.7})
    iris = k.rampe(k.math("ADD", k.math("MULTIPLY", fib, 0.75), k.math("MULTIPLY", r, 0.18)),
                   [(0.28, (0.045, 0.02, 0.008)), (0.45, (0.2, 0.1, 0.035)), (0.62, (0.42, 0.25, 0.09)), (0.8, (0.62, 0.45, 0.22))])
    iris = k.mix(k.plage(r, 0.72, 0.99), iris, (0.02, 0.012, 0.008, 1))
    iris = k.mix(k.plage(r, 0.40, 0.345), iris, (0.001, 0.001, 0.001, 1))
    veines = k.n("TexNoise", {"Vector": k.n("VectorMath", {0: v, 1: (1.0, 5.0, 1.0)}, operation="MULTIPLY"), "Scale": 5.0, "Detail": 6.0, "Distortion": 2.5})
    blanc = k.mix(k.math("MULTIPLY", k.plage(r, 1.1, 2.0), 0.35), (0.62, 0.575, 0.53, 1), (0.6, 0.36, 0.3, 1))
    blanc = k.mix(k.math("MULTIPLY", k.plage(k.math("ABSOLUTE", k.math("SUBTRACT", veines, 0.5)), 0.03, 0.0), 0.28), blanc, (0.5, 0.12, 0.08, 1))
    coul = k.mix(k.plage(r, 0.95, 1.07), iris, blanc)
    return k.fin(k.n("BsdfPrincipled", {"Base Color": coul, "Roughness": 0.35, "Subsurface Weight": k.plage(r, 1.0, 1.1, 0, 0.25),
                                        "Subsurface Scale": 0.03, "Normal": k.bump(fib, 0.01)}))


# ------------------------------------------------------------------ mèches (courbes de cheveux)
def semer(ob, n, masque, graine=1):
    """Tire n racines sur la peau, avec une densité donnée par masque(points, normales) entre 0 et 1."""
    me = ob.data
    me.calc_loop_triangles()
    tri = np.empty(len(me.loop_triangles) * 3, np.int32)
    me.loop_triangles.foreach_get("vertices", tri)
    tri = tri.reshape(-1, 3)
    v, nn = coords(me), normales(me)
    p = v[tri]
    cen, nor = p.mean(1), nn[tri].mean(1)
    poids = np.linalg.norm(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]), axis=1) * np.clip(masque(cen, nor), 0, 1)
    rng = np.random.default_rng(graine)
    t = rng.choice(len(tri), n, p=poids / poids.sum())
    a, b = rng.random(n), rng.random(n)
    m = a + b > 1
    a[m], b[m] = 1 - a[m], 1 - b[m]
    w = np.stack([1 - a - b, a, b], 1)[:, :, None]
    nr = (nn[tri[t]] * w).sum(1)
    return (p[t] * w).sum(1), nr / np.linalg.norm(nr, axis=1, keepdims=True)


def meches(nom, pts, rayon, mat, attributs=None, bout=0.25):
    """Objet cheveux : pts = (n, k, 3) ; rayon à la racine, aminci vers la pointe ; attributs par mèche."""
    n, k, _ = pts.shape
    cu = bpy.data.hair_curves.new(nom)
    cu.add_curves([k] * n)
    cu.attributes["position"].data.foreach_set("vector", np.asarray(pts, np.float32).ravel())
    r = cu.attributes.get("radius") or cu.attributes.new("radius", "FLOAT", "POINT")
    prof = 1 - (1 - bout) * np.linspace(0, 1, k) ** 2.2
    r.data.foreach_set("value", np.asarray(np.broadcast_to(np.asarray(rayon, float).reshape(-1, 1), (n, 1)) * prof, np.float32).ravel())
    for a, val in (attributs or {}).items():
        at = cu.attributes.new(a, "FLOAT", "CURVE")
        at.data.foreach_set("value", np.asarray(val, np.float32))
    return ajouter(nom, cu, mat)


def mat_cheveux(nom, sombre, clair, rug=0.32):
    """Cheveux : l'attribut « gris » (0..1, par mèche) mélange la couleur sombre et la couleur claire."""
    k = Noeuds(nom)
    c = k.mix(k.attr("gris"), sombre + (1,), clair + (1,))
    h = k.n("BsdfHairPrincipled", {"Color": c, "Roughness": rug, "Radial Roughness": 0.45, "Random Roughness": 0.25}, parametrization="COLOR", model="CHIANG")
    return k.fin(h)


def pousser(racines, normales_, arbre, longueur, direction, garde, pas=12, meche=0.0, graine=3, frise=0.0):
    """Fait pousser des mèches pas à pas. direction(p, n, t) -> flux souhaité ; garde(t) -> hauteur mini au-dessus de la peau."""
    rng = np.random.default_rng(graine)
    n = len(racines)
    p = racines.copy()
    nor = normales_.copy()
    d = None
    out = [p.copy()]
    long_ = np.broadcast_to(np.asarray(longueur, float), (n,))
    ds = (long_ / (pas - 1))[:, None]
    alea = rng.normal(0, 1, (n, 3))
    for i in range(1, pas):
        t = i / (pas - 1)
        w = direction(p, nor, t)
        w = w / np.maximum(np.linalg.norm(w, axis=1, keepdims=True), 1e-6)
        w = w + frise * alea + frise * 0.6 * rng.normal(0, 1, (n, 3))
        d = w if d is None else 0.45 * d + 0.55 * w
        d = d / np.linalg.norm(d, axis=1, keepdims=True)
        p = p + d * ds
        gt = np.broadcast_to(np.asarray(garde(t), float), (n,))
        for j in range(n):
            g = gt[j]
            q, nq, _, _ = arbre.find_nearest(p[j])
            if q is None:
                continue
            nor[j] = nq
            h = (p[j, 0] - q[0]) * nq[0] + (p[j, 1] - q[1]) * nq[1] + (p[j, 2] - q[2]) * nq[2]
            if h < g:
                p[j] += np.array(nq) * (g - h)
        out.append(p.copy())
    out = np.stack(out, 1)
    if meche:
        # regroupe les mèches : chacune se rapproche d'une mèche guide voisine, surtout vers la pointe
        ng = max(1, n // 45)
        g = rng.choice(n, ng, replace=False)
        from mathutils.kdtree import KDTree
        kd = KDTree(ng)
        for a, j in enumerate(g):
            kd.insert(racines[j], a)
        kd.balance()
        pr = np.array([g[kd.find(r)[1]] for r in racines])
        w = (np.linspace(0, 1, pas) ** 1.2 * meche)[None, :, None] * rng.uniform(0.5, 1, (n, 1, 1))
        ec = racines[:, None] - racines[pr][:, None]
        out = out * (1 - w) + (out[pr] + ec * 0.35) * w
    return out


def arbre_de(ob):
    me = ob.data
    me.calc_loop_triangles()
    tri = np.empty(len(me.loop_triangles) * 3, np.int32)
    me.loop_triangles.foreach_get("vertices", tri)
    return BVHTree.FromPolygons(coords(me).tolist(), tri.reshape(-1, 3).tolist())


# ------------------------------------------------------------------ le Solarien
def mat_peau():
    img = next(i for i in bpy.data.images if "lightskinned" in i.name)
    k = Noeuds("Peau")
    uv = k.n("TexCoord", sortie="UV")
    pos = k.n("TexCoord", sortie="Object")
    tex = k.n("TexImage", {"Vector": uv}, image=img)
    tache = k.n("TexNoise", {"Vector": pos, "Scale": 3.5, "Detail": 6.0, "Roughness": 0.65})
    fin_ = k.n("TexNoise", {"Vector": pos, "Scale": 26.0, "Detail": 5.0, "Roughness": 0.7})
    c = k.mix(1.0, tex, (1.0, 0.86, 0.76, 1), "MULTIPLY")
    c = k.mix(k.math("MULTIPLY", k.plage(tache, 0.45, 0.75), 0.25), c, (0.62, 0.3, 0.2, 1))
    c = k.mix(k.math("MULTIPLY", k.plage(fin_, 0.56, 0.75), 0.22), c, (0.42, 0.2, 0.12, 1))
    c = k.mix(k.math("MULTIPLY", k.attr("rouge"), 0.5), c, (0.66, 0.24, 0.17, 1))
    c = k.mix(k.math("MULTIPLY", k.attr("creux"), 0.4), c, (0.2, 0.08, 0.05, 1))
    pores = k.n("TexVoronoi", {"Vector": pos, "Scale": 85.0, "Randomness": 1.0}, feature="F1")
    grain = k.n("TexNoise", {"Vector": pos, "Scale": 130.0, "Detail": 3.0})
    h = k.math("ADD", k.math("MULTIPLY", k.plage(pores, 0.0, 0.42), 0.65), k.math("MULTIPLY", grain, 0.5))
    n1 = k.bump(h, 0.005, 0.6)
    n1 = k.bump(k.n("TexNoise", {"Vector": pos, "Scale": 14.0, "Detail": 4.0}), 0.015, 0.3, n1)
    rug = k.math("ADD", k.plage(fin_, 0.3, 0.7, 0.4, 0.54), k.math("MULTIPLY", k.attr("gras"), -0.1))
    return k.fin(k.n("BsdfPrincipled", {
        "Base Color": c, "Roughness": rug, "Normal": n1, "Subsurface Weight": 0.22, "Subsurface Radius": (1.0, 0.32, 0.16),
        "Subsurface Scale": 0.11, "Specular IOR Level": 0.45, "Coat Weight": 0.08, "Coat Roughness": 0.3}))


def visage(v):
    """Remodelage des traits : un homme d'une cinquantaine d'années, nez fort, sourire confiant."""
    v = bosse(v, (0, -1.2, -0.12), (0.12, 0.35, 0.26), (0, -0.07, 0.0), False)      # arête du nez
    v = bosse(v, (0, -1.25, -0.37), (0.16, 0.2, 0.12), (0, -0.03, -0.03), False)    # pointe
    v = bosse(v, (0.15, -1.02, -0.4), (0.09, 0.15, 0.1), (0.03, 0, 0))              # ailes
    v = bosse(v, (0.6, -0.75, -0.28), (0.24, 0.3, 0.2), (0.03, -0.05, 0.02))        # pommettes
    v = bosse(v, (0.55, -0.65, -0.72), (0.2, 0.35, 0.22), (-0.03, 0.03, 0))         # creux des joues
    v = bosse(v, (0.6, -0.2, -1.0), (0.25, 0.4, 0.25), (0.05, 0, -0.02))            # angle de la mâchoire
    v = bosse(v, (0, -1.0, -1.08), (0.3, 0.3, 0.18), (0, -0.06, -0.02), False)      # menton
    v = bosse(v, (0.3, -1.0, 0.3), (0.28, 0.25, 0.1), (0, -0.05, -0.015))           # arcade
    # sourire léger : coins de la bouche remontés et écartés, joues soulevées
    v = bosse(v, (0.27, -0.95, -0.73), (0.13, 0.25, 0.1), (0.045, 0.025, 0.095))
    v = bosse(v, (0.45, -0.85, -0.42), (0.18, 0.3, 0.15), (0.01, -0.035, 0.03))
    v = bosse(v, (0.31, -0.93, 0.15), (0.17, 0.12, 0.06), (0, -0.005, 0.045))       # paupière haute plus ouverte
    return v


def rides(v, n):
    v = sillon(v, n, [(0.19, -0.34), (0.29, -0.44), (0.37, -0.58), (0.41, -0.74)], 0.03, 0.026, 0.5)     # nez-bouche
    v = sillon(v, n, [(0.14, -0.1), (0.24, -0.16), (0.36, -0.16), (0.46, -0.09)], 0.025, 0.01, 0.3)      # cernes
    for a, z in ((0.0, 0.47), (0.01, 0.6), (0.0, 0.73)):
        v = sillon(v, n, [(-0.42, z - 0.02), (-0.25, z + 0.03 + a), (0.0, z - 0.01), (0.25, z + 0.035), (0.44, z)], 0.017, 0.0065, 0.3, False)
    v = sillon(v, n, [(0.06, 0.2), (0.075, 0.3), (0.06, 0.38)], 0.018, 0.004, 0.3)                       # ride du lion
    for z1, z2 in ((0.1, 0.15), (0.05, 0.055), (0.0, -0.05)):
        v = sillon(v, n, [(0.52, z1), (0.58, (z1 + z2) / 2 + 0.005), (0.65, z2)], 0.012, 0.005, 0.2)      # patte d'oie
    return v


def bord_paupiere(arbre, x, sens):
    """Bord de la paupière (sens +1 : haute, -1 : basse) à l'abscisse x : on monte jusqu'à toucher la peau devant l'oeil."""
    for k in range(60):
        z = OEIL[2] + 0.005 + sens * k * 0.004
        q = arbre.ray_cast(Vector((x, -2.5, z)), Vector((0, 1, 0)))[0]
        dx = min(1.0, abs(abs(x) - OEIL[0]) / R_OEIL)
        if q is not None and q.y < OEIL[1] - R_OEIL * math.sqrt(1 - dx * dx) + 0.03:
            return np.array(q)
    return None


def cils(arbre, n=70, long_haut=0.05, long_bas=0.02):
    rng = np.random.default_rng(5)
    out = []
    for s in (1, -1):
        for sens, lon, nb in ((1, long_haut, n), (-1, long_bas, n // 2)):
            for u in np.linspace(0.04, 0.98, nb):
                x = s * (0.175 + 0.28 * u) + rng.normal(0, 0.001)
                q = bord_paupiere(arbre, x, sens)
                if q is None:
                    continue
                L = lon * (0.6 + 0.5 * u) * rng.uniform(0.75, 1.1)
                d = np.array([s * (u - 0.35) * 0.7 + rng.normal(0, 0.08), -1.0, 0.05 * sens])
                t = np.linspace(0, 1, 6)[:, None]
                out.append(q + d * L * t * (1 - 0.25 * t) + np.array([0, 0, sens * L * 0.75]) * t ** 2)
    return np.array(out)


def cheveux(peau, arbre):
    """Chevelure ramenée en arrière, barbe courte, sourcils et cils. Renvoie (nom, points, rayon, matériau, gris)."""
    rng = np.random.default_rng(11)
    out = []
    m_tete = mat_cheveux("Cheveux", (0.022, 0.012, 0.007), (0.36, 0.34, 0.32), 0.34)
    m_poil = mat_cheveux("Poils", (0.04, 0.02, 0.01), (0.38, 0.36, 0.34), 0.4)

    def limite(p):
        phi = np.degrees(np.arctan2(np.abs(p[:, 0]), -(p[:, 1] - 0.1)))
        return np.interp(phi, [0, 18, 34, 46, 56, 66, 74, 82, 92, 104, 116, 130, 180],
                         [0.74, 0.8, 0.86, 0.72, 0.5, 0.36, 0.1, 0.0, 0.3, 0.3, 0.0, -0.45, -0.8]), phi

    def m_cheveux(p, n):
        z, phi = limite(p)
        oreille = (np.abs(p[:, 0]) > 0.79) & (p[:, 2] < 0.27) & (p[:, 1] > -0.05) & (p[:, 1] < 0.45)
        return lisse(-0.02, 0.12, p[:, 2] - z + 0.03 * bruit(p * 9)) * (~oreille) * (p[:, 2] > -1.1)

    r, nr = semer(peau, 52000, m_cheveux, 2)
    haut = lisse(0.45, 0.95, r[:, 2])
    _, phi = limite(r)
    lon = (0.42 + 0.95 * haut) * rng.uniform(0.75, 1.1, len(r)) * np.interp(phi, [0, 60, 82, 110, 180], [1, 0.95, 0.42, 0.9, 0.9])
    vol = (0.03 + 0.13 * haut) * rng.uniform(0.15, 1, len(r))
    onde = bruit(r * 2.2, 4)

    def flux(p, n, t):
        cote = 1 - lisse(0.5, 0.95, p[:, 2])
        w = np.stack([0.16 * onde + 0.25 * np.sign(r[:, 0]) * haut, np.ones(len(p)), -0.15 - 0.55 * cote], 1)
        w[:, 2] += (p[:, 1] < -0.5) * 0.5 * haut
        w -= n * (w * n).sum(1)[:, None]
        return w + n * ((1.1 * haut + 0.25) * max(0, 1 - t * 4.5))[:, None] - n * (0.3 * t)

    pts = pousser(r, nr, arbre, lon, flux, lambda t: 0.012 + vol * min(1, t * 3.5), 13, 0.75, 3, 0.07)
    gris = np.clip(0.1 + 0.42 * lisse(55, 80, phi) * (1 - haut) + rng.normal(0, 0.16, len(r)) + 0.2 * bruit(r * 3, 8), 0.0, 1)
    gris = np.where(rng.random(len(r)) < 0.12, 0.9, gris)
    out.append(("Cheveux", pts, 0.0019, m_tete, gris))

    def m_barbe(p, n):
        ax = np.abs(p[:, 0])
        joue = np.interp(ax, [0, 0.16, 0.3, 0.42, 0.55, 0.66, 0.74], [-0.5, -0.5, -0.6, -0.66, -0.55, -0.25, 0.05])
        levre = ((ax / 0.3) ** 2 + ((p[:, 2] + 0.74) / 0.1) ** 2) < 1
        mouche = (ax > 0.07) * (ax < 0.2) * (p[:, 2] > -0.95) * (p[:, 2] < -0.8)
        avant = p[:, 1] < np.interp(ax, [0, 0.35, 0.5], [-0.9, -0.82, 2.0])
        avant |= p[:, 2] < -1.0
        oreille = (p[:, 1] > -0.06) & (p[:, 2] > -0.75) | (p[:, 1] > 0.15)
        m = lisse(0.0, 0.09, joue - p[:, 2] + 0.03 * bruit(p * 10)) * lisse(-1.32, -1.16, p[:, 2])
        return m * (~levre) * avant * (~oreille) * (1 - 0.75 * mouche) * (n @ np.array([0, 0, 1]) < 0.75)

    r, nr = semer(peau, 30000, m_barbe, 6)
    ax = np.abs(r[:, 0])
    menton = np.exp(-(ax / 0.35) ** 2) * lisse(-0.8, -1.0, r[:, 2])
    lon = (0.065 + 0.15 * menton + 0.045 * lisse(-0.3, -0.8, r[:, 2])) * rng.uniform(0.7, 1.1, len(r))
    moustache = (r[:, 2] > -0.68) & (ax < 0.34)

    def flux_b(p, n, t):
        w = np.stack([np.where(moustache, 1.1, 0.1) * np.clip(r[:, 0] / 0.09, -1, 1), np.full(len(p), 0.1), np.full(len(p), -1.0)], 1)
        w -= n * (w * n).sum(1)[:, None]
        return w + n * (0.4 - 0.35 * t)

    pts = pousser(r, nr, arbre, lon, flux_b, lambda t: 0.004 + 0.02 * t, 8, 0.35, 7, 0.16)
    gris = np.clip(0.3 + 0.5 * menton + 0.25 * lisse(-0.6, -0.1, r[:, 2]) + rng.normal(0, 0.25, len(r)), 0.02, 1)
    out.append(("Barbe", pts, 0.0021, m_poil, gris))

    ligne = spline([(0.12, 0.165), (0.24, 0.225), (0.42, 0.275), (0.58, 0.2)], 30)

    def m_sourcil(p, n):
        d, t = distance_ligne(np.stack([np.abs(p[:, 0]), p[:, 2]], 1), ligne)
        return lisse(1.0, 0.45, d / (0.05 * (1 - 0.6 * t ** 2))) * (p[:, 1] < -0.5) * (0.35 + 0.65 * lisse(0, 0.12, t))

    r, nr = semer(peau, 2000, m_sourcil, 9)
    _, ts = distance_ligne(np.stack([np.abs(r[:, 0]), r[:, 2]], 1), ligne)

    def flux_s(p, n, t):
        w = np.stack([np.sign(r[:, 0]) * (0.5 + 0.8 * ts), np.full(len(p), 0.0), 0.75 - 1.35 * ts], 1)
        w -= n * (w * n).sum(1)[:, None]
        return w + n * (0.3 - 0.35 * t)

    pts = pousser(r, nr, arbre, 0.13 * rng.uniform(0.6, 1.1, len(r)), flux_s, lambda t: 0.004 + 0.008 * t, 7, 0.2, 10, 0.12)
    out.append(("Sourcils", pts, 0.0022, m_poil, np.clip(rng.normal(0.16, 0.2, len(r)), 0, 1)))
    c = cils(arbre)
    out.append(("Cils", c, 0.0013, m_poil, np.zeros(len(c))))
    return out


# ------------------------------------------------------------------ l'habit
def habit_de_corps(peau_me, ecart, tours=6, niveaux=2, bas=-1.35):
    """Copie le haut du corps (maillage de base), l'écarte de la peau et le lisse : base d'un vêtement ajusté."""
    import bmesh
    v, n = coords(peau_me), normales(peau_me)
    me = peau_me.copy()
    # les bords ouverts (bras et buste coupés) restent en place, sinon le lissage les rétracte
    nf = {}
    for pol in me.polygons:
        for e in pol.edge_keys:
            nf[e] = nf.get(e, 0) + 1
    w = np.ones(len(v))
    w[[i for e, q in nf.items() if q == 1 for i in e]] = 0
    set_coords(me, lisser(v + n * ecart, aretes(me), w, tours))
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.delete(bm, geom=[x for x in bm.verts if v[x.index, 2] > bas], context="VERTS")
    # les morceaux isolés (intérieur) disparaissent : on garde le plus grand
    reste, blocs = set(bm.verts), []
    while reste:
        pile, bloc = [reste.pop()], []
        while pile:
            x = pile.pop()
            bloc.append(x)
            for e in x.link_edges:
                y = e.other_vert(x)
                if y in reste:
                    reste.discard(y)
                    pile.append(y)
        blocs.append(bloc)
    grand = max(blocs, key=len)
    bmesh.ops.delete(bm, geom=[x for b in blocs if b is not grand for x in b], context="VERTS")
    bm.to_mesh(me)
    bm.free()
    me.materials.clear()
    for a in [a.name for a in me.attributes if a.name in ("rouge", "creux", "gras")]:
        me.attributes.remove(me.attributes[a])
    ob = ajouter("Habit", me)
    subdiviser(ob, niveaux)
    return ob


def velours(nom, fond, motif, taille=0.34, rug_motif=0.32, sheen=0.6):
    """Velours façonné : fond mat, motif en ogive tissé satiné (mêmes teintes, brillance différente)."""
    k = Noeuds(nom)
    pos = k.n("TexCoord", sortie="Object")
    sx = k.n("SeparateXYZ", {0: pos}, sortie=None)
    tau = 2 * math.pi / taille
    x, z = k.math("MULTIPLY", sx.outputs[0], tau), k.math("MULTIPLY", sx.outputs[2], tau * 0.62)
    a = k.math("ADD", k.math("COSINE", x), k.math("COSINE", z))
    b = k.math("ABSOLUTE", a)
    anneau = k.math("MAXIMUM", k.plage(k.math("ABSOLUTE", k.math("SUBTRACT", b, 0.42)), 0.16, 0.08), k.plage(b, 1.25, 1.4))
    c = k.math("COSINE", k.math("MULTIPLY", x, 2.0))
    c = k.math("ADD", c, k.math("COSINE", k.math("MULTIPLY", z, 3.0)))
    m = k.math("MAXIMUM", anneau, k.math("MULTIPLY", k.plage(c, 0.9, 1.2), k.plage(b, 0.6, 0.8)))
    fil = k.n("TexNoise", {"Vector": k.n("VectorMath", {0: pos, 1: (60.0, 60.0, 220.0)}, operation="MULTIPLY"), "Scale": 1.0, "Detail": 2.0})
    usure = k.n("TexNoise", {"Vector": pos, "Scale": 2.5, "Detail": 5.0})
    coul = k.mix(m, fond + (1,), motif + (1,))
    coul = k.mix(k.plage(usure, 0.35, 0.8, 0.0, 0.35), coul, tuple(1.6 * q for q in fond) + (1,))
    n1 = k.bump(m, 0.012, 0.7)
    n1 = k.bump(fil, 0.006, 0.6, n1)
    return k.fin(k.n("BsdfPrincipled", {"Base Color": coul, "Roughness": k.math("ADD", k.math("MULTIPLY", m, rug_motif - 0.75), 0.75), "Normal": n1,
                                        "Sheen Weight": sheen, "Sheen Roughness": 0.35, "Sheen Tint": tuple(min(1, 5 * q + 0.1) for q in motif) + (1,)}))


def mat_lin():
    k = Noeuds("Soie_claire")
    pos = k.n("TexCoord", sortie="Object")
    f = k.n("TexNoise", {"Vector": k.n("VectorMath", {0: pos, 1: (180.0, 180.0, 60.0)}, operation="MULTIPLY"), "Scale": 1.0})
    return k.fin(k.n("BsdfPrincipled", {"Base Color": (0.6, 0.54, 0.43, 1), "Roughness": 0.6, "Subsurface Weight": 0.2, "Subsurface Scale": 0.04,
                                        "Sheen Weight": 0.3, "Normal": k.bump(f, 0.006, 0.5)}))


def col(theta, h, rayon=1.0, ecart=0.0):
    """Surface du col montant. theta : 0 devant, +-pi derrière ; h : 0 en bas, 1 en haut."""
    c = (1 - np.cos(theta)) / 2                        # 0 devant, 1 derrière
    bas, haut = -2.3 + 0.5 * c ** 0.8, -1.46 + 0.4 * c
    evase = 1 + 0.05 * (1 - h) ** 2 * 3 + 0.05 * h ** 3
    rx, ry = 0.77 * rayon * evase + ecart, 0.72 * rayon * evase + ecart
    cy = 0.27 + 0.1 * (1 - h) * (c - 0.5) - 0.05 * h
    return np.stack([np.sin(theta) * rx, cy - np.cos(theta) * ry, bas + (haut - bas) * h], -1)


def sur_surface(arbre, pts, ecart=0.0):
    """Projette des points (x, z) vus de face sur un vêtement ; écart vers l'extérieur."""
    out = []
    for x, z in pts:
        q, n, _, _ = arbre.ray_cast(Vector((x, -6, z)), Vector((0, 1, 0)))
        if q is None:
            continue
        n = n if n.y < 0 else -n
        out.append(np.array(q + n * ecart))
    return np.array(out)


def spirale(c, r, a0, tours, sens, n=40):
    t = np.linspace(0, 1, n)
    a = a0 + sens * 2 * np.pi * tours * t
    rr = r * (1 - 0.86 * t)
    return np.stack([c[0] + rr * np.cos(a), c[1] + rr * np.sin(a)], 1)


def rinceau(haut, bas, larg, pas):
    """Motif brodé vertical (x > 0) : volutes alternées et feuilles ; renvoie des lignes (x, z) et leur grosseur."""
    L, R = [], []
    z, k = haut, 0
    while z > bas:
        c = (larg * 0.52, z - pas * 0.5)
        r = pas * 0.42
        sp = spirale(c, r, np.pi * 0.5, 1.6, 1 if k % 2 else -1)
        L.append(sp); R.append(np.linspace(0.013, 0.007, len(sp)))
        L.append(sp * [1, 1] + (np.array(c) - sp) * 0.13); R.append(np.full(len(sp), 0.005))
        for a in np.linspace(0.3, 2 * np.pi, 7)[:-1]:            # feuilles effilées autour de la volute
            q = np.array(c) + r * np.array([np.cos(a), np.sin(a)])
            d = np.array([np.cos(a + 0.6), np.sin(a + 0.6)]) * pas * 0.17
            t = np.linspace(0, 1, 9)[:, None]
            L.append(q + d * t + np.array([-d[1], d[0]]) * 0.35 * np.sin(np.pi * t)); R.append(0.002 + 0.012 * np.sin(np.pi * t[:, 0]) ** 0.8)
        z -= pas
        k += 1
    return L, R


def medaille(centre, rayon, arbre, m_or, m_pierre):
    """Médaille de guilde : soleil en relief, bord à grènetis, pierre d'ambre au centre."""
    nu, nv = 192, 70
    a = np.linspace(0, 2 * np.pi, nu, endpoint=False)
    r = np.linspace(0.001, 1, nv)
    R, A = np.meshgrid(r, a)
    long_ = 0.62 + 0.16 * (np.cos(A * 8) > 0)
    ray = np.clip(1 - np.abs(((A * 16 / (2 * np.pi) + 0.5) % 1) - 0.5) * 2 / np.maximum(1.05 - R / long_, 1e-3), 0, 1) * (R > 0.3) * (R < long_)
    h = 0.02 + 0.085 * ray + 0.10 * lisse(0.82, 0.88, R) * lisse(1.0, 0.95, R) + 0.07 * lisse(0.3, 0.2, R)
    v = np.stack([centre[0] + rayon * R * np.cos(A), centre[1] - rayon * h * 1.6, centre[2] + rayon * R * np.sin(A)], -1).reshape(-1, 3)
    maillage("Medaille", v, grille(nu, nv, True), m_or)
    perles = []
    for b in np.linspace(0, 2 * np.pi, 40, endpoint=False):
        perles.append(np.array(centre) + rayon * np.array([0.77 * np.cos(b), -0.07, 0.77 * np.sin(b)]))
    billes("Grenetis", perles, rayon * 0.04, m_or)
    billes("Pierre", [np.array(centre) + [0, -rayon * 0.17, 0]], rayon * 0.23, m_pierre, (1, 0.55, 1))
    t = np.linspace(0, 2 * np.pi, 60)
    tube("Sertissure", [np.array(centre) + rayon * np.stack([0.24 * np.cos(t), np.full(60, -0.19), 0.24 * np.sin(t)], 1)], rayon * 0.035, m_or)


def billes(nom, centres, rayon, mat, aplat=(1, 1, 1)):
    nu, nv = 24, 14
    a, t = np.linspace(0, 2 * np.pi, nu, endpoint=False), np.linspace(0.001, np.pi - 0.001, nv)
    T, A = np.meshgrid(t, a)
    b = np.stack([np.sin(T) * np.cos(A), np.sin(T) * np.sin(A), np.cos(T)], -1).reshape(-1, 3) * rayon * np.array(aplat)
    f = np.array(grille(nu, nv, True))[:, ::-1]
    v = np.concatenate([b + c for c in centres])
    fs = np.concatenate([f + i * len(b) for i in range(len(centres))])
    return maillage(nom, v, fs, mat)


def mat_pierre(nom, couleur):
    k = Noeuds(nom)
    return k.fin(k.n("BsdfPrincipled", {"Base Color": couleur + (1,), "Roughness": 0.04, "IOR": 1.6, "Transmission Weight": 0.5,
                                        "Coat Weight": 1.0, "Emission Color": couleur + (1,), "Emission Strength": 0.12}))


def habit(base):
    """Pourpoint de velours bleu nuit, col montant brodé, doublure de soie, pelisse à bord de zibeline, collier de guilde."""
    import bmesh
    m_or, m_fil = or_("Or"), or_("Fil_d_or", (0.86, 0.56, 0.19), 0.36, 0.01)
    m_v = velours("Velours_nuit", (0.006, 0.009, 0.022), (0.02, 0.03, 0.07))
    m_m = velours("Velours_pelisse", (0.016, 0.005, 0.006), (0.026, 0.008, 0.009), 0.30, 0.62, 0.3)
    pourpoint = habit_de_corps(base, 0.10)
    pourpoint.data.materials.append(m_v)
    bm = bmesh.new()
    bm.from_mesh(pourpoint.data)                       # sous la pelisse on n'en garde que le devant
    bmesh.ops.delete(bm, geom=[x for x in bm.verts if abs(x.co.x) > 1.05], context="VERTS")
    bm.to_mesh(pourpoint.data)
    bm.free()

    # pelisse : même base plus écartée, ouverte en biais sur le devant
    pelisse = habit_de_corps(base, 0.2, 9, 3, -1.15)
    me = pelisse.data
    v, n = coords(me), normales(me)
    ang = np.arctan2(v[:, 0], -(v[:, 1] - 0.25))
    loin = lisse(0.8, 2.0, np.hypot(v[:, 0], v[:, 1] - 0.25))
    # plis du tissu lourd, qui partent du cou et s'ouvrent sur l'épaule
    plis = np.sin(ang * 9 + 1.6 * bruit(v * 0.9, 3) + 0.8 * np.sign(v[:, 0])) * 0.075 + bruit(v * np.array([1.6, 1.6, 0.8]), 12) * 0.07
    set_coords(me, v + n * (plis * loin)[:, None])
    bm = bmesh.new()
    bm.from_mesh(me)
    moities = []
    for s in (1, -1):
        b2 = bm.copy()
        nrm = Vector((s * 1.0, 0, -0.16)).normalized()
        bmesh.ops.bisect_plane(b2, geom=b2.verts[:] + b2.edges[:] + b2.faces[:], dist=1e-5, plane_co=(s * 0.68, 0, -2.2), plane_no=nrm, clear_inner=True)
        m2 = bpy.data.meshes.new("Pelisse")
        b2.to_mesh(m2)
        b2.free()
        o = ajouter("Pelisse%d" % s, m2, m_m)
        moities.append(o)
    bm.free()
    bpy.data.objects.remove(pelisse)
    rng = np.random.default_rng(21)
    m_four = mat_cheveux("Zibeline", (0.018, 0.008, 0.004), (0.16, 0.085, 0.045), 0.4)
    for s, o in zip((1, -1), moities):
        nrm = np.array([s * 1.0, 0, -0.16]) / math.hypot(1, 0.16)
        ori = np.array([s * 0.68, 0, -2.2])

        def m_f(p, n):
            d = (p - ori) @ nrm
            return (d < 0.40) * (n[:, 1] < 0.75) * (p[:, 2] > -3.7)
        r, nr = semer(o, 36000, m_f, 30 + s)
        d0 = (r - ori) @ nrm
        t = np.linspace(0, 1, 7)[None, :, None]
        base_dir = nr * 0.75 + np.array([0, -0.05, -0.75]) + nrm * ((d0 - 0.18) * 3.0)[:, None]
        g1, g2 = bruit(r * 7, 5), bruit(r * 7, 6)
        base_dir += np.stack([g1, g2 * 0.4, g2], 1) * 0.6 + rng.normal(0, 0.16, (len(r), 3))
        base_dir /= np.linalg.norm(base_dir, axis=1, keepdims=True)
        lon = (0.17 * rng.uniform(0.6, 1.15, len(r)))[:, None, None]
        pts = r[:, None] + base_dir[:, None] * lon * t + np.array([0, 0.0, -0.35]) * lon * t ** 2
        meches("Fourrure%d" % s, pts, 0.0026, m_four, {"gris": np.clip(rng.normal(0.3, 0.28, len(r)) + 0.25 * g1, 0, 1)}, 0.15)

    # col montant : deux bords écartés devant, épaisseur, passepoil d'or, doublure de soie claire
    nu, nv = 180, 28
    h = np.linspace(0, 1, nv)
    ouv = 0.07 + 0.20 * h ** 1.5
    th = np.linspace(0, 1, nu)[:, None] * (2 * np.pi - 2 * ouv) + ouv
    H = np.broadcast_to(h, th.shape)
    o = maillage("Col", col(th, H).reshape(-1, 3), grille(nu, nv), m_v)
    so = o.modifiers.new("E", "SOLIDIFY")
    so.thickness, so.offset = 0.05, 0
    bord = np.concatenate([np.stack([ouv, h], 1), np.stack([np.linspace(ouv[-1], 2 * np.pi - ouv[-1], 160), np.ones(160)], 1), np.stack([2 * np.pi - ouv, h], 1)[::-1]])
    ligne = col(bord[:, 0], bord[:, 1], ecart=0.012)
    tube("Passepoil", [ligne], 0.022, m_fil)
    ret = bord.copy()
    ret[:, 1] = np.minimum(ret[:, 1], 0.9)
    ret[:, 0] = np.clip(ret[:, 0], ouv[-1] * 0 + np.interp(ret[:, 1], h, ouv) + 0.07, 2 * np.pi - np.interp(ret[:, 1], h, ouv) - 0.07)
    tube("Filet", [col(ret[:, 0], ret[:, 1], ecart=0.03)], 0.009, m_fil)
    th2 = np.linspace(0, 2 * np.pi, nu)[:, None] + np.zeros(nv)
    d = col(th2, H * 1.07, 0.93)
    d += 0.006 * np.sin(th2 * 40)[..., None] * np.array([1, 1, 0])
    maillage("Doublure", d.reshape(-1, 3), grille(nu, nv), mat_lin())
    # volutes brodées sur le col
    L, R = rinceau(0.0, -2.3, 0.5, 0.46)
    li, ra = [], []
    for s in (1, -1):
        for l, r in zip(L, R):
            t = 0.42 - l[:, 1]
            hh = 0.45 + (l[:, 0] - 0.26) * 1.5
            q = col(s * t, hh, ecart=0.03)
            li.append(q)
            ra.append(np.asarray(r) * 0.95)
    tube("Broderie_col", li, ra, m_fil)

    # devant du pourpoint : galons et volutes brodés, boutons
    arb = arbre_de(pourpoint)
    li, ra = [], []
    for s in (1, -1):
        for x in (0.055, 0.44):
            li.append(sur_surface(arb, [(s * x, z) for z in np.linspace(-2.3, -3.6, 60)], 0.008)); ra.append(0.014)
            li.append(sur_surface(arb, [(s * (x + (0.035 if x < 0.1 else -0.035)), z) for z in np.linspace(-2.3, -3.6, 60)], 0.006)); ra.append(0.006)
        L, R = rinceau(-2.28, -3.4, 0.5, 0.36)
        for l, r in zip(L, R):
            q = sur_surface(arb, [(s * (a - 0.008), z) for a, z in l], 0.008)
            if len(q) == len(l):
                li.append(q); ra.append(np.asarray(r))
    tube("Broderie_devant", li, ra, m_fil)

    # collier de guilde : plaques à cabochon reliées par des anneaux, puis la médaille
    arcs = spline([(-0.78, -2.02), (-0.6, -2.3), (-0.33, -2.44), (0, -2.5), (0.33, -2.44), (0.6, -2.3), (0.78, -2.02)], 400)
    cum = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(arcs, axis=0), axis=1))])
    nb = 25
    pos = [np.array([np.interp(x, cum, arcs[:, i]) for i in (0, 1)]) for x in np.linspace(0, cum[-1], nb)]
    p3 = sur_surface(arb, pos, 0.05)
    anneaux, cab, plaques_v, plaques_f = [], [], [], []
    for i, c in enumerate(p3):
        tg = p3[min(i + 1, len(p3) - 1)] - p3[max(i - 1, 0)]
        tg /= np.linalg.norm(tg)
        nrm = np.cross(tg, [0, 0, 1.0]); nrm = np.array([0.0, -1.0, 0.25]) - tg * (np.array([0.0, -1.0, 0.25]) @ tg)
        nrm /= np.linalg.norm(nrm)
        bi = np.cross(nrm, tg)
        a = np.linspace(0, 2 * np.pi, 40)
        if i % 2:
            for sx in (-0.018, 0.018):
                anneaux.append(c + np.outer(np.cos(a), tg) * 0.052 + np.outer(np.sin(a), bi * 0.8 + nrm * 0.5 * np.sign(sx)) * 0.036 + tg * sx)
        else:
            rr = 0.058 * (1 + 0.22 * np.abs(np.cos(2 * a)))
            anneaux.append(c + np.outer(rr * np.cos(a), tg) + np.outer(rr * np.sin(a), bi) + nrm * 0.01)
            k0 = len(plaques_v)
            plaques_v += [c + nrm * 0.018] + list(c + np.outer(rr * np.cos(a), tg) + np.outer(rr * np.sin(a), bi))
            plaques_f += [(k0, k0 + 1 + j, k0 + 2 + j) for j in range(39)]
            cab.append(c + nrm * 0.03)
    tube("Chaine", anneaux, 0.0115, m_or)
    maillage("Plaques", plaques_v, plaques_f, m_or)
    billes("Cabochons", cab, 0.026, mat_pierre("Ambre", (0.75, 0.22, 0.03)))
    q = sur_surface(arb, [(0, -2.69)], 0.07)[0]
    medaille(q, 0.185, arb, m_or, mat_pierre("Ambre_coeur", (0.85, 0.28, 0.03)))


def allonger_cou(v, de=0.25):
    """Descend les épaules : cou plus long, carrure moins massive."""
    v = v.copy()
    v[:, 2] -= de * lisse(-1.2, -1.95, v[:, 2]) * np.where(v[:, 2] > -1.4, lisse(-0.75, -0.3, v[:, 1]), 1)
    v[:, 0] *= 1 - 0.09 * lisse(-1.5, -2.2, v[:, 2])
    return v


def build():
    peau = charger_humain(vieux=0.45)
    me = peau.data
    set_coords(me, allonger_cou(visage(coords(me))))
    base = me.copy()
    me = subdiviser(peau, 3)
    v = coords(me)
    v = rides(v, normales(me))
    set_coords(me, v)
    attribut(me, "rouge", np.exp(-((np.abs(v[:, 0]) - 0.5) / 0.22) ** 2 - ((v[:, 2] + 0.35) / 0.22) ** 2) * 0.7 * (v[:, 1] < -0.3)
             + np.exp(-(v[:, 0] / 0.16) ** 2 - ((v[:, 2] + 0.36) / 0.14) ** 2) * 0.8 * (v[:, 1] < -0.9))
    attribut(me, "creux", np.zeros(len(v)))
    attribut(me, "gras", np.exp(-(v[:, 0] / 0.3) ** 2 - ((v[:, 2] - 0.5) / 0.4) ** 2) + np.exp(-(v[:, 0] / 0.14) ** 2 - ((v[:, 2] + 0.25) / 0.3) ** 2))
    me.materials.append(mat_peau())

    arbre = arbre_de(peau)
    pilosite = cheveux(peau, arbre)

    pose = pose_tete(-9, 2, 0)
    for nom, pts, rayon, mat, gris in pilosite:
        meches(nom, pose(pts.reshape(-1, 3)).reshape(pts.shape), rayon, mat, {"gris": gris})
    set_coords(me, pose(v))
    import bmesh
    bm = bmesh.new()                                   # la peau cachée par l'habit est retirée
    bm.from_mesh(me)
    bmesh.ops.delete(bm, geom=[x for x in bm.verts if x.co.z < -2.1 or math.hypot(x.co.x, x.co.y - 0.25) > 0.95 and x.co.z < -1.3], context="VERTS")
    bm.to_mesh(me)
    bm.free()
    habit(base)
    import common
    common.area("Reflet_yeux", (-1.6, -10.0, 1.8), 0.9, 70, (1.0, 0.97, 0.92), (0, -1, 0))      # point vif dans les yeux
    mg, mc = mat_oeil_humain(), mat_cornee()
    for s in (1, -1):
        c = pose(np.array([OEIL * (s, 1, 1)]))[0]
        oeil("Oeil%d" % s, c, R_OEIL, (0.0, -11.5, 0.1), mg, mc)
