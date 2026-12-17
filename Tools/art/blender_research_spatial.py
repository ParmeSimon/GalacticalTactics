"""Illustrations des technologies spatiales (voir blender_research.py). Repère : x à droite, -y vers la caméra, z en haut."""
import math
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

import blender_research_lib as R
from blender_research_lib import Shape, glow, glass, pbr

SHIP_VIEW = (-1.0, 1.3, 0.62)
I4 = Matrix.Identity(4)


def children(root):
    return [o for o in root.children_recursive if o.type == "MESH"]


def ship(kind, view=SHIP_VIEW, thrust=0.8, power=1.1, escort=None):
    def build():
        root = R.SH.build_ship(kind, "joueur", name="V")
        root["poussee"] = thrust
        obs = children(root)
        if escort:
            for i, (k, loc, s) in enumerate(escort):
                e = R.SH.build_ship(k, "joueur", name="E%d" % i)
                e["poussee"] = thrust
                e.location, e.scale = loc, (s, s, s)
                obs += children(e)
        bpy.context.view_layer.update()
        return dict(obs=obs, view=view, power=power)
    return build


def rot(x=0, y=0, z=0):
    return Matrix.Rotation(math.radians(z), 4, "Z") @ Matrix.Rotation(math.radians(y), 4, "Y") @ Matrix.Rotation(math.radians(x), 4, "X")


def turn(obs, m):
    for o in obs:
        o.matrix_world = m @ o.matrix_world
    return obs


# ---------------------------------------------------------------- Propulseurs : échappement vers -y

def propulsion():
    """Petit moteur ionique : grille bleue, anneau magnétique, câbles."""
    M = R.palette()
    S = Shape()
    F = (0, -1, 0)
    S.lathe(M["acier"], (0, 0, 0), F, [(0, -1.5), (0.45, -1.5), (0.5, -1.4), (0.5, -1.05), (0.95, -0.8), (1.05, -0.7), (1.05, 0.55)], seg=72)
    S.lathe(M["blanc"], (0, 0, 0), F, [(1.06, -0.55), (1.12, -0.5), (1.12, 0.1), (1.06, 0.15)], seg=72)
    S.lathe(M["cuivre"], (0, 0, 0), F, [(1.06, 0.2), (1.2, 0.24), (1.2, 0.44), (1.06, 0.48)], seg=72)
    S.lathe(M["canon"], (0, 0, 0), F, [(1.05, 0.5), (1.3, 0.55), (1.34, 0.65), (1.3, 0.8), (1.02, 0.84), (0.98, 0.7)], seg=72)
    S.bolts(M["acier"], (0, -0.8, 0), F, 1.16, 12, r=0.05, h=0.05)
    S.cyl(glow("grille_ion", (0.05, 0.42, 1.0), 5), (0, -0.62, 0), (0, -0.66, 0), 0.99, seg=72)
    for i in range(-5, 6):
        for j in range(-6, 7):
            x, z = i * 0.19 + (j % 2) * 0.095, j * 0.165
            if math.hypot(x, z) < 0.9:
                S.torus(M["sombre"], (x, -0.7, z), F, 0.085, 0.022, seg=14, seg2=6)
    S.lathe(R.plume("plume_ion", (0.03, 0.3, 1.0), (0.45, 0.85, 1.0), 3.0, y0=-0.7, y1=-3.2, power=1.6), (0, -0.7, 0), F, [(0.94, 0), (0.8, 1.2), (0.45, 2.5), (0.0, 2.5)], seg=64)
    for a in (40, 160, 280):
        c, s = math.cos(math.radians(a)), math.sin(math.radians(a))
        S.tube(M["noir"], [(0.5 * c, 1.2, 0.5 * s), (0.95 * c, 1.15, 0.95 * s), (1.22 * c, 0.6, 1.22 * s), (1.2 * c, -0.25, 1.2 * s)], 0.06)
    S.box(M["bleu"], (0, 0.35, 1.2), (0.6, 0.9, 0.26))
    S.box(M["cyan"], (0, 0.1, 1.34), (0.3, 0.12, 0.02))
    pts = [Vector((0, -1.6, 0))]
    obs = turn(S.build(0.02), rot(z=-8, x=-10))
    return dict(obs=obs, pts=R.points(obs) + [rot(z=-8, x=-10) @ p for p in pts])


def booster(S, M, y0=0.0, flame=True):
    F = (0, -1, 0)
    S.lathe(M["blanc"], (0, y0, 0), F, [(0, -1.95), (0.16, -1.88), (0.4, -1.5), (0.52, -1.0), (0.55, -0.6), (0.55, 0.7), (0.5, 0.8)], seg=56)
    S.lathe(M["bleu"], (0, y0, 0), F, [(0.553, -0.5), (0.575, -0.48), (0.575, -0.15), (0.553, -0.13)], seg=56)
    S.lathe(M["canon"], (0, y0, 0), F, [(0.5, 0.7), (0.4, 0.84), (0.34, 0.92), (0.46, 1.2), (0.6, 1.55), (0.56, 1.55), (0.42, 1.2), (0.3, 0.95), (0, 0.95)], seg=56)
    S.lathe(M["cuivre"], (0, y0, 0), F, [(0.4, 1.0), (0.5, 1.05), (0.53, 1.15), (0.46, 1.18)], seg=56)
    S.cyl(glow("foyer_aux", (1.0, 0.45, 0.12), 12), (0, y0 - 0.98, 0), (0, y0 - 1.0, 0), 0.3)
    S.lathe(R.plume("plume_aux", (1.0, 0.25, 0.04), (1.0, 0.85, 0.5), 4.0, y0=-1.3, y1=-3.1, power=1.4), (0, y0 - 1.1, 0), F, [(0.36, 0), (0.48, 0.5), (0.36, 1.2), (0, 2.0)], seg=48)


