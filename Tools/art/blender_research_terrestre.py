"""Illustrations des technologies terrestres (voir blender_research.py). Repère : x à droite, -y vers la caméra, z en haut."""
import math
import random

import bpy
from mathutils import Matrix, Vector

import blender_kit as K
import blender_tanks as T
import blender_research_lib as R
from blender_research_lib import Shape, glow, glass, pbr, rgb
from blender_research_spatial import I4, hexes, rot, turn, fins, reticle
from blender_research_urbain import sparks, arm

TANK_VIEW = (-0.8, 1.3, 0.5)      # l'avant des blindés est vers +y


def tank_mats():
    """Peinture des blindés du jeu, avec l'usure des arêtes de l'écran de recherche."""
    K._mats.clear()
    M, P = T.materials(), R.palette()
    M.update(peinture=pbr("t_peinture", rgb(104, 114, 82), 0.48, 0.2, wear=0.9, scale=0.4, radius=0.03),
             peinture2=pbr("t_peinture2", rgb(72, 80, 62), 0.55, 0.2, wear=0.9, scale=0.4, radius=0.03),
             metal=pbr("t_metal", rgb(96, 98, 104), 0.35, 0.9, wear=0.6, scale=0.5, radius=0.03),
             metal_clair=P["acier"], canon=P["canon"], chenille=pbr("t_chenille", rgb(52, 50, 47), 0.6, 0.7, wear=0.9, scale=0.5, radius=0.02))
    return M


def tank(kind, yaw=-22, view=TANK_VIEW, power=1.1, fill=0.94):
    def build():
        obs = getattr(T, kind)(tank_mats())
        for o in obs:
            if o.name.startswith("tourelle"):
                o.rotation_euler = (0, 0, math.radians(yaw))
        bpy.context.view_layer.update()
        return dict(obs=obs, view=view, power=power, fill=fill)
    return build


def turret(kind, ring, yaw=0, view=TANK_VIEW):
    """Tourelle seule, sur une couronne d'acier boulonnée."""
    def build():
        M = R.palette()
        obs = getattr(T, kind)(tank_mats())
        for o in obs[:-1]:
            bpy.data.objects.remove(o)
        tu = obs[-1]
        tu.location = (0, 0, 0)
        tu.rotation_euler = (0, 0, math.radians(yaw))
        S = Shape("socle")
        S.lathe(M["sombre"], (0, 0, 0), (0, 0, 1), [(0, -ring * 0.36), (ring * 1.28, -ring * 0.36), (ring * 1.3, -ring * 0.3), (ring * 1.3, -ring * 0.12), (ring * 1.22, -ring * 0.06), (0, -ring * 0.06)], seg=72)
        S.lathe(M["acier"], (0, 0, 0), (0, 0, 1), [(ring * 1.12, -ring * 0.07), (ring * 1.1, 0.02), (ring * 0.9, 0.03)], seg=72)
        S.bolts(M["acier"], (0, 0, -ring * 0.06), (0, 0, 1), ring * 1.2, 20, r=ring * 0.035, h=ring * 0.04)
        for i in range(16):
            if i % 2:
                a = math.radians(i * 22.5)
                S.box(M["jaune"], (ring * 1.3 * math.cos(a), ring * 1.3 * math.sin(a), -ring * 0.21), (0.03 * ring, ring * 0.24, ring * 0.13), rz=i * 22.5)
        return dict(obs=[tu] + S.build(0.02 * ring), view=view, power=1.1)
    return build


# ---------------------------------------------------------------- Missiles

