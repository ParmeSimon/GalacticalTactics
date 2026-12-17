"""
Cinématique d'introduction de Galactical Tactics (~30 s, 1920x1080, 30 i/s), construite entièrement en Python.

Usage (Blender 5.3, mode arrière-plan) :
  blender -b -P intro_cinematic.py -- [options]
    --still F [F ...]      rend des images fixes (frames) dans <out>/stills
    --anim A B             rend les images A..B (PNG) dans <out>/frames
    --res 0.5              facteur de résolution (1.0 = 1920x1080)
    --samples N            échantillons EEVEE (défaut 48)
    --out DIR              dossier de sortie (défaut : dossier temporaire du script)
    --save                 enregistre le .blend dans <out>/intro.blend
    --placeholder          force les vaisseaux de substitution (sans blender_ships)
    --nomb                 désactive le flou de mouvement (aperçus rapides)
    --skip                 ne rend pas les images déjà présentes (reprise après interruption)
    --diag                 affiche le nombre d'objets par catégorie

Chaque plan a sa caméra ; des marqueurs de la timeline (« S1 », « S2a »...) basculent la caméra active.
Les vaisseaux viennent de Tools/art/blender_ships.py (build_ship) ; s'il est absent, des maquettes simples les remplacent.
"""
import math
import os
import random
import re
import sys
import time

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector, noise as mnoise

# Chemins relatifs au script : fonctionne quel que soit l'emplacement du projet (autre PC compris).
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")).replace("\\", "/")
ART = ROOT + "/Tools/art"
LOGO = ROOT + "/Assets/Resources/UI/title.png"
PILOT_BLEND = ROOT + "/Tools/art/assets/mpfb_pilote/pilote_mpfb.blend"  # humain MPFB2/MakeHuman (CC0), voir README
DEFAULT_OUT = ROOT + "/Build/intro"  # images et .blend de travail (dossier ignoré par git)

FPS = 30
F_START, F_END = 1, 900

# ------------------------------------------------------------------ arguments

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []


def _arg(name, n=1, default=None, cast=str):
    if name not in argv:
        return default
    i = argv.index(name)
    vals = []
    for a in argv[i + 1:]:
        if a.startswith("--"):
            break
        vals.append(cast(a))
    if n == 1:
        return vals[0] if vals else default
    return vals


OPT_STILLS = _arg("--still", n="*", default=None, cast=int)
OPT_ANIM = _arg("--anim", n=2, default=None, cast=int)
OPT_RES = _arg("--res", default=0.5, cast=float)
OPT_SAMPLES = _arg("--samples", default=48, cast=int)
OPT_OUT = _arg("--out", default=DEFAULT_OUT)
OPT_SAVE = "--save" in argv
OPT_PLACEHOLDER = "--placeholder" in argv
OPT_NOMB = "--nomb" in argv

RNG = random.Random(7)

# ------------------------------------------------------------------ directions globales

SUN_DIR = Vector((0.62, 0.55, 0.36)).normalized()          # direction VERS le soleil
NEB_DIR = Vector((0.15, 1.0, 0.32)).normalized()           # cœur de la nébuleuse
PLANET_DIR = Vector((-0.3, 1.0, -0.95)).normalized()
PLANET_DIST = 72000.0
PLANET_R = 46000.0

# ------------------------------------------------------------------ petits outils


def sec(s):
    return int(round(s * FPS)) + F_START


def link(obj, coll=None):
    (coll or bpy.context.scene.collection).objects.link(obj)
    return obj


def new_empty(name, loc=(0, 0, 0), size=1.0, coll=None):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = size
    e.location = loc
    return link(e, coll)


def mesh_obj(name, bm, mat=None, smooth=False, coll=None):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    if smooth:
        me.shade_smooth()
    if mat is not None:
        if isinstance(mat, (list, tuple)):
            for m in mat:
                me.materials.append(m)
        else:
            me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    return link(ob, coll)