def propaux():
    """Deux propulseurs d'appoint jumelés sur un pylône."""
    M = R.palette()
    S = Shape()
    for s in (-1, 1):
        S.xf = Matrix.Translation((s * 0.82, 0, 0))
        booster(S, M)
        S.xf = I4
    S.box(M["sombre"], (0, 0.2, 0), (1.0, 1.1, 0.3))
    S.box(M["acier"], (0, 0.35, 0.36), (0.5, 1.5, 0.5))
    S.box(M["jaune"], (0, -0.42, 0.36), (0.52, 0.12, 0.52))
    S.tube(M["noir"], [(-0.5, -0.3, 0.42), (-0.2, -0.5, 0.62), (0.2, -0.5, 0.62), (0.5, -0.3, 0.42)], 0.06)
    m = rot(z=-8, x=-10)
    obs = turn(S.build(0.02), m)
    return dict(obs=obs, pts=R.points(obs) + [m @ Vector((0, -2.1, 0))])


def propplasma():
    """Grand moteur à plasma : tuyère en cloche, bobines de cuivre, jet violet."""
    M = R.palette()
    S = Shape()
    F = (0, -1, 0)
    S.lathe(M["acier"], (0, 0, 0), F, [(0, -2.3), (0.7, -2.3), (0.85, -2.15), (0.85, -1.5), (0.66, -1.35), (0.66, 0.0), (0.6, 0.1)], seg=72)
    for i in range(6):
        y = -1.2 + i * 0.24
        S.torus(M["cuivre"], (0, -y, 0), F, 0.8, 0.1, seg2=14)
    for a in range(0, 360, 60):
        c, s = math.cos(math.radians(a)), math.sin(math.radians(a))
        S.box(M["blanc"], (0.98 * c, 0.6, 0.98 * s), (0.16, 1.7, 0.26), ry=-a)
    S.lathe(M["canon"], (0, 0, 0), F, [(0.62, 0.05), (0.75, 0.15), (0.95, 0.45), (1.2, 0.95), (1.42, 1.5), (1.46, 1.5), (1.46, 1.58), (1.36, 1.58), (1.12, 1.0), (0.85, 0.45), (0.55, 0.12)], seg=96)
    for d, r in ((0.45, 0.99), (0.8, 1.17), (1.15, 1.32)):
        S.torus(M["laiton"], (0, -d, 0), F, r, 0.055, seg2=12)
    S.cyl(glow("foyer_plasma", (0.6, 0.12, 1.0), 6), (0, -0.14, 0), (0, -0.16, 0), 0.6, seg=64)
    S.lathe(R.plume("plume_plasma", (0.42, 0.06, 1.0), (0.75, 0.25, 1.0), 2.0, y0=-0.4, y1=-3.9, power=1.2), (0, -0.3, 0), F, [(0.66, 0), (1.05, 0.9), (1.15, 1.6), (0.8, 2.7), (0, 3.7)], seg=64)
    S.lathe(R.plume("plume_plasma2", (1.0, 0.5, 1.0), (1.0, 0.7, 1.0), 3.5, y0=-0.4, y1=-2.8, power=1.0), (0, -0.3, 0), F, [(0.3, 0), (0.4, 1.0), (0, 2.4)], seg=48)
    for a in (35, 145, 270):
        c, s = math.cos(math.radians(a)), math.sin(math.radians(a))
        S.tube(M["noir"], [(0.8 * c, 1.9, 0.8 * s), (1.2 * c, 1.6, 1.2 * s), (1.25 * c, 0.4, 1.25 * s), (1.05 * c, -0.4, 1.05 * s)], 0.07)
    m = rot(z=-8, x=-10)
    obs = turn(S.build(0.02), m)
    return dict(obs=obs, pts=R.points(obs) + [m @ Vector((0, -2.7, 0))])


def hyperprop():
    """Hyperpropulseur : couronne géante, segments mobiles, vortex au centre."""
    M = R.palette()
    S = Shape()
    F = (0, -1, 0)
    S.lathe(M["canon"], (0, 0, 0), F, [(1.75, -0.5), (2.3, -0.55), (2.45, -0.4), (2.45, 0.4), (2.3, 0.55), (1.75, 0.5), (1.62, 0.3), (1.62, -0.3), (1.75, -0.5)], seg=96)
    S.lathe(glow("anneau_hyper", (0.14, 0.5, 1.0), 9), (0, 0, 0), F, [(1.72, 0.51), (1.8, 0.535)], seg=96)
    S.lathe(M["or"], (0, 0, 0), F, [(1.9, 0.52), (1.94, 0.6), (2.04, 0.6), (2.08, 0.53)], seg=96)
    for i in range(12):
        S.xf = Matrix.Rotation(math.radians(i * 30), 4, "Y")
        S.prism(M["blanc"], [(-0.42, 2.36), (0.42, 2.36), (0.34, 2.75), (-0.34, 2.75)], -0.42, 0.42, plane="xz")
        S.box(M["cyan"], (0, -0.44, 2.56), (0.36, 0.03, 0.07))
        if i % 3 == 0:
            S.prism(M["acier"], [(-0.2, 2.7), (0.2, 2.7), (0.1, 3.25), (-0.1, 3.25)], -0.3, 0.3, plane="xz")
            S.box(M["or"], (0, -0.31, 2.95), (0.1, 0.03, 0.36))
    S.xf = I4
    # Vortex : spirale de filaments qui plonge vers le coeur.
    vm = glow("filament_champ", (0.16, 0.5, 1.0), 5)
    vw = glow("filament2_champ", (0.75, 0.92, 1.0), 9)
    for i in range(22):
        pts = []
        for k in range(15):
            t = k / 14
            r = 1.6 * (1 - t) ** 0.8 + 0.12
            a = 2 * math.pi * i / 22 + t * 2.9
            pts.append((r * math.cos(a), 0.15 + t * 1.5, r * math.sin(a)))
        S.tube(vw if i % 4 == 0 else vm, pts, 0.03 if i % 4 else 0.04, seg=8, smooth=False)
    S.lathe(R.plume("plume_hyper", (0.03, 0.14, 0.7), (0.3, 0.6, 1.0), 2.2, y0=0.2, y1=2.6, power=0.5), (0, 0, 0), F, [(1.62, -0.2), (1.0, -0.8), (0.4, -1.5)], seg=64)
    S.sphere(glow("coeur_hyper", (0.8, 0.94, 1.0), 25), (0, 1.5, 0), 0.34)
    return dict(obs=turn(S.build(0.02), rot(z=-20, x=-4)), view=(0.35, -1.3, 0.3))


