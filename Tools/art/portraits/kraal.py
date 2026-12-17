"""
Portrait du chef de guerre kraal (clans guerriers reptiliens) : tête massive à écailles, cornes, armure forgée.

La première moitié du fichier est une petite boîte à outils de sculpture (réutilisée par vex.py) :
un champ de distance sur une grille numpy -> maillage, puis écailles et détails déplacés sommet par sommet.
"""
import math

import bpy
import numpy as np
import openvdb
from mathutils import Euler, Vector

from common import area

F32 = np.float32


# ------------------------------------------------------------------ outils : bruit

def bruit(p, freq=1.0, seed=0):
    """Bruit de valeur lissé, entre -1 et 1. p : (N, 3)."""
    q = p * freq + 137.31 + seed * 17.17
    i = np.floor(q).astype(np.int64)
    f = q - i
    f = f * f * f * (f * (f * 6 - 15) + 10)

    def h(a, b, c):
        n = (a * 73856093) ^ (b * 19349663) ^ (c * 83492791) ^ (seed * 2654435)
        n = (n ^ (n >> 13)) * 1274126177 & 0x7FFFFFFF
        return ((n ^ (n >> 16)) & 0xFFFF) / 32767.5 - 1.0

    x, y, z = i.T
    fx, fy, fz = f.T
    r = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (fx if dx else 1 - fx) * (fy if dy else 1 - fy) * (fz if dz else 1 - fz)
                r = r + w * h(x + dx, y + dy, z + dz)
    return r


def fbm(p, freq=1.0, octaves=4, seed=0):
    r, a, s = 0, 1.0, 0
    for o in range(octaves):
        r = r + a * bruit(p, freq * 2.03 ** o, seed + o)
        s += a
        a *= 0.5
    return r / s


def rampe(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# ------------------------------------------------------------------ outils : champ de distance

def _smin(a, b, k):
    if k <= 0:
        return np.minimum(a, b)
    h = np.maximum(k - np.abs(a - b), 0) / k
    return np.minimum(a, b) - h * h * k * 0.25


class Champ:
    """Grille de distances signées. Symétrique : on ne calcule que x >= 0, puis miroir()."""

    def __init__(self, lo, hi, pas, sym=True):
        self.pas, self.sym = pas, sym
        self.lo = np.array([pas * 0.5 if sym else lo[0], lo[1], lo[2]], float)
        n = [int((b - a) / pas) + 1 for a, b in zip(self.lo, hi)]
        self.axes = [(a + pas * np.arange(m)).astype(F32) for a, m in zip(self.lo, n)]
        self.d = np.full(n, 1.0, F32)

    def _zone(self, lo, hi):
        s = []
        for a, l, h in zip(self.axes, lo, hi):
            i, j = np.searchsorted(a, l), np.searchsorted(a, h)
            s.append(slice(i, max(j, i)))
        s = tuple(s)
        x, y, z = (a[t] for a, t in zip(self.axes, s))
        return s, x[:, None, None], y[None, :, None], z[None, None, :]

    def _pose(self, s, v, k, op):
        if op == "+":
            self.d[s] = _smin(self.d[s], v, k)
        elif op == "-":
            self.d[s] = -_smin(-self.d[s], v, k)

    def ell(self, c, r, k=0.1, rot=None, op="+"):
        m = max(r) + k + 0.12
        s, x, y, z = self._zone([a - m for a in c], [a + m for a in c])
        x, y, z = x - c[0], y - c[1], z - c[2]
        if rot:
            R = np.array(Euler([math.radians(a) for a in rot]).to_matrix().transposed())
            x, y, z = [R[i, 0] * x + R[i, 1] * y + R[i, 2] * z for i in range(3)]
        k0 = np.sqrt((x / r[0]) ** 2 + (y / r[1]) ** 2 + (z / r[2]) ** 2)
        k1 = np.sqrt((x / r[0] ** 2) ** 2 + (y / r[1] ** 2) ** 2 + (z / r[2] ** 2) ** 2) + 1e-6
        self._pose(s, (k0 * (k0 - 1) / k1).astype(F32), k, op)

    def cone(self, a, b, ra, rb, k=0.1, op="+"):
        a, b = np.array(a, float), np.array(b, float)
        m = max(ra, rb) + k + 0.12
        s, x, y, z = self._zone(np.minimum(a, b) - m, np.maximum(a, b) + m)
        u = b - a
        t = np.clip(((x - a[0]) * u[0] + (y - a[1]) * u[1] + (z - a[2]) * u[2]) / (u @ u), 0, 1)
        v = np.sqrt((x - a[0] - t * u[0]) ** 2 + (y - a[1] - t * u[1]) ** 2 + (z - a[2] - t * u[2]) ** 2)
        self._pose(s, (v - (ra + (rb - ra) * t)).astype(F32), k, op)

    def ligne(self, pts, rs, k=0.1, op="+"):
        for i in range(len(pts) - 1):
            self.cone(pts[i], pts[i + 1], rs[i], rs[i + 1], k, op)

    def formule(self, f, k=0.0, op="+", lo=(-9, -9, -9), hi=(9, 9, 9)):
        s, x, y, z = self._zone(lo, hi)
        self._pose(s, np.broadcast_to(f(x, y, z), self.d[s].shape).astype(F32), k, op)

    def miroir(self):
        self.d = np.concatenate([self.d[::-1], self.d])
        x = self.axes[0]
        self.axes[0] = np.concatenate([-x[::-1], x])
        self.sym = False

    def lisser(self, n=1):
        d = np.clip(self.d, -6 * self.pas, 6 * self.pas)
        for _ in range(n):
            for ax in range(3):
                e = np.moveaxis(d, ax, 0)
                e[1:-1] = e[:-2] * 0.25 + e[1:-1] * 0.5 + e[2:] * 0.25
        self.d = d

    def rayon(self, o, u, tmax=3.0):
        """Point de sortie de la matière en partant de o (dedans) dans la direction u."""
        o, u = np.array(o, float), np.array(u, float)
        u = u / np.linalg.norm(u)
        t = np.arange(0, tmax, self.pas * 0.5)
        p = o + t[:, None] * u
        q = p.copy()
        if self.sym:
            q[:, 0] = np.abs(q[:, 0])
        i = [np.clip(((q[:, a] - self.axes[a][0]) / self.pas).round().astype(int), 0, len(self.axes[a]) - 1) for a in range(3)]
        v = self.d[i[0], i[1], i[2]]
        dehors = np.nonzero(v > 0)[0]
        return p[dehors[0]] if len(dehors) else p[-1]

    def mailler(self):
        if self.sym:
            self.miroir()
        g = openvdb.FloatGrid(1.0)
        g.copyFromArray(np.ascontiguousarray(self.d.astype(F32)))
        v, q = g.convertToQuads(isovalue=0.0)
        lo = np.array([a[0] for a in self.axes], float)
        v, q = v * self.pas + lo, q.astype(np.int64)
        # sens des faces : vers l'extérieur
        a = np.cross(v[q[:, 2]] - v[q[:, 0]], v[q[:, 3]] - v[q[:, 1]])
        if (a * v[q[:, 0]]).sum() < 0:
            q = q[:, ::-1]
        return v.astype(np.float64), q


# ------------------------------------------------------------------ outils : maillages

def objet(nom, v, f, mat=None, attrs=None, subdiv=0):
    me = bpy.data.meshes.new(nom)
    f = np.asarray(f)
    me.vertices.add(len(v))
    me.vertices.foreach_set("co", np.asarray(v, F32).ravel())
    n = f.shape[1]
    me.loops.add(f.size)
    me.loops.foreach_set("vertex_index", f.astype(np.int32).ravel())
    me.polygons.add(len(f))
    me.polygons.foreach_set("loop_start", np.arange(0, f.size, n, dtype=np.int32))
    me.update(calc_edges=True)
    me.shade_smooth()
    for nom_a, val in (attrs or {}).items():
        val = np.asarray(val, F32)
        if val.ndim == 1:
            me.attributes.new(nom_a, "FLOAT", "POINT").data.foreach_set("value", val)
        else:
            c = np.ones((len(val), 4), F32)
            c[:, :3] = val
            me.attributes.new(nom_a, "FLOAT_COLOR", "POINT").data.foreach_set("color", c.ravel())
    ob = bpy.data.objects.new(nom, me)
    bpy.context.collection.objects.link(ob)
    if mat:
        me.materials.append(mat)
    if subdiv:
        md = ob.modifiers.new("Sub", "SUBSURF")
        md.levels = md.render_levels = subdiv
    return ob


def affiner(v, f):
    """Subdivise une fois (Catmull-Clark) et rend sommets, faces et normales."""
    ob = objet("tmp", v, f, subdiv=1)
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    v2 = np.empty(len(me.vertices) * 3, F32)
    me.vertices.foreach_get("co", v2)
    f2 = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", f2)
    v2, f2 = v2.reshape(-1, 3).astype(np.float64), f2.reshape(len(me.polygons), -1)
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    return v2, f2, calc_normales(v2, f2)


def calc_normales(v, f):
    a = np.cross(v[f[:, 2]] - v[f[:, 0]], v[f[:, -1]] - v[f[:, 1]])
    n = np.zeros_like(v)
    for i in range(f.shape[1]):
        for c in range(3):
            n[:, c] += np.bincount(f[:, i], a[:, c], len(v))
    return n / (np.linalg.norm(n, axis=1, keepdims=True) + 1e-12)


def etaler(f, val, n, tours=1):
    """Moyenne des voisins, répétée."""
    nb = np.zeros(n)
    for i in range(4):
        a, b = f[:, i], f[:, (i + 1) % 4]
        nb += np.bincount(a, minlength=n) + np.bincount(b, minlength=n)
    for _ in range(tours):
        s = np.zeros(n)
        for i in range(4):
            a, b = f[:, i], f[:, (i + 1) % 4]
            s += np.bincount(a, val[b], n) + np.bincount(b, val[a], n)
        val = s / np.maximum(nb, 1)
    return val


def arete(v, f, n, echelle, tours=3):
    """Attribut d'usure : positif sur les arêtes saillantes, négatif dans les creux (entre -1 et 1)."""
    moy = np.column_stack([etaler(f, v[:, c], len(v), tours) for c in range(3)])
    lap = ((v - moy) * n).sum(1)
    return np.clip(etaler(f, lap, len(v), 2) / echelle, -1, 1)


def spline(pts, n):
    """Catmull-Rom passant par pts (colonnes quelconques), n échantillons."""
    p = np.array(pts, float)
    p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    t = np.linspace(0, len(p) - 3 - 1e-9, n)
    i = t.astype(int)
    u = (t - i)[:, None]
    a, b, c, d = p[i], p[i + 1], p[i + 2], p[i + 3]
    return 0.5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u ** 2 + (3 * b - a - 3 * c + d) * u ** 3)