def smoothstep(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def ease_out(t):
    t = max(0.0, min(1.0, t))
    return 1 - (1 - t) ** 3


def look_quat(fwd, up=Vector((0, 0, 1))):
    """Quaternion qui oriente +Y vers fwd et +Z vers up."""
    f = fwd.normalized()
    r = f.cross(up)
    if r.length < 1e-6:
        r = f.cross(Vector((1, 0, 0)))
    r.normalize()
    u = r.cross(f).normalized()
    m = Matrix((r, f, u)).transposed()
    return m.to_quaternion()


def cam_quat(pos, target, roll=0.0, up=Vector((0, 0, 1))):
    """Caméra (regarde -Z, haut +Y) visant target."""
    d = (target - pos).normalized()
    q = look_quat(d, up)  # +Y -> d
    # +Y -> d, +Z -> haut ; la caméra veut -Z -> d et +Y -> haut : rotation +90° autour de X local
    q = q @ Quaternion((1, 0, 0), math.radians(90))
    if roll:
        q = q @ Quaternion((0, 0, 1), roll)
    return q


# ------------------------------------------------------------------ animation : écriture rapide des clés

def _fcurve(obj, path, index, action=None):
    ad = obj.animation_data or obj.animation_data_create()
    if ad.action is None:
        ad.action = bpy.data.actions.new(obj.name + "_act")
    act = ad.action
    try:
        return act.fcurve_ensure_for_datablock(obj, path, index=index)
    except Exception:
        obj.keyframe_insert(path, index=index, frame=F_START)
        for fc in _all_fcurves(act):
            if fc.data_path == path and fc.array_index == index:
                fc.keyframe_points.clear()
                return fc
        raise


def _all_fcurves(act):
    try:
        return list(act.fcurves)
    except Exception:
        out = []
        for layer in act.layers:
            for strip in layer.strips:
                for cb in strip.channelbags:
                    out.extend(cb.fcurves)
        return out


INTERP = {"CONSTANT": 0, "LINEAR": 1, "BEZIER": 2}


def set_keys(obj, path, frames, values, interp="BEZIER"):
    """values : liste de scalaires ou de vecteurs (une courbe par composante)."""
    if not frames:
        return
    n = len(values[0]) if hasattr(values[0], "__len__") else 1
    for i in range(n):
        fc = _fcurve(obj, path, i)
        kp = fc.keyframe_points
        start = len(kp)
        kp.add(len(frames))
        co = []
        for f, v in zip(frames, values):
            co.extend((f, v[i] if n > 1 else v))
        # positions des nouvelles clés seulement
        allco = [0.0] * (2 * len(kp))
        kp.foreach_get("co", allco)
        allco[2 * start:] = co
        kp.foreach_set("co", allco)
        ip = [0] * len(kp)
        kp.foreach_get("interpolation", ip)
        for j in range(start, len(kp)):
            ip[j] = INTERP[interp]
        kp.foreach_set("interpolation", ip)
        fc.update()


def key_prop(obj, prop, pairs, interp="LINEAR"):
    """Clés sur une propriété personnalisée obj[prop] : pairs = [(frame, valeur), ...]."""
    if prop not in obj:
        obj[prop] = float(pairs[0][1])
    set_keys(obj, '["%s"]' % prop, [p[0] for p in pairs], [float(p[1]) for p in pairs], interp)


def key_visible(obj, f_on, f_off=None):
    """Visible au rendu de f_on à f_off (exclu)."""
    frames, vals = [F_START - 10], [False]   # vals = caché ?
    if f_on > F_START - 10:
        frames, vals = [F_START - 10, f_on], [True, False]
    if f_off is not None:
        frames.append(f_off)
        vals.append(True)
    set_keys(obj, "hide_render", frames, [1.0 if v else 0.0 for v in vals], "CONSTANT")
    obj.hide_render = vals[0]


def bake_pose(obj, pose_fn, f0, f1, step=1):
    """pose_fn(f) -> (loc, quat) ; clés à chaque image (interpolation de Bézier)."""
    obj.rotation_mode = "QUATERNION"
    frames, locs, quats = [], [], []
    prev = None
    f = f0
    while f <= f1:
        loc, q = pose_fn(f)
        if prev is not None and prev.dot(q) < 0:
            q = -q
        prev = q
        frames.append(f)
        locs.append(tuple(loc))
        quats.append(tuple(q))
        f += step
    set_keys(obj, "location", frames, locs, "BEZIER")
    set_keys(obj, "rotation_quaternion", frames, quats, "BEZIER")


# ------------------------------------------------------------------ déplacements (fonctions du temps)

class Drift:
    """Mouvement rectiligne uniforme, cap fixe, légère houle."""

    def __init__(self, p0, fwd, speed, f0=F_START, wobble=0.0, seed=0):
        self.p0 = Vector(p0)
        self.fwd = Vector(fwd).normalized()
        self.speed = speed
        self.f0 = f0
        self.q = look_quat(self.fwd)
        self.wobble = wobble
        self.seed = seed

    def pose(self, f):
        t = (f - self.f0) / FPS
        p = self.p0 + self.fwd * self.speed * t
        q = self.q
        if self.wobble:
            a = self.wobble * math.sin(t * 0.35 + self.seed)
            b = self.wobble * 0.6 * math.sin(t * 0.27 + self.seed * 2.1)
            q = q @ Quaternion((0, 1, 0), a) @ Quaternion((1, 0, 0), b)
        return p, q

    def matrix(self, f):
        p, q = self.pose(f)
        return Matrix.Translation(p) @ q.to_matrix().to_4x4()


class Path:
    """Trajectoire lisse (Hermite) passant par des points (frame, position) ; orientation selon la vitesse + inclinaison."""

    def __init__(self, keys, bank=1.0, g=40.0, up=Vector((0, 0, 1)), extra_roll=None):
        self.keys = sorted(keys, key=lambda k: k[0])
        self.t = [k[0] for k in self.keys]
        self.p = [Vector(k[1]) for k in self.keys]
        self.bank = bank
        self.g = g
        self.up = up
        self.extra_roll = extra_roll  # fonction f -> radians
        n = len(self.p)
        self.m = []
        for i in range(n):
            if i == 0:
                self.m.append((self.p[1] - self.p[0]) / (self.t[1] - self.t[0]))
            elif i == n - 1:
                self.m.append((self.p[-1] - self.p[-2]) / (self.t[-1] - self.t[-2]))
            else:
                self.m.append((self.p[i + 1] - self.p[i - 1]) / (self.t[i + 1] - self.t[i - 1]))

    def pos(self, f):
        t, p, m = self.t, self.p, self.m
        if f <= t[0]:
            return p[0] + m[0] * (f - t[0])
        if f >= t[-1]:
            return p[-1] + m[-1] * (f - t[-1])
        i = 0
        while t[i + 1] < f:
            i += 1
        h = t[i + 1] - t[i]
        s = (f - t[i]) / h
        h00 = 2 * s ** 3 - 3 * s ** 2 + 1
        h10 = s ** 3 - 2 * s ** 2 + s
        h01 = -2 * s ** 3 + 3 * s ** 2
        h11 = s ** 3 - s ** 2
        return p[i] * h00 + m[i] * (h10 * h) + p[i + 1] * h01 + m[i + 1] * (h11 * h)

    def vel(self, f):
        e = 0.25
        return (self.pos(f + e) - self.pos(f - e)) / (2 * e) * FPS

    def pose(self, f):
        v = self.vel(f)
        if v.length < 1e-4:
            v = Vector((0, 1, 0))
        a = (self.vel(f + 5.0) - self.vel(f - 5.0)) / (10.0 / FPS)  # fenêtre large : inclinaison sans à-coups aux points de passage
        q = look_quat(v, self.up)
        right = q @ Vector((1, 0, 0))
        roll = math.atan2(a.dot(right), self.g) * self.bank
        if self.extra_roll:
            roll += self.extra_roll(f)
        q = q @ Quaternion((0, 1, 0), roll)
        return self.pos(f), q

    def matrix(self, f):
        p, q = self.pose(f)
        return Matrix.Translation(p) @ q.to_matrix().to_4x4()


class Arrive:
    """Sortie d'hyperespace : la position finale est atteinte depuis très loin derrière, avec une décélération exponentielle."""

    def __init__(self, base, f_arrive, dist=6000.0, tau=2.2):
        self.base = base
        self.fa = f_arrive
        self.dist = dist
        self.tau = tau

    def offset(self, f):
        if f < self.fa:
            return self.dist * 3
        return self.dist * math.exp(-(f - self.fa) / self.tau)

    def pose(self, f):
        p, q = self.base.pose(f)
        fwd = q @ Vector((0, 1, 0))
        return p - fwd * self.offset(f), q

    def matrix(self, f):
        p, q = self.pose(f)
        return Matrix.Translation(p) @ q.to_matrix().to_4x4()


# ------------------------------------------------------------------ nœuds de shader

class NB:
    def __init__(self, nt):
        self.nt = nt
        self.nodes = nt.nodes

    def n(self, typ, **props):
        node = self.nodes.new(typ)
        for k, v in props.items():
            setattr(node, k, v)
        return node

    def put(self, sock, v):
        if isinstance(v, bpy.types.NodeSocket):
            self.nt.links.new(v, sock)
        elif v is not None:
            if isinstance(v, (tuple, list)) and len(v) == 3 and sock.type == "RGBA":
                v = tuple(v) + (1.0,)
            sock.default_value = v

    def math(self, op, a, b=None, c=None, clamp=False):
        node = self.n("ShaderNodeMath", operation=op, use_clamp=clamp)
        self.put(node.inputs[0], a)
        if b is not None:
            self.put(node.inputs[1], b)
        if c is not None:
            self.put(node.inputs[2], c)
        return node.outputs[0]

    def vmath(self, op, a, b=None, scale=None):
        node = self.n("ShaderNodeVectorMath", operation=op)
        self.put(node.inputs[0], a)
        if b is not None:
            self.put(node.inputs[1], b)
        if scale is not None:
            self.put(node.inputs["Scale"], scale)
        if op in ("DOT_PRODUCT", "LENGTH", "DISTANCE"):
            return node.outputs["Value"]
        return node.outputs["Vector"]

    def mixc(self, fac, a, b, blend="MIX"):
        node = self.n("ShaderNodeMix", data_type="RGBA", blend_type=blend)
        ins = {s.identifier: s for s in node.inputs}
        self.put(ins["Factor_Float"], fac)
        self.put(ins["A_Color"], a)
        self.put(ins["B_Color"], b)
        return {s.identifier: s for s in node.outputs}["Result_Color"]

    def ramp(self, fac, stops):
        node = self.n("ShaderNodeValToRGB")
        cr = node.color_ramp
        while len(cr.elements) < len(stops):
            cr.elements.new(0.5)
        for el, (pos, col) in zip(cr.elements, stops):
            el.position = pos
            el.color = tuple(col) + ((1.0,) if len(col) == 3 else ())
        self.put(node.inputs[0], fac)
        return node.outputs[0]

    def maprange(self, v, a, b, c=0.0, d=1.0, clamp=True, interp="LINEAR"):
        node = self.n("ShaderNodeMapRange", clamp=clamp, interpolation_type=interp)
        self.put(node.inputs["Value"], v)
        node.inputs["From Min"].default_value = a
        node.inputs["From Max"].default_value = b
        node.inputs["To Min"].default_value = c
        node.inputs["To Max"].default_value = d
        return node.outputs[0]

    def noise(self, vec, scale=1.0, detail=4.0, rough=0.5, dist=0.0, w=None, lac=2.0):
        node = self.n("ShaderNodeTexNoise")
        node.noise_dimensions = "4D" if w is not None else "3D"
        self.put(node.inputs["Vector"], vec)
        if w is not None:
            self.put(node.inputs["W"], w)
        self.put(node.inputs["Scale"], scale)
        self.put(node.inputs["Detail"], detail)
        self.put(node.inputs["Roughness"], rough)
        self.put(node.inputs["Distortion"], dist)
        self.put(node.inputs["Lacunarity"], lac)
        return node

    def attr(self, name):
        node = self.n("ShaderNodeAttribute", attribute_type="OBJECT", attribute_name=name)
        return node.outputs["Fac"]

    def texco(self, which="Object"):
        return self.n("ShaderNodeTexCoord").outputs[which]

    def emission(self, color, strength):
        node = self.n("ShaderNodeEmission")
        self.put(node.inputs["Color"], color)
        self.put(node.inputs["Strength"], strength)
        return node.outputs[0]

    def transparent(self):
        return self.n("ShaderNodeBsdfTransparent").outputs[0]

    def add(self, a, b):
        node = self.n("ShaderNodeAddShader")
        self.put(node.inputs[0], a)
        self.put(node.inputs[1], b)
        return node.outputs[0]

    def mixs(self, fac, a, b):
        node = self.n("ShaderNodeMixShader")
        self.put(node.inputs[0], fac)
        self.put(node.inputs[1], a)
        self.put(node.inputs[2], b)
        return node.outputs[0]

    def combine(self, x, y, z):
        node = self.n("ShaderNodeCombineXYZ")
        self.put(node.inputs[0], x)
        self.put(node.inputs[1], y)
        self.put(node.inputs[2], z)
        return node.outputs[0]

    def separate(self, v):
        node = self.n("ShaderNodeSeparateXYZ")
        self.put(node.inputs[0], v)
        return node.outputs


def new_mat(name, blended=False, shadow=True):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    for nd in list(nt.nodes):
        if nd.type != "OUTPUT_MATERIAL":
            nt.nodes.remove(nd)
    if blended:
        m.surface_render_method = "BLENDED"
        try:
            m.use_transparency_overlap = True
        except Exception:
            pass
    if not shadow:
        try:
            m.use_transparent_shadow = True
        except Exception:
            pass
    return m, NB(nt), nt.nodes.get("Material Output")


def no_shadow(ob):
    """Les effets lumineux ne projettent pas d'ombre et ne se voient pas dans les reflets diffus."""
    try:
        ob.visible_shadow = False
    except Exception:
        pass
    return ob


# ------------------------------------------------------------------ matériaux des effets

MATS = {}


def mat_glow(name, color, strength, core=None):
    """Émissif additif (lasers, flammes de moteur). L'attribut d'objet « fade » (0..1, défaut 1) module l'intensité."""
    key = ("glow", name)
    if key in MATS:
        return MATS[key]
    m, nb, out = new_mat(name, blended=True)
    lw = nb.n("ShaderNodeLayerWeight")
    lw.inputs["Blend"].default_value = 0.5
    facing = lw.outputs["Facing"]
    centre = nb.math("POWER", nb.math("SUBTRACT", 1.0, facing, clamp=True), 1.5)
    col = nb.mixc(nb.math("POWER", centre, 3.0), color, core or (1, 1, 1))
    fade = nb.attr("fade")
    has = nb.attr("fade_on")  # 0 si la propriété n'existe pas -> intensité pleine
    fade = nb.mixc(has, (1, 1, 1), fade)
    k = nb.math("MULTIPLY", nb.math("MULTIPLY", centre, strength), nb.separate(fade)[0])
    sh = nb.add(nb.transparent(), nb.emission(col, k))
    nb.nt.links.new(sh, out.inputs["Surface"])
    MATS[key] = m
    return m


def mat_fireball():
    if "fire" in MATS:
        return MATS["fire"]
    m, nb, out = new_mat("M_fireball", blended=True)
    age = nb.attr("age")
    seed = nb.attr("seed")
    hot = nb.attr("hot")
    co = nb.texco("Object")
    w = nb.math("ADD", nb.math("MULTIPLY", seed, 7.3), nb.math("MULTIPLY", age, 1.6))
    nz = nb.noise(co, scale=2.8, detail=10.0, rough=0.68, dist=0.6, w=w).outputs["Fac"]
    lw = nb.n("ShaderNodeLayerWeight")
    lw.inputs["Blend"].default_value = 0.45
    facing = nb.math("SUBTRACT", 1.0, lw.outputs["Facing"], clamp=True)  # 1 au centre, 0 au bord
    # chaleur : décroît avec l'âge, structurée par le bruit
    heat = nb.math("ADD", nb.math("MULTIPLY", nb.math("SUBTRACT", nz, 0.5), 2.2),
                   nb.math("MULTIPLY", nb.math("POWER", nb.math("SUBTRACT", 1.0, age, clamp=True), 2.2), 1.0))
    heat = nb.math("ADD", heat, nb.math("MULTIPLY", facing, 0.15))
    heat = nb.math("MULTIPLY", heat, hot)
    col = nb.ramp(heat, [(0.0, (0.01, 0.008, 0.006)), (0.3, (0.18, 0.02, 0.003)), (0.5, (0.9, 0.16, 0.015)),
                         (0.72, (1.0, 0.42, 0.06)), (0.9, (1.0, 0.75, 0.4)), (1.0, (1.0, 0.92, 0.8))])
    strength = nb.math("MULTIPLY", nb.math("POWER", nb.math("MAXIMUM", heat, 0.0), 2.8), 4.5)
    # opacité : rongée par le bruit avec l'âge, adoucie au bord
    dis = nb.math("SUBTRACT", nb.math("ADD", nz, nb.math("MULTIPLY", facing, 0.6)), nb.math("MULTIPLY", age, 1.25))
    alpha = nb.math("MULTIPLY", nb.maprange(dis, -0.1, 0.35), nb.math("POWER", facing, 1.2))
    smoke = nb.n("ShaderNodeBsdfPrincipled")
    smoke.inputs["Base Color"].default_value = (0.012, 0.01, 0.009, 1)
    smoke.inputs["Roughness"].default_value = 1.0
    surf = nb.add(smoke.outputs[0], nb.emission(col, strength))
    sh = nb.mixs(alpha, nb.transparent(), surf)
    nb.nt.links.new(sh, out.inputs["Surface"])
    MATS["fire"] = m
    return m


def mat_smoke():
    if "smoke" in MATS:
        return MATS["smoke"]
    m, nb, out = new_mat("M_smoke", blended=True)
    age = nb.attr("age")
    seed = nb.attr("seed")
    dens = nb.attr("dens")
    co = nb.texco("Object")
    nz = nb.noise(co, scale=1.6, detail=7.0, rough=0.6, dist=0.6,
                  w=nb.math("ADD", nb.math("MULTIPLY", seed, 5.1), nb.math("MULTIPLY", age, 0.8))).outputs["Fac"]
    lw = nb.n("ShaderNodeLayerWeight")
    lw.inputs["Blend"].default_value = 0.4
    facing = nb.math("SUBTRACT", 1.0, lw.outputs["Facing"], clamp=True)
    a = nb.math("MULTIPLY", nb.maprange(nb.math("ADD", nz, nb.math("MULTIPLY", facing, 0.5)), 0.4, 1.1),
                nb.math("POWER", facing, 2.0))
    a = nb.math("MULTIPLY", a, nb.math("MULTIPLY", dens, nb.math("SUBTRACT", 1.0, age, clamp=True)))
    p = nb.n("ShaderNodeBsdfPrincipled")
    p.inputs["Base Color"].default_value = (0.012, 0.011, 0.01, 1)
    p.inputs["Roughness"].default_value = 1.0
    # braise résiduelle au cœur, au début
    ember = nb.math("MULTIPLY", nb.math("POWER", nb.math("SUBTRACT", 1.0, nb.math("MULTIPLY", age, 2.5), clamp=True), 2.0),
                    nb.math("MULTIPLY", nb.math("POWER", facing, 3.0), 3.0))
    surf = nb.add(p.outputs[0], nb.emission((1.0, 0.3, 0.05), ember))
    sh = nb.mixs(nb.math("MINIMUM", a, 1.0), nb.transparent(), surf)
    nb.nt.links.new(sh, out.inputs["Surface"])
    MATS["smoke"] = m
    return m


def mat_ring(name, color):
    key = ("ring", name)
    if key in MATS:
        return MATS[key]
    m, nb, out = new_mat(name, blended=True)
    age = nb.attr("age")
    co = nb.texco("Object")
    r = nb.vmath("LENGTH", co)
    ring = nb.math("EXPONENT", nb.math("MULTIPLY", nb.math("POWER", nb.math("DIVIDE", nb.math("SUBTRACT", r, 0.86), 0.09), 2.0), -1.0))
    inner = nb.math("MULTIPLY", nb.math("POWER", r, 3.0), 0.25)
    nz = nb.noise(co, scale=6.0, detail=5.0, rough=0.6).outputs["Fac"]
    v = nb.math("MULTIPLY", nb.math("ADD", ring, inner), nb.maprange(nz, 0.3, 0.7, 0.3, 1.0))
    v = nb.math("MULTIPLY", v, nb.math("POWER", nb.math("SUBTRACT", 1.0, age, clamp=True), 2.0))
    v = nb.math("MULTIPLY", v, nb.math("LESS_THAN", r, 1.0))
    sh = nb.add(nb.transparent(), nb.emission(color, nb.math("MULTIPLY", nb.math("MULTIPLY", v, 10.0), nb.attr("str"))))
    nb.nt.links.new(sh, out.inputs["Surface"])
    MATS[key] = m
    return m


def mat_debris():
    if "debris" in MATS:
        return MATS["debris"]
    m, nb, out = new_mat("M_debris")
    p = nb.n("ShaderNodeBsdfPrincipled")
    co = nb.texco("Object")
    nz = nb.noise(co, scale=3.0, detail=6.0).outputs["Fac"]
    p.inputs["Metallic"].default_value = 0.8
    nb.put(p.inputs["Base Color"], nb.ramp(nz, [(0.3, (0.05, 0.05, 0.055)), (0.7, (0.22, 0.2, 0.19))]))
    nb.put(p.inputs["Roughness"], nb.maprange(nz, 0.3, 0.7, 0.35, 0.8))
    heat = nb.math("MULTIPLY", nb.math("POWER", nb.math("SUBTRACT", 1.0, nb.attr("age"), clamp=True), 3.0),
                   nb.maprange(nz, 0.35, 0.65, 0.0, 1.0))
    nb.put(p.inputs["Emission Color"], (1.0, 0.35, 0.06, 1))
    nb.put(p.inputs["Emission Strength"], nb.math("MULTIPLY", heat, 12.0))
    nb.nt.links.new(p.outputs[0], out.inputs["Surface"])
    MATS["debris"] = m
    return m


def mat_shield(color):
    key = ("shield", tuple(color))
    if key in MATS:
        return MATS[key]
    m, nb, out = new_mat("M_shield", blended=True)
    age = nb.attr("age")
    co = nb.texco("Object")  # sphère unité (objet mis à l'échelle)
    hit = nb.combine(nb.attr("hx"), nb.attr("hy"), nb.attr("hz"))
    d = nb.vmath("DISTANCE", co, hit)
    radius = nb.math("MULTIPLY", nb.math("POWER", age, 0.55), 0.3)
    ring = nb.math("EXPONENT", nb.math("MULTIPLY", nb.math("POWER", nb.math("DIVIDE", nb.math("SUBTRACT", d, radius), 0.035), 2.0), -1.0))
    spot = nb.math("EXPONENT", nb.math("MULTIPLY", nb.math("DIVIDE", d, 0.05), -1.0))
    # motif hexagonal discret (Voronoi) près de l'impact
    vor = nb.n("ShaderNodeTexVoronoi", feature="DISTANCE_TO_EDGE")
    nb.put(vor.inputs["Vector"], co)
    vor.inputs["Scale"].default_value = 14.0
    cells = nb.math("SUBTRACT", 1.0, nb.maprange(vor.outputs["Distance"], 0.0, 0.06))
    near = nb.math("EXPONENT", nb.math("MULTIPLY", nb.math("POWER", nb.math("DIVIDE", d, 0.2), 2.0), -1.0))
    v = nb.math("ADD", nb.math("MULTIPLY", ring, 0.6), nb.math("MULTIPLY", spot, 3.0))
    v = nb.math("ADD", v, nb.math("MULTIPLY", nb.math("MULTIPLY", cells, ring), 0.25))
    v = nb.math("MULTIPLY", v, near)
    fade = nb.math("POWER", nb.math("SUBTRACT", 1.0, age, clamp=True), 1.5)
    lw = nb.n("ShaderNodeLayerWeight")
    lw.inputs["Blend"].default_value = 0.3
    rim = nb.math("ADD", 0.5, nb.math("MULTIPLY", lw.outputs["Facing"], 0.8))
    v = nb.math("MULTIPLY", nb.math("MULTIPLY", v, fade), rim)
    sh = nb.add(nb.transparent(), nb.emission(color, nb.math("MULTIPLY", v, 5.0)))
    nb.nt.links.new(sh, out.inputs["Surface"])
    m.use_backface_culling = False
    MATS[key] = m
    return m


def mat_trail(name, color, smoke=False):
    """Traînée : UV.x = image où le point a été émis ; l'attribut « t » = image courante ; « life » = durée de vie."""
    key = ("trail", name)
    if key in MATS:
        return MATS[key]
    m, nb, out = new_mat(name, blended=True)
    uv = nb.n("ShaderNodeUVMap")
    u = nb.separate(uv.outputs[0])[0]
    age = nb.math("SUBTRACT", nb.attr("t"), u)
    life = nb.attr("life")
    k = nb.math("DIVIDE", age, life)
    alive = nb.math("MULTIPLY", nb.math("GREATER_THAN", age, -0.01), nb.math("LESS_THAN", k, 1.0))
    fade = nb.math("POWER", nb.math("SUBTRACT", 1.0, k, clamp=True), 1.6)
    lw = nb.n("ShaderNodeLayerWeight")
    lw.inputs["Blend"].default_value = 0.5
    soft = nb.math("POWER", nb.math("SUBTRACT", 1.0, lw.outputs["Facing"], clamp=True), 1.5)
    a = nb.math("MULTIPLY", nb.math("MULTIPLY", alive, fade), soft)
    if smoke:
        co = nb.texco("Object")
        nz = nb.noise(co, scale=0.35, detail=5.0, rough=0.6, dist=0.5).outputs["Fac"]
        a2 = nb.math("MULTIPLY", a, nb.maprange(nz, 0.35, 0.7, 0.25, 0.9))
        p = nb.n("ShaderNodeBsdfPrincipled")
        p.inputs["Base Color"].default_value = (0.32, 0.31, 0.3, 1)
        p.inputs["Roughness"].default_value = 1.0
        hot = nb.math("MULTIPLY", nb.math("EXPONENT", nb.math("MULTIPLY", age, -0.6)), alive)
        surf = nb.add(p.outputs[0], nb.emission(color, nb.math("MULTIPLY", hot, 30.0)))
        sh = nb.mixs(nb.math("MINIMUM", nb.math("MULTIPLY", a2, 0.8), 1.0), nb.transparent(), surf)
    else:
        sh = nb.add(nb.transparent(), nb.emission(color, nb.math("MULTIPLY", a, nb.attr("glow"))))
    nb.nt.links.new(sh, out.inputs["Surface"])
    MATS[key] = m
    return m


# ------------------------------------------------------------------ scène, rendu, compositing

def soft_shadow(ld):
    """Ombres stables d'une image à l'autre : filtrage + jitter sur les échantillons TAA (évite le grésillement des coques)."""
    for attr, val in (("shadow_filter_radius", 2.0), ("use_shadow_jitter", True), ("shadow_jitter_overblur", 10.0),
                      ("shadow_maximum_resolution", 0.004)):
        try:
            setattr(ld, attr, val)
        except Exception as ex:
            print("light", attr, ex)


def setup_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.fps = FPS
    sc.frame_start, sc.frame_end = F_START, F_END
    sc.render.resolution_x = int(1920 * OPT_RES)
    sc.render.resolution_y = int(1080 * OPT_RES)
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = False
    sc.render.filter_size = 1.2
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGB"
    sc.render.image_settings.color_depth = "8"
    sc.render.use_motion_blur = not OPT_NOMB
    sc.render.motion_blur_shutter = 0.5
    ee = sc.eevee
    ee.taa_render_samples = OPT_SAMPLES
    for attr, val in (("use_raytracing", True), ("ray_tracing_method", "SCREEN"), ("use_shadows", True),
                      ("shadow_pool_size", "2048"), ("shadow_ray_count", 3), ("shadow_step_count", 12), ("shadow_resolution_scale", 1.0),
                      ("motion_blur_steps", 1), ("use_overscan", True), ("overscan_size", 0.05),
                      ("clamp_surface_indirect", 10.0), ("use_fast_gi", True), ("light_threshold", 0.001),
                      ("volumetric_tile_size", "8"), ("volumetric_samples", 64)):
        try:
            setattr(ee, attr, val)
        except Exception as ex:
            print("eevee", attr, ex)
    try:
        ee.ray_tracing_options.resolution_scale = "1"
    except Exception:
        pass
    sc.view_settings.view_transform = "AgX"
    try:
        sc.view_settings.look = "AgX - Punchy"
    except Exception:
        pass
    sc.view_settings.exposure = 0.3  # un peu plus lumineux, sans perdre le noir de l'espace
    return sc


def setup_compositor(sc):
    ng = bpy.data.node_groups.new("IntroComp", "CompositorNodeTree")
    ng.interface.new_socket("Image", in_out="OUTPUT", socket_type="NodeSocketColor")
    N = ng.nodes
    L = ng.links
    rl = N.new("CompositorNodeRLayers")
    rl.scene = sc

    def glare(src, typ, thr, strength, size=None, streaks=None, angle=None, quality="High", fade=None, sat=None):
        g = N.new("CompositorNodeGlare")
        L.new(src, g.inputs["Image"])
        g.inputs["Type"].default_value = typ
        g.inputs["Quality"].default_value = quality
        g.inputs["Threshold"].default_value = thr
        g.inputs["Strength"].default_value = strength
        if size is not None:
            g.inputs["Size"].default_value = size
        if streaks is not None:
            g.inputs["Streaks"].default_value = streaks
        if angle is not None:
            g.inputs["Streaks Angle"].default_value = angle
        if fade is not None:
            g.inputs["Fade"].default_value = fade
        if sat is not None:
            g.inputs["Saturation"].default_value = sat
        return g.outputs["Image"]

    img = glare(rl.outputs["Image"], "Bloom", 1.8, 0.5, size=0.9)
    img = glare(img, "Streaks", 40.0, 0.08, streaks=4, angle=math.radians(12), fade=0.9)
    lens = N.new("CompositorNodeLensdist")
    L.new(img, lens.inputs["Image"])
    lens.inputs["Distortion"].default_value = -0.012
    lens.inputs["Dispersion"].default_value = 0.008
    lens.inputs["Fit"].default_value = True
    img = lens.outputs["Image"]
    # vignettage doux
    mask = N.new("CompositorNodeEllipseMask")
    try:
        mask.inputs["Size"].default_value = (1.25, 1.25)
    except Exception:
        try:
            mask.inputs["Width"].default_value = 1.25
            mask.inputs["Height"].default_value = 1.25
        except Exception:
            pass
    blur = N.new("CompositorNodeBlur")
    try:
        blur.inputs["Size"].default_value = (300, 300)
    except Exception:
        pass
    L.new(mask.outputs[0], blur.inputs["Image"])
    mr = N.new("ShaderNodeMapRange")
    L.new(blur.outputs[0], mr.inputs["Value"])
    mr.inputs["To Min"].default_value = 0.6
    mr.inputs["To Max"].default_value = 1.0
    mul = N.new("ShaderNodeMix")
    mul.data_type = "RGBA"
    mul.blend_type = "MULTIPLY"
    ins = {s.identifier: s for s in mul.inputs}
    ins["Factor_Float"].default_value = 1.0
    L.new(img, ins["A_Color"])
    L.new(mr.outputs[0], ins["B_Color"])
    img = {s.identifier: s for s in mul.outputs}["Result_Color"]
    out = N.new("NodeGroupOutput")
    L.new(img, out.inputs[0])
    sc.compositing_node_group = ng
    return ng


# ------------------------------------------------------------------ ciel : étoiles, voie lactée, nébuleuse, soleil

def build_world(sc):
    w = bpy.data.worlds.new("Space")
    sc.world = w
    w.use_nodes = True
    nt = w.node_tree
    for nd in list(nt.nodes):
        nt.nodes.remove(nd)
    nb = NB(nt)
    out = nb.n("ShaderNodeOutputWorld")
    d = nb.vmath("NORMALIZE", nb.texco("Generated"))

    def star_layer(scale, density, bright, radius, seed_off):
        v = nb.n("ShaderNodeTexVoronoi", feature="F1", voronoi_dimensions="3D")
        v.inputs["Randomness"].default_value = 1.0
        nb.put(v.inputs["Vector"], nb.vmath("ADD", nb.vmath("SCALE", d, scale=scale), (seed_off, seed_off * 0.7, -seed_off)))
        v.inputs["Scale"].default_value = 1.0
        c = nb.separate(v.outputs["Color"])
        dist = v.outputs["Distance"]
        g = nb.math("EXPONENT", nb.math("MULTIPLY", nb.math("POWER", nb.math("DIVIDE", dist, radius), 2.0), -1.0))
        present = nb.math("LESS_THAN", c[0], density)
        mag = nb.math("POWER", c[1], 6.0)
        val = nb.math("MULTIPLY", nb.math("MULTIPLY", g, present), nb.math("MULTIPLY", mag, bright))
        tint = nb.ramp(c[2], [(0.0, (1.0, 0.62, 0.38)), (0.25, (1.0, 0.86, 0.7)), (0.55, (1.0, 1.0, 1.0)),
                              (0.85, (0.72, 0.82, 1.0)), (1.0, (0.6, 0.72, 1.0))])
        return nb.mixc(1.0, tint, val, blend="MULTIPLY")

    # bande galactique
    band_n = Vector((0.25, -0.35, 0.9)).normalized()
    bd = nb.vmath("DOT_PRODUCT", d, tuple(band_n))
    band = nb.math("EXPONENT", nb.math("MULTIPLY", nb.math("POWER", nb.math("DIVIDE", bd, 0.22), 2.0), -1.0))
    bandn = nb.noise(d, scale=3.0, detail=10.0, rough=0.62, dist=0.3).outputs["Fac"]
    band = nb.math("MULTIPLY", band, nb.maprange(bandn, 0.35, 0.75))
    dust = nb.noise(d, scale=7.0, detail=8.0, rough=0.65, dist=0.8).outputs["Fac"]
    dustm = nb.maprange(dust, 0.45, 0.62, 1.0, 0.15)

    s1 = star_layer(160.0, 0.35, 260.0, 0.010, 0.0)
    s2 = star_layer(420.0, 0.45, 90.0, 0.016, 13.0)
    s3 = star_layer(900.0, 0.55, 28.0, 0.022, 37.0)
    s4 = star_layer(1600.0, 0.8, 14.0, 0.03, 71.0)  # poussière d'étoiles, modulée par la bande
    s4 = nb.mixc(nb.math("MULTIPLY", band, dustm), (0, 0, 0), s4)
    stars = nb.mixc(1.0, s1, s2, "ADD")
    stars = nb.mixc(1.0, stars, s3, "ADD")
    stars = nb.mixc(1.0, stars, s4, "ADD")
    bandglow = nb.mixc(nb.math("MULTIPLY", nb.math("MULTIPLY", band, dustm), 0.018), (0, 0, 0), (0.85, 0.78, 0.7))

    # nébuleuse
    ndot = nb.vmath("DOT_PRODUCT", d, tuple(NEB_DIR))
    region = nb.math("POWER", nb.maprange(ndot, 0.45, 1.0), 1.8)
    warp = nb.noise(d, scale=2.2, detail=4.0, rough=0.5, dist=0.0)
    dw = nb.vmath("ADD", d, nb.vmath("SCALE", nb.vmath("SUBTRACT", warp.outputs["Color"], (0.5, 0.5, 0.5)), scale=0.35))
    n1 = nb.noise(dw, scale=2.6, detail=12.0, rough=0.62, dist=0.0).outputs["Fac"]
    n2 = nb.noise(dw, scale=5.5, detail=10.0, rough=0.7, dist=0.6).outputs["Fac"]
    gas = nb.math("POWER", nb.maprange(n1, 0.42, 0.78), 1.6)
    wisps = nb.maprange(n2, 0.4, 0.7)
    dens = nb.math("MULTIPLY", nb.math("MULTIPLY", gas, region), nb.math("ADD", 0.35, nb.math("MULTIPLY", wisps, 0.9)))
    hue = nb.noise(dw, scale=1.3, detail=3.0).outputs["Fac"]
    ncol = nb.ramp(hue, [(0.3, (0.05, 0.22, 0.55)), (0.45, (0.14, 0.42, 0.75)), (0.55, (0.7, 0.18, 0.45)), (0.68, (1.0, 0.45, 0.22))])
    core = nb.math("POWER", nb.maprange(ndot, 0.85, 1.0), 2.0)
    neb = nb.mixc(nb.math("MULTIPLY", dens, 0.22), (0, 0, 0), ncol)
    neb = nb.mixc(nb.math("MULTIPLY", nb.math("MULTIPLY", core, gas), 0.12), neb, (1.0, 0.72, 0.5), "ADD")
    # poussière sombre devant la nébuleuse (éteint aussi les étoiles)
    dlane = nb.maprange(nb.noise(dw, scale=4.0, detail=9.0, rough=0.65, dist=1.2).outputs["Fac"], 0.5, 0.66, 1.0, 0.2)
    dlane = nb.mixc(region, (1, 1, 1), dlane)
    stars = nb.mixc(1.0, stars, dlane, "MULTIPLY")
    neb = nb.mixc(1.0, neb, dlane, "MULTIPLY")

    # soleil (disque + couronne)
    sd = nb.vmath("DOT_PRODUCT", d, tuple(SUN_DIR))
    ang = nb.math("ARCCOSINE", nb.math("MINIMUM", sd, 1.0))
    disc = nb.math("LESS_THAN", ang, math.radians(0.45))
    corona = nb.math("ADD", nb.math("MULTIPLY", nb.math("EXPONENT", nb.math("MULTIPLY", ang, -180.0)), 60.0),
                     nb.math("MULTIPLY", nb.math("EXPONENT", nb.math("MULTIPLY", ang, -14.0)), 0.25))
    sun = nb.mixc(nb.math("ADD", nb.math("MULTIPLY", disc, 2500.0), corona), (0, 0, 0), (1.0, 0.92, 0.8))

    total = nb.mixc(1.0, stars, neb, "ADD")
    total = nb.mixc(1.0, total, bandglow, "ADD")
    total = nb.mixc(1.0, total, sun, "ADD")
    bg = nb.n("ShaderNodeBackground")
    nb.put(bg.inputs["Color"], total)
    bg.inputs["Strength"].default_value = 1.0
    # l'éclairage d'ambiance n'utilise qu'une version très atténuée (l'espace est noir)
    lp = nb.n("ShaderNodeLightPath")
    amb = nb.n("ShaderNodeBackground")
    nb.put(amb.inputs["Color"], nb.mixc(1.0, nb.mixc(1.0, neb, bandglow, "ADD"), (0.02, 0.025, 0.04), "ADD"))
    amb.inputs["Strength"].default_value = 0.6
    sh = nb.mixs(lp.outputs["Is Camera Ray"], amb.outputs[0], bg.outputs[0])
    nt.links.new(sh, out.inputs["Surface"])
    try:
        w.sun_threshold = 1e6
    except Exception:
        pass

    # lampe soleil + lumière de la planète (bleutée, faible) + contre-jour très doux
    sd_ = bpy.data.lights.new("Soleil", "SUN")
    sd_.energy = 5.5
    sd_.color = (1.0, 0.93, 0.84)
    sd_.angle = math.radians(0.6)
    soft_shadow(sd_)
    sun = link(bpy.data.objects.new("Soleil", sd_))
    sun.rotation_euler = (-SUN_DIR).to_track_quat("-Z", "Y").to_euler()
    pl = bpy.data.lights.new("Planetshine", "SUN")
    pl.energy = 0.35
    pl.color = (0.45, 0.62, 1.0)
    pl.use_shadow = False
    ps = link(bpy.data.objects.new("Planetshine", pl))
    ps.rotation_euler = (-PLANET_DIR).to_track_quat("-Z", "Y").to_euler()
    key = bpy.data.lights.new("Cle_flotte", "SUN")  # lumière de modelé côté joueur (éclaire la proue ennemie, sombre)
    key.energy = 1.6
    key.color = (0.75, 0.85, 1.0)
    key.angle = math.radians(2.0)
    soft_shadow(key)
    ko = link(bpy.data.objects.new("Cle_flotte", key))
    ko.rotation_euler = (-Vector((-0.45, -0.8, 0.4)).normalized()).to_track_quat("-Z", "Y").to_euler()
    neb_l = bpy.data.lights.new("Nebshine", "SUN")
    neb_l.energy = 0.25
    neb_l.color = (0.85, 0.45, 0.6)
    neb_l.use_shadow = False
    nl = link(bpy.data.objects.new("Nebshine", neb_l))
    nl.rotation_euler = (-Vector((-0.3, 0.2, -0.9)).normalized()).to_track_quat("-Z", "Y").to_euler()


# ------------------------------------------------------------------ planète

def build_planet():
    c = PLANET_DIR * PLANET_DIST
    # surface
    m, nb, out = new_mat("M_planet")
    co = nb.texco("Object")
    nrm = nb.vmath("NORMALIZE", co)
    cont = nb.noise(nrm, scale=3.2, detail=15.0, rough=0.62, dist=0.35).outputs["Fac"]
    land = nb.maprange(cont, 0.49, 0.52)
    rough_n = nb.noise(nrm, scale=28.0, detail=14.0, rough=0.66).outputs["Fac"]
    lat = nb.math("ABSOLUTE", nb.separate(nrm)[2])
    ice = nb.maprange(nb.math("ADD", lat, nb.math("MULTIPLY", nb.math("SUBTRACT", rough_n, 0.5), 0.3)), 0.84, 0.9)
    landcol = nb.ramp(rough_n, [(0.3, (0.09, 0.06, 0.035)), (0.45, (0.22, 0.15, 0.09)), (0.58, (0.06, 0.09, 0.04)), (0.72, (0.3, 0.24, 0.18))])
    ocean = nb.mixc(nb.maprange(cont, 0.38, 0.5), (0.002, 0.006, 0.02), (0.006, 0.025, 0.055))
    col = nb.mixc(land, ocean, landcol)
    col = nb.mixc(ice, col, (0.75, 0.78, 0.82))
    lwp = nb.n("ShaderNodeLayerWeight")
    lwp.inputs["Blend"].default_value = 0.6
    col = nb.mixc(nb.math("MULTIPLY", nb.math("POWER", lwp.outputs["Facing"], 4.0), 0.3), col, (0.06, 0.16, 0.45))
    p = nb.n("ShaderNodeBsdfPrincipled")
    nb.put(p.inputs["Base Color"], col)
    nb.put(p.inputs["Roughness"], nb.mixc(land, (0.5, 0.5, 0.5), (0.95, 0.95, 0.95)))
    p.inputs["Specular IOR Level"].default_value = 0.08
    # lumières des villes côté nuit
    geo = nb.n("ShaderNodeNewGeometry")
    lit = nb.vmath("DOT_PRODUCT", geo.outputs["Normal"], tuple(SUN_DIR))
    night = nb.maprange(lit, 0.05, -0.15)
    city = nb.math("MULTIPLY", nb.maprange(nb.noise(nrm, scale=40.0, detail=8.0, rough=0.7).outputs["Fac"], 0.58, 0.72), land)
    city = nb.math("MULTIPLY", nb.math("MULTIPLY", city, night), nb.math("SUBTRACT", 1.0, ice))
    nb.put(p.inputs["Emission Color"], (1.0, 0.55, 0.22, 1))
    nb.put(p.inputs["Emission Strength"], nb.math("MULTIPLY", city, 0.6))
    nb.nt.links.new(p.outputs[0], out.inputs["Surface"])
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=192, v_segments=96, radius=PLANET_R)
    planet = mesh_obj("Planete", bm, m, smooth=True)
    planet.location = c
    # pôles au bord du disque visible (sinon on regarde la calotte glaciaire)
    pole = (-PLANET_DIR).cross(Vector((1, 0, 0))).normalized()
    planet.rotation_euler = (pole.to_track_quat("Z", "X") @ Quaternion((0, 0, 1), 0.7)).to_euler()
    no_shadow(planet)

    # nuages
    m2, nb, out = new_mat("M_clouds", blended=True)
    co = nb.texco("Object")
    nrm = nb.vmath("NORMALIZE", co)
    warp = nb.noise(nrm, scale=2.0, detail=3.0).outputs["Color"]
    cw = nb.vmath("ADD", nrm, nb.vmath("SCALE", nb.vmath("SUBTRACT", warp, (0.5, 0.5, 0.5)), scale=0.6))
    cl = nb.noise(cw, scale=11.0, detail=15.0, rough=0.66, dist=0.5).outputs["Fac"]
    a = nb.math("MULTIPLY", nb.math("POWER", nb.maprange(cl, 0.55, 0.78), 1.5), 0.85)
    p = nb.n("ShaderNodeBsdfPrincipled")
    p.inputs["Base Color"].default_value = (0.62, 0.63, 0.66, 1)
    p.inputs["Roughness"].default_value = 1.0
    p.inputs["Specular IOR Level"].default_value = 0.0
    nb.nt.links.new(nb.mixs(a, nb.transparent(), p.outputs[0]), out.inputs["Surface"])
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=192, v_segments=96, radius=PLANET_R * 1.006)
    clouds = mesh_obj("Nuages", bm, m2, smooth=True)
    clouds.location = c
    clouds.rotation_euler = planet.rotation_euler
    no_shadow(clouds)

    # atmosphère (diffusion au limbe, côté éclairé)
    m3, nb, out = new_mat("M_atmo", blended=True)
    geo = nb.n("ShaderNodeNewGeometry")
    lw = nb.n("ShaderNodeLayerWeight")
    lw.inputs["Blend"].default_value = 0.5
    rim = nb.math("POWER", lw.outputs["Facing"], 6.0)
    sunf = nb.maprange(nb.vmath("DOT_PRODUCT", geo.outputs["Normal"], tuple(SUN_DIR)), -0.25, 0.6, 0.0, 1.0)
    tw = nb.math("MULTIPLY", nb.maprange(nb.vmath("DOT_PRODUCT", geo.outputs["Normal"], tuple(SUN_DIR)), -0.3, 0.1), nb.maprange(nb.vmath("DOT_PRODUCT", geo.outputs["Normal"], tuple(SUN_DIR)), 0.35, 0.0))
    col = nb.mixc(nb.math("MULTIPLY", tw, 0.7), (0.25, 0.55, 1.0), (1.0, 0.45, 0.2))
    inten = nb.math("MULTIPLY", nb.math("MULTIPLY", rim, sunf), 1.6)
    nb.nt.links.new(nb.add(nb.transparent(), nb.emission(col, inten)), out.inputs["Surface"])
    m3.use_backface_culling = True
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=192, v_segments=96, radius=PLANET_R * 1.012)
    atmo = mesh_obj("Atmosphere", bm, m3, smooth=True)
    atmo.location = c
    no_shadow(atmo)
    # halo extérieur plus large et plus faible
    m4, nb, out = new_mat("M_atmo2", blended=True)
    geo = nb.n("ShaderNodeNewGeometry")
    lw = nb.n("ShaderNodeLayerWeight")
    lw.inputs["Blend"].default_value = 0.5
    fac = nb.math("POWER", lw.outputs["Facing"], 7.0)
    sunf = nb.maprange(nb.vmath("DOT_PRODUCT", geo.outputs["Normal"], tuple(SUN_DIR)), -0.3, 0.7)
    nb.nt.links.new(nb.add(nb.transparent(), nb.emission((0.3, 0.55, 1.0), nb.math("MULTIPLY", nb.math("MULTIPLY", fac, sunf), 0.6))), out.inputs["Surface"])
    m4.use_backface_culling = True
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=128, v_segments=64, radius=PLANET_R * 1.03)
    a2 = mesh_obj("Atmosphere2", bm, m4, smooth=True)
    a2.location = c
    no_shadow(a2)
    return planet