# ---------------------------------------------------------------- Missiles : pointe vers +z, puis inclinés

def fins(S, m, n, r, z0, z1, out, a0=45, th=0.05, sweep=0.35):
    for i in range(n):
        S.xf = Matrix.Rotation(math.radians(a0 + i * 360 / n), 4, "Z")
        S.prism(m, [(r * 0.9, z0), (r + out, z0 - sweep * 0.3), (r + out, z0 + (z1 - z0) * 0.45), (r * 0.9, z1)], -th / 2, th / 2, plane="xz")
    S.xf = I4


MISSILE = rot(y=48, z=0) @ rot(z=20)


def missiles():
    M = R.palette()
    S = Shape()
    U = (0, 0, 1)
    S.lathe(M["blanc"], (0, 0, 0), U, [(0.42, -2.0), (0.42, 1.2)], seg=64)
    S.lathe(M["rouge"], (0, 0, 0), U, [(0.42, 1.2), (0.43, 1.2), (0.43, 1.42), (0.42, 1.42)], seg=64)
    S.lathe(M["canon"], (0, 0, 0), U, [(0.42, 1.42), (0.39, 1.8), (0.3, 2.2), (0.16, 2.52), (0.0, 2.66)], seg=64)
    for z in (-1.1, 0.1):
        S.lathe(M["acier"], (0, 0, 0), U, [(0.42, z), (0.44, z + 0.02), (0.44, z + 0.1), (0.42, z + 0.12)], seg=64)
    S.box(M["jaune"], (0, -0.41, 0.6), (0.2, 0.04, 0.5))
    S.lathe(M["sombre"], (0, 0, 0), U, [(0, -1.95), (0.3, -1.95), (0.36, -2.3), (0.4, -2.3), (0.42, -1.98)], seg=64)
    fins(S, M["rouge"], 4, 0.42, -1.95, -0.95, 0.55)
    fins(S, M["acier"], 4, 0.42, 0.55, 1.0, 0.28)
    S.cyl(glow("foyer_mis", (1.0, 0.5, 0.15), 14), (0, 0, -2.0), (0, 0, -2.02), 0.28)
    S.lathe(R.plume("plume_mis", (1.0, 0.22, 0.03), (1.0, 0.85, 0.5), 5.0, axis=2, y0=-2.2, y1=-4.0, power=1.2), (0, 0, -2.15), (0, 0, -1), [(0.3, 0), (0.4, 0.4), (0.26, 1.1), (0, 1.9)], seg=48)
    obs = turn(S.build(0.012), MISSILE)
    return dict(obs=obs, view=(0, -1.3, 0.3), pts=R.points(obs) + [MISSILE @ Vector((0, 0, -3.2))])


def torpilles():
    """Torpille lourde : corps épais, hublot de charge à protons, anneaux, hélice de guidage carénée."""
    M = R.palette()
    S = Shape()
    U = (0, 0, 1)
    S.lathe(M["canon"], (0, 0, 0), U, [(0.45, -2.1), (0.66, -1.5), (0.7, -1.0), (0.7, 0.2)], seg=72)
    S.lathe(M["bleu"], (0, 0, 0), U, [(0.7, -0.75), (0.725, -0.73), (0.725, -0.2), (0.7, -0.18)], seg=72)
    S.lathe(M["acier"], (0, 0, 0), U, [(0.7, 0.2), (0.78, 0.24), (0.78, 0.4), (0.62, 0.44)], seg=72)
    S.lathe(glow("protons", (0.05, 0.55, 1.0), 7), (0, 0, 0), U, [(0.44, 0.4), (0.44, 1.2)], seg=48)
    for i in range(10):
        a = 2 * math.pi * i / 10
        S.cyl(M["acier"], (0.64 * math.cos(a), 0.64 * math.sin(a), 0.4), (0.64 * math.cos(a), 0.64 * math.sin(a), 1.2), 0.055)
    for z in (0.67, 0.93):
        S.torus(M["cuivre"], (0, 0, z), U, 0.62, 0.05, seg2=12)
    S.lathe(M["acier"], (0, 0, 0), U, [(0.62, 1.16), (0.78, 1.2), (0.78, 1.36), (0.7, 1.4)], seg=72)
    S.lathe(M["blanc"], (0, 0, 0), U, [(0.7, 1.4), (0.68, 1.75), (0.58, 2.1), (0.36, 2.38), (0.0, 2.5)], seg=72)
    S.lathe(M["jaune"], (0, 0, 0), U, [(0.705, 1.45), (0.715, 1.47), (0.712, 1.58), (0.7, 1.6)], seg=72)
    fins(S, M["bleu"], 4, 0.6, -2.2, -1.1, 0.42, th=0.08, sweep=0.2)
    S.lathe(M["canon"], (0, 0, 0), U, [(0.98, -2.45), (1.05, -2.4), (1.05, -1.95), (0.98, -1.9), (0.95, -2.2), (0.98, -2.45)], seg=72)
    S.cyl(glow("foyer_torp", (0.12, 0.62, 1.0), 12), (0, 0, -2.08), (0, 0, -2.14), 0.4)
    S.lathe(R.plume("plume_torp", (0.03, 0.32, 1.0), (0.6, 0.9, 1.0), 4.0, axis=2, y0=-2.2, y1=-3.9, power=1.2), (0, 0, -2.2), (0, 0, -1), [(0.42, 0), (0.5, 0.4), (0.3, 1.1), (0, 1.7)], seg=48)
    obs = turn(S.build(0.015), MISSILE)
    return dict(obs=obs, view=(0, -1.3, 0.3), pts=R.points(obs) + [MISSILE @ Vector((0, 0, -3.0))])