def roquettes():
    """Lance-roquettes multiple : quatre rangées de tubes, ogives rouges."""
    M = R.palette()
    S = Shape()
    S.lathe(M["sombre"], (0, 0, 0), (0, 0, 1), [(0, 0), (1.15, 0), (1.15, 0.16), (0.8, 0.28), (0.6, 0.75), (0.78, 0.85), (0, 0.85)], seg=48)
    S.bolts(M["acier"], (0, 0, 0.16), (0, 0, 1), 1.02, 12, r=0.05, h=0.05)
    for s in (-1, 1):
        S.prism(M["vert2"], [(-0.4, 0.8), (0.4, 0.8), (0.25, 1.75), (-0.25, 1.75)], s * 1.2 - 0.1, s * 1.2 + 0.1, plane="yz")
        S.cyl(M["acier"], (s * 1.05, 0, 1.55), (s * 1.38, 0, 1.55), 0.22)
        S.cyl(M["chrome"], (s * 0.7, -0.45, 0.75), (s * 0.7, -0.75, 1.4), 0.08)
    S.xf = Matrix.Translation((0, 0, 1.75)) @ rot(x=-24)
    L, w, h = 3.2, 2.1, 1.5
    S.box(M["vert"], (0, 0.05, 0), (w, L - 0.5, h))
    for y in (-1.1, 0.0, 1.1):
        S.box(M["vert2"], (0, y, 0), (w + 0.12, 0.16, h + 0.12))
    S.box(M["canon"], (0, -L / 2 + 0.12, 0), (w + 0.06, 0.26, h + 0.06))
    for i in range(4):
        for j in range(3):
            x, z = -0.76 + i * 0.507, -0.48 + j * 0.48
            y = -L / 2 - 0.1
            S.lathe(M["acier"], (x, y, z), (0, 1, 0), [(0.2, 0.2), (0.215, 0), (0.17, 0), (0.17, 0.3)], seg=32)
            S.cyl(M["noir"], (x, y + 0.2, z), (x, y + 0.24, z), 0.18)
            if (i, j) != (2, 2):
                S.lathe(M["rouge"], (x, y + 0.16, z), (0, -1, 0), [(0.15, 0), (0.15, 0.06), (0.1, 0.22), (0.0, 0.36)], seg=32)
                S.lathe(M["laiton"], (x, y + 0.16, z), (0, -1, 0), [(0.153, 0.02), (0.156, 0.06), (0.148, 0.085)], seg=32)
    S.box(M["jaune"], (0, -0.55, h / 2 + 0.01), (0.9, 0.3, 0.02))
    S.xf = I4
    return dict(obs=turn(S.build(0.025), rot(z=-30)), view=(0.35, -1.3, 0.4))


def guidage():
    """Missile guidé sur sa rampe : autodirecteur en verre, empennage, faisceau de guidage."""
    M = R.palette()
    S = Shape()
    S.lathe(M["sombre"], (0, 0, -1.75), (0, 0, 1), [(0, 0), (1.0, 0), (1.0, 0.16), (0.6, 0.28), (0.4, 0.95), (0, 0.95)], seg=48)
    A = rot(x=62)                        # axe z local -> vers la caméra et vers le haut
    S.xf = A
    S.box(M["vert2"], (0, 0.62, 0.0), (0.5, 0.26, 3.4))
    S.box(M["acier"], (0, 0.48, 0.0), (0.22, 0.1, 3.5))
    for z in (-1.1, 0.9):
        S.box(M["canon"], (0, 0.4, z), (0.34, 0.2, 0.3))
    U = (0, 0, 1)
    S.lathe(M["sable"], (0, 0, 0), U, [(0, -2.0), (0.36, -2.0), (0.4, -1.9), (0.4, 1.35)], seg=64)
    S.lathe(M["vert"], (0, 0, 0), U, [(0.402, -0.5), (0.41, -0.48), (0.41, 0.3), (0.402, 0.32)], seg=64)
    S.lathe(M["jaune"], (0, 0, 0), U, [(0.402, 0.75), (0.41, 0.76), (0.41, 0.88), (0.402, 0.9)], seg=64)
    S.lathe(M["acier"], (0, 0, 0), U, [(0.4, 1.35), (0.42, 1.38), (0.42, 1.52), (0.36, 1.6)], seg=64)
    S.sphere(M["optique"], (0, 0, 1.6), 0.355)
    S.lathe(M["acier"], (0, 0, 1.6), U, [(0.16, 0.3), (0.2, 0.31), (0.17, 0.335)], seg=40)
    S.sphere(M["rougelum"], (0, 0, 1.9), 0.085)
    T4 = S.xf.copy()
    for z0, z1, o in ((-1.95, -1.1, 0.5), (0.95, 1.3, 0.28)):
        for i in range(4):
            S.xf = T4 @ Matrix.Rotation(math.radians(45 + i * 90), 4, "Z")
            S.prism(M["vert2"], [(0.36, z0), (0.4 + o, z0), (0.4 + o, z0 + (z1 - z0) * 0.4), (0.36, z1)], -0.03, 0.03, plane="xz")
    S.xf = I4
    return dict(obs=turn(S.build(0.015), rot(z=-48)), view=(0.35, -1.3, 0.35))