# ------------------------------------------------------------------ vaisseaux : adaptateur

LENGTHS = {"chasseur": 12, "super_chasseur": 16, "intercepteur": 14, "corvette": 60, "corvette_lourde": 90,
           "destroyer": 150, "destroyer_lourd": 220, "amiral": 450, "colon": 120}
FIGHTERS = ("chasseur", "super_chasseur", "intercepteur")
SHIP_LIB = None
SHIP_LIB_ERR = None
if not OPT_PLACEHOLDER:
    try:
        if ART not in sys.path:
            sys.path.insert(0, ART)
        import importlib
        import blender_ships as SHIP_LIB  # noqa
        importlib.reload(SHIP_LIB)
    except Exception as ex:  # pragma: no cover
        SHIP_LIB = None
        SHIP_LIB_ERR = repr(ex)


def _hull_mat(faction):
    key = ("hull", faction)
    if key in MATS:
        return MATS[key]
    m, nb, out = new_mat("M_hull_" + faction)
    p = nb.n("ShaderNodeBsdfPrincipled")
    co = nb.texco("Object")
    panels = nb.n("ShaderNodeTexVoronoi", feature="DISTANCE_TO_EDGE")
    nb.put(panels.inputs["Vector"], co)
    panels.inputs["Scale"].default_value = 0.35
    seams = nb.maprange(panels.outputs["Distance"], 0.0, 0.03, 0.45, 1.0)
    nz = nb.noise(co, scale=0.8, detail=6).outputs["Fac"]
    if faction == "joueur":
        base = nb.ramp(nz, [(0.35, (0.36, 0.4, 0.45)), (0.65, (0.62, 0.65, 0.68))])
    else:
        base = nb.ramp(nz, [(0.35, (0.07, 0.07, 0.075)), (0.55, (0.16, 0.15, 0.15)), (0.7, (0.32, 0.08, 0.04))])
    nb.put(p.inputs["Base Color"], nb.mixc(1.0, base, seams, "MULTIPLY"))
    p.inputs["Metallic"].default_value = 0.6
    nb.put(p.inputs["Roughness"], nb.maprange(nz, 0.3, 0.7, 0.3, 0.6))
    nb.nt.links.new(p.outputs[0], out.inputs["Surface"])
    MATS[key] = m
    return m


def _box(bm, c, s, taper=1.0):
    geom = bmesh.ops.create_cube(bm, size=1.0)
    vs = geom["verts"]
    for v in vs:
        k = taper if v.co.y > 0 else 1.0
        v.co = Vector((v.co.x * s[0] * k + c[0], v.co.y * s[1] + c[1], v.co.z * s[2] * k + c[2]))


def placeholder_ship(kind, faction, name):
    L = LENGTHS[kind]
    root = new_empty(name, size=L * 0.2)
    root["longueur"] = float(L)
    root["poussee"] = 1.0
    hull = _hull_mat(faction)
    glow_col = (0.3, 0.85, 1.0) if faction == "joueur" else (1.0, 0.35, 0.1)
    eng = mat_glow("M_engine_" + faction, glow_col, 40.0)
    bm = bmesh.new()
    if kind in FIGHTERS:
        _box(bm, (0, 0, 0), (0.18 * L, L, 0.1 * L), taper=0.35)
        _box(bm, (0, -0.15 * L, 0), (0.9 * L, 0.3 * L, 0.025 * L), taper=0.6)
        _box(bm, (0, 0.12 * L, 0.06 * L), (0.1 * L, 0.25 * L, 0.06 * L), taper=0.6)
    else:
        _box(bm, (0, 0, 0), (0.16 * L, L, 0.07 * L), taper=0.45)
        _box(bm, (0, -0.15 * L, 0.05 * L), (0.1 * L, 0.45 * L, 0.06 * L), taper=0.8)
        _box(bm, (0, -0.3 * L, 0.1 * L), (0.05 * L, 0.08 * L, 0.06 * L))
        _box(bm, (0, -0.2 * L, -0.04 * L), (0.22 * L, 0.3 * L, 0.03 * L), taper=0.8)
    h = mesh_obj(name + "_coque", bm, hull)
    h.parent = root
    n_eng = 2 if kind in FIGHTERS else 3
    for i in range(n_eng):
        x = (i - (n_eng - 1) / 2) * 0.07 * L
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, segments=12, radius1=0.03 * L, radius2=0.03 * L, depth=0.02 * L)
        e = mesh_obj("%s_moteur_%d" % (name, i), bm, eng)
        e.parent = root
        e.location = (x, -0.5 * L, 0)
        e.rotation_euler = (math.radians(90), 0, 0)
    if kind in FIGHTERS:
        ck = new_empty(name + "_cockpit", (0, 0.12 * L, 0.08 * L), 0.5)
        ck.parent = root
        cc = new_empty(name + "_camera_cockpit", (0, 0.1 * L, 0.11 * L), 0.3)
        cc.parent = root
        cp = new_empty(name + "_camera_poursuite", (0, -1.6 * L, 0.4 * L), 0.5)
        cp.parent = root
        # verrière (montants)
        bm = bmesh.new()
        for x in (-0.06 * L, 0.06 * L):
            _box(bm, (x, 0.22 * L, 0.12 * L), (0.006 * L, 0.18 * L, 0.006 * L))
        _box(bm, (0, 0.32 * L, 0.12 * L), (0.12 * L, 0.006 * L, 0.006 * L))
        _box(bm, (0, 0.17 * L, 0.06 * L), (0.14 * L, 0.06 * L, 0.04 * L))
        fr = mesh_obj(name + "_verriere", bm, hull)
        fr.parent = root
        for i, x in enumerate((-0.35 * L, 0.35 * L)):
            c = new_empty("%s_canon_%d" % (name, i), (x, 0.1 * L, -0.02 * L), 0.3)
            c.parent = root
    else:
        n_t = {"corvette": 2, "corvette_lourde": 3, "destroyer": 4, "destroyer_lourd": 5, "amiral": 8, "colon": 2}[kind]
        for i in range(n_t):
            y = 0.35 * L - i * (0.7 * L / max(1, n_t - 1))
            side = 0 if i % 2 == 0 else 1
            z = 0.075 * L if side == 0 else -0.06 * L
            t = new_empty("%s_tourelle_%d" % (name, i), (0, y, z), 2.0)
            t.parent = root
            if side == 1:
                t.rotation_euler = (math.pi, 0, 0)
            bm = bmesh.new()
            _box(bm, (0, 0, 0.01 * L), (0.05 * L, 0.05 * L, 0.02 * L))
            _box(bm, (0, 0.04 * L, 0.015 * L), (0.008 * L, 0.06 * L, 0.008 * L))
            tm = mesh_obj("%s_tourelle_geo_%d" % (name, i), bm, hull)
            tm.parent = t
            c = new_empty("%s_canon_%d" % (name, i), (0, 0.075 * L, 0.015 * L), 1.0)
            c.parent = t
    return root


def get_ship(kind, faction, name):
    if SHIP_LIB is not None:
        try:
            return SHIP_LIB.build_ship(kind, faction, name=name)
        except Exception as ex:
            print("[intro] build_ship a échoué (%s %s) : %r -> maquette" % (kind, faction, ex))
    return placeholder_ship(kind, faction, name)


# ------------------------------------------------------------------ registre des vaisseaux

def descendants(ob):
    out = []
    for c in ob.children:
        out.append(c)
        out.extend(descendants(c))
    return out