def antimatiere():
    """Missile à charge d'antimatière : sphère confinée dans une cage dorée au milieu du corps."""
    M = R.palette()
    S = Shape()
    U = (0, 0, 1)
    S.lathe(M["sombre"], (0, 0, 0), U, [(0.5, -2.4), (0.62, -2.0), (0.62, -0.95), (0.8, -0.8), (0.84, -0.6), (0.5, -0.5), (0, -0.5)], seg=72)
    S.lathe(M["sombre"], (0, 0, 0), U, [(0, 1.2), (0.5, 1.2), (0.84, 1.3), (0.8, 1.5), (0.62, 1.62), (0.58, 1.95), (0.42, 2.4), (0.2, 2.75), (0.0, 2.88)], seg=72)
    for z in (-1.75, -1.45, -1.15):
        S.lathe(M["violet"], (0, 0, 0), U, [(0.622, z), (0.63, z + 0.02), (0.63, z + 0.06), (0.622, z + 0.08)], seg=72)
    S.lathe(M["or"], (0, 0, 0), U, [(0.62, 1.64), (0.66, 1.67), (0.65, 1.8), (0.6, 1.83)], seg=72)
    c = (0, 0, 0.35)
    S.sphere(glow("antim", (0.9, 0.75, 1.0), 22), c, 0.3)
    S.sphere(glass("champ_antim", (0.5, 0.12, 1.0), alpha=0.12, rim=0.75, emit=5.0), c, 0.6)
    for i in range(6):
        S.torus(M["or"], c, (math.cos(i * math.pi / 6), math.sin(i * math.pi / 6), 0), 0.93, 0.05, seg2=10)
    S.torus(M["or"], c, U, 0.93, 0.075, seg2=12)
    for i in range(6):
        S.sphere(M["acier"], (0.97 * math.cos(i * math.pi / 3), 0.97 * math.sin(i * math.pi / 3), 0.35), 0.13)
    fins(S, M["acier"], 4, 0.6, -2.4, -0.9, 0.62, th=0.07)
    fins(S, M["or"], 4, 0.64, -2.3, -1.7, 0.62, th=0.085)
    S.cyl(glow("foyer_anti", (0.7, 0.3, 1.0), 14), (0, 0, -2.38), (0, 0, -2.44), 0.44)
    S.lathe(R.plume("plume_anti", (0.4, 0.05, 1.0), (0.95, 0.75, 1.0), 5.0, axis=2, y0=-2.5, y1=-4.4, power=1.2), (0, 0, -2.5), (0, 0, -1), [(0.45, 0), (0.56, 0.5), (0.34, 1.2), (0, 1.9)], seg=48)
    obs = turn(S.build(0.015), MISSILE)
    return dict(obs=obs, view=(0, -1.3, 0.3), pts=R.points(obs) + [MISSILE @ Vector((0, 0, -3.4))])


# ---------------------------------------------------------------- Boucliers : panneaux hexagonaux

def hexes(S, m, c, r, keep, sub=3, gap=0.9, edge=None):
    """Panneaux hexagonaux d'une sphère géodésique (dual d'une icosphère) ; keep(direction) choisit les panneaux."""
    b = bmesh.new()
    bmesh.ops.create_icosphere(b, subdivisions=sub, radius=1.0)
    b.verts.ensure_lookup_table()
    c = Vector(c)
    for v in b.verts:
        d = v.co.normalized()
        if not keep(d):
            continue
        t = d.orthogonal().normalized()
        o = d.cross(t)
        pts = sorted((f.calc_center_median().normalized() for f in v.link_faces), key=lambda p: math.atan2(p.dot(o), p.dot(t)))
        mid = sum(pts, Vector()) / len(pts)
        ring = [c + (mid + (p - mid) * gap).normalized() * r for p in pts]
        S.mesh(m, ring, [tuple(range(len(ring)))])
        if edge is not None:
            S.tube(edge, ring + [ring[0]], 0.011 * r, seg=6, smooth=False)
    b.free()


def emitter(S, M, accent):
    """Générateur de champ : socle, bobines et tête émettrice (axe z)."""
    S.lathe(M["sombre"], (0, 0, 0), (0, 0, 1), [(0, 0), (0.95, 0), (0.95, 0.16), (0.8, 0.28), (0.62, 0.32), (0.55, 0.5), (0, 0.5)], seg=8)
    S.lathe(M["acier"], (0, 0, 0), (0, 0, 1), [(0.5, 0.5), (0.42, 0.62), (0.36, 1.3), (0.48, 1.42), (0.48, 1.5), (0.3, 1.56), (0, 1.56)], seg=48)
    for i in range(4):
        S.torus(M["cuivre"], (0, 0, 0.72 + i * 0.16), (0, 0, 1), 0.44, 0.065, seg2=12)
    S.sphere(accent, (0, 0, 1.74), 0.24)
    for i in range(3):
        S.xf = Matrix.Rotation(math.radians(120 * i + 30), 4, "Z")
        S.tube(M["or"], [(0.42, 0, 1.45), (0.5, 0, 1.75), (0.36, 0, 2.05)], 0.05)
        S.box(M["blanc"], (0.72, 0, 0.42), (0.3, 0.34, 0.34))
    S.xf = I4