def plasma():
    """Canon à plasma sur affût : bobines de cuivre, tube éclaté et bouche incandescente."""
    M = R.palette()
    S = Shape()
    F = (0, -1, 0)
    hot = glow("plasma_terre", (1.0, 0.28, 0.05), 7)
    S.lathe(M["sombre"], (0, 0.3, -1.7), (0, 0, 1), [(0, 0), (1.15, 0), (1.15, 0.16), (0.75, 0.3), (0.5, 0.8), (0, 0.8)], seg=48)
    for s in (-1, 1):
        S.prism(M["vert2"], [(-0.15, -0.95), (0.75, -0.95), (0.55, 0.1), (0.05, 0.1)], s * 0.82 - 0.09, s * 0.82 + 0.09, plane="yz")
        S.cyl(M["acier"], (s * 0.65, 0.3, 0), (s * 0.98, 0.3, 0), 0.2)
    S.xf = rot(x=-12)
    S.prism(M["vert"], [(1.9, -0.5), (1.7, 0.55), (0.0, 0.68), (-0.5, 0.45), (-0.5, -0.45), (0.0, -0.62)], -0.6, 0.6, plane="yz")
    S.box(M["vert2"], (0, 1.0, 0.68), (0.6, 1.0, 0.2))
    for i in range(5):
        S.box(hot, (0, 0.65 + i * 0.18, 0.79), (0.42, 0.07, 0.02))
        S.box(hot, (0.605, 0.3 + i * 0.22, 0.1), (0.02, 0.09, 0.36))
    S.lathe(hot, (0, -0.4, 0), F, [(0.2, 0), (0.2, 2.2)], seg=40)
    for i in range(7):
        S.lathe(M["cuivre"], (0, -0.6 - i * 0.28, 0), F, [(0.28, 0), (0.44, 0.015), (0.46, 0.08), (0.44, 0.14), (0.28, 0.155)], seg=48)
    for a in (45, 135, 225, 315):
        c, q = 0.46 * math.cos(math.radians(a)), 0.46 * math.sin(math.radians(a))
        S.box(M["canon"], (c, -1.5, q), (0.14, 2.3, 0.14), ry=-a)
    S.lathe(M["canon"], (0, -2.5, 0), F, [(0.3, 0), (0.6, 0.03), (0.64, 0.12), (0.64, 0.42), (0.56, 0.55), (0.36, 0.55), (0.28, 0.2)], seg=56)
    S.lathe(M["acier"], (0, -2.5, 0), F, [(0.645, 0.16), (0.67, 0.18), (0.67, 0.3), (0.645, 0.32)], seg=56)
    S.sphere(glow("boule_plasma", (1.0, 0.62, 0.3), 14), (0, -2.95, 0), 0.26)
    S.sphere(glass("champ_bouche", (1.0, 0.25, 0.05), alpha=0.05, rim=0.5, emit=4), (0, -3.0, 0), 0.42)
    S.xf = I4
    S.tube(M["noir"], [(0.5, 1.7, 0.1), (0.95, 1.9, -0.4), (0.8, 1.2, -1.2), (0.5, 0.7, -1.4)], 0.09)
    S.tube(M["noir"], [(-0.5, 1.7, 0.1), (-0.95, 1.9, -0.4), (-0.8, 1.2, -1.2), (-0.5, 0.7, -1.4)], 0.09)
    return dict(obs=turn(S.build(0.02), rot(z=-38)), view=(0.35, -1.3, 0.4))


# ---------------------------------------------------------------- Protection