class Ship:
    def __init__(self, name, kind, faction, mover):
        self.name, self.kind, self.faction, self.mover = name, kind, faction, mover
        _t = time.time()
        self.root = get_ship(kind, faction, name)
        # Une copie rapide (ob.copy()) partage l'action du modèle déjà animé : on la retire pour que
        # chaque vaisseau ait sa propre trajectoire (sinon tous les chasseurs d'un même type suivent le dernier animé).
        for ob in [self.root] + descendants(self.root):
            if ob.animation_data and ob.animation_data.action is not None:
                ob.animation_data.action = None
        print("[intro] vaisseau %s (%s) construit en %.1f s" % (name, kind, time.time() - _t), flush=True)
        bpy.context.view_layer.update()
        self.L = float(self.root.get("longueur", LENGTHS[kind]))
        rinv = self.root.matrix_world.inverted()
        self.desc = descendants(self.root)
        self.turrets = []   # (obj, rest_basis, rel_matrix)
        self.muzzles = []   # (rel_matrix, turret_index or None)
        self.engines = []
        tur_idx = {}
        pre = re.escape(self.root.name)
        for ob in self.desc:
            nm = ob.name
            if re.fullmatch(pre + r"_tourelle_\d+", nm):
                tur_idx[nm] = len(self.turrets)
                self.turrets.append([ob, ob.matrix_basis.copy(), rinv @ ob.matrix_world])
        for ob in self.desc:
            nm = ob.name
            if re.fullmatch(pre + r"_canon_\d+", nm):
                ti = None
                p = ob.parent
                while p is not None and p != self.root:
                    if p.name in tur_idx:
                        ti = tur_idx[p.name]
                        break
                    p = p.parent
                self.muzzles.append((rinv @ ob.matrix_world, ti))
            if re.fullmatch(pre + r"_moteur_\d+", nm):
                self.engines.append(rinv @ ob.matrix_world)
        # points de surface (pour viser la coque)
        self.rest_rel = {ob.name: rinv @ ob.matrix_world for ob in self.desc}
        self.hull_pts = []
        self.bb_min = Vector((1e9, 1e9, 1e9))
        self.bb_max = Vector((-1e9, -1e9, -1e9))
        for ob in self.desc:
            if ob.type != "MESH" or "_flamme_" in ob.name:
                continue
            mw = rinv @ ob.matrix_world
            vs = ob.data.vertices
            if len(vs) == 0:
                continue
            co = np.empty(len(vs) * 3, dtype=np.float32)
            vs.foreach_get("co", co)
            co = co.reshape(-1, 3)
            M3 = np.array(mw.to_3x3(), dtype=np.float32)
            wc = co @ M3.T + np.array(mw.translation, dtype=np.float32)
            self.bb_min = Vector(np.minimum(np.array(self.bb_min), wc.min(axis=0)).tolist())
            self.bb_max = Vector(np.maximum(np.array(self.bb_max), wc.max(axis=0)).tolist())
            step = max(1, len(vs) // 300)
            for i in range(0, len(vs), step):
                self.hull_pts.append(Vector(wc[i].tolist()))
        if not self.hull_pts:
            self.hull_pts = [Vector((0, 0, 0))]
            self.bb_min, self.bb_max = Vector((-self.L / 4,) * 3), Vector((self.L / 4,) * 3)
        self.turret_angle = [dict() for _ in self.turrets]
        self.root.rotation_mode = "QUATERNION"

    def matrix(self, f):
        return self.mover.matrix(f)

    def pos(self, f):
        return self.mover.pose(f)[0]

    def hull_point(self, rng, f, centre_bias=0.0):
        p = rng.choice(self.hull_pts)
        p = p.lerp(Vector((0, 0, 0)), centre_bias)
        return self.matrix(f) @ p

    def centre(self):
        return (self.bb_min + self.bb_max) / 2

    def half(self):
        return (self.bb_max - self.bb_min) / 2

    def muzzle_world(self, i, f):
        rel, ti = self.muzzles[i % len(self.muzzles)]
        M = self.matrix(f)
        if ti is None:
            return M @ rel.translation
        _, _, trel = self.turrets[ti]
        a = self.turret_angle[ti].get(int(round(f)), 0.0)
        return (M @ trel @ Matrix.Rotation(a, 4, "Z") @ trel.inverted() @ rel).translation

    def engine_world(self, f):
        if self.engines:
            c = sum((m.translation for m in self.engines), Vector()) / len(self.engines)
        else:
            c = Vector((0, -self.L / 2, 0))
        return self.matrix(f) @ c

    def bake(self, f0=F_START - 5, f1=F_END + 5, hide_before=None, hide_after=None):
        bake_pose(self.root, self.mover.pose, f0, f1)
        if hide_before is not None or hide_after is not None:
            for ob in [self.root] + self.desc:
                key_visible(ob, hide_before if hide_before is not None else F_START - 10, hide_after)

    def aim_turrets(self, targets_fn, f0, f1, rate=math.radians(70)):
        """targets_fn(turret_index, f) -> point monde visé (ou None)."""
        for ti, (ob, basis, trel) in enumerate(self.turrets):
            a = 0.0
            frames, quats = [], []
            for f in range(f0, f1 + 1):
                tgt = targets_fn(ti, f)
                if tgt is not None:
                    W = self.matrix(f) @ trel
                    lp = W.inverted() @ tgt
                    want = math.atan2(-lp.x, lp.y)
                    d = (want - a + math.pi) % (2 * math.pi) - math.pi
                    mx = rate / FPS
                    a += max(-mx, min(mx, d))
                self.turret_angle[ti][f] = a
                frames.append(f)
                quats.append(tuple((basis @ Matrix.Rotation(a, 4, "Z")).to_quaternion()))
            ob.rotation_mode = "QUATERNION"
            set_keys(ob, "rotation_quaternion", frames, quats, "BEZIER")

    def set_thrust(self, pairs):
        try:
            key_prop(self.root, "poussee", pairs)
        except Exception as ex:
            print("poussee", ex)


# ------------------------------------------------------------------ effets : maillages partagés

_SHARED = {}


def shared_mesh(kind):
    if kind in _SHARED:
        return _SHARED[kind]
    bm = bmesh.new()
    if kind == "sphere":
        bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=8, radius=1.0)
    elif kind == "ico":
        bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0)
    elif kind.startswith("lumpy"):
        seed = int(kind[5:])
        bmesh.ops.create_icosphere(bm, subdivisions=4, radius=1.0)
        off = Vector((seed * 13.1, seed * 7.7, seed * 3.3))
        for v in bm.verts:
            n = v.co.normalized()
            d = mnoise.fractal(n * 1.4 + off, 0.6, 2.0, 4) * 0.28 + mnoise.fractal(n * 4.0 + off, 0.5, 2.0, 3) * 0.08
            v.co = n * (1.0 + d)
    elif kind == "disc":
        bmesh.ops.create_circle(bm, cap_ends=True, segments=48, radius=1.0)
    elif kind == "cyl":
        bmesh.ops.create_cone(bm, cap_ends=False, segments=12, radius1=1.0, radius2=1.0, depth=1.0)
        bmesh.ops.rotate(bm, verts=bm.verts, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"))
        bmesh.ops.translate(bm, verts=bm.verts, vec=(0, 0.5, 0))  # de y=0 à y=1
    me = bpy.data.meshes.new("shared_" + kind)
    bm.to_mesh(me)
    bm.free()
    me.shade_smooth()
    me.materials.append(None)
    _SHARED[kind] = me
    return me


FX_COLL = None


def fx_obj(name, kind, mat, parent=None):
    me = shared_mesh(kind)
    ob = bpy.data.objects.new(name, me)
    ob_mat_set(ob, mat)
    link(ob, FX_COLL)
    if parent is not None:
        ob.parent = parent
    no_shadow(ob)
    return ob


def ob_mat_set(ob, mat):
    # matériau lié à l'objet (le maillage est partagé)
    if len(ob.material_slots) == 0:
        if len(ob.data.materials) == 0:
            ob.data.materials.append(None)
    ob.material_slots[0].link = "OBJECT"
    ob.material_slots[0].material = mat


def point_light(name, color, pairs, radius=1.0, parent=None, loc=(0, 0, 0), cutoff=None):
    ld = bpy.data.lights.new(name, "POINT")
    ld.color = color
    ld.shadow_soft_size = radius
    ld.use_shadow = False
    ld.energy = 0.0
    if cutoff:
        try:
            ld.use_custom_distance = True
            ld.cutoff_distance = cutoff
        except Exception:
            pass
    ob = link(bpy.data.objects.new(name, ld), FX_COLL)
    ob.location = loc
    if parent is not None:
        ob.parent = parent
    set_keys(ld, "energy", [p[0] for p in pairs], [p[1] for p in pairs], "LINEAR")
    f_on, f_off = pairs[0][0], pairs[-1][0] + 1
    key_visible(ob, f_on, f_off)
    return ob


COUNTER = [0]


def uid(prefix):
    COUNTER[0] += 1
    return "%s_%04d" % (prefix, COUNTER[0])


# ------------------------------------------------------------------ effets : tirs, impacts, explosions

COL_P = (0.2, 0.65, 1.0)     # tirs joueur (cyan)
COL_E = (1.0, 0.28, 0.06)    # tirs ennemis (orange-rouge)
SHAKES = []                  # (frame, amplitude, position) : secousses de caméra


def flash(pos, f, size, color, parent=None, energy=None, dur=6, light=True):
    ob = fx_obj(uid("flash"), "sphere", mat_glow("M_flash_%.2f_%.2f_%.2f" % color, color, 25.0), parent)
    ob.location = pos
    set_keys(ob, "scale", [f - 1, f, f + 1, f + dur // 2, f + dur],
             [(0.01,) * 3, (size,) * 3, (size * 0.8,) * 3, (size * 0.35,) * 3, (0.01,) * 3], "LINEAR")
    key_visible(ob, f - 1, f + dur + 1)
    if light:
        e = energy if energy is not None else 4000.0 * size * size
        point_light(uid("lflash"), color, [(f - 1, 0.0), (f, e), (f + dur, 0.0)], radius=size, parent=parent, loc=pos,
                    cutoff=size * 60)
    return ob


def sparks(pos, f, n, speed, length, color, rng, parent=None, normal=None, life=14, radius=0.12):
    m = mat_glow("M_spark", (1.0, 0.55, 0.15), 90.0)
    for i in range(n):
        d = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))).normalized()
        if normal is not None and d.dot(normal) < 0:
            d = d - 2 * d.dot(normal) * normal
        v = d * speed * rng.uniform(0.4, 1.0)
        lf = int(life * rng.uniform(0.6, 1.2))
        ob = fx_obj(uid("spark"), "sphere", m, parent)
        ob.rotation_mode = "QUATERNION"
        ob.rotation_quaternion = look_quat(d)
        p1 = Vector(pos) + v * lf / FPS
        set_keys(ob, "location", [f, f + lf], [tuple(pos), tuple(p1)], "LINEAR")
        set_keys(ob, "scale", [f, f + lf], [(radius, length, radius), (radius * 0.3, length * 0.2, radius * 0.3)], "LINEAR")
        key_visible(ob, f, f + lf)


def fireball(pos, f, size, life, rng, parent=None, hot=1.0, grow=1.0):
    ob = fx_obj(uid("fire"), "lumpy%d" % rng.randint(0, 3), mat_fireball(), parent)
    ob.location = pos
    ob.rotation_euler = (rng.uniform(0, 6), rng.uniform(0, 6), rng.uniform(0, 6))
    ob["seed"] = rng.uniform(0, 10)
    ob["hot"] = hot
    frames = [f + i for i in range(0, life + 1, 2)]
    sc_ = [size * (0.15 + 0.85 * ease_out((fr - f) / (life * 0.35)) + 0.35 * grow * (fr - f) / life) for fr in frames]
    set_keys(ob, "scale", frames, [(s, s, s * 0.92) for s in sc_], "LINEAR")
    key_prop(ob, "age", [(f, 0.0), (f + life, 1.0)])
    key_visible(ob, f, f + life + 1)
    return ob


def smoke(pos, f, size, life, rng, parent=None, dens=0.85, drift=None):
    ob = fx_obj(uid("smoke"), "lumpy%d" % rng.randint(0, 3), mat_smoke(), parent)
    ob.location = pos
    ob.rotation_euler = (rng.uniform(0, 6), rng.uniform(0, 6), rng.uniform(0, 6))
    ob["seed"] = rng.uniform(0, 10)
    ob["dens"] = dens
    frames = [f, f + life // 3, f + life]
    sc_ = [size * 0.4, size * 1.0, size * 1.45]
    set_keys(ob, "scale", frames, [(s, s * 0.9, s * 0.85) for s in sc_], "BEZIER")
    if drift is not None:
        set_keys(ob, "location", [f, f + life], [tuple(pos), tuple(Vector(pos) + drift * life / FPS)], "LINEAR")
    key_prop(ob, "age", [(f, 0.0), (f + life, 1.0)])
    key_visible(ob, f, f + life + 1)
    return ob


def shock_ring(pos, f, size, color, rng, parent=None, life=26, normal=None, strength=1.0):
    ob = fx_obj(uid("ring"), "disc", mat_ring("M_ring_%.1f_%.1f" % (color[0], color[2]), color), parent)
    ob["str"] = strength
    ob.location = pos
    n = normal or Vector((rng.gauss(0, 0.3), rng.gauss(0, 0.3), 1)).normalized()
    ob.rotation_mode = "QUATERNION"
    ob.rotation_quaternion = n.to_track_quat("Z", "Y")
    frames = [f, f + 4, f + 10, f + life]
    sc_ = [size * 0.1, size * 1.6, size * 2.8, size * 4.2]
    set_keys(ob, "scale", frames, [(s, s, s) for s in sc_], "LINEAR")
    key_prop(ob, "age", [(f, 0.0), (f + life, 1.0)])
    key_visible(ob, f, f + life + 1)


def debris(pos, f, n, size, speed, rng, parent=None, life=150, base_vel=None):
    m = mat_debris()
    for i in range(n):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
        for v in bm.verts:
            v.co = v.co * rng.uniform(0.55, 1.25)
        s = size * rng.uniform(0.25, 1.0)
        bmesh.ops.scale(bm, vec=(s * rng.uniform(0.5, 1.6), s * rng.uniform(0.5, 2.2), s * rng.uniform(0.15, 0.6)), verts=bm.verts)
        ob = mesh_obj(uid("debris"), bm, m, coll=FX_COLL)
        if parent is not None:
            ob.parent = parent
        d = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))).normalized()
        v = d * speed * rng.uniform(0.3, 1.0)
        if base_vel is not None:
            v = v + base_vel
        p1 = Vector(pos) + v * life / FPS
        set_keys(ob, "location", [f, f + life], [tuple(pos), tuple(p1)], "LINEAR")
        r0 = Vector((rng.uniform(0, 6), rng.uniform(0, 6), rng.uniform(0, 6)))
        w = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))) * rng.uniform(1.0, 6.0) * life / FPS
        set_keys(ob, "rotation_euler", [f, f + life], [tuple(r0), tuple(r0 + w)], "LINEAR")
        key_prop(ob, "age", [(f, 0.0), (f + life * 0.5, 1.0)])
        key_visible(ob, f, f + life)


def explosion(pos, f, size, rng, parent=None, big=True, debris_n=None, shake=1.0, color_ring=(1.0, 0.6, 0.3)):
    pos = Vector(pos)
    flash(pos, f, size * 0.3, (1.0, 0.8, 0.55), parent, energy=size * size * 1.2e3 if big else size * size * 6e2, dur=7)
    life = int(70 if big else 40)
    fireball(pos, f, size, life, rng, parent)
    if big:
        for k in range(6):
            off = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))) * size * 0.55
            fireball(pos + off, f + rng.randint(1, 12), size * rng.uniform(0.35, 0.7), int(life * rng.uniform(0.6, 0.9)), rng, parent)
        for k in range(3):
            off = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))) * size * 0.4
            smoke(pos + off, f + 6 + k * 3, size * rng.uniform(1.1, 1.6), 200, rng, parent, dens=0.8)
        point_light(uid("lfire"), (1.0, 0.45, 0.12), [(f, 0.0), (f + 3, size * size * 5e2), (f + life, 0.0)],
                    radius=size, parent=parent, loc=pos, cutoff=size * 40)
    else:
        smoke(pos, f + 4, size * 1.2, 120, rng, parent, dens=0.7)
    dn = debris_n if debris_n is not None else (16 if big else 6)
    if dn:
        debris(pos, f, dn, size * 0.12, size * 2.2, rng, parent)
    sparks(pos, f, 12 if big else 6, size * 5.0, size * 0.25, (1, 0.6, 0.2), rng, parent, life=18, radius=size * 0.012)
    SHAKES.append((f, shake * (1.0 if big else 0.4), pos if parent is None else None))


def bolt(p0, p1, f0, speed, color, radius, length, core=(1, 1, 1)):
    """Tir laser de p0 vers p1 ; renvoie l'image d'impact."""
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    dist = d.length
    dur = max(1.0, dist / speed * FPS)
    f1 = f0 + dur
    m = mat_glow("M_bolt_%.2f_%.2f" % (color[0], color[2]), color, 45.0, core)
    ob = fx_obj(uid("bolt"), "sphere", m)
    ob.rotation_mode = "QUATERNION"
    ob.rotation_quaternion = look_quat(d)
    ob.scale = (radius, length / 2, radius)
    u = d.normalized()
    set_keys(ob, "location", [f0, f1], [tuple(p0 + u * length * 0.5), tuple(p1 - u * length * 0.5)], "LINEAR")
    key_visible(ob, int(math.floor(f0)), int(math.ceil(f1)) + 1)
    return f1


def beam(src_fn, dst_fn, f0, f1, color, radius):
    """Rayon continu entre deux points mobiles."""
    m = mat_glow("M_beam_%.2f" % color[0], color, 70.0)
    ob = fx_obj(uid("beam"), "cyl", m)
    ob.rotation_mode = "QUATERNION"
    frames, locs, quats, scales = [], [], [], []
    for f in range(f0 - 1, f1 + 2):
        a, b = src_fn(f), dst_fn(f)
        d = b - a
        k = smoothstep(f0, f0 + 3, f) * (1 - smoothstep(f1 - 4, f1, f))
        frames.append(f)
        locs.append(tuple(a))
        quats.append(tuple(look_quat(d)))
        r = radius * (0.15 + 0.85 * k) * (1 + 0.12 * math.sin(f * 2.3))
        scales.append((r, d.length, r))
    set_keys(ob, "location", frames, locs)
    set_keys(ob, "rotation_quaternion", frames, quats)
    set_keys(ob, "scale", frames, scales)
    key_visible(ob, f0, f1 + 1)
    return ob


def shield_hit(ship, f, local_dir, rng):
    """Ondulation du bouclier de ship ; local_dir : direction (repère du vaisseau) d'où vient le tir. Renvoie le point d'impact local."""
    c = ship.centre()
    h = ship.half() * 1.3 + Vector((ship.L * 0.04,) * 3)
    u = Vector((local_dir.x / h.x, local_dir.y / h.y, local_dir.z / h.z)).normalized()  # point sur la sphère unité
    hit_local = c + Vector((u.x * h.x, u.y * h.y, u.z * h.z))
    ob = fx_obj(uid("shield"), "sphere", mat_shield(COL_P if ship.faction == "joueur" else (1.0, 0.5, 0.2)), ship.root)
    ob.location = c
    ob.scale = h
    ob["hx"], ob["hy"], ob["hz"] = u.x, u.y, u.z
    key_prop(ob, "age", [(f, 0.0), (f + 22, 1.0)])
    key_visible(ob, f, f + 23)
    flash(hit_local, f, ship.L * 0.02, (0.5, 0.8, 1.0), ship.root, dur=5, light=False)
    return hit_local


def hull_hit(ship, f, local_pt, rng, big=False):
    n = (local_pt - ship.centre()).normalized()
    s = ship.L * (0.05 if big else 0.025)
    flash(local_pt, f, s, (1.0, 0.7, 0.4), ship.root, dur=6, energy=s * s * 2500)
    sparks(local_pt, f, 5, s * 14, s * 1.2, (1, 0.6, 0.2), rng, ship.root, normal=n, life=16, radius=s * 0.05)
    if big:
        fireball(local_pt, f, s * 1.6, 40, rng, ship.root)
    smoke(local_pt + n * s, f + 3, s * 2.0, 110, rng, ship.root, dens=0.5, drift=n * s * 2)


def trail(name, pts, radius, mat, life, glow=30.0, sides=6, parent=None):
    """pts = [(frame, position monde)] ; tube dont l'opacité dépend de l'âge de chaque point."""
    if len(pts) < 2:
        return None
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    rings = []
    prev_n = None
    for i, (fr, p) in enumerate(pts):
        p = Vector(p)
        if i < len(pts) - 1:
            t = (Vector(pts[i + 1][1]) - p)
        else:
            t = (p - Vector(pts[i - 1][1]))
        if t.length < 1e-6:
            t = Vector((0, 1, 0))
        t.normalize()
        if prev_n is None:
            prev_n = t.orthogonal().normalized()
        nrm = (prev_n - t * prev_n.dot(t)).normalized()
        prev_n = nrm
        b = t.cross(nrm)
        ring = []
        for k in range(sides):
            a = 2 * math.pi * k / sides
            ring.append(bm.verts.new(p + (nrm * math.cos(a) + b * math.sin(a)) * radius))
        rings.append((fr, ring))
    for i in range(len(rings) - 1):
        fa, ra = rings[i]
        fb, rb = rings[i + 1]
        for k in range(sides):
            k2 = (k + 1) % sides
            face = bm.faces.new((ra[k], ra[k2], rb[k2], rb[k]))
            for lp, (u, v) in zip(face.loops, ((fa, k / sides), (fa, (k + 1) / sides), (fb, (k + 1) / sides), (fb, k / sides))):
                lp[uvl].uv = (u, v)
    ob = mesh_obj(name, bm, mat, smooth=True, coll=FX_COLL)
    no_shadow(ob)
    ob["life"] = float(life)
    ob["glow"] = float(glow)
    key_prop(ob, "t", [(F_START - 10, F_START - 10), (F_END + 10, F_END + 10)])
    f_on = int(pts[0][0])
    f_off = int(pts[-1][0] + life + 2)
    key_visible(ob, f_on, f_off)
    return ob


def hyperspace_arrival(ship, rng):
    mv = ship.mover
    fa = mv.fa
    L = ship.L
    col = (1.0, 0.55, 0.35) if ship.faction == "ennemi" else (0.6, 0.8, 1.0)
    m = mat_glow("M_hyper_%s" % ship.faction, col, 60.0)
    ob = fx_obj(uid("hyper"), "cyl", m)
    ob.rotation_mode = "QUATERNION"
    frames, locs, quats, scales = [], [], [], []
    w = max(ship.half().x, ship.half().z) * 0.5
    for f in range(fa - 1, fa + 16):
        p, q = mv.pose(f)
        fwd = q @ Vector((0, 1, 0))
        k = smoothstep(fa, fa + 14, f)
        length = (1 - k) * 4500 + L * 0.5
        frames.append(f)
        locs.append(tuple(p + fwd * L * 0.4))
        quats.append(tuple(look_quat(-fwd)))
        scales.append((w * (1 - k * 0.8), length, w * (1 - k * 0.8)))
    set_keys(ob, "location", frames, locs)
    set_keys(ob, "rotation_quaternion", frames, quats)
    set_keys(ob, "scale", frames, scales)
    key_visible(ob, fa, fa + 15)
    p_arr = mv.base.pose(fa + 3)[0]
    flash(p_arr + (mv.base.pose(fa)[1] @ Vector((0, L * 0.45, 0))), fa + 1, L * 0.08, (1.0, 0.85, 0.75), dur=7, light=False)
    point_light(uid("lhyper"), (1.0, 0.8, 0.7), [(fa, 0.0), (fa + 2, L * L * 400), (fa + 14, 0.0)], radius=L * 0.2,
                loc=p_arr, cutoff=L * 8)
    SHAKES.append((fa, 0.25, p_arr))


# ------------------------------------------------------------------ dislocation d'un vaisseau

def mat_molten():
    if "molten" in MATS:
        return MATS["molten"]
    m, nb, out = new_mat("M_molten")
    p = nb.n("ShaderNodeBsdfPrincipled")
    co = nb.texco("Object")
    nz = nb.noise(co, scale=0.15, detail=8.0, rough=0.65, dist=0.5).outputs["Fac"]
    p.inputs["Base Color"].default_value = (0.03, 0.025, 0.02, 1)
    p.inputs["Roughness"].default_value = 0.9
    nb.put(p.inputs["Emission Color"], nb.ramp(nz, [(0.35, (0.4, 0.04, 0.0)), (0.6, (1.0, 0.35, 0.05)), (0.75, (1.0, 0.75, 0.4))]))
    nb.put(p.inputs["Emission Strength"], nb.math("MULTIPLY", nb.maprange(nz, 0.35, 0.7, 0.3, 1.0), 14.0))
    nb.nt.links.new(p.outputs[0], out.inputs["Surface"])
    MATS["molten"] = m
    return m