def deflecteurs():
    M = R.palette()
    S = Shape()
    emitter(S, M, M["cyan"])
    d0 = Vector((-0.62, -0.8, 0.12)).normalized()
    hexes(S, glass("verre_def", (0.12, 0.5, 1.0), alpha=0.22, rim=0.7, emit=1.0), (0.5, 0.35, 1.1), 2.35, lambda d: d.dot(d0) > 0.8,
          edge=glow("bord_def", (0.2, 0.62, 1.0), 4.5))
    return dict(obs=S.build(0.02), view=(0.55, -1.3, 0.35))


def champs():
    M = R.palette()
    S = Shape()
    S.lathe(M["pierre"], (0, 0, -0.2), (0, 0, 1), [(0, 0), (2.5, 0), (2.5, 0.12), (2.35, 0.2), (0, 0.2)], seg=96)
    S.torus(M["acier"], (0, 0, 0.02), (0, 0, 1), 2.28, 0.09)
    S.torus(M["cyan"], (0, 0, 0.1), (0, 0, 1), 2.28, 0.03, seg2=8)
    emitter(S, M, M["cyan"])
    hexes(S, glass("verre_champs", (0.12, 0.5, 1.0), alpha=0.02, rim=0.4, emit=0.5), (0, 0, 0), 2.28, lambda d: d.z > 0.06,
          edge=glow("bord_champs", (0.2, 0.62, 1.0), 2.6))
    return dict(obs=S.build(0.02), view=(0.5, -1.3, 0.45))


def quantique():
    M = R.palette()
    S = Shape()
    c = (0, 0, 0)
    S.sphere(glow("noyau_q", (0.95, 0.8, 1.0), 16), c, 0.3)
    S.sphere(glass("champ_q", (0.5, 0.2, 1.0), alpha=0.08, rim=0.7, emit=3.0), c, 0.55)
    for ax, r in (((1, 0.2, 0.3), 0.85), ((0.1, 1, 0.5), 1.02), ((0.3, -0.5, 1), 1.2)):
        S.torus(M["or"], c, ax, r, 0.06, seg2=12)
        S.torus(M["acier"], c, ax, r + 0.08, 0.035, seg2=8)
    hexes(S, glass("verre_q1", (0.45, 0.2, 1.0), alpha=0.04, rim=0.45, emit=0.8), c, 1.62, lambda d: d.y > -0.35, sub=2,
          edge=glow("bord_q1", (0.5, 0.25, 1.0), 3.0))
    hexes(S, glass("verre_q2", (0.12, 0.5, 1.0), alpha=0.04, rim=0.6, emit=1.0), c, 2.3, lambda d: True, sub=3, gap=0.88,
          edge=glow("bord_q2", (0.25, 0.65, 1.0), 2.2))
    for s in (-1, 1):
        S.lathe(M["or"], (0, 0, s * 2.2), (0, 0, s), [(0.62, 0), (0.7, 0.08), (0.62, 0.2), (0.3, 0.3), (0, 0.32)], seg=48)
        S.sphere(M["cyan"], (0, 0, s * 2.52), 0.12)
    return dict(obs=S.build(0.015), view=(0.4, -1.3, 0.4))


# ---------------------------------------------------------------- Modules

def reticle(S, m, r, thin=0.03):
    """Réticule dans le plan xz."""
    F = (0, -1, 0)
    S.torus(m, (0, 0, 0), F, r, thin, seg2=8)
    for i in range(4):
        S.torus(m, (0, 0, 0), F, r * 0.62, thin * 0.8, seg=16, seg2=8, a0=i * 90 + 18, a1=i * 90 + 72)
    for a in range(4):
        S.xf = S.xf @ Matrix.Rotation(math.radians(90), 4, "Y")
        S.box(m, (0, 0, r * 0.88), (thin * 1.6, thin * 1.6, r * 0.62))
    S.sphere(m, (0, 0, 0), thin * 1.9, seg=16)


def visee():
    """Calculateur de tir : boîtier blindé et projection d'un vaisseau ennemi dans le viseur."""
    M = R.palette()
    S = Shape()
    S.prism(M["canon"], [(-1.7, -0.9), (1.7, -0.9), (1.9, -0.5), (1.9, 0.8), (1.6, 1.0), (-1.6, 1.0), (-1.9, 0.8), (-1.9, -0.5)], 0, 0.62)
    S.prism(M["blanc"], [(-1.5, -0.72), (1.5, -0.72), (1.65, -0.4), (1.65, 0.65), (1.4, 0.82), (-1.4, 0.82), (-1.65, 0.65), (-1.65, -0.4)], 0.6, 0.74)
    S.lathe(M["sombre"], (0, 0, 0.7), (0, 0, 1), [(0.95, 0), (0.9, 0.2), (0.7, 0.24), (0.62, 0.1), (0, 0.1)], seg=64)
    S.cyl(glow("proj", (0.1, 0.65, 1.0), 6), (0, 0, 0.78), (0, 0, 0.82), 0.6)
    for x in (-1.35, 1.35):
        for i in range(4):
            S.box(M["cyan"] if i < 3 else M["rougelum"], (x, -0.42 + i * 0.24, 0.75), (0.3, 0.1, 0.03))
    for i in range(9):
        S.box(M["sombre"], (-1.2 + i * 0.3, -0.92, 0.32), (0.14, 0.06, 0.34))
    S.lathe(R.plume("plume_holo", (0.03, 0.3, 0.9), (0.2, 0.7, 1.0), 1.0, axis=2, y0=0.8, y1=2.6, power=1.2), (0, 0, 0.8), (0, 0, 1), [(0.55, 0), (1.35, 1.7)], seg=48)
    holo = glow("holo", (0.16, 0.66, 1.0), 5)
    S.xf = Matrix.Translation((0, -0.1, 2.5))
    reticle(S, holo, 1.45, 0.045)
    S.xf = I4
    obs = S.build(0.025)
    r = R.SH.build_ship("chasseur", "ennemi", name="Cible")
    r.scale = (0.2,) * 3
    cible = glass("champ_cible", (1.0, 0.06, 0.03), alpha=0.45, rim=1.0, emit=3.5)
    for o in children(r):
        for sl in o.material_slots:
            sl.material = cible
    r.location = (0, 0.1, 2.5)
    r.rotation_euler = (math.radians(24), math.radians(18), math.radians(205))
    bpy.context.view_layer.update()
    return dict(obs=obs, view=(0.3, -1.3, 0.35))