def reactif():
    """Briques de blindage réactif sur un glacis ; l'une d'elles vient d'exploser."""
    M = R.palette()
    rnd = random.Random(2)
    S = Shape()
    S.xf = rot(x=48)
    S.box(M["canon"], (0, 0, -0.16), (4.3, 3.3, 0.22))
    S.box(M["acier"], (0, 0, -0.34), (4.1, 3.1, 0.14))
    for i in range(4):
        for j in range(3):
            x, y = -1.53 + i * 1.02, -1.02 + j * 1.02
            if (i, j) == (2, 1):
                S.box(M["noir"], (x, y, -0.03), (0.9, 0.9, 0.04))
                S.sphere(glow("braise", (1.0, 0.32, 0.05), 9), (x, y, 0.02), 0.2, s=(1, 1, 0.4))
                for _ in range(16):
                    a, r = rnd.uniform(0, 6.28), rnd.uniform(0.3, 1.0)
                    S.box(M["vert2"], (x + r * math.cos(a), y + r * math.sin(a), rnd.uniform(0.35, 1.2)), [rnd.uniform(0.08, 0.26) for _ in range(3)], rx=rnd.uniform(0, 90), ry=rnd.uniform(0, 90))
                sparks(S, M, (x, y, 0.15), 70, 1.5, rnd)
                continue
            S.box(M["vert"], (x, y, 0.12), (0.94, 0.94, 0.34))
            S.box(M["vert2"], (x, y, 0.3), (0.7, 0.7, 0.05))
            for p in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                S.cyl(M["acier"], (x + p[0] * 0.39, y + p[1] * 0.39, 0.28), (x + p[0] * 0.39, y + p[1] * 0.39, 0.34), 0.055, seg=6)
    S.xf = I4
    return dict(obs=S.build(0.035), view=(0.6, -1.3, 0.4))


def bouclierperso():
    """Char léger sous une bulle de protection orangée."""
    obs = T.blinde_leger(tank_mats())
    S = Shape("bulle")
    c = (0, 0.3, 0.4)
    hexes(S, glass("verre_bp", (1.0, 0.36, 0.10), alpha=0.0, rim=0.25, emit=0.3), c, 5.1, lambda d: d.z > 0.1,
          edge=glow("bord_bp", (1.0, 0.30, 0.06), 1.5))
    S.torus(R.palette()["sombre"], (0, 0.3, 0.55), (0, 0, 1), 5.1, 0.14)
    return dict(obs=obs + S.build(0), view=TANK_VIEW, power=1.35)


def composite():
    """Blindage composite éclaté : acier, céramique, maille, cuivre, acier."""
    M = R.palette()
    cer = pbr("ceramique", rgb(206, 196, 176), 0.35, 0.0, wear=0.3, grime=0.3)
    S = Shape()

    def plate(y, m, t, inset=0.0):
        w, h, c = 1.6 - inset, 1.9 - inset, 0.4
        S.prism(m, [(-w + c, -h), (w - c, -h), (w, -h + c), (w, h - c), (w - c, h), (-w + c, h), (-w, h - c), (-w, -h + c)], y - t / 2, y + t / 2, plane="xz")
    plate(1.5, M["canon"], 0.3)
    plate(0.75, M["cuivre"], 0.12, 0.08)
    plate(0.1, M["noir"], 0.08, 0.08)
    for i in range(-5, 6):
        for j in range(-6, 7):
            x, z = i * 0.29 + (j % 2) * 0.145, j * 0.25
            if abs(x) < 1.42 and abs(z) < 1.7 and abs(x) + abs(z) < 2.85:
                S.lathe(cer, (x, 0.06, z), (0, -1, 0), [(0.155, 0), (0.155, 0.14), (0.12, 0.18), (0, 0.18)], seg=6)
    plate(-0.75, M["orange"], 0.07, 0.08)
    plate(-1.5, M["vert"], 0.26)
    for p in ((-1.25, -1.45), (1.25, -1.45), (1.25, 1.45), (-1.25, 1.45)):
        S.cyl(M["acier"], (p[0], -1.75, p[1]), (p[0], 1.8, p[1]), 0.07)
        S.cyl(M["acier"], (p[0], -1.63, p[1]), (p[0], -1.8, p[1]), 0.15, seg=6)
    S.prism(M["vert2"], [(-0.75, 0.75), (0, 0.35), (0.75, 0.75), (0.75, 0.35), (0, -0.05), (-0.75, 0.35)], -1.69, -1.62, plane="xz")
    S.prism(M["vert2"], [(-0.75, 0.0), (0, -0.4), (0.75, 0.0), (0.75, -0.4), (0, -0.8), (-0.75, -0.4)], -1.69, -1.62, plane="xz")
    return dict(obs=S.build(0.03), view=(1.3, -1.15, 0.45))