def break_apart(ship, fb, cut_frac, rng, pitch=0.25, roll=0.12, sep=10.0):
    """À l'image fb, le vaisseau se casse en deux au plan y = cut (repère du vaisseau)."""
    cut = ship.bb_min.y + (ship.bb_max.y - ship.bb_min.y) * cut_frac
    dg = bpy.context.evaluated_depsgraph_get()
    molten = mat_molten()
    halves = []
    base = ship.mover
    for side, sgn in (("avant", 1), ("arriere", -1)):
        e = new_empty("%s_%s" % (ship.name, side), size=ship.L * 0.1)
        halves.append((e, sgn))
    # géométrie (pose de repos : la racine est à l'origine au moment de la construction)
    for ob in ship.desc:
        if ob.type != "MESH":
            continue
        rel = ship.rest_rel[ob.name]
        ev = ob.evaluated_get(dg)
        me = ev.to_mesh()
        for (e, sgn) in halves:
            bm = bmesh.new()
            bm.from_mesh(me)
            bm.transform(rel)
            geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
            res = bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(0, cut, 0), plane_no=(0, sgn, 0),
                                         clear_inner=True, clear_outer=False)
            if len(bm.faces) == 0:
                bm.free()
                continue
            cut_edges = [g for g in res["geom_cut"] if isinstance(g, bmesh.types.BMEdge)]
            mats = [s.material for s in ob.material_slots] or [None]
            mi = len(mats)
            try:
                if cut_edges:
                    r = bmesh.ops.holes_fill(bm, edges=cut_edges, sides=0)
                    for fc in r.get("faces", []):
                        fc.material_index = mi
            except Exception:
                pass
            # bord incandescent : faces proches du plan de coupe
            for fc in bm.faces:
                if abs(fc.calc_center_median().y - cut) < ship.L * 0.004:
                    fc.material_index = mi
            nm = "%s_%s_%s" % (ob.name, "av" if sgn > 0 else "ar", "frag")
            part = mesh_obj(nm, bm, mats + [molten])
            part.parent = e
            key_visible(part, fb, None)
        ev.to_mesh_clear()
    # mouvement des moitiés : pivot au plan de coupe
    for (e, sgn) in halves:
        def pose(f, sgn=sgn):
            M = base.matrix(min(f, F_END + 5))
            t = max(0.0, (f - fb) / FPS)
            a = sgn * pitch * t * (1 + 0.3 * t) * (-1)
            r = sgn * roll * t
            piv = Matrix.Translation((0, cut, 0))
            local = (piv @ Matrix.Translation((sgn * 0.4 * ship.L * 0.0 + 0, sgn * sep * t, -sgn * sep * 0.3 * t))
                     @ Matrix.Rotation(a, 4, "X") @ Matrix.Rotation(r, 4, "Y") @ piv.inverted())
            W = M @ local
            return W.translation, W.to_quaternion()
        bake_pose(e, pose, fb - 2, F_END + 5)
        key_visible(e, fb, None)
    for ob in [ship.root] + ship.desc:
        key_visible(ob, F_START - 10, fb)
    # feu le long de la coupure
    for k in range(5):
        lp = Vector((rng.uniform(ship.bb_min.x, ship.bb_max.x) * 0.6, cut, rng.uniform(ship.bb_min.z, ship.bb_max.z) * 0.6))
        explosion(ship.matrix(fb + k * 3) @ lp, fb + k * 3, ship.L * rng.uniform(0.06, 0.1), rng, big=True, debris_n=10, shake=1.4)
    return halves


# ------------------------------------------------------------------ logo

def _pilot_mat(name, color, rough, metal=0.0, emit=None, strength=0.0):
    m, nb, out = new_mat(name)
    p = nb.n("ShaderNodeBsdfPrincipled")
    nb.put(p.inputs["Base Color"], color)
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    if emit is not None:
        nb.put(p.inputs["Emission Color"], emit)
        p.inputs["Emission Strength"].default_value = strength
    nb.nt.links.new(p.outputs[0], out.inputs["Surface"])
    return m


def build_pilot(parent, c, r, f_on=598, f_off=811, f_alarm=None):
    """Pilote solarien (casque à visière dorée, masque à oxygène, tuyau annelé, harnais, bras sur les commandes).
    c = centre du casque dans le repère du vaisseau (le pilote regarde +Y, +X à sa droite) ; r = rayon du casque.
    f_alarm : à partir de cette image, alarme rouge qui clignote dans le cockpit."""
    mats = {
        "casque": _pilot_mat("M_sol_casque", (0.16, 0.17, 0.16), 0.45, 0.35),
        "or": _pilot_mat("M_sol_or", (1.0, 0.72, 0.28), 0.28, 1.0, (1.0, 0.7, 0.25), 0.4),
        "visiere": _pilot_mat("M_sol_visiere", (0.55, 0.38, 0.1), 0.04, 1.0),
        "caoutchouc": _pilot_mat("M_sol_caoutchouc", (0.025, 0.025, 0.028), 0.55, 0.0),
        "metal": _pilot_mat("M_sol_metal", (0.5, 0.5, 0.52), 0.3, 1.0),
        "combi": _pilot_mat("M_sol_combi", (0.13, 0.12, 0.085), 0.8, 0.0),
        "gilet": _pilot_mat("M_sol_gilet", (0.07, 0.075, 0.06), 0.7, 0.0),
        "sangle": _pilot_mat("M_sol_sangle", (0.03, 0.03, 0.03), 0.6, 0.0),
        "gant": _pilot_mat("M_sol_gant", (0.05, 0.045, 0.04), 0.6, 0.0),
    }
    bms = {k: bmesh.new() for k in mats}
    c = Vector(c)

    def P(x, y, z):
        return c + Vector((x * r, y * r, z * r))

    def S(*v):
        return Matrix.Diagonal(Vector(v)).to_4x4()

    def sphere(key, loc, scale, seg=24, keep=None):
        bm = bms[key]
        before = set(bm.verts)
        bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=max(8, seg * 2 // 3), radius=1.0)
        new = [v for v in bm.verts if v not in before]
        if keep is not None:
            bmesh.ops.delete(bm, geom=[v for v in new if not keep(v.co)], context="VERTS")
            new = [v for v in bm.verts if v not in before]
        bmesh.ops.transform(bm, matrix=Matrix.Translation(loc) @ S(*scale), verts=new)

    def box(key, loc, size, bevel=0.25):
        bm = bms[key]
        res = bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation(loc) @ S(*size))
        if bevel:
            edges = list({e for v in res["verts"] for e in v.link_edges})
            bmesh.ops.bevel(bm, geom=edges, offset=min(size) * bevel, segments=2, affect="EDGES")

    def tube(key, p0, p1, rad, rad1=None, seg=14, caps=True):
        d = p1 - p0
        q = Vector((0, 0, 1)).rotation_difference(d.normalized())
        M = Matrix.Translation((p0 + p1) / 2) @ q.to_matrix().to_4x4()
        bmesh.ops.create_cone(bms[key], cap_ends=caps, segments=seg, radius1=rad, radius2=rad if rad1 is None else rad1,
                              depth=d.length, matrix=M)

    def hose(key, a, b, cc, rad, n=22):
        pts = [a * (1 - t) ** 2 + b * 2 * t * (1 - t) + cc * t * t for t in (i / n for i in range(n + 1))]
        for i in range(n):
            tube(key, pts[i], pts[i + 1], rad * (1.18 if i % 2 else 0.92), seg=10)

    # --- casque
    sphere("casque", P(0, 0, 0), (r, 1.08 * r, 1.02 * r), seg=40)
    sphere("or", P(0, -0.04, 0.02), (0.17 * r, 1.1 * r, 1.05 * r), seg=40, keep=lambda co: co.z > 0.15)       # bande dorée
    sphere("casque", P(0, 0.02, 0.02), (1.08 * r, 1.12 * r, 1.08 * r), seg=40,
           keep=lambda co: co.y > 0.05 and 0.5 < co.z < 0.72)                                                 # visière relevée (boîtier)
    sphere("visiere", P(0, 0.02, 0.0), (1.06 * r, 1.12 * r, 1.05 * r), seg=40,
           keep=lambda co: co.y > 0.22 and -0.12 < co.z < 0.56)                                               # visière miroir dorée
    for sx in (-1, 1):
        tube("casque", P(sx * 0.86, -0.06, -0.18), P(sx * 1.1, -0.06, -0.18), 0.4 * r, seg=24)                # écouteurs
        tube("or", P(sx * 1.1, -0.06, -0.18), P(sx * 1.13, -0.06, -0.18), 0.24 * r, seg=24)                  # emblème
    # --- masque à oxygène, sangles et tuyau annelé
    sphere("caoutchouc", P(0, 0.84, -0.5), (0.44 * r, 0.42 * r, 0.42 * r), seg=24)
    tube("metal", P(0, 1.12, -0.6), P(0, 1.3, -0.68), 0.13 * r, seg=16)
    for sx in (-1, 1):
        tube("sangle", P(sx * 0.36, 0.78, -0.38), P(sx * 0.92, 0.05, -0.14), 0.045 * r, seg=8)
    hose("caoutchouc", P(0, 1.28, -0.78), P(0.12, 1.35, -1.75), P(0.62, 0.78, -2.45), 0.09 * r)
    tube("metal", P(0.62, 0.74, -2.4), P(0.62, 0.62, -2.55), 0.14 * r, seg=12)
    # --- cou, combinaison, gilet, harnais
    tube("combi", P(0, -0.1, -0.75), P(0, -0.16, -1.35), 0.42 * r, seg=18)
    box("combi", P(0, -0.25, -2.25), (2.5 * r, 1.3 * r, 1.9 * r), bevel=0.3)
    for sx in (-1, 1):
        box("gilet", P(sx * 0.62, 0.42, -2.05), (0.95 * r, 0.3 * r, 1.05 * r), bevel=0.3)
        box("gilet", P(sx * 0.62, 0.5, -1.82), (0.7 * r, 0.12 * r, 0.32 * r), bevel=0.3)                       # poches
        box("sangle", P(sx * 0.5, 0.6, -2.05), (0.2 * r, 0.07 * r, 1.6 * r), bevel=0.2)                        # bretelles
        sphere("combi", P(sx * 1.22, -0.25, -1.55), (0.72 * r, 0.62 * r, 0.42 * r), seg=16)                    # épaules
        box("sangle", P(sx * 1.05, -0.2, -1.32), (0.5 * r, 0.9 * r, 0.08 * r), bevel=0.2)                      # bretelles sur l'épaule
    box("sangle", P(0, 0.6, -2.95), (2.3 * r, 0.08 * r, 0.22 * r), bevel=0.2)                                  # ventrale
    box("or", P(0, 0.66, -2.35), (0.42 * r, 0.08 * r, 0.42 * r), bevel=0.25)                                   # boucle
    # --- bras : main droite sur le manche, main gauche sur les gaz
    for sx, hand in ((1, P(0.6, 1.9, -2.85)), (-1, P(-1.45, 1.55, -2.55))):
        sh = P(sx * 1.3, -0.1, -1.7)
        el = P(sx * 1.5, 0.75, -2.75)
        tube("combi", sh, el, 0.3 * r, 0.26 * r, seg=14)
        sphere("combi", el, (0.27 * r,) * 3, seg=14)
        tube("gant", el, hand, 0.25 * r, 0.22 * r, seg=14)
        sphere("gant", hand, (0.28 * r, 0.3 * r, 0.26 * r), seg=16)
    tube("metal", P(0.6, 1.9, -3.7), P(0.6, 1.9, -2.95), 0.08 * r, seg=12)                                    # manche
    box("caoutchouc", P(-1.45, 1.55, -2.85), (0.5 * r, 0.6 * r, 0.25 * r), bevel=0.3)                         # manette des gaz

    obs = []
    for key, bm in bms.items():
        if not bm.verts:
            bm.free()
            continue
        ob = mesh_obj("P_hero_pilote_" + key, bm, mats[key], smooth=True)
        ob.parent = parent
        ob.matrix_parent_inverse = Matrix.Identity(4)
        obs.append(ob)
    # lueur bleutée du tableau de bord sur le visage
    obs.append(point_light("L_pilote_tableau", (0.4, 0.75, 1.0), [(f_on, r * r * 120), (f_off, r * r * 120)],
                           radius=r * 0.5, parent=parent, loc=P(0, 3.0, -0.8)))
    # alarme rouge qui clignote après la perte de l'ailier
    if f_alarm is not None:
        pairs = [(f_on, 0.0), (f_alarm, 0.0)]
        f = f_alarm + 2
        while f < f_off - 6:
            pairs += [(f, r * r * 900), (f + 5, r * r * 250)]
            f += 12
        pairs.append((f_off, 0.0))
        obs.append(point_light("L_pilote_alarme", (1.0, 0.1, 0.06), pairs, radius=r * 0.8, parent=parent,
                               loc=P(0.3, 2.2, 1.2)))
    return [o for o in obs if o is not None]


# ------------------------------------------------------------------ pilote humain (MPFB2 / MakeHuman, CC0) + verrière

def _ik(rig, bone, target, pole, chain=2, pole_angle=-90.0):
    c = rig.pose.bones[bone].constraints.new("IK")
    c.target = target
    c.pole_target = pole
    c.pole_angle = math.radians(pole_angle)
    c.chain_count = chain
    return c


def _target(name, parent, loc):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.03
    link(e, FX_COLL)
    e.parent = parent
    e.matrix_parent_inverse = Matrix.Identity(4)
    e.location = loc
    return e


def _flightsuit_mat(m):
    """Combinaison de travail MakeHuman recolorée en combinaison de vol (vert sauge, tissu mat)."""
    nt = m.node_tree
    p = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    src = p.inputs["Base Color"].links[0].from_socket if p.inputs["Base Color"].links else None
    bw = nt.nodes.new("ShaderNodeRGBToBW")
    if src is not None:
        nt.links.new(src, bw.inputs[0])
    mr = nt.nodes.new("ShaderNodeMapRange")
    mr.inputs["From Min"].default_value, mr.inputs["From Max"].default_value = 0.0, 0.6
    mr.inputs["To Min"].default_value, mr.inputs["To Max"].default_value = 0.3, 0.8
    nt.links.new(bw.outputs[0], mr.inputs["Value"])
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs["Factor"].default_value = 1.0
    mix.inputs[6].default_value = (0.15, 0.17, 0.12, 1)    # vert sauge (A)
    nt.links.new(mr.outputs[0], mix.inputs[7])
    nt.links.new(mix.outputs[2], p.inputs["Base Color"])
    p.inputs["Roughness"].default_value = 0.82
    try:
        p.inputs["Sheen Weight"].default_value = 0.25
    except Exception:
        pass


def _simple_mat(name, color, rough, metal=0.0, coat=0.0, noise_rough=0.0):
    m, nb, out = new_mat(name)
    p = nb.n("ShaderNodeBsdfPrincipled")
    nb.put(p.inputs["Base Color"], color)
    p.inputs["Metallic"].default_value = metal
    p.inputs["Coat Weight"].default_value = coat
    if noise_rough > 0:
        nz = nb.noise(nb.texco("Object"), scale=60.0, detail=6.0, rough=0.6).outputs["Fac"]
        nb.nt.links.new(nb.maprange(nz, 0.3, 0.7, rough - noise_rough, rough + noise_rough), p.inputs["Roughness"])
    else:
        p.inputs["Roughness"].default_value = rough
    nb.nt.links.new(p.outputs[0], out.inputs["Surface"])
    return m


def _canopy_glass_mat():
    """Verre fin : transparent teinté + reflet de Fresnel + voile très léger de poussière / micro-rayures.
    Rendu « blended » (pas de tramage) : aucun bruit."""
    m, nb, out = new_mat("M_verriere_verre", blended=True, shadow=False)
    m.use_backface_culling = False
    try:
        m.use_transparency_overlap = True
    except Exception:
        pass
    nt = nb.nt
    co = nb.texco("Object")
    dust = nb.noise(co, scale=420.0, detail=4.0, rough=0.6).outputs["Fac"]
    dust = nb.maprange(dust, 0.66, 0.95, 0.0, 1.0)
    smear = nb.noise(nb.vmath("MULTIPLY", co, (1.0, 6.0, 1.0)), scale=3.0, detail=3.0, rough=0.5).outputs["Fac"]
    smear = nb.maprange(smear, 0.5, 0.85, 0.0, 1.0)
    haze = nb.math("ADD", nb.math("MULTIPLY", dust, 0.5), nb.math("MULTIPLY", smear, 0.25))      # 0..0.75
    fr = nb.n("ShaderNodeFresnel")
    fr.inputs["IOR"].default_value = 1.52
    refl = nb.math("ADD", nb.math("MULTIPLY", fr.outputs[0], 0.85), nb.math("MULTIPLY", haze, 0.02))
    gl = nb.n("ShaderNodeBsdfGlossy")
    gl.inputs["Color"].default_value = (0.95, 0.97, 1.0, 1)
    nt.links.new(nb.maprange(haze, 0.0, 1.0, 0.015, 0.09), gl.inputs["Roughness"])
    tr = nb.n("ShaderNodeBsdfTransparent")
    tr.inputs["Color"].default_value = (0.95, 0.975, 0.98, 1)     # légère teinte vert-bleu du verre
    df = nb.n("ShaderNodeBsdfDiffuse")
    df.inputs["Color"].default_value = (0.6, 0.62, 0.62, 1)
    base = nb.mixs(nb.math("MULTIPLY", haze, 0.008), tr.outputs[0], df.outputs[0])
    sh = nb.mixs(nb.math("MINIMUM", refl, 1.0), base, gl.outputs[0])
    nt.links.new(sh, out.inputs["Surface"])
    return m


def build_canopy(parent, f_on, f_off, zb=0.555):
    """Verrière bulle (verre fin + arceaux) aux dimensions d'un vrai pilote ; remplace celle de la bibliothèque."""
    # (y, demi-largeur, sommet)
    prof = [(0.50, 0.20, 0.70), (0.72, 0.36, 0.93), (1.00, 0.42, 1.05), (1.30, 0.435, 1.09), (1.52, 0.43, 1.075),
            (1.66, 0.415, 1.035), (1.80, 0.37, 0.89), (1.95, 0.31, 0.775), (2.10, 0.23, 0.68), (2.26, 0.12, 0.61), (2.36, 0.03, 0.575)]
    ys = [y for y, _, _ in prof]

    def at(y):
        for i in range(len(prof) - 1):
            if prof[i][0] <= y <= prof[i + 1][0]:
                t = (y - prof[i][0]) / (prof[i + 1][0] - prof[i][0])
                t = t * t * (3 - 2 * t)
                return tuple(prof[i][k] * (1 - t) + prof[i + 1][k] * t for k in (1, 2))
        return prof[-1][1], prof[-1][2]

    ex = 2.6

    def pt(y, th, grow=0.0):
        hw, top = at(y)
        c, s_ = math.cos(th), math.sin(th)
        x = (hw + grow) * math.copysign(abs(c) ** (2 / ex), c)
        z = zb + (top - zb + grow) * abs(s_) ** (2 / ex)
        return Vector((x, y, z))

    bm = bmesh.new()
    NY, NU = 70, 64
    rows = []
    for i in range(NY + 1):
        y = ys[0] + (ys[-1] - ys[0]) * i / NY
        rows.append([bm.verts.new(pt(y, math.pi * j / NU)) for j in range(NU + 1)])
    for i in range(NY):
        for j in range(NU):
            bm.faces.new((rows[i][j], rows[i][j + 1], rows[i + 1][j + 1], rows[i + 1][j]))
    glass = mesh_obj("P_hero_verriere_verre", bm, _canopy_glass_mat(), smooth=True)
    glass.parent = parent
    glass.matrix_parent_inverse = Matrix.Identity(4)
    no_shadow(glass)
    # arceaux (montant du pare-brise, arceau arrière) + rails latéraux
    frame_m = _simple_mat("M_verriere_cadre", (0.035, 0.037, 0.04), 0.42, metal=0.55, noise_rough=0.1)
    fb = bmesh.new()

    def ring(y, w, t):
        prev = None
        for j in range(NU + 1):
            th = math.pi * j / NU
            a = pt(y - w / 2, th, t)
            b = pt(y + w / 2, th, t)
            ai = pt(y - w / 2, th, -0.004)
            bi = pt(y + w / 2, th, -0.004)
            cur = [fb.verts.new(v) for v in (a, b, bi, ai)]
            if prev is not None:
                for k in range(4):
                    fb.faces.new((prev[k], prev[(k + 1) % 4], cur[(k + 1) % 4], cur[k]))
            prev = cur

    ring(1.66, 0.035, 0.014)
    ring(0.74, 0.05, 0.014)
    for sx in (-1, 1):
        n = 40
        prev = None
        for i in range(n + 1):
            y = ys[0] + 0.05 + (ys[-1] - ys[0] - 0.15) * i / n
            p0 = pt(y, 0.0 if sx > 0 else math.pi, 0.0)
            q = [p0 + Vector((sx * 0.012, 0, 0.012)), p0 + Vector((sx * 0.012, 0, -0.03)),
                 p0 + Vector((-sx * 0.02, 0, -0.03)), p0 + Vector((-sx * 0.02, 0, 0.012))]
            cur = [fb.verts.new(v) for v in q]
            if prev is not None:
                for k in range(4):
                    fb.faces.new((prev[k], prev[(k + 1) % 4], cur[(k + 1) % 4], cur[k]))
            prev = cur
    frame = mesh_obj("P_hero_verriere_cadre", fb, frame_m, smooth=True)
    frame.parent = parent
    frame.matrix_parent_inverse = Matrix.Identity(4)
    for ob in (glass, frame):
        key_visible(ob, f_on, f_off)
    return [glass, frame]