def furtivite():
    """Chasseur qui s'efface : le montage fond le rendu normal dans une version spectrale."""
    o = ship("chasseur", thrust=0.3)()

    def ghost(sc):
        for l in bpy.data.objects:
            if l.type == "LIGHT":
                l.hide_render = True
        sc.view_settings.view_transform = "AgX"
        m = bpy.data.materials.new("spectre")
        if m.node_tree is None:
            m.use_nodes = True
        nt = m.node_tree
        nt.nodes.clear()
        N, L = nt.nodes.new, nt.links.new
        out, mx, tr, em, lw = (N(n) for n in ("ShaderNodeOutputMaterial", "ShaderNodeMixShader", "ShaderNodeBsdfTransparent", "ShaderNodeEmission", "ShaderNodeLayerWeight"))
        lw.inputs["Blend"].default_value = 0.22
        em.inputs["Color"].default_value = (0.25, 0.5, 1.0, 1)
        em.inputs["Strength"].default_value = 1.6
        L(lw.outputs["Facing"], mx.inputs[0])
        L(tr.outputs[0], mx.inputs[1])
        L(em.outputs[0], mx.inputs[2])
        L(mx.outputs[0], out.inputs["Surface"])
        bpy.context.view_layer.material_override = m
        sc.cycles.samples = 64
    o["ghost"] = ghost
    return o


def soute():
    """Soute ouverte : arche de coque, rampe et blindé prêt à débarquer."""
    import blender_tanks as T
    import blender_kit as K
    M = R.palette()
    K._mats.clear()
    tank = T.blinde_leger(T.materials())
    S = Shape()
    L, w, h = 9.5, 2.9, 4.3

    def sec(g):
        return [(-w - g, 0), (-w - g, h * 0.62), (-w * 0.62 - g * 0.5, h + g), (w * 0.62 + g * 0.5, h + g), (w + g, h * 0.62), (w + g, 0)]
    for i in range(5):            # arceaux
        y = -L / 2 + 0.3 + i * (L - 0.6) / 4
        o, n = sec(0.55), sec(0.0)
        vs = [(x, y + d, z) for d in (-0.28, 0.28) for p in (o, n) for x, z in p]
        fs = []
        for k in range(5):
            fs += [(k, 6 + k, 7 + k, k + 1), (12 + k, 13 + k, 19 + k, 18 + k), (k, k + 1, 13 + k, 12 + k), (6 + k, 18 + k, 19 + k, 7 + k)]
        S.mesh(M["blanc"] if i % 4 == 0 else M["acier"], vs, fs)
    o = sec(0.3)
    vs = [(x, y, z) for y in (-L / 2 + 0.3, L / 2 - 0.3) for x, z in o]
    S.mesh(M["canon"], vs, [(k, k + 1, 7 + k, 6 + k) for k in range(5)])
    S.box(M["sombre"], (0, 0, -0.2), (2 * w + 1.2, L, 0.4))
    for x in (-1.25, 1.25):
        S.box(M["jaune"], (x * 1.75, 0.2, 0.02), (0.12, L, 0.03))
    S.mesh(M["canon"], [(-w, L / 2, 0), (w, L / 2, 0), (w * 0.95, L / 2 + 3.4, -1.1), (-w * 0.95, L / 2 + 3.4, -1.1), (-w, L / 2, -0.35), (w, L / 2, -0.35), (w * 0.95, L / 2 + 3.4, -1.3), (-w * 0.95, L / 2 + 3.4, -1.3)],
           [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (3, 7, 6, 2), (0, 4, 7, 3), (1, 2, 6, 5)])
    for i in range(7):
        S.box(M["acier"], (0, L / 2 + 0.35 + i * 0.45, -0.1 - i * 0.145), (2 * w * 0.9, 0.08, 0.08), rx=-18)
    for s in (-1, 1):
        S.cyl(M["chrome"], (s * 2.8, L / 2 - 0.1, 2.0), (s * 2.7, L / 2 + 2.2, -0.65), 0.09)
        for i in range(4):
            S.box(M["blanclum"], (s * 1.8, -L / 2 + 1.4 + i * 2.2, h * 0.98 - 0.05), (0.2, 1.1, 0.08), ry=s * 35)
    S.box(M["feu"], (0, -L / 2 + 0.35, 2.4), (3.6, 0.05, 0.3))
    for ob in tank:
        ob.location.y += 2.2
    tl = [o for o in tank if o.name.startswith("tourelle")][0]
    tl.rotation_euler = (0, 0, math.radians(14))
    obs = S.build(0.05)
    bpy.context.view_layer.update()
    return dict(obs=obs + tank, view=(-0.62, 1.3, 0.42), power=1.25)


def bot(S, M, p, yaw, s=0.5):
    """Nano-robot réparateur à pattes."""
    S.xf = Matrix.Translation(Vector(p)) @ Matrix.Rotation(math.radians(yaw), 4, "Z") @ Matrix.Scale(s, 4)
    S.sphere(M["orange"], (0, 0, 0.5), 0.42, s=(1, 1.25, 0.7))
    S.sphere(M["sombre"], (0, -0.42, 0.5), 0.2)
    S.sphere(M["cyan"], (0, -0.55, 0.52), 0.1)
    for q in (-1, 1):
        for i in range(3):
            y = -0.35 + i * 0.35
            S.tube(M["acier"], [(q * 0.3, y, 0.5), (q * 0.72, y * 1.4, 0.82), (q * 0.95, y * 1.8, 0.0)], 0.05, smooth=False)
    S.cyl(M["cuivre"], (0, -0.5, 0.4), (0, -0.85, 0.12), 0.05, 0.02)
    out = S.xf @ Vector((0, -0.88, 0.1))
    S.xf = I4
    return out