# ---------------------------------------------------------------- Modules

def optiques():
    """Lunette de visée : grande lentille traitée, réticule, molettes."""
    M = R.palette()
    S = Shape()
    F = (0, -1, 0)
    S.lathe(M["sombre"], (0, 0, 0), F, [(0, -2.1), (0.52, -2.1), (0.56, -2.0), (0.56, -1.45), (0.38, -1.2), (0.38, 0.1), (0.5, 0.35), (0.92, 1.0), (0.96, 1.1), (0.96, 1.75), (0.9, 1.8), (0.84, 1.72), (0.84, 1.5)], seg=96)
    S.lathe(M["acier"], (0, 0, 0), F, [(0.962, 1.2), (1.0, 1.23), (1.0, 1.36), (0.962, 1.39)], seg=96)
    S.lathe(M["acier"], (0, 0, 0), F, [(0.562, -1.9), (0.6, -1.88), (0.6, -1.62), (0.562, -1.6)], seg=48)
    lens = pbr("lentille", (0.10, 0.02, 0.22), 0.03, 0.6, wear=0, grime=0, coat=1.0, bump=0, hue2=(0.02, 0.10, 0.25), scale=0.4)
    S.lathe(lens, (0, -1.45, 0), F, [(0.85, 0), (0.6, 0.13), (0.3, 0.19), (0, 0.21)], seg=96)
    S.xf = Matrix.Translation((0, -1.69, 0))
    reticle(S, glow("ret_opt", (1.0, 0.24, 0.06), 3.5), 0.56, 0.016)
    S.xf = I4
    S.box(M["canon"], (0, 0.55, 0), (0.95, 0.75, 0.95))
    for ax in ((0, 0, 1), (1, 0, 0), (-1, 0, 0)):
        S.lathe(M["canon"], Vector((0, 0.55, 0)) + Vector(ax) * 0.45, ax, [(0.3, 0), (0.3, 0.12), (0.26, 0.14), (0.26, 0.36), (0.22, 0.4), (0, 0.4)], seg=24)
    S.box(M["vert2"], (0, 0.5, -0.85), (0.7, 2.4, 0.22))
    for y in (-0.25, 1.3):
        S.box(M["vert"], (0, y, -0.45), (0.5, 0.3, 0.8))
    return dict(obs=turn(S.build(0.02), rot(z=-36)), view=(0.35, -1.3, 0.3))


def autorep():
    """Bras de réparation embarqué qui ressoude une plaque de blindage percée."""
    M = R.palette()
    rnd = random.Random(6)
    S = Shape()
    S.box(M["vert"], (-0.2, -0.75, -0.16), (3.5, 2.5, 0.3))
    for x in (-1.5, 1.5):
        S.box(M["vert2"], (x * 0.8 - 0.2, -0.75, 0.0), (0.9, 2.3, 0.06))
    S.box(M["canon"], (0.1, -1.1, 0.02), (1.5, 1.2, 0.12), rz=8)
    for s in (-1, 1):
        for q in (-1, 1):
            S.cyl(M["acier"], (0.1 + s * 0.6, -1.1 + q * 0.45, 0.05), (0.1 + s * 0.6, -1.1 + q * 0.45, 0.14), 0.07, seg=6)
    a = math.radians(8)
    cr = [(0.1 + x * math.cos(a) - y * math.sin(a), -1.1 + x * math.sin(a) + y * math.cos(a)) for x, y in ((-0.76, -0.61), (0.76, -0.61), (0.76, 0.61), (-0.76, 0.61), (-0.76, -0.61))]
    S.tube(M["ambre"], [(x, y, 0.06) for x, y in cr[:3]], 0.045, smooth=False)
    for x, y in ((-1.1, -1.55), (0.5, 0.25), (1.25, -0.1), (1.2, -1.75)):     # impacts
        S.lathe(M["noir"], (x, y, 0.0), (0, 0, 1), [(0, 0.005), (0.16, 0.01), (0.2, 0.035), (0.27, 0.0)], seg=20)
    t = arm(S, M, (-1.35, -0.45, 0), 72, 28, 148, 180, s=0.95, paint="jaune")
    sparks(S, M, t, 90, 1.4, rnd)
    return dict(obs=S.build(0.025), view=(0.8, -1.3, 0.5))