def _helmet(c, rad, mats):
    """Casque de pilote dans le repère du rig MPFB (le modèle regarde -Y) : coque mate, visière claire baissée,
    boîtier de visière, écouteurs, jugulaire, micro. c = centre du crâne, rad = demi-axes (x, y, z) du crâne."""
    bms = {k: bmesh.new() for k in mats}
    R = Matrix(((-1, 0, 0), (0, -1, 0), (0, 0, 1)))     # repère local : x = gauche du modèle, y = avant, z = haut
    rx, ry, rz = rad

    def P(x, y, z):
        return c + R @ Vector((x * rx, y * ry, z * rz))

    def sph(key, cc, k, keep=None, seg=56):
        bm = bms[key]
        before = set(bm.verts)
        bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=seg // 2, radius=1.0)
        new = [v for v in bm.verts if v not in before]
        if keep is not None:
            bmesh.ops.delete(bm, geom=[v for v in new if not keep(v.co)], context="VERTS")
            new = [v for v in bm.verts if v not in before and v.is_valid]
        M = Matrix.Translation(cc) @ R.to_4x4() @ Matrix.Diagonal(Vector((k * rx, k * ry, k * rz))).to_4x4()
        bmesh.ops.transform(bm, matrix=M, verts=new)

    def cyl(key, a, b, r_, seg=24):
        d = b - a
        q = Vector((0, 0, 1)).rotation_difference(d.normalized())
        bmesh.ops.create_cone(bms[key], cap_ends=True, segments=seg, radius1=r_, radius2=r_, depth=d.length,
                              matrix=Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4())

    face = lambda co: co.y > 0.2 and co.z < 0.16 and abs(co.x) < 0.74
    shell = lambda co: co.z > -0.78 + 0.25 * max(0.0, co.y) and not face(co)
    sph("coque", P(0, 0, 0), 1.0, keep=shell)                       # coque extérieure
    sph("coque", P(0, 0, 0), 0.93, keep=shell)                      # doublure (épaisseur visible au bord)
    sph("coque", P(0, 0, 0), 1.06, keep=lambda co: co.y > 0.15 and 0.12 < co.z < 0.5 and abs(co.x) < 0.8)   # boîtier de visière
    sph("visiere", P(0, 0, 0), 1.045, keep=lambda co: co.y > 0.12 and -0.98 < co.z < 0.2 and abs(co.x) < 0.8)
    for sx in (-1, 1):
        cyl("coque", P(sx * 0.9, 0.05, -0.35), P(sx * 1.08, 0.05, -0.35), 0.3 * rz)          # écouteurs
        cyl("metal", P(sx * 1.05, 0.25, 0.12), P(sx * 1.1, 0.25, 0.12), 0.07 * rz)           # pivot de visière
        cyl("sangle", P(sx * 0.82, 0.18, -0.7), P(sx * 0.42, 0.42, -1.25), 0.035 * rz, seg=10)  # jugulaire
    cyl("metal", P(0.98, 0.2, -0.5), P(0.5, 0.92, -0.95), 0.018 * rz, seg=10)                   # tige du micro
    sph("sangle", P(0.42, 0.98, -0.98), 0.075, seg=16)
    obs = []
    for k, bm in bms.items():
        if not bm.verts:
            bm.free()
            continue
        obs.append(mesh_obj("P_hero_pilote_" + k, bm, mats[k], smooth=True))
    return obs


def build_pilot_human(parent, eye, f_on=598, f_off=811, f_alarm=None, look=None):
    """Pilote humain réaliste : maillage MPFB2 (CC0) avec peau SSS, combinaison de vol, casque à visière claire,
    harnais ; posé assis, main droite sur le manche, main gauche sur les gaz (IK). eye = milieu des yeux (repère vaisseau)."""
    with bpy.data.libraries.load(PILOT_BLEND, link=False) as (src, dst):
        dst.objects = [n for n in src.objects]
    coll = bpy.data.collections.new("Pilote")
    bpy.context.scene.collection.children.link(coll)
    obs = [o for o in dst.objects if o is not None]
    for o in obs:
        coll.objects.link(o)
    rig = next(o for o in obs if o.type == "ARMATURE")
    eyes = next(o for o in obs if "high-poly" in o.name)
    body = next(o for o in obs if o.name.endswith(".body"))
    suit = next((o for o in obs if "worksuit" in o.name), None)
    rig.name = "P_hero_pilote_rig"
    bpy.context.view_layer.update()
    E = sum((eyes.matrix_world @ v.co for v in eyes.data.vertices), Vector()) / len(eyes.data.vertices)
    Rz = Matrix.Rotation(math.pi, 4, "Z")              # le modèle regarde -Y ; le pilote regarde +Y
    rig.parent = parent
    rig.matrix_parent_inverse = Matrix.Identity(4)
    rig.matrix_basis = Matrix.Translation(Vector(eye) - (Rz @ E)) @ Rz
    bpy.context.view_layer.update()
    # repères (repère vaisseau) : avant +Y, droite du pilote +X
    eye = Vector(eye)
    pel = eye + Vector((0, -0.02, -0.66))
    T = {}
    T["pied_d"] = _target("P_pil_pied_d", parent, pel + Vector((0.16, 0.50, -0.36)))
    T["pied_g"] = _target("P_pil_pied_g", parent, pel + Vector((-0.16, 0.50, -0.36)))
    T["genou_d"] = _target("P_pil_genou_d", parent, pel + Vector((0.2, 1.2, 0.3)))
    T["genou_g"] = _target("P_pil_genou_g", parent, pel + Vector((-0.2, 1.2, 0.3)))
    T["main_d"] = _target("P_pil_main_d", parent, eye + Vector((0.07, 0.36, -0.45)))     # manche
    T["main_g"] = _target("P_pil_main_g", parent, eye + Vector((-0.24, 0.30, -0.40)))    # manette des gaz
    T["coude_d"] = _target("P_pil_coude_d", parent, eye + Vector((0.5, -0.1, -0.7)))
    T["coude_g"] = _target("P_pil_coude_g", parent, eye + Vector((-0.5, -0.1, -0.7)))
    # bassin descendu (assis) : on abaisse tout le corps sauf la tête n'est pas possible -> on plie les jambes
    _ik(rig, "calf_r", T["pied_d"], T["genou_d"], pole_angle=PIL_POLE_LEG)
    _ik(rig, "calf_l", T["pied_g"], T["genou_g"], pole_angle=PIL_POLE_LEG)
    _ik(rig, "lowerarm_r", T["main_d"], T["coude_d"], pole_angle=PIL_POLE_ARM)
    _ik(rig, "lowerarm_l", T["main_g"], T["coude_g"], pole_angle=PIL_POLE_ARM)
    # doigts refermés sur les poignées
    for sd in ("l", "r"):
        for fg in ("index", "middle", "ring", "pinky"):
            for k, a in ((1, 55), (2, 70), (3, 45)):
                pb = rig.pose.bones.get("%s_%02d_%s" % (fg, k, sd))
                if pb:
                    pb.rotation_mode = "XYZ"
                    pb.rotation_euler = (math.radians(PIL_FINGER_SIGN * a), 0, 0)
        tb = rig.pose.bones.get("thumb_02_%s" % sd)
        if tb:
            tb.rotation_mode = "XYZ"
            tb.rotation_euler = (math.radians(PIL_FINGER_SIGN * 25), 0, 0)
    # pose IK figée en rotations simples (pas de résolution IK à chaque sous-image du flou de mouvement)
    bpy.context.view_layer.update()
    posed = {pb.name: pb.matrix.copy() for pb in rig.pose.bones}
    for pb in rig.pose.bones:
        for c_ in list(pb.constraints):
            pb.constraints.remove(c_)
    def _depth(b):
        d = 0
        while b.parent:
            b, d = b.parent, d + 1
        return d
    for pb in sorted(rig.pose.bones, key=lambda b: _depth(b.bone)):
        if pb.name in ("head", "neck_01"):
            continue
        pb.matrix = posed[pb.name]
        bpy.context.view_layer.update()
    for e in T.values():
        bpy.data.objects.remove(e)
    # tête : regard vers l'ailier abattu puis retour (look = [(frame, lacet°, tangage°)])
    hb = rig.pose.bones["head"]
    nb_ = rig.pose.bones["neck_01"]
    for pb in (hb, nb_):
        pb.rotation_mode = "XYZ"
    if look:
        for f, yaw, pitch in look:
            for pb, k in ((hb, 0.6), (nb_, 0.4)):
                pb.rotation_euler = (math.radians(pitch * k), math.radians(yaw * k), 0)
                pb.keyframe_insert("rotation_euler", frame=f)
    # matériaux
    if suit is not None:
        _flightsuit_mat(suit.active_material)
    for o in obs:
        if o.type == "MESH":
            o.visible_shadow = True
            sub = o.modifiers.new("Subdiv", "SUBSURF")
            sub.levels = 0
            sub.render_levels = 1 if o in (body, suit) else 0
    # casque (suit la tête) : construit dans le repère du rig au repos puis parenté à l'os « head »
    bpy.context.view_layer.update()
    # crâne mesuré sur le maillage au repos (groupe « body », au-dessus des yeux)
    dg = bpy.context.evaluated_depsgraph_get()
    be = body.evaluated_get(dg)
    bme = be.to_mesh()
    Mb = body.matrix_world.inverted() @ be.matrix_world   # identité ; maillage évalué (cibles + masque)
    Rinv = rig.matrix_world.inverted() @ body.matrix_world
    sk = [Rinv @ v.co for v in bme.vertices]
    be.to_mesh_clear()
    sk = [v for v in sk if v.z > E.z + 0.015 and abs(v.y - E.y) < 0.2]
    x0, x1 = min(v.x for v in sk), max(v.x for v in sk)
    y0, y1 = min(v.y for v in sk), max(v.y for v in sk)
    z1 = max(v.z for v in sk)
    hc_rig = Vector(((x0 + x1) / 2, (y0 + y1) / 2 + 0.004, E.z + 0.02))
    hrad = Vector(((x1 - x0) / 2 + 0.03, (y1 - y0) / 2 + 0.03, z1 - hc_rig.z + 0.03))
    print("[intro] crâne du pilote : centre %s demi-axes %s" % (tuple(round(x, 3) for x in hc_rig), tuple(round(x, 3) for x in hrad)))
    mats = {
        "coque": _simple_mat("M_pil_casque", (0.19, 0.2, 0.18), 0.5, metal=0.0, coat=0.35, noise_rough=0.12),
        "visiere": None,
        "metal": _simple_mat("M_pil_metal", (0.55, 0.55, 0.57), 0.3, metal=1.0),
        "sangle": _simple_mat("M_pil_sangle", (0.03, 0.03, 0.032), 0.65),
    }
    vm, vnb, vout = new_mat("M_pil_visiere", blended=True, shadow=False)
    vm.use_backface_culling = False
    fr = vnb.n("ShaderNodeFresnel")
    fr.inputs["IOR"].default_value = 1.55
    vg = vnb.n("ShaderNodeBsdfGlossy")
    vg.inputs["Roughness"].default_value = 0.03
    vt = vnb.n("ShaderNodeBsdfTransparent")
    vt.inputs["Color"].default_value = (0.86, 0.85, 0.82, 1)     # visière à peine fumée
    vnb.nt.links.new(vnb.mixs(vnb.math("MULTIPLY", fr.outputs[0], 0.8), vt.outputs[0], vg.outputs[0]), vout.inputs["Surface"])
    mats["visiere"] = vm
    hobs = _helmet(hc_rig, hrad, mats)
    for ho in hobs:
        coll.objects.link(ho) if ho.name not in coll.objects else None
        ho.parent = rig
        ho.parent_type = "BONE"
        ho.parent_bone = "head"
        # placement : le maillage est dans le repère du rig ; on compense la matrice de l'os au repos
        bm_ = rig.data.bones["head"].matrix_local
        ho.matrix_parent_inverse = (bm_ @ Matrix.Translation((0, rig.data.bones["head"].length, 0))).inverted()
    # harnais : sangles d'épaules plaquées sur la combinaison (shrinkwrap) + boucle centrale
    sobs = []
    if suit is not None:
        top = E.z - 0.2
        strap_m = _simple_mat("M_pil_harnais", (0.035, 0.036, 0.034), 0.7, noise_rough=0.1)
        buckle_m = _simple_mat("M_pil_boucle", (0.5, 0.5, 0.52), 0.32, metal=1.0)
        for sx in (-1, 1):
            pts = [Vector((sx * 0.085, 0.11, top - 0.06)), Vector((sx * 0.085, 0.03, top + 0.012)),
                   Vector((sx * 0.08, -0.06, top - 0.03)), Vector((sx * 0.065, -0.12, top - 0.13)),
                   Vector((sx * 0.035, -0.14, top - 0.25)), Vector((sx * 0.012, -0.14, top - 0.34))]
            bm = bmesh.new()
            prev = None
            n = 40
            for i in range(n + 1):
                t = i / n * (len(pts) - 1)
                k = min(int(t), len(pts) - 2)
                u = t - k
                pp = pts[k].lerp(pts[k + 1], u)
                d = (pts[k + 1] - pts[k]).normalized()
                w = d.cross(Vector((0, -1, 0)) if abs(d.y) < 0.7 else Vector((0, 0, 1))).normalized() * 0.019
                cur = (bm.verts.new(pp - w), bm.verts.new(pp + w))
                if prev:
                    bm.faces.new((prev[0], prev[1], cur[1], cur[0]))
                prev = cur
            so = mesh_obj("P_hero_pilote_harnais_%d" % (sx > 0), bm, strap_m, smooth=True)
            so.parent = rig
            so.matrix_parent_inverse = Matrix.Identity(4)
            sw = so.modifiers.new("Plaque", "SHRINKWRAP")
            sw.target = suit
            sw.wrap_method = "NEAREST_SURFACEPOINT"
            sw.wrap_mode = "OUTSIDE_SURFACE"
            sw.offset = 0.006
            sl = so.modifiers.new("Epaisseur", "SOLIDIFY")
            sl.thickness = 0.004
            sobs.append(so)
        # anneau de col (fixation du casque / combinaison pressurisée), cache l'encolure du vêtement
        ring_m = _simple_mat("M_pil_col", (0.045, 0.048, 0.04), 0.75, noise_rough=0.08)   # col rembourré
        bm = bmesh.new()
        neck = rig.data.bones["neck_01"].head_local
        bmesh.ops.create_cone(bm, cap_ends=False, segments=48, radius1=0.098, radius2=0.074, depth=0.07,
                              matrix=Matrix.Translation((neck.x, neck.y - 0.014, neck.z - 0.012)) @ Matrix.Rotation(math.radians(-12), 4, "X"))
        ro = mesh_obj("P_hero_pilote_col", bm, ring_m, smooth=True)
        ro.parent = rig
        ro.matrix_parent_inverse = Matrix.Identity(4)
        sl = ro.modifiers.new("Epaisseur", "SOLIDIFY")
        sl.thickness = 0.012
        sobs.append(ro)
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation((0, -0.15, top - 0.35)) @ Matrix.Diagonal((0.07, 0.02, 0.07, 1)))
        bo = mesh_obj("P_hero_pilote_boucle", bm, buckle_m)
        bo.parent = rig
        bo.matrix_parent_inverse = Matrix.Identity(4)
        sw = bo.modifiers.new("Plaque", "SHRINKWRAP")
        sw.target = suit
        sw.wrap_method = "NEAREST_SURFACEPOINT"
        sw.wrap_mode = "OUTSIDE_SURFACE"
        sw.offset = 0.012
        sobs.append(bo)
    # yeux : rendu tramé (le mode « blended » se trie mal derrière la visière et la verrière, eux aussi transparents)
    for o in obs:
        if "high-poly" in o.name and o.active_material:
            o.active_material.surface_render_method = "DITHERED"
    for o in obs + hobs + sobs:
        key_visible(o, f_on, f_off)
    return obs + hobs + sobs, rig


def pilot_lights(parent, c, r, f_on, f_off, f_alarm=None):
    out = [point_light("L_pilote_tableau", (0.4, 0.75, 1.0), [(f_on, r * r * 300), (f_off, r * r * 300)],
                       radius=r * 1.2, parent=parent, loc=c + Vector((0, 3.0 * r, -0.8 * r)))]
    if f_alarm is not None:
        pairs = [(f_on, 0.0), (f_alarm, 0.0)]
        f = f_alarm + 2
        while f < f_off - 6:
            pairs += [(f, r * r * 900), (f + 5, r * r * 250)]
            f += 12
        pairs.append((f_off, 0.0))
        out.append(point_light("L_pilote_alarme", (1.0, 0.1, 0.06), pairs, radius=r * 0.8, parent=parent,
                               loc=c + Vector((0.3 * r, 2.2 * r, 1.2 * r))))
    for o in out:
        o.data.specular_factor = 0.0   # pas de disque de reflet dans la verrière / la visière
    return out


PIL_POLE_LEG = 90.0
PIL_POLE_ARM = -90.0
PIL_FINGER_SIGN = 1.0
PIL_HEAD_R = 0.118