def tube(pts, rayons, n=80, cotes=40, aplat=1.0, haut=(0.03, 1, 0.05)):
    """Tube effilé le long d'une courbe. Rend sommets, faces, et les coordonnées (t, angle)."""
    c = spline(np.column_stack([np.array(pts, float), rayons]), n)
    r, c = np.maximum(c[:, 3], 0.0015), c[:, :3]
    t = np.gradient(c, axis=0)
    t /= np.linalg.norm(t, axis=1, keepdims=True)
    # repère transporté le long de la courbe (pas de vrille)
    a = np.zeros_like(c)
    g = np.array(haut, float)
    for i in range(n):
        g = g - t[i] * (g @ t[i])
        g = g / np.linalg.norm(g)
        a[i] = g
    b = np.cross(t, a)
    w = np.linspace(0, 2 * np.pi, cotes, endpoint=False)
    v = c[:, None] + r[:, None, None] * (np.cos(w)[None, :, None] * a[:, None] + aplat * np.sin(w)[None, :, None] * b[:, None])
    i, j = np.meshgrid(np.arange(n - 1), np.arange(cotes), indexing="ij")
    k = (j + 1) % cotes
    f = np.stack([i * cotes + j, i * cotes + k, (i + 1) * cotes + k, (i + 1) * cotes + j], -1).reshape(-1, 4)
    v = v.reshape(-1, 3)
    # bouchon au bout (pour les cornes cassées)
    q = (n - 1) * cotes + np.arange(cotes // 2)
    q2 = (n - 1) * cotes + (cotes - 1 - np.arange(cotes // 2))
    f = np.vstack([f, np.stack([q[:-1], q[1:], q2[1:], q2[:-1]], -1)])
    return v, f, np.repeat(np.linspace(0, 1, n), cotes), np.tile(w, n)


def fusion(morceaux):
    """Réunit des (v, f, attr...) en un seul maillage."""
    vs, fs, reste, d = [], [], [], 0
    for m in morceaux:
        vs.append(m[0])
        fs.append(m[1] + d)
        reste.append(m[2:])
        d += len(m[0])
    return (np.vstack(vs), np.vstack(fs), *[np.concatenate(a) for a in zip(*reste)])


# ------------------------------------------------------------------ outils : écailles

class Voisins:
    """Recherche rapide des sommets autour d'un point (cases triées)."""

    def __init__(self, v, c):
        self.v, self.c, self.lo = v, c, v.min(0) - c
        q = ((v - self.lo) / c).astype(np.int64)
        self.n = q.max(0) + 2
        cle = (q[:, 0] * self.n[1] + q[:, 1]) * self.n[2] + q[:, 2]
        self.ordre = np.argsort(cle, kind="stable")
        self.cle = cle[self.ordre]

    def __call__(self, p, r):
        a = np.maximum(((p - r - self.lo) / self.c).astype(int), 0)
        b = np.minimum(((p + r - self.lo) / self.c).astype(int), self.n - 1)
        x, y = np.meshgrid(np.arange(a[0], b[0] + 1), np.arange(a[1], b[1] + 1), indexing="ij")
        base = (x.ravel() * self.n[1] + y.ravel()) * self.n[2]
        i = np.searchsorted(self.cle, base + a[2])
        j = np.searchsorted(self.cle, base + b[2], side="right")
        l = [self.ordre[s:e] for s, e in zip(i, j) if e > s]
        if not l:
            return np.empty(0, int), np.empty(0)
        l = np.concatenate(l)
        d = np.linalg.norm(self.v[l] - p, axis=1)
        m = d < r
        return l[m], d[m]


def ecailles(v, n, rayon, graines=(), seed=1, actif=None, ecart=1.0, var=(0.75, 1.3)):
    """
    Pave la surface d'écailles de taille variable (rayon : un par sommet).
    graines : [(point, rayon)] posées d'abord. Rend f1, f2 (distances relatives), id, centres et rayons.
    """
    rng = np.random.default_rng(seed)
    N = len(v)
    vois = Voisins(v, max(float(np.median(rayon)), 0.02))
    f1, f2 = np.full(N, 9.0), np.full(N, 9.0)
    ident = np.zeros(N, int)
    pris = np.zeros(N, bool)
    if actif is not None:
        pris[~actif] = True
    centres, rs = [np.zeros(3)], [0.05]

    def poser(p, nr, r):
        l, d = vois(p, r * 2.6)
        if not len(l):
            return
        ok = (n[l] @ nr) > 0.0   # pas d'écaille qui traverse une paroi fine (lèvres, paupières)
        l, d = l[ok], d[ok] / r
        pris[l[d < ecart]] = True
        k = len(centres)
        centres.append(p)
        rs.append(r)
        m = d < f1[l]
        a, b = l[m], l[~m]
        f2[a], f1[a], ident[a] = f1[a], d[m], k
        f2[b] = np.minimum(f2[b], d[~m])

    for p, r in graines:
        l, d = vois(np.array(p, float), 0.12)
        if len(l):
            i = l[np.argmin(d)]
            poser(v[i], n[i], r)
    for i in rng.permutation(N):
        if not pris[i]:
            poser(v[i], n[i], rayon[i] * rng.uniform(*var))
    return f1, f2, ident, np.array(centres), np.array(rs)


# ------------------------------------------------------------------ outils : matériaux

class Mat:
    """Petit assistant pour écrire des matériaux à nœuds sans trop de lignes."""

    def __init__(self, nom, **kw):
        self.m = bpy.data.materials.new(nom)
        self.m.use_nodes = True
        self.nt = self.m.node_tree
        self.b = self.nt.nodes["Principled BSDF"]
        for k, v in kw.items():
            self.set(k.replace("_", " "), v)

    def _brancher(self, s, v):
        if isinstance(v, bpy.types.NodeSocket):
            self.nt.links.new(v, s)
        elif isinstance(v, (tuple, list)) and len(v) == 3 and s.type == "RGBA":
            s.default_value = tuple(v) + (1,)
        else:
            s.default_value = v

    def set(self, entree, val):
        self._brancher(self.b.inputs[entree], val)

    def n(self, genre, entrees=None, sortie=0, **props):
        nd = self.nt.nodes.new("ShaderNode" + genre)
        for k, v in props.items():
            setattr(nd, k, v)
        for k, v in (entrees or {}).items():
            self._brancher(nd.inputs[k], v)
        return nd.outputs[sortie]

    def attr(self, nom, couleur=False):
        return self.n("Attribute", sortie="Color" if couleur else "Fac", attribute_name=nom)

    def pos(self):
        return self.n("TexCoord", sortie="Object")

    def noise(self, echelle, detail=6, rough=0.6, vec=None):
        return self.n("TexNoise", {"Vector": vec or self.pos(), "Scale": echelle, "Detail": detail, "Roughness": rough}, 0)

    def map(self, x, a, b, c=0.0, d=1.0):
        return self.n("MapRange", {"Value": x, 1: a, 2: b, 3: c, 4: d}, 0)

    def math(self, op, a, b=0.0):
        return self.n("Math", {0: a, 1: b}, operation=op)

    def mix(self, t, a, b, mode="MIX"):
        nd = self.nt.nodes.new("ShaderNodeMix")
        nd.data_type, nd.blend_type = "RGBA", mode
        for s, v in ((nd.inputs[0], t), (nd.inputs[6], a), (nd.inputs[7], b)):
            self._brancher(s, v)
        return nd.outputs[2]

    def bump(self, h, force=0.3, dist=0.02, suite=None):
        e = {"Strength": force, "Distance": dist, "Height": h}
        if suite:
            e["Normal"] = suite
        return self.n("Bump", e, 0)


def tourner(p, pivot, yaw, pitch, roll, poids):
    """Tourne les points autour du pivot ; poids par point (0 = corps fixe, 1 = tête)."""
    q = p - pivot
    for ang, (i, j) in ((roll, (0, 2)), (pitch, (1, 2)), (yaw, (0, 1))):
        a = math.radians(ang) * poids
        c, s = np.cos(a), np.sin(a)
        x, y = q[:, i].copy(), q[:, j].copy()
        q[:, i], q[:, j] = c * x - s * y, s * x + c * y
    return q + pivot


def oeil(nom, centre, r, regard, iris, blanc, iris_r=0.8, lueur=0.05):
    """Globe oculaire : sphère peinte (iris strié, pupille en fente) sous une cornée transparente bombée."""
    regard = Vector(regard).normalized()
    obs = []
    for k in (0, 1):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=96, ring_count=96, radius=r if k == 0 else r * 1.015)
        o = bpy.context.object
        o.name = f"{nom}_{k}"
        me = o.data
        me.shade_smooth()
        v = np.empty(len(me.vertices) * 3, F32)
        me.vertices.foreach_get("co", v)
        v = v.reshape(-1, 3)
        rho = np.linalg.norm(v[:, :2], axis=1) / r
        u = rampe(1 - rho / iris_r, 0, 0.8) * (v[:, 2] > 0)
        v[:, 2] += r * (-0.08 if k == 0 else 0.10) * u
        me.vertices.foreach_set("co", v.ravel())
        o.rotation_euler = regard.to_track_quat("Z", "Y").to_euler()
        o.location = centre
        obs.append(o)
    m = Mat(nom, Roughness=0.4)
    sep = m.n("SeparateXYZ", {0: m.pos()}, 0).node
    X, Y = m.math("DIVIDE", sep.outputs[0], r), m.math("DIVIDE", sep.outputs[1], r)
    rr = m.math("SQRT", m.math("ADD", m.math("MULTIPLY", X, X), m.math("MULTIPLY", Y, Y)))
    ang = m.math("ARCTAN2", Y, X)
    v2 = m.n("CombineXYZ", {0: m.math("MULTIPLY", m.math("COSINE", ang), 5.0), 1: m.math("MULTIPLY", m.math("SINE", ang), 5.0), 2: m.math("MULTIPLY", rr, 1.3)})
    col = m.mix(m.map(m.noise(3.0, 8, 0.7, v2), 0.38, 0.58), iris[0], iris[1])
    col = m.mix(m.map(rr, iris_r * 0.05, iris_r * 0.55), iris[2], col)
    col = m.mix(m.map(rr, iris_r * 0.76, iris_r * 0.98), col, (0.01, 0.006, 0.004))
    veines = m.mix(m.map(m.noise(9, 8, 0.7), 0.5, 0.75), blanc, (0.25, 0.03, 0.01))
    col = m.mix(m.map(rr, iris_r * 0.97, iris_r * 1.06), col, veines)
    # fente verticale : |x| < largeur * (1 - (y/h)²)
    yy = m.math("DIVIDE", Y, iris_r * 0.86)
    larg = m.math("MULTIPLY", m.math("SUBTRACT", 1.0, m.math("MULTIPLY", yy, yy)), 0.12)
    col = m.mix(m.map(m.math("SUBTRACT", m.math("ABSOLUTE", X), larg), -0.012, 0.012), (0.001, 0.001, 0.001), col)
    ombre = m.map(Y, iris_r * 0.15, iris_r * 0.75)   # ombre portée de l'arcade
    col = m.mix(m.math("MULTIPLY", ombre, 0.8), col, (0.02, 0.004, 0.002))
    m.set("Base Color", col)
    m.set("Emission Color", col)
    m.set("Emission Strength", lueur)
    c = Mat(nom + "_cornee", Roughness=0.02, IOR=1.38, Transmission_Weight=1.0, Base_Color=(1, 1, 1))
    # la lumière traverse la cornée sans ombre
    mx = c.nt.nodes.new("ShaderNodeMixShader")
    c.nt.links.new(c.n("LightPath", sortie="Is Shadow Ray"), mx.inputs[0])
    c.nt.links.new(c.b.outputs[0], mx.inputs[1])
    c.nt.links.new(c.n("BsdfTransparent"), mx.inputs[2])
    c.nt.links.new(mx.outputs[0], c.nt.nodes["Material Output"].inputs[0])
    obs[0].data.materials.append(m.m)
    obs[1].data.materials.append(c.m)


# ================================================================== KRAAL

OEIL = np.array([0.47, -0.50, 0.17])
R_OEIL = 0.17
PIVOT = np.array([0, 0.35, -0.6])


def pose(p):
    """Tête tournée de trois quarts, menton un peu rentré ; le cou suit, le corps ne bouge pas."""
    w = rampe(p[:, 2], -1.7, -0.5)
    q = tourner(p, PIVOT, -20, 4, 0, w)
    return q + (q - PIVOT) * (0.13 * w)[:, None] + w[:, None] * [0.10, 0, -0.10]


def z_bouche(y):
    """Ligne de la bouche, de l'avant (y = -1,3) à la commissure (y = 0)."""
    return -0.30 + 0.05 * np.sin((y + 1.25) * 3.2) + 0.09 * np.clip(y + 0.55, 0, 1)


def ouverture(y):
    return 0.062 * np.clip((0.02 - y) / 0.7, 0, 1) ** 0.6


def eventail():
    """Départs et angles pour semer dents et écailles le long des lèvres, du milieu vers la commissure."""
    r = []
    for s in np.linspace(0, 1, 60):
        r.append((-0.86 + 0.78 * max(0, (s - 0.3) / 0.7), math.radians(90 * min(1, s / 0.45))))
    return r


def sculpter():
    c = Champ((0, -1.7, -3.2), (2.2, 1.9, 1.35), 0.013)
    # crâne, museau, mâchoire
    c.ell((0, 0.32, 0.36), (0.68, 0.85, 0.52), 0)
    c.cone((0.25, -0.10, 0.02), (0.17, -1.00, -0.07), 0.32, 0.235, 0.15)
    c.ligne([(0, -0.1, 0.48), (0, -0.55, 0.32), (0, -1.02, 0.14)], [0.2, 0.14, 0.11], 0.10)
    # plis du museau (il montre les dents)
    for k in range(3):
        c.ligne([(0.14, -0.86 + 0.13 * k, 0.17 + 0.05 * k), (0.27, -0.80 + 0.13 * k, 0.08 + 0.05 * k), (0.36, -0.80 + 0.13 * k, -0.08 + 0.03 * k)], [0.030, 0.040, 0.022], 0.05)
    c.ell((0.20, -1.10, 0.06), (0.13, 0.14, 0.11), 0.07)
    c.cone((0.44, 0.10, -0.56), (0.16, -0.92, -0.51), 0.23, 0.19, 0.12)
    c.ell((0, -0.97, -0.57), (0.24, 0.22, 0.17), 0.12)
    # bourrelet à la base des cornes
    c.ell((0.60, 0.13, 0.70), (0.27, 0.26, 0.16), 0.10, (0, 40, 0))
    c.ell((0.60, 0.22, -0.28), (0.23, 0.42, 0.42), 0.14)
    # pommette, orbite, arcade lourde
    c.cone((0.56, -0.36, -0.04), (0.76, 0.30, 0.10), 0.13, 0.20, 0.12)
    c.ell(OEIL + [0.02, 0.0, 0], (0.25, 0.25, 0.22), 0.06, op="-")
    c.ligne([(0.17, -0.70, 0.27), (0.42, -0.65, 0.40), (0.74, -0.27, 0.49), (0.80, 0.15, 0.50)], [0.11, 0.150, 0.155, 0.17], 0.08)
    # boule des paupières, poche sous l'œil
    c.ell(OEIL, (R_OEIL + 0.035,) * 3, 0.05)
    c.ell(OEIL + [0.11, -0.16, -0.17], (0.17, 0.10, 0.045), 0.08, (0, 15, 38))
    # cou, gorge, muscles, épaules
    c.cone((0, 0.50, -0.2), (0, 0.65, -2.7), 0.74, 1.0, 0.15)
    c.ligne([(0.62, 0.35, -0.45), (0.56, 0.05, -1.3), (0.28, -0.22, -2.3)], [0.2, 0.2, 0.17], 0.14)
    c.ligne([(0, -0.15, -0.72), (0, -0.16, -1.3), (0, -0.22, -2.4)], [0.30, 0.30, 0.34], 0.16)
    c.cone((0.45, 0.65, -0.9), (1.9, 0.70, -2.1), 0.42, 0.5, 0.25)
    c.ell((0.75, 0.35, -2.9), (1.1, 0.75, 0.75), 0.2)
    levres = [c.rayon((0.05, y0, z_bouche(y0)), (math.sin(a), -math.cos(a), 0)) for y0, a in eventail()]
    # bouche entrouverte
    c.formule(lambda x, y, z: np.maximum(np.abs(z - z_bouche(y)) - ouverture(y), y - 0.02), 0.035, "-", (-9, -1.7, -0.6), (9, 0.05, 0.1))
    # narines
    c.ell((0.235, -1.215, 0.075), (0.075, 0.10, 0.036), 0.035, (0, -32, 35), "-")
    # fente de l'œil : en amande, inclinée vers le museau (regard dur)
    d = np.array([0.50, -0.86, -0.02])
    d /= np.linalg.norm(d)
    h = np.cross(d, [0, 0, 1.0])
    h *= np.sign(h[0]) / np.linalg.norm(h)
    b = np.cross(h, d)
    b *= np.sign(b[2])
    i = math.radians(17)
    h, b = math.cos(i) * h + math.sin(i) * b, math.cos(i) * b - math.sin(i) * h

    def fente(x, y, z):
        px, py, pz = x - OEIL[0], y - OEIL[1], z - OEIL[2]
        u = px * h[0] + py * h[1] + pz * h[2]
        w = px * b[0] + py * b[1] + pz * b[2]
        p = px * d[0] + py * d[1] + pz * d[2]
        R = 0.21
        haut = np.sqrt(u ** 2 + (w + R - 0.085) ** 2) - R
        bas = np.sqrt(u ** 2 + (w - R + 0.085) ** 2) - R
        return np.maximum(np.maximum(haut, bas), 0.03 - p)

    c.formule(fente, 0.02, "-", OEIL - 0.35, OEIL + 0.35)
    c.miroir()
    c.lisser(1)
    return c, levres


def peau_kraal():
    m = Mat("Peau", IOR=1.45)
    col, creux, bouche = m.attr("col", True), m.attr("creux"), m.attr("bouche")
    g = m.noise(22, 8, 0.65)
    col = m.mix(1.0, col, m.mix(m.map(g, 0.3, 0.7), (0.62, 0.60, 0.58), (1.3, 1.28, 1.22)), "MULTIPLY")
    gros = m.map(m.noise(5, 5), 0.52, 0.7)
    col = m.mix(m.math("MULTIPLY", gros, 0.35), col, (0.03, 0.022, 0.02))
    col = m.mix(m.math("MULTIPLY", creux, 0.86), col, (0.012, 0.007, 0.006))
    col = m.mix(bouche, col, m.mix(m.noise(9), (0.10, 0.012, 0.012), (0.03, 0.004, 0.006)))
    m.set("Base Color", col)
    r = m.map(m.noise(40, 5), 0.3, 0.7, 0.26, 0.50)
    r = m.math("ADD", r, m.math("MULTIPLY", creux, 0.2))
    m.set("Roughness", m.math("SUBTRACT", r, m.math("MULTIPLY", bouche, 0.35)))
    m.set("Subsurface Weight", 0.06)
    m.set("Subsurface Radius", (0.06, 0.02, 0.01))
    fissure = m.map(m.n("TexVoronoi", {"Vector": m.pos(), "Scale": 34.0, "Randomness": 1.0}, 0, feature="DISTANCE_TO_EDGE"), 0.0, 0.10)
    col2 = m.mix(m.math("MULTIPLY", m.math("SUBTRACT", 1.0, fissure), 0.40), m.b.inputs["Base Color"].links[0].from_socket, (0.02, 0.012, 0.01))
    piq = m.map(m.noise(75, 3, 0.8), 0.58, 0.70)
    m.set("Base Color", m.mix(m.math("MULTIPLY", piq, 0.35), col2, (0.30, 0.20, 0.13)))
    grain = m.bump(m.noise(38, 8, 0.65), 0.45, 0.014, m.bump(fissure, 0.35, 0.008))
    m.set("Normal", m.bump(m.noise(140, 4, 0.75), 0.25, 0.005, grain))
    return m.m


def corne_mat(nom, base, pointe):
    m = Mat(nom, IOR=1.5)
    n = m.noise(14, 8, 0.65)
    t = m.math("ADD", m.attr("t"), m.math("MULTIPLY", m.math("SUBTRACT", n, 0.5), 0.5))
    col = m.mix(m.map(t, 0.15, 0.8), base, pointe)
    col = m.mix(m.map(m.attr("strie"), 0.35, 1.0, 0.85, 0.0), col, (0.015, 0.009, 0.006))
    m.set("Base Color", col)
    m.set("Roughness", m.map(m.noise(30), 0.3, 0.7, 0.28, 0.6))
    m.set("Subsurface Weight", 0.08)
    m.set("Subsurface Radius", (0.05, 0.03, 0.02))
    m.set("Normal", m.bump(m.noise(60, 6, 0.7), 0.35, 0.01))
    return m.m


def corne(pts, r, n=140, cotes=72, force=0.05, anneaux=22, seed=0):
    """Corne : tube effilé, stries en longueur, anneaux de croissance et ébréchures."""
    v, f, t, w = tube(pts, r, n, cotes)
    no = calc_normales(v, f)
    R = np.interp(t, np.linspace(0, 1, len(r)), r)
    cw, sw = np.cos(w), np.sin(w)
    lon = bruit(np.column_stack([cw * 5, sw * 5, t * 2.0]), 1.6, seed)
    ph = t ** 0.8 * anneaux + 0.6 * bruit(np.column_stack([cw * 1.5, sw * 1.5, t * 3]), 1.4, seed + 3)
    an = rampe(np.abs((ph % 1) - 0.5) * 2, 0.0, 0.8) * (1 - rampe(t, 0.55, 0.9))
    ech = np.minimum(0, fbm(v, 5, 3, seed + 9) + 0.25)
    v = v + no * (R * (force * (1.1 * lon + 1.5 * (an - 1)) + 0.18 * ech))[:, None]
    strie = np.clip(0.55 + 0.45 * lon, 0, 1) * (0.35 + 0.65 * np.clip(an + rampe(t, 0.5, 0.8), 0, 1))
    return v, f, t, strie


def metal(nom, peinture=None, use=0.5):
    """Fer forgé usé ; avec peinture : émail écaillé, arêtes à nu."""
    m = Mat(nom)
    bord = m.attr("bord")
    gr, fin = m.noise(7, 10, 0.7), m.noise(45, 8, 0.7)
    fer = m.mix(m.map(gr, 0.35, 0.7), (0.045, 0.040, 0.038), (0.17, 0.155, 0.145))
    fer = m.mix(m.map(bord, 0.2, 0.9, 0.0, 0.9), fer, (0.50, 0.46, 0.42))
    ray = m.map(m.noise(1.0, 9, 0.75, m.n("Mapping", {0: m.pos(), "Rotation": (0.4, 0.9, 0.3), "Scale": (3, 60, 6)})), 0.60, 0.68)
    fer = m.mix(ray, fer, (0.42, 0.38, 0.35))
    rouille = m.math("MULTIPLY", m.map(m.noise(4.5, 10, 0.72), 0.50, 0.64), m.map(bord, 0.2, 0.9, 1.0, 0.2))
    col = m.mix(m.math("MULTIPLY", rouille, 0.8), fer, m.mix(fin, (0.10, 0.028, 0.010), (0.035, 0.014, 0.009)))
    met = m.map(rouille, 0.0, 1.0, 1.0, 0.1)
    rug = m.math("ADD", m.map(fin, 0.3, 0.7, 0.30, 0.48), m.math("MULTIPLY", rouille, 0.35))
    h = m.math("ADD", m.math("MULTIPLY", gr, 0.8), m.math("ADD", m.math("MULTIPLY", fin, 0.25), m.math("MULTIPLY", ray, -0.25)))
    if peinture:
        ecl = m.math("ADD", m.noise(6, 12, 0.75), m.math("MULTIPLY", bord, 0.35))
        pe = m.map(m.math("ADD", ecl, m.math("MULTIPLY", ray, 0.15)), use, use + 0.025, 1.0, 0.0)
        col = m.mix(pe, col, m.mix(m.map(gr, 0.3, 0.7), tuple(c * 0.45 for c in peinture), peinture))
        met = m.math("MULTIPLY", met, m.math("SUBTRACT", 1.0, pe))
        rug = m.math("ADD", m.math("MULTIPLY", rug, m.math("SUBTRACT", 1.0, pe)), m.math("MULTIPLY", pe, m.map(fin, 0.3, 0.7, 0.35, 0.6)))
        h = m.math("ADD", h, m.math("MULTIPLY", pe, 0.35))
    m.set("Base Color", col)
    m.set("Metallic", met)
    m.set("Roughness", rug)
    m.set("Normal", m.bump(h, 0.5, 0.02))
    return m.m


def plaque(nom, forme, mat, lo, hi, pas=0.016, bosses=0.007, seed=0, rive=None):
    """Plaque de métal donnée par une formule de distance ; ajoute bosses de marteau et coups."""
    c = Champ(lo, hi, pas, False)
    c.formule(forme)
    c.lisser(1)
    v, f, n = affiner(*c.mailler())
    if rive:   # rivets bombés, régulièrement espacés le long de la bordure
        ok = np.where((np.abs(rive(v)) < 0.012) & (n[:, 1] < 0.2) & ((n * (v - v.mean(0))).sum(1) > 0))[0]
        pts = []
        for i in ok[np.argsort(v[ok, 0])]:
            if all(((v[i] - q) ** 2).sum() > 0.21 ** 2 for q in pts):
                pts.append(v[i])
                bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=0.034, location=v[i])
                o = bpy.context.object
                o.scale = (1, 1, 0.6)
                o.rotation_euler = Vector(n[i]).to_track_quat("Z", "Y").to_euler()
                o.data.shade_smooth()
                o.data.materials.append(mat)
                o.data.attributes.new("bord", "FLOAT", "POINT").data.foreach_set("value", np.full(len(o.data.vertices), 0.6, F32))
    v = v + n * (bosses * (bruit(v, 7, seed) + 0.5 * bruit(v, 15, seed + 1)) - 0.016 * rampe(bruit(v, 4.3, seed + 5), 0.2, 1.0))[:, None]
    return objet(nom, v, f, mat, {"bord": arete(v, f, n, pas * 0.08)})


def armure():
    fer = metal("Fer")
    rouge = metal("FerRouge", (0.30, 0.018, 0.012), 0.56)
    for s in (-1, 1):
        # spalière : lames qui se recouvrent, du cou vers l'extérieur
        for k in range(4):
            cx, cz = s * (1.62 + 0.17 * k), -2.28 - 0.20 * k
            R = (0.80 + 0.05 * k, 0.95, 0.80 + 0.03 * k)

            def forme(x, y, z):
                px, py, pz = x - cx, y - 0.25, z - cz
                d = (np.sqrt((px / R[0]) ** 2 + (py / R[1]) ** 2 + (pz / R[2]) ** 2) - 1) * 0.8
                h = pz - 0.10 - 0.25 * s * px if k == 0 else pz * 0.75 - s * px * 0.55 + 0.12
                ep = 0.028 + 0.030 * np.clip(1 - np.abs(h - 0.035) / 0.045, 0, 1) ** 0.5
                return np.maximum(np.maximum(np.abs(d) - ep, -h), -(s * px + (0.55 if k == 0 else 0.35)))

            plaque(f"Spaliere_{s}_{k}", forme, rouge if k in (0, 2) else fer, (cx - 1.1, -0.95, cz - 0.9), (cx + 1.1, 1.0, cz + 1.0), 0.017, seed=k + 5 * s + 9,
                   rive=lambda v: (v[:, 2] - cz - 0.10 - 0.25 * (v[:, 0] - cx) * s if k == 0 else (v[:, 2] - cz) * 0.75 - s * (v[:, 0] - cx) * 0.55 + 0.12) - 0.13)

    # gorgerin : large col de métal, échancré devant
    def col(x, y, z):
        R = 0.86 + (-1.55 - z) * 0.80 + 0.07 * np.exp(-(x / 0.10) ** 2)
        d = (np.sqrt((x / 1.20) ** 2 + ((y - 0.30) / 0.95) ** 2) - R) * 0.75
        haut = z - (-1.66 + 0.40 * np.clip(y, -1, 1) - 0.16 * np.exp(-(x / 0.40) ** 2))
        ep = 0.035 + 0.035 * np.clip(1 - np.abs(haut + 0.05) / 0.06, 0, 1) ** 0.5
        return np.maximum(np.abs(d) - ep, haut)

    plaque("Gorgerin", col, fer, (-2, -1.6, -3.0), (2, 1.6, -0.9), 0.016, seed=31, rive=lambda v: v[:, 2] - (-1.66 + 0.40 * np.clip(v[:, 1], -1, 1) - 0.16 * np.exp(-(v[:, 0] / 0.40) ** 2)) + 0.16)


def build():
    champ, levres = sculpter()
    v, f, n = affiner(*champ.mailler())
    x, y, z = v.T
    ax = np.abs(x)

    # ---- taille des écailles selon la région
    d_oeil = np.linalg.norm(np.column_stack([ax, y, z]) - OEIL, axis=1)
    dessus = rampe(n[:, 2], 0.35, 0.8) * rampe(z, 0.1, 0.3)
    ro = 0.052 + 0.020 * dessus + 0.035 * rampe(y, 0.0, 0.5) * rampe(z, -0.9, -0.2)
    ro = np.where(d_oeil < 0.36, 0.018 + 0.030 * rampe(d_oeil, 0.20, 0.36), ro)
    ro = ro * (1 - 0.35 * rampe(-y, 0.75, 1.1) * rampe(z, -0.25, 0.0))
    ro = ro + 0.045 * rampe(-z, 0.6, 1.0) * rampe(-n[:, 1], 0.2, 0.7) * rampe(0.5 - ax, 0, 0.2) + 0.03 * rampe(-z, 1.0, 2.0)

    zb, ouv = z_bouche(y), ouverture(y)
    dedans = (np.abs(z - zb) < ouv + 0.004) & (y < 0.0) & (np.abs(n[:, 2]) > 0.55)
    actif = ~(dedans | (d_oeil < R_OEIL + 0.025)) & (y < 1.2)

    # plaques labiales, sourcilières et dorsales posées à la main
    graines = []
    for s in (-1, 1):
        for i in range(0, 60, 4):
            p = levres[i] * [s, 1, 1]
            o = ouverture(p[1])
            graines += [(p + [0, 0, o + 0.052], 0.055), (p + [0, 0, -o - 0.052], 0.055)]
        for courbe, r in (([(0.22, -0.82, 0.30), (0.45, -0.76, 0.46), (0.80, -0.36, 0.58), (0.93, 0.1, 0.60)], 0.095),
                          ([(0.60, -0.60, -0.10), (0.80, -0.2, -0.02), (0.96, 0.25, 0.08)], 0.075)):
            graines += [(q * [s, 1, 1], r) for q in spline(courbe, 7)]
    for yy, zz, rr in ((-0.95, 0.22, 0.05), (-0.82, 0.27, 0.06), (-0.67, 0.36, 0.07), (-0.50, 0.46, 0.085), (-0.30, 0.6, 0.10)):
        graines.append(((0, yy, zz), rr))

    f1, f2, ident, centres, rs = ecailles(v, n, ro, graines, 3, actif, 1.05, (0.55, 1.45))
    alea = np.random.default_rng(5).uniform(0, 1, len(centres))
    R = rs[ident]
    e = np.clip(f2 - f1, 0, 2)
    plat = rampe(e, 0.02, 0.42)
    rel = v - centres[ident]
    bas = rampe(-z, 0.3, 1.0)[:, None]
    flux = np.array([0, 0.8, 0.0]) + bas * [0, 0, -0.9] + (1 - bas) * [0, 0, 0.25]
    pente = np.clip((rel * flux).sum(1) / R, -1.2, 1.2)
    carene = np.exp(-(np.linalg.norm(np.cross(rel, flux), axis=1) / (0.28 * R)) ** 2) * rampe(R, 0.045, 0.08)
    visage = rampe(-y, -0.3, 0.3) * rampe(z, -0.9, -0.7) * rampe(0.075 - R, 0, 0.03)
    plat = plat * (1 - 0.35 * visage)
    h = R * plat * (0.30 + (0.10 + 0.16 * rampe(-z, 0.6, 1.1)) * pente + 0.10 * carene + 0.14 * (alea[ident] - 0.5))
    h = np.where(actif, h, 0) * (0.35 + 0.65 * rampe(d_oeil, R_OEIL + 0.02, 0.30))

    # ---- plis de peau et irrégularités
    h = h - 0.010 * np.abs(bruit(v * [1, 1, 3.0], 3.5, 40)) * rampe(-z, 0.5, 1.0) + 0.014 * fbm(v, 3.0, 3, 8)

    # ---- cicatrices (tracées de face) : griffures en travers de l'arcade, du museau et de la joue
    cica = np.zeros(len(v))
    pr = np.where(y < 0.15)[0]
    for (a, b, c, l) in (((0.16, 0.62), (0.40, 0.18), (0.62, -0.36), 0.034), ((0.30, 0.66), (0.54, 0.20), (0.74, -0.26), 0.024),
                         ((-0.30, 0.16), (-0.08, 0.06), (0.20, -0.14), 0.026), ((-0.55, -0.30), (-0.42, -0.48), (-0.36, -0.75), 0.020)):
        q = spline([a, b, c], 60)
        q3 = np.column_stack([q, q[:, :1]])
        q = q + 0.012 * np.column_stack([bruit(q3, 9, 2), bruit(q3, 9, 4)])
        d, t = np.full(len(v), 9.0), np.zeros(len(v))
        for i, (qx, qz) in enumerate(q):
            di = np.hypot(x[pr] - qx, z[pr] - qz)
            m = di < d[pr]
            d[pr[m]], t[pr[m]] = di[m], i / 59
        l2 = l * (0.35 + 0.65 * np.sin(np.pi * np.clip(t, 0.03, 0.97)) ** 0.6)
        cica = np.maximum(cica, np.exp(-(d / l2) ** 2) * (d_oeil > R_OEIL + 0.03))
    h = h * (1 - 0.8 * cica) - 0.032 * cica
    vv = v + n * h[:, None]

    # ---- couleurs
    a = alea[ident][:, None]
    sombre, brun, rouge, clair = (np.array(c) for c in ((0.040, 0.032, 0.030), (0.120, 0.072, 0.046), (0.30, 0.020, 0.012), (0.29, 0.175, 0.095)))
    motif = fbm(v * [1, 1, 1.4], 1.9, 4, 20)
    col = sombre + (brun - sombre) * (0.35 + 0.6 * a)
    col = col + (brun * 1.25 - col) * rampe(motif, 0.0, 0.5)[:, None] * 0.7
    mr = rampe(z + 0.35 * motif, 0.30, 0.62) * 0.75 + 0.6 * rampe(motif, 0.22, 0.45) * rampe(y, -0.5, 0.2)
    mr = np.clip(mr, 0, 1) * (0.45 + 0.55 * alea[ident])
    col = col + (rouge - col) * mr[:, None]
    ventre = rampe(-z, 0.30, 0.62) * rampe(0.62 - ax + 0.1 * motif, 0.0, 0.35) * rampe(-y, -0.45, 0.2)
    col = col + (clair * (0.7 + 0.5 * a) - col) * (0.85 * ventre)[:, None]
    levre = np.exp(-((np.abs(z - zb) - ouv) / 0.05) ** 2) * (y < -0.02)
    col = col + (clair * 0.55 - col) * (0.45 * levre)[:, None]
    col = col * (0.35 + 0.65 * rampe(d_oeil, R_OEIL + 0.02, 0.30))[:, None]
    col = col * (0.75 + 0.5 * alea[(ident * 7) % len(alea)])[:, None]
    col = col + (np.array([0.50, 0.22, 0.16]) - col) * (0.85 * cica)[:, None]
    creux = np.where(actif, 1 - rampe(e, 0.0, 0.22), 0.2) * (1 - 0.7 * cica)
    objet("Peau", pose(vv), f, peau_kraal(), {"col": col, "creux": creux, "bouche": dedans * 1.0})

    # ---- yeux
    cam = np.array(bpy.context.scene.camera.location)
    for s in (-1, 1):
        ctr = pose(np.array([OEIL * [s, 1, 1]]))[0]
        oeil(f"Oeil{s}", ctr, R_OEIL, cam - ctr + [s * 0.6, 0, 0], ((0.80, 0.20, 0.010), (0.30, 0.045, 0.003), (0.95, 0.42, 0.04)), (0.22, 0.10, 0.03))

    # ---- dents : crocs inégaux, ceux du haut passent devant la lèvre du bas
    rng = np.random.default_rng(11)
    haut = {1: (0.13, 0.032), 5: (0.14, 0.032), 9: (0.12, 0.030), 15: (0.25, 0.050), 22: (0.15, 0.036), 27: (0.19, 0.040), 33: (0.13, 0.032), 38: (0.15, 0.033), 43: (0.11, 0.028), 48: (0.10, 0.026), 52: (0.09, 0.024), 56: (0.07, 0.022)}
    basses = {3: (0.11, 0.028), 7: (0.15, 0.032), 12: (0.18, 0.038), 19: (0.12, 0.030), 25: (0.12, 0.030), 30: (0.10, 0.028), 36: (0.10, 0.026), 41: (0.09, 0.026), 46: (0.08, 0.024), 50: (0.07, 0.022)}
    dents = []
    for s in (-1, 1):
        for sens, rangee in ((-1, haut), (1, basses)):
            for i, (lg, r) in rangee.items():
                # racine : sur la gencive, juste derrière le bord de la lèvre
                y0, an = eventail()[i]
                zr = z_bouche(levres[i][1]) - sens * (ouverture(levres[i][1]) + 0.05)
                p = champ.rayon((0.05 * s, y0, zr), (s * math.sin(an), -math.cos(an), 0))
                dehors = p * [1, 1, 0] + [0, 0.6, 0]
                dehors /= np.linalg.norm(dehors)
                lg *= rng.uniform(0.9, 1.15)
                b = p - dehors * (0.035 if sens < 0 else 0.060)
                lg += 0.02
                av = 0.062 if sens < 0 else 0.0
                dents.append(corne([b, b + dehors * av + [0, 0, sens * lg * 0.5], b + dehors * av * 0.6 + [rng.uniform(-0.012, 0.012), 0, sens * lg]],
                                   [r, r * 0.72, 0.004], 40, 28, 0.02, 4, i))
    dv, df, dt, ds = fusion(dents)
    objet("Dents", pose(dv), df, corne_mat("Ivoire", (0.22, 0.12, 0.05), (0.62, 0.50, 0.33)), {"t": dt, "strie": np.clip(ds + 0.35, 0, 1)})

    # ---- cornes et pointes osseuses
    cornes = []
    for s in (-1, 1):
        m = np.array([s, 1, 1])
        g = [(0.42, 0.10, 0.58), (0.78, 0.18, 0.86), (0.99, 0.28, 1.00), (1.06, 0.24, 1.20), (0.94, 0.08, 1.38)]
        ray = [0.235, 0.185, 0.14, 0.085, 0.006]
        if s < 0:   # une corne cassée au combat
            g, ray = g[:3] + [(1.12, 0.26, 1.17)], [0.235, 0.185, 0.14, 0.100]
        cornes.append(corne([np.array(p) * m for p in g], ray, 200, 96, 0.055, 24, 50 + s))
        for (p, u, lg, r) in (((0.86, 0.10, 0.50), (0.85, 0.2, 0.35), 0.30, 0.085), ((0.93, 0.28, 0.12), (0.95, 0.35, 0.1), 0.34, 0.085),
                              ((0.80, 0.22, -0.32), (0.9, 0.35, -0.25), 0.30, 0.08), ((0.66, 0.06, -0.64), (0.85, 0.1, -0.5), 0.28, 0.08)):
            p, u = np.array(p) * m, np.array(u) * m
            u = u / np.linalg.norm(u)
            p = champ.rayon(p - u * 0.35, u) - u * 0.04
            cornes.append(corne([p, p + u * lg * 0.5, p + u * lg + [0, 0.04, 0.05]], [r, r * 0.62, 0.005], 60, 40, 0.05, 7, abs(int(p[2] * 50)) + 9))
    for yy, zz, lg, r in ((-0.10, 0.75, 0.14, 0.075), (0.12, 0.85, 0.20, 0.085), (0.36, 0.88, 0.24, 0.09)):
        cornes.append(corne([(0, yy, zz - 0.05), (0, yy + 0.04, zz + lg * 0.6), (0, yy + 0.12, zz + lg)], [r, r * 0.6, 0.005], 60, 40, 0.05, 7, int(yy * 50) + 70))
    hv, hf, ht, hs = fusion(cornes)
    objet("Cornes", pose(hv), hf, corne_mat("Corne", (0.14, 0.095, 0.06), (0.030, 0.022, 0.018)), {"t": ht, "strie": hs})

    armure()
    # lueur de lave en appoint : détache la joue dans l'ombre
    area("Lave", (3.2, -5.0, -2.2), 1.5, 170, (1.0, 0.42, 0.16), (0.2, -0.5, 0))
    area("Reflet", (-1.6, -9.5, 1.3), 0.5, 45, (1.0, 0.95, 0.9), (0.2, -0.5, 0))
    area("Face", (1.2, -8.0, 2.0), 2.0, 60, (1.0, 0.93, 0.85), (0, -0.5, 0))