def telemetre():
    """Télémètre stéréoscopique : deux optiques écartées et faisceau laser."""
    M = R.palette()
    S = Shape()
    F = (0, -1, 0)
    S.lathe(M["sombre"], (0, 0, -1.5), (0, 0, 1), [(0, 0), (0.85, 0), (0.85, 0.14), (0.45, 0.26), (0.32, 0.9), (0, 0.9)], seg=48)
    S.prism(M["vert"], [(-1.1, -0.6), (1.1, -0.6), (1.1, 0.35), (0.8, 0.6), (-0.8, 0.6), (-1.1, 0.35)], -0.5, 0.6, plane="xz")
    for s in (-1, 1):
        S.cyl(M["vert2"], (s * 1.05, 0.0, 0), (s * 2.0, 0.0, 0), 0.36)
        S.lathe(M["canon"], (s * 1.95, 0.35, 0), F, [(0, -0.2), (0.5, -0.2), (0.54, -0.1), (0.54, 0.85), (0.5, 0.95), (0.44, 0.93), (0.42, 0.7)], seg=56)
        S.lathe(M["optique"], (s * 1.95, -0.32, 0), F, [(0.43, 0), (0.25, 0.08), (0, 0.11)], seg=48)
    S.lathe(M["canon"], (0, -0.5, 0.0), F, [(0.42, 0), (0.42, 0.3), (0.36, 0.36), (0.26, 0.34), (0.22, 0.1)], seg=48)
    S.sphere(M["rougelum"], (0, -0.72, 0), 0.17)
    S.cyl(R.plume("plume_laser", (1.0, 0.03, 0.02), (1.0, 0.5, 0.4), 8.0, y0=-0.7, y1=-4.6, power=0.6), (0, -0.75, 0), (0, -4.6, 0), 0.06)
    S.box(M["noir"], (0.0, 0, 0.68), (0.9, 0.7, 0.18))
    S.box(M["ambre"], (0, -0.36, 0.69), (0.5, 0.02, 0.08))
    m = rot(z=-24)
    obs = turn(S.build(0.025), m)
    return dict(obs=obs, view=(0.3, -1.3, 0.35), pts=R.points(obs) + [m @ Vector((0, -2.6, 0))])


def radartir():
    """Radar de conduite de tir : antenne plane à éléments sur un affût pivotant."""
    M = R.palette()
    S = Shape()
    S.lathe(M["sombre"], (0, 0, 0), (0, 0, 1), [(0, 0), (1.2, 0), (1.2, 0.18), (0.85, 0.32), (0.6, 0.85), (0.75, 0.95), (0, 0.95)], seg=48)
    S.bolts(M["acier"], (0, 0, 0.18), (0, 0, 1), 1.05, 12, r=0.05, h=0.05)
    S.box(M["vert2"], (0, 0.35, 1.2), (1.5, 0.8, 0.6))
    for s in (-1, 1):
        S.prism(M["vert"], [(-0.3, 1.0), (0.6, 1.0), (0.4, 2.4), (-0.1, 2.4)], s * 0.8 - 0.08, s * 0.8 + 0.08, plane="yz")
    S.xf = Matrix.Translation((0, -0.15, 2.35)) @ rot(x=-16)
    w, h, c = 1.7, 1.45, 0.45
    o = [(-w + c, -h), (w - c, -h), (w, -h + c), (w, h - c), (w - c, h), (-w + c, h), (-w, h - c), (-w, -h + c)]
    S.prism(M["vert"], o, 0.0, 0.34, plane="xz")
    S.prism(M["canon"], [(x * 0.92, z * 0.92) for x, z in o], -0.06, 0.02, plane="xz")
    em = glow("element", (1.0, 0.42, 0.14), 1.6)
    for i in range(-5, 6):
        for j in range(-4, 5):
            x, z = i * 0.275, j * 0.275
            if abs(x) / 1.5 + abs(z) / 1.25 < 1.62:
                S.box(M["laiton"], (x, -0.08, z), (0.2, 0.06, 0.2))
                S.box(em if (i * 3 + j * 5) % 4 == 0 else M["sombre"], (x, -0.115, z), (0.1, 0.02, 0.1))
    S.box(M["blanc"], (0, 0.02, h + 0.2), (1.3, 0.22, 0.26))
    S.xf = I4
    return dict(obs=turn(S.build(0.025), rot(z=-26)), view=(0.35, -1.3, 0.35))