def build_logo(center, width):
    img = bpy.data.images.load(LOGO, check_existing=True)
    W, H = img.size
    height = width * H / W
    # halo : alpha dilaté + flou (numpy), dans une image plus grande
    try:
        import numpy as np
        px = np.empty(W * H * 4, dtype=np.float32)
        img.pixels.foreach_get(px)
        a = px.reshape(H, W, 4)[:, :, 3]
        ds = 4
        a = a[: H - H % ds, : W - W % ds].reshape(H // ds, ds, W // ds, ds).mean(axis=(1, 3))
        pad = int(a.shape[1] * 0.12)
        a = np.pad(a, pad)

        def blur(x, r):
            k = 2 * r + 1
            for axis in (0, 1):
                c = np.cumsum(np.pad(x, [(r + 1, r) if i == axis else (0, 0) for i in range(2)], mode="edge"), axis=axis)
                if axis == 0:
                    x = (c[k:] - c[:-k]) / k
                else:
                    x = (c[:, k:] - c[:, :-k]) / k
            return x
        g = a
        for r in (10, 10, 10):
            g = blur(g, r)
        g2 = a
        for r in (3, 3):
            g2 = blur(g2, r)
        g = np.clip(g * 1.6 + g2 * 0.5, 0, 1)
        hh, ww = g.shape
        hal = bpy.data.images.new("logo_halo", ww, hh, alpha=True, float_buffer=True)
        out = np.zeros((hh, ww, 4), dtype=np.float32)
        out[:, :, 0] = g
        out[:, :, 1] = g
        out[:, :, 2] = g
        out[:, :, 3] = 1.0
        hal.pixels.foreach_set(out.ravel())
        hal.pack()
        halo_scale = ww / (W / ds)
    except Exception as ex:
        print("[intro] halo :", ex)
        hal = None
        halo_scale = 1.2

    root = new_empty("Logo", center, width * 0.1)

    def plane(name, w, h, mat, y=0.0):
        bm = bmesh.new()
        uvl = bm.loops.layers.uv.new("UVMap")
        vs = [bm.verts.new((x * w / 2, y, z * h / 2)) for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        fc = bm.faces.new(vs)
        for lp, uv in zip(fc.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
            lp[uvl].uv = uv
        ob = mesh_obj(name, bm, mat)
        ob.parent = root
        no_shadow(ob)
        return ob

    # matériau du logo
    m, nb, outn = new_mat("M_logo", blended=True)
    tex = nb.n("ShaderNodeTexImage", image=img, interpolation="Cubic", extension="CLIP")
    uv = nb.n("ShaderNodeUVMap").outputs[0]
    nb.put(tex.inputs["Vector"], uv)
    uvs = nb.separate(uv)
    glow = nb.attr("glow")
    fl = nb.attr("flash")
    sweep = nb.attr("sweep")
    band = nb.math("EXPONENT", nb.math("MULTIPLY", nb.math("POWER", nb.math("DIVIDE", nb.math(
        "SUBTRACT", nb.math("ADD", uvs[0], nb.math("MULTIPLY", uvs[1], 0.35)), sweep), 0.045), 2.0), -1.0))
    e = nb.math("ADD", glow, nb.math("MULTIPLY", band, 2.2))
    e = nb.math("ADD", e, nb.math("MULTIPLY", fl, 2.5))
    em = nb.emission(tex.outputs["Color"], e)
    sh = nb.mixs(tex.outputs["Alpha"], nb.transparent(), em)
    nb.nt.links.new(sh, outn.inputs["Surface"])
    logo = plane("Logo_titre", width, height, m)
    logo["glow"] = 1.0
    logo["flash"] = 0.0
    logo["sweep"] = -1.0
    # halo derrière
    if hal is not None:
        m2, nb, outn = new_mat("M_logo_halo", blended=True)
        t2 = nb.n("ShaderNodeTexImage", image=hal, interpolation="Linear", extension="CLIP")
        nb.put(t2.inputs["Vector"], nb.n("ShaderNodeUVMap").outputs[0])
        k = nb.math("MULTIPLY", nb.separate(t2.outputs["Color"])[0], nb.attr("halo"))
        sh = nb.add(nb.transparent(), nb.emission((1.0, 0.62, 0.3), k))
        nb.nt.links.new(sh, outn.inputs["Surface"])
        halo = plane("Logo_halo", width * halo_scale, height * halo_scale * (hh / ww) / (H / W), m2, y=1.0)
        halo["halo"] = 1.0
    else:
        halo = None
    # voile qui scintille au passage du chasseur
    m3, nb, outn = new_mat("M_logo_voile", blended=True)
    co = nb.texco("Object")
    nz = nb.noise(co, scale=0.08, detail=6.0, rough=0.6, dist=1.0, w=nb.attr("flash")).outputs["Fac"]
    r = nb.vmath("LENGTH", nb.vmath("MULTIPLY", co, (1.0 / (width * 0.6), 0, 1.0 / (height * 1.2))))
    k = nb.math("MULTIPLY", nb.math("MULTIPLY", nb.maprange(nz, 0.45, 0.8), nb.maprange(r, 1.0, 0.2)), nb.attr("flash"))
    sh = nb.add(nb.transparent(), nb.emission((0.6, 0.8, 1.0), nb.math("MULTIPLY", k, 0.9)))
    nb.nt.links.new(sh, outn.inputs["Surface"])
    veil = plane("Logo_voile", width * 1.4, height * 2.4, m3, y=0.3)
    veil["flash"] = 0.0
    return root, logo, halo, veil, height


# ------------------------------------------------------------------ caméras

CAMS = []


def make_cam(name, f0, f1, pose_fn, lens=35.0, shake=1.0, clip=(1.0, 200000.0), dof=None, lens_fn=None, seed=0, follow=None):
    cd = bpy.data.cameras.new(name)
    cd.lens = lens
    cd.sensor_width = 36.0
    cd.clip_start, cd.clip_end = clip[0], max(clip[1], 300000.0)
    if dof:
        cd.dof.use_dof = True
        cd.dof.focus_distance = dof[0]
        cd.dof.aperture_fstop = dof[1]
    ob = link(bpy.data.objects.new(name, cd))

    def shaken(f):
        loc, q = pose_fn(f)
        amp = 0.05 * shake
        for (fe, a, p) in SHAKES:
            if fe <= f < fe + 40:
                k = a * math.exp(-(f - fe) / 7.0)
                if p is not None:
                    k *= min(1.0, 900.0 / max(1.0, (Vector(p) - loc).length))
                else:
                    k *= 0.4
                amp += k * shake * 1.2
        t = f * 0.9
        rx = mnoise.noise(Vector((t * 0.35, seed, 0.0))) * amp
        ry = mnoise.noise(Vector((t * 0.35, seed + 10.0, 3.0))) * amp
        rz = mnoise.noise(Vector((t * 0.3, seed + 20.0, 7.0))) * amp * 0.5
        q = q @ Quaternion((1, 0, 0), math.radians(rx)) @ Quaternion((0, 1, 0), math.radians(rz)) @ Quaternion((0, 0, 1), math.radians(ry))
        return loc, q

    if follow is not None:
        # caméra embarquée : enfant de l'objet suivi, clés en coordonnées locales. Sinon, à ~300 m/s, les
        # interpolations de Bézier indépendantes (caméra / vaisseau) divergent de quelques cm entre deux images
        # et le flou de mouvement étale le cockpit au début et à la fin du plan.
        fol_ob, fol_mat = follow
        ob.parent = fol_ob
        ob.matrix_parent_inverse = Matrix.Identity(4)
        world_fn = shaken

        def shaken(f, world_fn=world_fn):
            loc, q = world_fn(f)
            Ml = fol_mat(f).inverted() @ Matrix.LocRotScale(loc, q, None)
            return Ml.to_translation(), Ml.to_quaternion()
    CAMS.append((name, f0, f1, ob, shaken, lens_fn))
    return ob


def bake_cams(sc):
    for (name, f0, f1, ob, fn, lens_fn) in CAMS:
        bake_pose(ob, fn, f0 - 3, f1 + 3)
        if lens_fn:
            set_keys(ob.data, "lens", list(range(f0 - 3, f1 + 4)), [lens_fn(f) for f in range(f0 - 3, f1 + 4)], "LINEAR")
        mk = sc.timeline_markers.new(name, frame=f0)
        mk.camera = ob
    sc.camera = CAMS[0][3]


def cam_for(f):
    best = CAMS[0]
    for c in CAMS:
        if c[1] <= f:
            best = c
    return best[3]


# ------------------------------------------------------------------ la scène complète

_ZPRIO = {"coque": 0, "sombre": 1, "meca": 1, "blindage": 2, "accent": 3, "marquage": 4}


def fix_coplanar_hulls(rel=0.00012):
    """Les coques de la bibliothèque sont des blocs (îlots) qui se chevauchent avec des faces exactement coplanaires
    (plaque de blindage blanche + bande d'accent bleue + acier). En EEVEE ces faces se battent dans le tampon de
    profondeur ; le jitter d'anticrénelage moyenne le résultat en taches translucides aux bords en diagonale / en
    escalier (« texture qui bugue »). Correctif : chaque îlot est gonflé d'une fraction de millimètre à quelques
    dizaines de centimètres selon la couche (acier < blindage < accent < marquage), invisible à l'échelle du vaisseau."""
    seen, n_isl = set(), 0
    for ob in bpy.data.objects:
        if ob.type != "MESH" or not ob.name.startswith(("P_", "E_")) or not ob.name.endswith(("_coque", "_details")):
            continue
        me = ob.data
        if me in seen or me.users == 0:
            continue
        seen.add(me)
        names = [(s.material.name.rsplit("_", 1)[-1] if s.material else "") for s in ob.material_slots]
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.normal_update()
        dim = max(ob.dimensions) / max(max(ob.scale), 1e-6)
        eps = rel * max(dim, 1.0)
        done = set()
        for f0 in bm.faces:
            if f0.index in done:
                continue
            isl, st = [f0], [f0]
            done.add(f0.index)
            while st:
                x = st.pop()
                for e in x.edges:
                    for y in e.link_faces:
                        if y.index not in done:
                            done.add(y.index)
                            isl.append(y)
                            st.append(y)
            mi = f0.material_index
            prio = _ZPRIO.get(names[mi] if mi < len(names) else "", 1)
            if ob.name.endswith("_details"):
                prio += 0.5
            d = eps * (prio + 1 + 0.18 * (n_isl % 5))  # même couche : léger décalage (< 1 couche) pour départager aussi
            verts = {v for fc in isl for v in fc.verts}
            moves = [(v, v.normal * d * min(v.calc_shell_factor(), 2.0)) for v in verts]
            for v, dv in moves:
                v.co += dv
            n_isl += 1
        bm.to_mesh(me)
        bm.free()
        me.update()
    print("[intro] faces coplanaires des coques séparées : %d maillages, %d îlots" % (len(seen), n_isl))


def build():
    global FX_COLL
    t0 = time.time()
    sc = setup_scene()
    FX_COLL = bpy.data.collections.new("FX")
    sc.collection.children.link(FX_COLL)
    build_world(sc)
    build_planet()
    for nm in ("Planete", "Nuages", "Atmosphere", "Atmosphere2"):
        key_visible(bpy.data.objects[nm], F_START - 10, 811)  # plan du logo : fond dégagé
    rng = random.Random(11)
    ships = {}

    def add(name, kind, fac, mover):
        s = Ship(name, kind, fac, mover)
        ships[name] = s
        return s

    VP, VE = 25.0, 6.0
    FP, FE = (0, 1, 0), (0, -1, 0)
    # flotte du joueur
    amiral = add("P_amiral", "amiral", "joueur", Drift((0, -700, 0), FP, VP, wobble=0.002, seed=1))
    p_dl = add("P_dl", "destroyer_lourd", "joueur", Drift((-560, -330, 110), FP, VP, wobble=0.004, seed=2))
    p_d1 = add("P_d1", "destroyer", "joueur", Drift((520, -260, -60), FP, VP, wobble=0.004, seed=3))
    p_d2 = add("P_d2", "destroyer", "joueur", Drift((300, -1100, 190), FP, VP, wobble=0.004, seed=4))
    p_cl = add("P_cl", "corvette_lourde", "joueur", Drift((-980, -120, -70), FP, VP, wobble=0.006, seed=5))
    p_c1 = add("P_c1", "corvette", "joueur", Drift((930, 40, 90), FP, VP, wobble=0.006, seed=6))
    p_col = add("P_colon", "colon", "joueur", Drift((-260, -1550, -170), FP, VP, wobble=0.003, seed=7))
    # flotte ennemie (sortie d'hyperespace)
    def enemy(name, kind, pos, fa, seed):
        return add(name, kind, "ennemi", Arrive(Drift(pos, FE, VE, wobble=0.004, seed=seed), fa))
    e_dl = enemy("E_dl", "destroyer_lourd", (120, 2000, 70), 140, 11)
    e_d1 = enemy("E_d1", "destroyer", (-640, 1800, -20), 150, 12)
    e_d2 = enemy("E_d2", "destroyer", (680, 1850, 140), 158, 13)
    e_cl = enemy("E_cl", "corvette_lourde", (-260, 1650, 230), 166, 14)
    e_c1 = enemy("E_c1", "corvette", (1150, 1600, 40), 176, 15)
    e_c2 = enemy("E_c2", "corvette", (-1150, 1650, -70), 215, 16)
    caps_P = [amiral, p_dl, p_d1, p_d2, p_cl, p_c1]
    caps_E = [e_dl, e_d1, e_d2, e_cl, e_c1, e_c2]

    for s in [amiral, p_dl, p_d1, p_d2, p_cl, p_c1, p_col]:
        s.bake()
        s.set_thrust([(F_START, 1.0), (F_END, 1.0)])
    for s in caps_E:
        s.bake(hide_before=s.mover.fa)
        s.set_thrust([(F_START, 1.0), (s.mover.fa + 4, 1.0), (s.mover.fa + 20, 0.35), (F_END, 0.35)])
        hyperspace_arrival(s, rng)

    # ---------------- chasseurs
    def arena(f):
        t = (f - F_START) / FPS
        return Vector((0, 650 + 25 * (t - 10), 60))

    def wander(seed, f0, f1, R=(380, 420, 160), w=(0.42, 0.33, 0.5), step=15):
        r = random.Random(seed)
        ph = [r.uniform(0, 6.28) for _ in range(3)]
        ww = [x * r.uniform(0.8, 1.2) * (1 if r.random() < 0.5 else -1) for x in w]
        keys = []
        for f in range(f0, f1 + 1, step):
            t = (f - F_START) / FPS
            keys.append((f, arena(f) + Vector((R[0] * math.sin(ww[0] * t + ph[0]), R[1] * math.sin(ww[1] * t + ph[1]),
                                                R[2] * math.sin(ww[2] * t + ph[2])))))
        return keys

    def chase(lead_path, f0, f1, lag=14, off=(12, -6, 4), step=6):
        return [(f, lead_path.pos(f - lag) + Vector(off) * (1 + 0.3 * math.sin(f * 0.1))) for f in range(f0, f1 + 1, step)]

    fighters = {}

    def fighter(name, kind, fac, keys, f_on=F_START - 10, f_off=None, bank=1.0):
        mv = Path(keys, bank=bank)
        s = add(name, kind, fac, mv)
        s.bake(hide_before=f_on if f_on > F_START - 10 else None, hide_after=f_off)
        fighters[name] = s
        return s

    # formation de passage (plan 1) puis combat
    form = {
        # devant la caméra dès la première image, puis filent vers la planète
        "P_f1": ((-40, -520, -142), (-24, -120, -128), (-10, 300, -95)),
        "P_f2": ((-8, -560, -150), (14, -170, -138), (30, 250, -100)),
        "P_f3": ((26, -535, -140), (52, -140, -122), (70, 280, -84)),
    }
    lead_E1 = Path(wander(101, 240, 700) , bank=1.0)
    lead_P3 = Path(wander(102, 200, 700), bank=1.0)
    lead_E3 = Path(wander(103, 240, 700), bank=1.0)
    k_E1 = [(f, p) for f, p in wander(101, 240, 700)]
    k_E3 = [(f, p) for f, p in wander(103, 240, 700)]
    # arrivée des chasseurs ennemis depuis leur ligne
    e_start = lambda x, z: [(220, Vector((x, 1750, z))), (238, Vector((x * 0.9, 1550, z)))]
    E_f1 = fighter("E_f1", "intercepteur", "ennemi", e_start(-200, 40) + [k for k in k_E1 if k[0] >= 260], f_on=220, f_off=453)
    E_f3 = fighter("E_f3", "chasseur", "ennemi", e_start(300, -60) + [k for k in k_E3 if k[0] >= 260], f_on=220)
    P_f1 = fighter("P_f1", "chasseur", "joueur", [(1, Vector(form["P_f1"][0])), (60, Vector(form["P_f1"][1])), (120, Vector(form["P_f1"][2]))] + [k for k in wander(104, 230, 700)])
    P_f2 = fighter("P_f2", "super_chasseur", "joueur", [(1, Vector(form["P_f2"][0])), (60, Vector(form["P_f2"][1])), (120, Vector(form["P_f2"][2]))] + chase(E_f1.mover, 300, 700, lag=12, off=(10, -4, 6)))
    P_f3 = fighter("P_f3", "intercepteur", "joueur", [(1, Vector(form["P_f3"][0])), (60, Vector(form["P_f3"][1])), (120, Vector(form["P_f3"][2]))] + [k for k in wander(102, 230, 700)])
    E_f2 = fighter("E_f2", "chasseur", "ennemi", e_start(80, 120) + chase(P_f3.mover, 280, 700, lag=15, off=(-14, -8, 5)), f_on=220)
    P_f4 = fighter("P_f4", "chasseur", "joueur", [(200, Vector((200, 0, -40)))] + chase(E_f3.mover, 280, 700, lag=13, off=(-8, 5, -6)), f_on=200)
    E_f4 = fighter("E_f4", "intercepteur", "ennemi", e_start(-400, 150) + chase(P_f1.mover, 280, 700, lag=16, off=(9, 9, -4)), f_on=220)

    # ---------------- logo et héros
    LOGO_C = Vector((150, 2500, 110))
    LOGO_W = 200.0
    logo_root, logo, halo, veil, logo_h = build_logo(LOGO_C, LOGO_W)
    for ob in [logo_root, logo, halo, veil]:
        if ob is not None:
            key_visible(ob, 700, None)
    F_CROSS = 800

    def eL(f):  # E_dl : repère monde
        return e_dl.matrix(f)

    # Trajectoire du héros : larges courbes régulières (pas de zigzags latéraux), passage le long de E_dl puis le logo.
    hero_keys = [
        (600, Vector((-120, 380, 90))),
        (650, Vector((-70, 905, 74))),
        (700, Vector((30, 1430, 60))),
        (742, Vector((120 + e_dl.half().x + 28, 1852, 66))),
        (772, Vector((170, 2180, 80))),
        (F_CROSS, LOGO_C + Vector((0, 0, -4))),
        (830, LOGO_C + Vector((5, 330, 45))),
        (860, LOGO_C + Vector((10, 660, 90))),
    ]
    hero = fighter("P_hero", "chasseur", "joueur", hero_keys, f_on=598, f_off=811, bank=0.45)

    # ---------------- patrouille de 3 : deux ailiers en formation, l'ailier gauche est abattu (plan cockpit)
    F_KILL = 676
    ZUP = Vector((0, 0, 1))

    def form_frame(f):
        fwd = hero.mover.vel(f).normalized()
        right = fwd.cross(ZUP).normalized()
        return fwd, right, right.cross(fwd)

    def formation(off, f0, f1, seed, step=4):
        keys = []
        for f in range(f0, f1 + 1, step):
            fwd, right, up = form_frame(f)
            t = f / FPS
            dx = off[0] + 0.8 * math.sin(t * 1.3 + seed)
            dz = off[2] + 0.6 * math.sin(t * 1.7 + seed * 2.0)
            keys.append((f, hero.pos(f) + right * dx + fwd * off[1] + up * dz))
        return keys

    wing_g = fighter("P_ailier_g", "chasseur", "joueur", formation((-13, -20, 2.0), 590, 880, 1.0), f_on=598, f_off=F_KILL, bank=0.45)
    wing_d = fighter("P_ailier_d", "chasseur", "joueur", formation((13, -22, 2.5), 590, 880, 2.0), f_on=598, f_off=811, bank=0.45)

    def pursuer_keys():
        keys = []
        for f in range(620, 760, 5):
            fwd, right, up = form_frame(f)
            peel = max(0.0, f - 684.0)
            keys.append((f, hero.pos(f) + right * (-24 - peel * 3.0) + fwd * (-150 + peel * 1.5) + up * (9 + peel * 2.5)))
        return keys

    pursuer = fighter("E_poursuivant", "chasseur", "ennemi", pursuer_keys(), f_on=630, f_off=731, bank=0.8)

    # ---------------- pilote dans le cockpit du héros (vu de face au plan 4a)
    pilot_c = None
    pilot_r = 0.1
    canopy = bpy.data.objects.get("P_hero_cockpit")
    ck_e = bpy.data.objects.get("P_hero_camera_cockpit")
    if ck_e is not None and ck_e.name in hero.rest_rel:
        eye = hero.rest_rel[ck_e.name].translation.copy()
        wx = 0.4
        if canopy is not None and canopy.name in hero.rest_rel and len(canopy.data.vertices):
            rel = hero.rest_rel[canopy.name]
            wx = max(abs((rel @ v.co).x) for v in canopy.data.vertices)
        pilot_r = 0.3 * wx
        pilot_c = eye + Vector((0, -0.35 * pilot_r, -0.15 * pilot_r))
        print("[intro] pilote : oeil %s, demi-largeur verrière %.3f, rayon casque %.3f" % (tuple(round(x, 3) for x in eye), wx, pilot_r))
        if os.path.exists(PILOT_BLEND):
            # humain réaliste (MPFB2, CC0) ; regard vers l'ailier gauche quand il explose, puis retour
            look = [(631, 0, 0), (668, 0, 0), (674, 12, 0), (682, 38, 4), (700, 34, 2), (716, 8, 0), (730, 0, 0)]
            build_pilot_human(hero.root, eye, f_on=598, f_off=811, f_alarm=F_KILL, look=look)
            pilot_lights(hero.root, pilot_c, pilot_r, 598, 811, F_KILL)
            build_canopy(hero.root, 598, 811)
            if canopy is not None:
                # verrière de la bibliothèque trop basse pour un humain (la tête la traverse) : remplacée
                for cl in list(canopy.users_collection):
                    cl.objects.unlink(canopy)
        else:
            for ob in build_pilot(hero.root, pilot_c, pilot_r, f_alarm=F_KILL):
                key_visible(ob, 598, 811)
    if canopy is not None and not os.path.exists(PILOT_BLEND):
        # verrière masquée pendant le plan face au pilote (vue de l'intérieur, elle ne donne que du bruit)
        set_keys(canopy, "hide_render", [F_START - 10, 598, 631, 731, 811], [1.0, 0.0, 1.0, 0.0, 1.0], "CONSTANT")

    # ---------------- traînées de moteurs des chasseurs
    trail_range = {"P_hero": (598, 811), "P_ailier_g": (598, F_KILL), "P_ailier_d": (598, 811), "E_poursuivant": (630, 731)}
    for nm, s in fighters.items():
        col = (0.35, 0.8, 1.0) if s.faction == "joueur" else (1.0, 0.45, 0.15)
        m = mat_trail("M_trail_" + s.faction, col)
        f_on = 1 if nm.startswith("P_f") and nm in ("P_f1", "P_f2", "P_f3") else (220 if nm.startswith("E") else 200)
        f_off = 453 if nm == "E_f1" else F_END
        if nm in trail_range:
            f_on, f_off = trail_range[nm]
        pts = []
        f = float(f_on)
        while f <= f_off:
            pts.append((f, s.engine_world(f)))
            f += 0.5
        trail(nm + "_trainee", pts, s.L * 0.035, m, life=16 if nm != "P_hero" else 10, glow=18.0)

    # ---------------- tirs des capitaux
    def assign_plan(shooter, targets, seed):
        r = random.Random(seed)
        plans = []
        for ti in range(max(1, len(shooter.turrets))):
            segs = []
            f = F_START
            while f < F_END:
                segs.append((f, r.choice(targets)))
                f += r.randint(70, 140)
            plans.append(segs)
        return plans

    dead = {"E_d1": 505, "E_c1": 590}

    def alive(s, f):
        return f < dead.get(s.name, 10 ** 6)

    def plan_target(plans, ti, f):
        segs = plans[ti % len(plans)]
        cur = segs[0][1]
        for (fs, t) in segs:
            if fs <= f:
                cur = t
        return cur

    def fire_at(shooter, mi, f, target, speed, color, radius, length, shield_p, r, miss_p=0.12, big=False):
        p0 = shooter.muzzle_world(mi, f)
        tc = target.pos(f)
        fh = f + (tc - p0).length / speed * FPS
        if not alive(target, fh + 2):
            return None
        Mh = target.matrix(fh)
        if r.random() < miss_p:
            aim = Mh @ (target.centre() + Vector((r.uniform(-1, 1), 0, r.uniform(-1, 1))) * target.L * 0.5)
            d = (aim - p0).normalized()
            bolt(p0, p0 + d * ((aim - p0).length + 350), f, speed, color, radius, length)
            return None
        if r.random() < shield_p:
            ld = (Mh.inverted() @ p0) - target.centre()
            hl = shield_hit(target, int(round(fh)), ld, r)
            bolt(p0, Mh @ hl, f, speed, color, radius, length)
        else:
            lp = r.choice(target.hull_pts)
            bolt(p0, Mh @ lp, f, speed, color, radius, length)
            hull_hit(target, int(round(fh)), lp, r, big=big)
        return fh

    def capital_fire(shooters, targets, f_from, f_to, color, speed, shield_p, seed, interval=(100, 170)):
        r = random.Random(seed)
        for si, s in enumerate(shooters):
            plans = assign_plan(s, targets, seed * 31 + si)
            def tfn(ti, f, s=s, plans=plans):
                t = plan_target(plans, ti, f)
                return t.pos(f) if f >= f_from - 30 else None
            if s.turrets:
                s.aim_turrets(tfn, F_START - 5, F_END + 5)
            if not s.muzzles:
                continue
            rad = 0.6 + s.L / 450.0 * 0.9
            groups = {}
            for mi, (_, ti) in enumerate(s.muzzles):
                groups.setdefault(ti, []).append(mi)
            for gi, (ti, mis) in enumerate(sorted(groups.items(), key=lambda kv: -1 if kv[0] is None else kv[0])):
                f = f_from + r.randint(0, 50)
                k = 0
                while f < f_to:
                    if not alive(s, f):
                        break
                    tgt = plan_target(plans, ti if ti is not None else gi, f)
                    if alive(tgt, f):
                        for b in range(r.choice((1, 2, 2))):
                            mi = mis[k % len(mis)]
                            k += 1
                            fb = f + b * 5
                            fire_at(s, mi, fb, tgt, speed, color, rad, rad * 55, shield_p, r)
                            flash(s.muzzle_world(mi, fb), fb, rad * 3.0, (1, 0.9, 0.8) if color == COL_E else (0.7, 0.9, 1.0),
                                  dur=4, light=False)
                    f += r.randint(*interval)

    capital_fire(caps_E, caps_P, 248, 640, COL_E, 1400.0, 0.7, 5)
    capital_fire(caps_P, [e_dl, e_d1, e_d2, e_cl, e_c1, e_c2], 266, 640, COL_P, 1500.0, 0.15, 6)

    # ---------------- tirs des chasseurs
    def fighter_bursts(shooter, target, f_from, f_to, color, r, kill_at=None):
        f = f_from + r.randint(0, 10)
        while f < f_to:
            for b in range(4):
                fb = f + b * 2
                if kill_at and fb > kill_at - 4:
                    break
                p0 = shooter.muzzle_world(b, fb) if shooter.muzzles else shooter.pos(fb)
                tp = target.pos(fb + 6)
                miss = Vector((r.gauss(0, 1), r.gauss(0, 1), r.gauss(0, 1))) * r.uniform(4, 14)
                d = (tp + miss - p0).normalized()
                bolt(p0, p0 + d * 900, fb, 900.0, color, 0.18, 7.0)
            f += r.randint(16, 30)
        if kill_at:
            for b in range(6):
                fb = kill_at - 10 + b * 2
                p0 = shooter.muzzle_world(b, fb) if shooter.muzzles else shooter.pos(fb)
                bolt(p0, target.pos(kill_at), fb, 900.0, color, 0.2, 7.0)
            explosion(target.pos(kill_at), kill_at, target.L * 1.4, r, big=True, debris_n=14, shake=0.8)

    rr = random.Random(21)
    fighter_bursts(P_f2, E_f1, 330, 452, COL_P, rr, kill_at=452)
    fighter_bursts(E_f2, P_f3, 300, 640, COL_E, rr)
    fighter_bursts(P_f4, E_f3, 300, 640, COL_P, rr)
    fighter_bursts(E_f4, P_f1, 300, 640, COL_E, rr)
    fighter_bursts(hero, e_dl, 700, 735, COL_P, rr)

    # ---------------- missiles : P_dl -> E_d1
    m_trail = mat_trail("M_missile_smoke", (1.0, 0.55, 0.2), smoke=True)
    mr = random.Random(33)
    impacts = []
    for i in range(7):
        f0 = 398 + i * 3
        fl = 78 + mr.randint(0, 10)
        f1 = f0 + fl
        p0 = p_dl.hull_point(mr, f0)
        lp = mr.choice(e_d1.hull_pts)
        p3 = e_d1.matrix(f1) @ lp
        up = Vector((mr.uniform(-0.6, 0.6), 0.2, 1.0)).normalized()
        dist = (p3 - p0).length
        P1 = p0 + up * dist * 0.35
        P2 = p3 - (p3 - p0).normalized() * dist * 0.25 + Vector((mr.uniform(-1, 1), 0, mr.uniform(-0.3, 0.6))) * dist * 0.15
        def bez(f, p0=p0, P1=P1, P2=P2, p3=p3, f0=f0, f1=f1):
            u = max(0.0, min(1.0, (f - f0) / (f1 - f0)))
            u = u ** 1.25  # accélération
            return p0 * (1 - u) ** 3 + P1 * 3 * u * (1 - u) ** 2 + P2 * 3 * u * u * (1 - u) + p3 * u ** 3
        mis = fx_obj(uid("missile"), "sphere", mat_glow("M_missile_glow", (1.0, 0.6, 0.25), 80.0))
        mis.scale = (0.5, 2.2, 0.5)
        bake_pose(mis, lambda f, b=bez: (b(f), look_quat(b(f + 0.5) - b(f - 0.5) + Vector((0, 1e-4, 0)))), f0, f1)
        key_visible(mis, f0, f1)
        pts = []
        ff = float(f0)
        while ff <= f1:
            pts.append((ff, bez(ff)))
            ff += 0.5
        trail(uid("missile_trail"), pts, 1.6, m_trail, life=70)
        impacts.append((f1, lp))
    for (f1, lp) in impacts:
        explosion(lp, f1, e_d1.L * 0.06, mr, parent=e_d1.root, big=True, debris_n=6, shake=0.6)

    # ---------------- rayon lourd de l'amiral sur E_d1, puis dislocation
    bow = Vector((0, amiral.bb_max.y * 0.92, (amiral.bb_max.z + amiral.centre().z) * 0.5))
    beam(lambda f: amiral.matrix(f) @ bow, lambda f: e_d1.matrix(f) @ (e_d1.centre() + Vector((0, e_d1.L * 0.05, 0))),
         486, 504, (0.3, 0.75, 1.0), 2.2)
    flash(e_d1.matrix(490) @ e_d1.centre(), 490, e_d1.L * 0.12, (0.6, 0.85, 1.0), dur=14)
    explosion(e_d1.centre(), 500, e_d1.L * 0.2, mr, parent=e_d1.root, big=True, shake=1.6)
    break_apart(e_d1, 505, 0.47, mr, pitch=0.22, roll=0.1, sep=9.0)

    # ---------------- E_c1 : rafales de l'amiral puis destruction (plan 3e)
    cr = random.Random(44)
    for k in range(8):
        f = 560 + k * 3
        mi = k % max(1, len(amiral.muzzles))
        fire_at(amiral, mi, f, e_c1, 1500.0, COL_P, 1.4, 42.0, 0.0, cr, miss_p=0.0)
    explosion(e_c1.centre(), 590, e_c1.L * 0.45, cr, parent=e_c1.root, big=True, shake=1.0)
    break_apart(e_c1, 592, 0.55, cr, pitch=0.5, roll=0.4, sep=18.0)

    # ---------------- le poursuivant ennemi tire sur la patrouille (vu par-dessus l'épaule du pilote, plan 4a)
    br = random.Random(55)
    for k in range(10):
        fh = 642 + k * 6 + br.randint(-2, 2)
        if fh > F_KILL - 12:
            break
        tgt = wing_g if k % 3 != 2 else hero
        p0 = pursuer.pos(fh)
        fa = fh + 6
        miss = Vector((br.gauss(0, 1), br.gauss(0, 1), br.gauss(0, 1))) * br.uniform(5, 12)
        d = (tgt.pos(fa) + miss - p0).normalized()
        bolt(p0, p0 + d * 700, fh, 1400.0, COL_E, 0.35, 12.0)
        flash(p0, fh, 1.2, (1, 0.9, 0.8), dur=3, light=False)
    # rafale fatale : les tirs arrivent sur l'ailier gauche à F_KILL
    for b in range(5):
        fh = F_KILL - 9 + b * 2
        p0 = pursuer.pos(fh)
        hit = wing_g.pos(min(F_KILL, fh + 7))
        dur = max(2.0, min(F_KILL, fh + 7) - fh)
        bolt(p0, hit, fh, (hit - p0).length / dur * FPS, COL_E, 0.35, 12.0)
    hull_hit(wing_g, F_KILL - 4, Vector((0, -wing_g.L * 0.3, 0)), br)
    explosion(wing_g.pos(F_KILL), F_KILL, wing_g.L * 0.85, br, big=True, debris_n=20, shake=1.0)
    # quelques tirs qui frôlent le cockpit juste après
    for k in range(4):
        fh = F_KILL + 8 + k * 9
        hp = hero.pos(fh)
        fwd, right, up = form_frame(fh)
        P = hp + right * (br.choice((-1, 1)) * br.uniform(6, 14)) + up * br.uniform(2, 8)
        d = fwd
        bolt(P - d * 600, P + d * 500, fh - 600 / 1400.0 * FPS, 1400.0, COL_E, 0.5, 18.0)

    # ---------------- logo : lueur, balayage, flash du passage
    key_prop(logo, "glow", [(700, 1.2), (F_CROSS - 30, 1.4), (F_CROSS, 2.0), (811, 1.45), (900, 1.6)])
    key_prop(logo, "flash", [(F_CROSS - 8, 0.0), (F_CROSS - 1, 1.0), (F_CROSS + 2, 0.6), (F_CROSS + 10, 0.0)])
    key_prop(logo, "sweep", [(F_CROSS - 40, -0.6), (F_CROSS, 1.6), (850, -0.6), (880, 1.6)])
    key_prop(veil, "flash", [(F_CROSS - 10, 0.0), (F_CROSS + 10, 0.0)])  # voile éteint (lisait comme de la fumée)
    if halo is not None:
        key_prop(halo, "halo", [(700, 0.15), (F_CROSS, 0.3), (811, 0.03), (900, 0.045)])
    point_light("L_logo_flash", (0.8, 0.9, 1.0), [(F_CROSS - 6, 0.0), (F_CROSS, 3e5), (F_CROSS + 8, 0.0)], radius=20, loc=LOGO_C)

    # ---------------- caméras
    def rel(ship, local, f):
        return ship.matrix(f) @ Vector(local)

    # Plan 1 : sous l'amiral, la caméra recule pendant que le vaisseau passe au-dessus et s'éloigne
    zb = amiral.bb_min.z
    def s1(f):
        # dès l'image 1 : la coque de l'amiral au-dessus, la patrouille juste devant ; la caméra recule sous le ventre
        u = (f - 1) / 119.0
        y0 = amiral.bb_max.y * 0.05
        y1 = amiral.bb_min.y * 1.3
        ry = y0 + (y1 - y0) * (u * 0.75 + 0.25 * u * u)
        p = rel(amiral, (75 - 30 * u, ry, zb - 70 + 10 * u), f)
        tgt = rel(amiral, (-25, ry + 400, zb + 75 - 95 * u), f)
        return p, cam_quat(p, tgt, roll=math.radians(-7 + 5 * u))
    make_cam("S1", 1, 120, s1, lens=22.0, shake=0.5, seed=1)

    # Plan 2a : derrière P_dl, regard vers la zone d'arrivée
    def s2a(f):
        u = (f - 121) / 79.0
        p = rel(p_dl, (-160 + 20 * u, -320 + 40 * u, 75), f)
        tgt = Vector((30, 1750, 80))
        return p, cam_quat(p, tgt, roll=math.radians(3))
    make_cam("S2a", 121, 200, s2a, lens=32.0, shake=0.6, clip=(4.0, 200000.0), seed=2)

    # Plan 2b : contre-plongée sur E_dl
    def s2b(f):
        u = (f - 201) / 69.0
        base = e_dl.mover.base
        p = base.matrix(f) @ Vector((-120 + 25 * u, 240 - 25 * u, -55 + 10 * u))
        tgt = base.matrix(f) @ Vector((10, 20, 10))
        return p, cam_quat(p, tgt, roll=math.radians(-8))
    make_cam("S2b", 201, 270, s2b, lens=30.0, shake=0.7, seed=3)

    # Plan 3a : grand plan latéral de la bataille
    def s3a(f):
        u = (f - 271) / 64.0
        p = Vector((1450 - 60 * u, 380 + 70 * u, 230 - 20 * u))
        tgt = Vector((-150, 760 + 40 * u, 10))
        return p, cam_quat(p, tgt, roll=math.radians(-4))
    make_cam("S3a", 271, 335, s3a, lens=24.0, shake=0.8, seed=4)

    # Plan 3b : au ras de la coque de P_d1, tourelles en action, impacts sur le bouclier
    zt = p_d1.bb_max.z
    def s3b(f):
        u = (f - 336) / 59.0
        p = rel(p_d1, (p_d1.bb_max.x * 0.35, p_d1.bb_min.y * 0.35 + 10 * u, zt * 0.55 + 2 * u), f)
        tgt = rel(p_d1, (-p_d1.bb_max.x * 0.1, p_d1.bb_max.y + 300, zt * 0.2 - 30), f)
        return p, cam_quat(p, tgt, roll=math.radians(5))
    make_cam("S3b", 336, 395, s3b, lens=20.0, shake=1.2, clip=(0.3, 200000.0), seed=5)

    # Plan 3c : poursuite de chasseurs (P_f2 sur E_f1)
    def s3c(f):
        pf = P_f2.pos(f)
        q = P_f2.mover.pose(f - 6)[1]
        p = pf + q @ Vector((26, -48, 10))
        tgt = pf.lerp(E_f1.pos(min(f, 452)), 0.55)
        return p, cam_quat(p, tgt, roll=math.radians(-6))
    make_cam("S3c", 396, 470, s3c, lens=35.0, shake=1.0, seed=6)

    # Plan 3d : E_d1 touché par les missiles, explose et se brise
    def s3d(f):
        u = (f - 471) / 79.0
        base = e_d1.mover.base
        p = base.matrix(f) @ Vector((-300 + 50 * u, 190 - 30 * u, -110 + 20 * u))
        tgt = base.matrix(f) @ Vector((0, 0, 0))
        return p, cam_quat(p, tgt, roll=math.radians(7))
    make_cam("S3d", 471, 550, s3d, lens=38.0, shake=1.3, seed=7)

    # Plan 3e : sous le flanc de l'amiral, bordées ; la corvette E_c1 explose au loin
    def s3e(f):
        u = (f - 551) / 79.0
        p = rel(amiral, (amiral.bb_max.x + 22, amiral.bb_min.y * 0.35 + 40 * u, amiral.centre().z - 6), f)
        tgt = rel(amiral, (amiral.bb_max.x + 90, amiral.bb_max.y + 700, amiral.centre().z + 25), f)
        return p, cam_quat(p, tgt, roll=math.radians(8))
    make_cam("S3e", 551, 630, s3e, lens=20.0, shake=1.0, clip=(4.0, 200000.0), seed=8)

    # Plan 4a : caméra du tableau de bord tournée vers le pilote ; les ailiers volent derrière lui,
    # le poursuivant tire et l'ailier gauche explose dans la verrière arrière.
    pc = pilot_c if pilot_c is not None else Vector((0, hero.L * 0.1, hero.L * 0.11))
    pr = pilot_r
    def s4a(f):
        M = hero.matrix(f)
        p = M @ (pc + Vector((-1.9 * pr, 4.2 * pr, 0.6 * pr)))  # décalée : le pilote passe à gauche de l'image, l'ailier abattu reste visible à droite
        tgt = M @ (pc + Vector((-2.6 * pr, -10.0 * pr, 1.2 * pr)))  # pilote un peu à gauche : l'explosion de l'ailier se voit à droite
        up = M.to_quaternion() @ Vector((0, 0, 1))
        return p, cam_quat(p, tgt, up=up)
    make_cam("S4a", 631, 730, s4a, lens=16.0, shake=0.45, clip=(0.05, 200000.0), seed=9, follow=(hero.root, hero.matrix))

    # Plan 4b : de l'extérieur, la caméra se laisse distancer ; les deux chasseurs filent vers le logo et le traversent
    dir_logo = LOGO_C - hero.pos(731)
    dir_logo.z = 0.0
    dir_logo.normalize()
    right_logo = dir_logo.cross(ZUP).normalized()
    def s4b(f):
        hf = f if f <= 768 else 768 + 12.0 * (1.0 - math.exp(-(f - 768) / 12.0))  # suit la patrouille puis se laisse distancer
        p = hero.pos(hf) - dir_logo * 62 - right_logo * 8 + ZUP * 11
        mid = (hero.pos(f) + wing_d.pos(f)) * 0.5
        tgt = mid.lerp(LOGO_C, 0.45 * smoothstep(731, 800, f))
        return p, cam_quat(p, tgt, roll=math.radians(-4))
    make_cam("S4b", 731, 810, s4b, lens=35.0, shake=0.6, clip=(0.2, 200000.0), seed=10)

    # Plan 5 : le logo
    def s5(f):
        # poussée lente puis quasi immobile sur la dernière seconde et demie (transition vers le menu)
        dist = 400 - 50 * ease_out((f - 811) / 50.0) - 2.0 * max(0.0, f - 861) / 39.0
        p = LOGO_C + Vector((0, -dist, 4))
        return p, cam_quat(p, LOGO_C + Vector((0, 0, 2)))
    make_cam("S5", 811, 900, s5, lens=50.0, shake=0.03, seed=11)

    fix_coplanar_hulls()
    bake_cams(sc)
    setup_compositor(sc)
    print("[intro] scène construite en %.1f s ; objets : %d ; vaisseaux : %s" % (
        time.time() - t0, len(bpy.data.objects), "bibliothèque" if SHIP_LIB else "maquettes (%s)" % SHIP_LIB_ERR))
    return sc


# ------------------------------------------------------------------ rendu

def render_frames(sc, frames, folder):
    os.makedirs(folder, exist_ok=True)
    for f in frames:
        t = time.time()
        if "--skip" in argv and os.path.exists(os.path.join(folder, "f%04d.png" % f)):
            continue
        cam = cam_for(f)
        # le flou de mouvement évalue des sous-images : sans cela, les marqueurs de caméra basculent vers le plan
        # voisin aux bords d'un plan (première / dernière image floues comme un fouetté)
        for mk in sc.timeline_markers:
            mk.camera = cam
        sc.frame_set(f)
        sc.camera = cam
        sc.render.filepath = os.path.join(folder, "f%04d.png" % f)
        bpy.ops.render.render(write_still=True)
        print("[intro] image %d rendue en %.1f s" % (f, time.time() - t), flush=True)


def main():
    sc = build()
    if "--diag" in argv:
        from collections import Counter
        c = Counter(re.sub(r"[_.]?\d+$", "", o.name.split("_")[0] + "_" + (o.name.split("_")[1] if "_" in o.name else "")) for o in bpy.data.objects)
        print("[diag]", c.most_common(40))
        c2 = Counter(o.type for o in bpy.data.objects)
        print("[diag]", c2)
        ships_c = Counter(o.name.split("_")[0] + "_" + o.name.split("_")[1] for o in bpy.data.objects if o.name[:2] in ("P_", "E_"))
        print("[diag]", ships_c.most_common(30))
    if OPT_SAVE:
        os.makedirs(OPT_OUT, exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OPT_OUT, "intro.blend"))
    if OPT_STILLS:
        render_frames(sc, OPT_STILLS, os.path.join(OPT_OUT, "stills"))
    if OPT_ANIM:
        render_frames(sc, list(range(OPT_ANIM[0], OPT_ANIM[1] + 1)), os.path.join(OPT_OUT, "frames"))


if __name__ == "__main__":
    main()