def nanorep():
    """Brèche de coque refermée par un essaim de petits robots soudeurs."""
    import blender_research_urbain as U
    M = R.palette()
    rnd = random.Random(11)
    S = Shape()
    for i in range(4):
        for j in range(4):
            if (i, j) in ((1, 1), (1, 2), (2, 1), (2, 2)):
                continue
            S.box(M["blanc"] if (i + j) % 3 else M["bleu"], (-2.1 + i * 1.4, -2.1 + j * 1.4, 0), (1.36, 1.36, 0.2))
    S.box(M["sombre"], (0, 0, -0.35), (5.6, 5.6, 0.3))
    for i in range(6):
        S.tube(M["cuivre" if i % 2 else "noir"], [(-1.6, -1.1 + i * 0.45, -0.12), (0, -1.2 + i * 0.47, -0.05), (1.6, -1.1 + i * 0.45, -0.12)], 0.07)
    # Bord déchiqueté de la brèche, encore chaud.
    n = 26
    R0 = [1.15 + rnd.uniform(-0.28, 0.2) for _ in range(n)]
    sq = []
    for k in range(n):
        a = 2 * math.pi * k / n
        m = 1.42 / max(abs(math.cos(a)), abs(math.sin(a)))
        sq.append((a, R0[k], m))
    for k in range(n):
        a0, r0, m0 = sq[k]
        a1, r1, m1 = sq[(k + 1) % n]
        q = [(m0 * math.cos(a0), m0 * math.sin(a0)), (r0 * math.cos(a0), r0 * math.sin(a0)), (r1 * math.cos(a1), r1 * math.sin(a1)), (m1 * math.cos(a1), m1 * math.sin(a1))]
        S.prism(M["blanc"], q, -0.1, 0.1)
        S.tube(M["ambre"], [(*q[1], 0.06), (*q[2], 0.06)], 0.035, seg=8, smooth=False)
    for x, y in ((-0.35, 0.25), (0.3, -0.3)):      # plaques déjà posées
        S.lathe(M["acier"], (x, y, -0.04), (0, 0, 1), [(0, 0.1), (0.42, 0.1), (0.46, 0.05), (0.46, 0)], seg=6)
    for p, yaw in (((-1.65, -0.55, 0.1), 70), ((1.8, -0.2, 0.1), -80), ((0.0, 1.8, 0.1), 5)):
        t = bot(S, M, p, yaw, 1.15)
        U.sparks(S, M, t, 22, 0.7, rnd)
    return dict(obs=S.build(0.025), view=(0.6, -1.3, 0.95))


# ---------------------------------------------------------------- Radars

def dish(S, M, R0, depth, mat="blanc", ribs=12, horn="cyan", gold=False):
    """Parabole tournée vers +z (repère courant)."""
    base = S.xf.copy()
    prof = [(R0 * k / 14, depth * (k / 14) ** 2) for k in range(15)]
    back = [(r, z - 0.07 * R0 ** 0.5) for r, z in prof]
    S.lathe(M[mat], (0, 0, 0), (0, 0, 1), prof + [(R0 * 1.02, depth + 0.01), (R0 * 1.02, depth - 0.07)] + back[::-1], seg=96)
    S.torus(M["or" if gold else "acier"], (0, 0, depth), (0, 0, 1), R0 * 1.01, 0.03 * R0, seg2=12)
    for i in range(ribs):
        S.xf = base @ Matrix.Rotation(2 * math.pi * i / ribs, 4, "Z")
        S.tube(M["acier"], [(prof[k][0], 0, prof[k][1] - 0.1 * R0 ** 0.5) for k in (2, 6, 10, 14)], 0.022 * R0)
        S.box(M["sombre"], (R0 * 0.55, 0, depth * 0.3 + 0.012), (R0 * 0.86, 0.008 * R0, 0.01), ry=-math.degrees(math.atan2(depth, R0)) * 1.0)
    S.xf = base
    f = depth * 1.15 + R0 * 0.42
    for i in range(3):
        a = 2 * math.pi * i / 3 + 0.5
        S.cyl(M["acier"], (R0 * 0.82 * math.cos(a), R0 * 0.82 * math.sin(a), depth * 0.67), (0, 0, f), 0.02 * R0)
    S.cyl(M["canon"], (0, 0, f - 0.12 * R0), (0, 0, f + 0.1 * R0), 0.09 * R0, 0.06 * R0)
    S.sphere(M[horn], (0, 0, f - 0.15 * R0), 0.07 * R0)
    S.lathe(M["canon"], (0, 0, -0.02), (0, 0, -1), [(0.34 * R0, 0), (0.3 * R0, 0.18 * R0), (0.16 * R0, 0.3 * R0), (0, 0.3 * R0)], seg=40)


def fork(S, M, z, w, h, t=0.2):
    for s in (-1, 1):
        S.prism(M["blanc"], [(-t * 1.6, z), (t * 1.6, z), (t, z + h), (-t, z + h)], s * w - t / 2, s * w + t / 2, plane="yz")
        S.cyl(M["canon"], (s * (w - t), 0, z + h * 0.92), (s * (w + t), 0, z + h * 0.92), t * 1.15)


AIM = rot(x=52)


def radar2():
    M = R.palette()
    S = Shape()
    S.lathe(M["sombre"], (0, 0, 0), (0, 0, 1), [(0, 0), (0.95, 0), (0.95, 0.14), (0.6, 0.26), (0.5, 0.9), (0.62, 1.0), (0, 1.0)], seg=48)
    fork(S, M, 0.95, 0.62, 1.0, 0.16)
    S.xf = Matrix.Translation((0, -0.1, 1.95)) @ AIM
    dish(S, M, 1.45, 0.45)
    S.xf = I4
    return dict(obs=turn(S.build(0.02), rot(z=-28)), view=(0.3, -1.3, 0.35))