def guidagesat():
    """Satellite de guidage : panneaux solaires, parabole et optique braquée vers le sol."""
    from blender_research_spatial import dish
    M = R.palette()
    cell = pbr("cellule_sat", rgb(14, 34, 96), 0.18, 0.4, wear=0, grime=0.4, coat=1.0, bump=0, hue2=rgb(8, 18, 56))
    foil = pbr("feuille_or", (0.82, 0.44, 0.12), 0.3, 1.0, wear=0, grime=0.4, scale=1.5, bump=0.9)
    S = Shape()
    S.prism(foil, [(0.75 * math.cos(math.radians(22.5 + i * 45)), 0.75 * math.sin(math.radians(22.5 + i * 45))) for i in range(8)], -0.85, 0.85)
    for z in (-0.9, 0.9):
        S.prism(M["blanc"], [(0.82 * math.cos(math.radians(22.5 + i * 45)), 0.82 * math.sin(math.radians(22.5 + i * 45))) for i in range(8)], z - 0.07, z + 0.07)
    for s in (-1, 1):
        S.cyl(M["acier"], (s * 0.7, 0, 0.1), (s * 1.25, 0, 0.1), 0.07)
        S.xf = Matrix.Translation((s * 2.75, 0, 0.1)) @ rot(x=58)
        S.box(M["acier"], (0, 0, -0.03), (3.0, 1.5, 0.05))
        for i in range(6):
            for j in range(3):
                S.box(cell, (-1.23 + i * 0.492, -0.48 + j * 0.48, 0.01), (0.46, 0.45, 0.03))
        S.xf = I4
    S.lathe(M["canon"], (0, 0, -0.95), (0, 0, -1), [(0.5, 0), (0.5, 0.5), (0.44, 0.56), (0.38, 0.5), (0.36, 0.3)], seg=48)
    S.cyl(M["rougelum"], (0, 0, -1.2), (0, 0, -1.22), 0.2)
    S.lathe(R.plume("plume_sat", (1.0, 0.10, 0.03), (1.0, 0.5, 0.3), 3.0, axis=2, y0=-1.4, y1=-3.4, power=1.0), (0, 0, -1.4), (0, 0, -1), [(0.12, 0), (0.42, 2.0)], seg=48)
    S.xf = Matrix.Translation((0, -0.1, 1.35)) @ rot(x=38)
    S.cyl(M["canon"], (0, 0, -0.45), (0, 0, 0), 0.1)
    dish(S, M, 0.95, 0.3, ribs=12, horn="ambre")
    S.xf = I4
    m = rot(y=-18) @ rot(z=-24)
    obs = turn(S.build(0.015), m)
    return dict(obs=obs, view=(0.15, -1.3, 0.35), pts=R.points(obs) + [m @ Vector((0, 0, -2.5))])


TECHS = {
    "blindage": tank("blinde_leger"),
    "chars": tank("char_lourd"),
    "artillerie": tank("artillerie", yaw=-14),
    "tourelle": turret("blinde_leger", 1.1),
    "tourellelourde": turret("char_lourd", 1.45),
    "tourelledouble": turret("tourelle_defense", 3.1),
    "telemetre": telemetre,
    "radartir": radartir,
    "guidagesat": guidagesat,
    "roquettes": roquettes,
    "guidage": guidage,
    "plasma": plasma,
    "reactif": reactif,
    "bouclierperso": bouclierperso,
    "composite": composite,
    "optiques": optiques,
    "autorep": autorep,
}