def radar3():
    """Deux paraboles sur une tour en treillis."""
    M = R.palette()
    S = Shape()
    H, a, b = 2.6, 1.0, 0.62
    S.box(M["pierre"], (0, 0, -0.1), (2.7, 2.7, 0.24))
    cs = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for lv in range(3):
        z0, z1 = H * lv / 3, H * (lv + 1) / 3
        r0, r1 = a + (b - a) * lv / 3, a + (b - a) * (lv + 1) / 3
        for i in range(4):
            x0, y0 = cs[i]
            x1, y1 = cs[(i + 1) % 4]
            S.cyl(M["acier"], (x0 * r0, y0 * r0, z0), (x0 * r1, y0 * r1, z1), 0.07)
            S.cyl(M["acier"], (x0 * r0, y0 * r0, z0), (x1 * r1, y1 * r1, z1), 0.04)
            S.cyl(M["acier"], (x1 * r0, y1 * r0, z0), (x0 * r1, y0 * r1, z1), 0.04)
            S.cyl(M["acier"], (x0 * r1, y0 * r1, z1), (x1 * r1, y1 * r1, z1), 0.05)
    S.lathe(M["sombre"], (0, 0, H), (0, 0, 1), [(0, 0), (0.95, 0), (1.0, 0.1), (0.95, 0.2), (0, 0.2)], seg=48)
    S.lathe(M["cyan"], (0, 0, H), (0, 0, 1), [(1.002, 0.07), (1.002, 0.12)], seg=48)
    fork(S, M, H + 0.15, 0.8, 1.15, 0.2)
    S.xf = Matrix.Translation((0, -0.1, H + 1.3)) @ AIM
    dish(S, M, 1.95, 0.62, ribs=16)
    S.xf = Matrix.Translation((0.95, -0.75, 1.35)) @ rot(z=40) @ rot(x=70)
    dish(S, M, 0.62, 0.2, ribs=8)
    S.xf = I4
    S.box(M["blanc"], (-0.2, 0, 0.35), (0.9, 0.8, 0.7))
    return dict(obs=turn(S.build(0.02), rot(z=-28)), view=(0.3, -1.3, 0.3))


def radar4():
    """Radar quantique : parabole dorée, anneaux orbitaux et coeur lumineux."""
    M = R.palette()
    S = Shape()
    S.lathe(M["pierre"], (0, 0, -0.2), (0, 0, 1), [(0, 0), (2.1, 0), (2.1, 0.14), (1.9, 0.22), (0, 0.22)], seg=8)
    S.lathe(M["sombre"], (0, 0, 0), (0, 0, 1), [(1.45, 0), (1.45, 0.3), (1.2, 0.46), (0.85, 0.5), (0.7, 1.3), (0.9, 1.42), (0, 1.42)], seg=8)
    for i in range(8):
        S.xf = Matrix.Rotation(math.radians(22.5 + 45 * i), 4, "Z")
        S.box(M["violet"], (1.3, 0, 0.2), (0.12, 0.5, 0.06))
    S.xf = I4
    S.torus(M["or"], (0, 0, 1.36), (0, 0, 1), 0.86, 0.07)
    fork(S, M, 1.35, 1.0, 1.3, 0.24)
    D = Matrix.Translation((0, -0.15, 2.65)) @ AIM
    S.xf = D
    dish(S, M, 2.15, 0.72, mat="blanc", ribs=20, horn="violet", gold=True)
    f = Vector((0, 0, 0.72 * 1.15 + 2.15 * 0.42 - 0.3))
    S.sphere(glow("coeur_rad", (0.85, 0.75, 1.0), 14), f, 0.26)
    S.sphere(glass("champ_rad", (0.45, 0.25, 1.0), alpha=0.06, rim=0.6, emit=2.5), f, 0.5)
    for ax, r in (((1, 0.3, 0.2), 0.72), ((0.1, 1, 0.25), 0.86), ((0.2, 0.15, 1), 1.0)):
        S.torus(M["or"], f, ax, r, 0.035, seg2=10)
    S.lathe(M["violet"], (0, 0, 0), (0, 0, 1), [(1.35, 0.72 * 0.394 + 0.02), (1.39, 0.72 * 0.418 + 0.02)], seg=96)
    S.xf = I4
    return dict(obs=turn(S.build(0.02), rot(z=-28)), view=(0.3, -1.3, 0.35))


TECHS = {
    "spatial": ship("colon", view=(-1.0, 0.9, 0.5), power=1.2),
    "laser": ship("destroyer_lourd", view=(-1.25, 0.9, 0.5)),
    "croiseur": ship("corvette", view=(-0.8, 1.3, 0.75)),
    "particules": ship("corvette_lourde", view=(-0.8, 1.3, 0.75), escort=[("chasseur", (30, 4, 14), 1.1), ("chasseur", (-30, 22, -12), 1.1)]),
    "amiral": ship("amiral", view=(-0.75, 1.3, 0.28), power=1.2,
                   escort=[("corvette", (95, 110, 20), 0.7), ("corvette", (-105, 60, -50), 0.7)]),
    "chasseurs": ship("super_chasseur", view=(-0.9, 1.3, 0.8), escort=[("intercepteur", (-12.5, 6.5, -1.5), 1.0)]),
    "propulsion": propulsion,
    "propaux": propaux,
    "propplasma": propplasma,
    "hyperprop": hyperprop,
    "missiles": missiles,
    "torpilles": torpilles,
    "antimatiere": antimatiere,
    "deflecteurs": deflecteurs,
    "champs": champs,
    "quantique": quantique,
    "visee": visee,
    "furtivite": furtivite,
    "soute": soute,
    "nanorep": nanorep,
    "radar2": radar2,
    "radar3": radar3,
    "radar4": radar4,
}
