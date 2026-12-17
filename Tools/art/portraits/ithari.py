"""
Portrait de la dirigeante ithari : navigatrice psychique amphibie. Peau lisse et humide bleu-vert, grands yeux
sombres, ouïes sur le cou, voiles translucides à la place des oreilles, crête dorsale, taches bioluminescentes cyan,
parure d'argent.

Base : la tête humaine CC0 (voir solarien.py), fortement déformée : oreilles et nez effacés, yeux presque doublés,
crâne étiré vers l'arrière, mâchoire et cou affinés. Le reste est construit par code.
"""
import math

import bmesh
import bpy
import numpy as np
from mathutils import Vector

import common
from solarien import (OEIL, R_OEIL, Noeuds, allonger_cou, arbre_de, aretes, attribut, billes, bosse, bruit, charger_humain, coords,
                      distance_ligne, grille, habit_de_corps, lisse, lisser, maillage, mat_cornee, normales, oeil, or_, pose_tete,
                      set_coords, sillon, spline, subdiviser, sur_surface, tube)

YEUX = np.array([0.445, -0.635, 0.06])       # nouveau centre de l'oeil
GROSSI = 1.95                                # agrandissement des yeux


# ------------------------------------------------------------------ forme
def effacer_oreilles(v, e):
    ax = np.abs(v[:, 0])
    z = (ax > 0.45) & (((v[:, 1] - 0.18) / 0.40) ** 2 + ((v[:, 2] + 0.1) / 0.56) ** 2 < 1)
    return lisser(v, e, z.astype(float), 900, 0.9)


def effacer_nez(v, e):
    """Aplatit le nez en un museau doux : membrane tendue entre ses bords, mélangée à la forme d'origine."""
    ax = np.abs(v[:, 0])
    z = (ax < 0.27 - 0.1 * lisse(-0.25, 0.1, v[:, 2])) & (v[:, 2] < 0.13) & (v[:, 2] > -0.56) & (v[:, 1] < -0.5)
    w = lisser(v, e, z.astype(float), 900, 0.9)
    r = w * 0.97 + v * 0.03
    return lisser(r, e, z * 0.9, 25)


def grands_yeux(v):
    r = v.copy()
    for s in (1, -1):
        c0, c1 = OEIL * (s, 1, 1), YEUX * (s, 1, 1)
        d = v - c0
        dist = np.linalg.norm(d * (1, 0.8, 1), axis=1)
        w = lisse(0.80, 0.22, dist) * lisse(0.0, 0.12, v[:, 0] * s)
        q = d.copy()
        # fente plus haute et légèrement relevée vers l'extérieur, en restant posée sur le globe
        pres = lisse(0.34, 0.17, dist)
        rad = np.linalg.norm(q, axis=1, keepdims=True)
        q[:, 2] = q[:, 2] * (1 + 0.95 * pres) + 0.20 * s * d[:, 0] * pres
        q = np.where(pres[:, None] > 0, q / np.maximum(np.linalg.norm(q, axis=1, keepdims=True), 1e-6) * rad, q)
        r += w[:, None] * (c1 + q * GROSSI - v)
    return r


def hors_des_yeux(v):
    """Repousse la peau des tempes qui rentrerait dans le globe."""
    r = v.copy()
    for s in (1, -1):
        c, R = YEUX * (s, 1, 1), R_OEIL * GROSSI
        d = v - c
        dist = np.linalg.norm(d, axis=1)
        m = (dist < 1.05 * R) & (dist > 0.6 * R) & (d[:, 0] * s > 0.55 * R) & (d[:, 1] < 0.9 * R)
        r[m] = c + d[m] / dist[m][:, None] * 1.05 * R
    return r


def forme(v, e):
    v = effacer_oreilles(v, e)
    v = effacer_nez(v, e)
    v = grands_yeux(v)
    # tempes ramenées vers une silhouette ovale (l'agrandissement des yeux les pousse trop dehors)
    ax = np.abs(v[:, 0])
    lim = 0.50
    plus = np.maximum(ax - lim, 0)
    cible = np.where(ax > lim, lim + 0.36 * np.tanh(plus / 0.40), ax) * (1 - 0.13 * np.clip((v[:, 2] - 0.22) / 0.8, -1.2, 1.2) ** 2)
    w = lisse(-1.15, -0.45, v[:, 2])
    v[:, 0] = np.sign(v[:, 0]) * (ax * (1 - w) + cible * w)
    v = lisser(v, e, lisse(0.20, 0.06, np.abs(v[:, 0])) * lisse(-0.35, -0.15, v[:, 2]) * (v[:, 1] < -0.6), 20)
    # crâne étiré vers l'arrière et vers le haut
    h = lisse(0.15, 1.2, v[:, 2]) * lisse(-1.2, 0.6, v[:, 1])
    v[:, 1] += 0.55 * h
    v[:, 2] += 0.32 * h
    v[:, 0] *= 1 + 0.13 * lisse(0.0, 0.6, v[:, 2]) * lisse(1.5, 0.9, v[:, 2]) + 0.05 * lisse(0.8, 1.2, v[:, 2])
    v = lisser(v, e, lisse(0.36, 0.62, v[:, 2]) * 0.9, 14)
    # bas du visage affiné, menton court
    bas = lisse(-0.15, -1.0, v[:, 2]) * lisse(-1.75, -1.15, v[:, 2])
    v[:, 0] *= 1 - 0.20 * bas
    v = bosse(v, (0, -1.0, -1.05), (0.35, 0.4, 0.22), (0, 0.06, 0.07), False)
    v = bosse(v, (0.56, -0.7, -0.36), (0.22, 0.3, 0.2), (0.05, -0.05, 0.02))           # pommettes hautes
    v = bosse(v, (0.26, -0.95, -0.73), (0.13, 0.3, 0.10), (0.10, 0.05, 0.07))          # bouche large
    v = bosse(v, (0, -1.1, -0.64), (0.22, 0.2, 0.05), (0, 0.03, 0.0), False)           # lèvre haute effacée
    v = bosse(v, (0.0, -1.1, 0.22), (0.16, 0.3, 0.35), (0, -0.05, 0), False)           # arête douce entre les yeux
    v = bosse(v, (0.42, -0.9, 0.46), (0.30, 0.3, 0.12), (0.02, -0.06, 0.0))            # arcade
    # raccords adoucis : joue-mâchoire, dessus de la lèvre, tempes
    ax, dev = np.abs(v[:, 0]), lisse(0.5, 0.1, v[:, 1])
    v = bosse(v, (0.50, -0.55, -0.90), (0.20, 0.45, 0.20), (0.07, -0.05, 0))
    v = lisser(v, e, lisse(0.30, 0.42, ax) * lisse(-1.15, -0.95, v[:, 2]) * lisse(-0.36, -0.52, v[:, 2]) * dev, 30)
    v = lisser(v, e, lisse(0.22, 0.10, ax) * lisse(-0.68, -0.62, v[:, 2]) * lisse(0.0, -0.2, v[:, 2]) * (v[:, 1] < -0.7), 30)
    v = lisser(v, e, lisse(0.60, 0.70, ax) * lisse(0.12, 0.3, v[:, 2]) * dev, 25)
    v = lisser(v, e, lisse(0.74, 0.80, ax) * lisse(-0.6, -0.4, v[:, 2]), 12)
    v = hors_des_yeux(v)
    # cou plus fin et plus long
    cou = lisse(-1.1, -1.5, v[:, 2]) * lisse(-2.15, -1.7, v[:, 2])
    v[:, 0] *= 1 - 0.14 * cou
    v[:, 1] = 0.25 + (v[:, 1] - 0.25) * (1 - 0.10 * cou)
    v = allonger_cou(v, 0.42)
    v[:, 0] *= 1 - 0.10 * lisse(-1.7, -2.4, v[:, 2])
    return v


OUIES = [[(0.27 + 0.035 * k, -1.64 - 0.15 * k), (0.37 + 0.035 * k, -1.63 - 0.15 * k), (0.47 + 0.03 * k, -1.53 - 0.15 * k), (0.56 + 0.02 * k, -1.36 - 0.15 * k)] for k in range(3)]


def details(v, n):
    """Narines en fente, plis autour des yeux, ouïes."""
    v = sillon(v, n, [(0.060, -0.45), (0.085, -0.39), (0.125, -0.34)], 0.018, 0.045, 0.08)
    v = sillon(v, n, [(0.12, 0.27), (0.28, 0.42), (0.5, 0.45), (0.72, 0.32)], 0.030, 0.022, 0.4)      # pli de paupière
    v = sillon(v, n, [(0.16, -0.17), (0.32, -0.29), (0.52, -0.28), (0.68, -0.14)], 0.028, 0.016, 0.4)
    for l in OUIES:
        v = sillon(v, n, l, 0.034, 0.065, 0.8, devant=0.6)
    return v


def semer_taches():
    """Lignes de photophores (vue de face : x, z, rayon), symétriques."""
    t = []
    for k, u in enumerate(np.linspace(0, 1, 9)):                         # du front vers le haut du crâne
        t.append((0.13 + 0.20 * u + 0.03 * math.sin(u * 6), 0.40 + 0.95 * u, 0.034 - 0.016 * u))
    for u in np.linspace(0, 1, 8):                                       # arcade et tempe
        t.append((0.26 + 0.36 * u, 0.56 + 0.10 * math.sin(u * 3.1) - 0.22 * u * u, 0.017 + 0.010 * math.sin(u * 3.1)))
    for u in np.linspace(0, 1, 7):                                       # pommette
        t.append((0.30 + 0.33 * u, -0.46 + 0.24 * u * u, 0.013 + 0.013 * u))
    for u in np.linspace(0, 1, 4):
        t.append((0.36 + 0.20 * u, -0.60 + 0.16 * u, 0.011))
    for u in np.linspace(0, 1, 6):                                       # clavicule
        t.append((0.22 + 0.65 * u, -2.42 + 0.12 * u, 0.026 - 0.010 * u))
    return t


# ------------------------------------------------------------------ matériaux
def mat_peau():
    k = Noeuds("Peau_ithari")
    pos = k.n("TexCoord", sortie="Object")
    dos = k.attr("dos")
    gros = k.n("TexNoise", {"Vector": pos, "Scale": 2.2, "Detail": 5.0, "Roughness": 0.6})
    tordu = k.n("VectorMath", {0: pos, 1: k.n("VectorMath", {0: k.n("TexNoise", {"Vector": pos, "Scale": 3.0, "Detail": 3.0}, sortie="Color"), 1: (0.35, 0.35, 0.35)}, operation="MULTIPLY")}, operation="ADD")
    cell = k.n("TexVoronoi", {"Vector": tordu, "Scale": 5.5}, feature="DISTANCE_TO_EDGE")
    petit = k.n("TexVoronoi", {"Vector": tordu, "Scale": 17.0}, feature="F1")
    c = k.mix(k.math("ADD", dos, k.math("MULTIPLY", k.math("SUBTRACT", gros, 0.5), 0.6)), (0.30, 0.52, 0.46, 1), (0.012, 0.105, 0.15, 1))
    # marbrures : réseau clair entre des plages sombres, seulement sur le dessus et les côtés
    marb = k.math("MULTIPLY", k.plage(cell, 0.05, 0.16), k.plage(dos, 0.25, 0.75))
    c = k.mix(k.math("MULTIPLY", marb, 0.72), c, (0.006, 0.035, 0.06, 1))
    c = k.mix(k.math("MULTIPLY", k.plage(petit, 0.30, 0.18), k.plage(dos, 0.05, 0.5, 0.12, 0.45)), c, (0.01, 0.07, 0.10, 1))
    c = k.mix(k.math("MULTIPLY", k.attr("levre"), 0.55), c, (0.10, 0.17, 0.27, 1))
    c = k.mix(k.attr("ouie"), c, (0.30, 0.035, 0.07, 1))
    halo, tache = k.attr("halo"), k.attr("tache")
    c = k.mix(k.math("MULTIPLY", halo, 0.5), c, (0.02, 0.30, 0.36, 1))
    grain = k.n("TexNoise", {"Vector": pos, "Scale": 60.0, "Detail": 4.0})
    granul = k.n("TexVoronoi", {"Vector": pos, "Scale": 42.0}, feature="SMOOTH_F1")
    n1 = k.bump(granul, 0.010, 0.38)
    n1 = k.bump(grain, 0.004, 0.5, n1)
    n1 = k.bump(k.n("TexNoise", {"Vector": pos, "Scale": 9.0, "Detail": 3.0}), 0.02, 0.35, n1)
    eau = k.n("TexNoise", {"Vector": pos, "Scale": 6.0, "Detail": 4.0})
    nc = k.bump(k.n("TexNoise", {"Vector": pos, "Scale": 22.0, "Detail": 2.0}), 0.012, 0.35)
    em = k.mix(tache, (0.0, 0.10, 0.14, 1), (0.10, 0.85, 1.0, 1))
    return k.fin(k.n("BsdfPrincipled", {
        "Base Color": c, "Roughness": k.plage(grain, 0.3, 0.7, 0.34, 0.5), "Normal": n1, "Subsurface Weight": 0.28,
        "Subsurface Radius": (0.25, 0.8, 1.0), "Subsurface Scale": 0.10, "Coat Weight": k.plage(eau, 0.3, 0.6, 0.45, 0.95), "Coat Roughness": 0.09,
        "Coat IOR": 1.38, "Coat Normal": nc, "Emission Color": em, "Emission Strength": k.math("ADD", k.math("MULTIPLY", tache, 3.2), k.math("MULTIPLY", halo, 0.35))}))


def mat_voile():
    """Membrane des nageoires : translucide, veinée, plus claire au bord. u, v : position sur la voile."""
    k = Noeuds("Voile")
    pos = k.n("TexCoord", sortie="Object")
    v = k.attr("v")
    veines = k.n("TexVoronoi", {"Vector": k.n("VectorMath", {0: pos, 1: k.n("VectorMath", {0: k.n("TexNoise", {"Vector": pos, "Scale": 5.0}, sortie="Color"), 1: (0.12,) * 3}, operation="MULTIPLY")}, operation="ADD"), "Scale": 11.0}, feature="DISTANCE_TO_EDGE")
    vn = k.plage(veines, 0.045, 0.0)
    c = k.rampe(v, [(0.0, (0.02, 0.13, 0.17)), (0.45, (0.03, 0.34, 0.42)), (0.75, (0.16, 0.36, 0.62)), (1.0, (0.50, 0.20, 0.62))])
    c = k.mix(k.math("MULTIPLY", vn, 0.75), c, (0.02, 0.06, 0.13, 1))
    n1 = k.bump(vn, 0.012, 0.5)
    sol = k.n("BsdfPrincipled", {"Base Color": c, "Roughness": 0.25, "Coat Weight": 0.7, "Coat Roughness": 0.08, "Normal": n1,
                                 "Emission Color": (0.05, 0.6, 0.8, 1), "Emission Strength": k.math("MULTIPLY", k.plage(v, 0.86, 1.0), 0.35)})
    tr = k.n("BsdfTranslucent", {"Color": c, "Normal": n1})
    m = k.n("MixShader", {0: 0.55, 1: sol, 2: tr})
    return k.fin(k.n("MixShader", {0: k.math("MULTIPLY", k.plage(v, 0.1, 0.95, 0.08, 0.38), k.math("SUBTRACT", 1.0, vn)), 1: m, 2: k.n("BsdfTransparent")}))


def mat_rayon():
    k = Noeuds("Rayons")
    pos = k.n("TexCoord", sortie="Object")
    b = k.n("TexNoise", {"Vector": pos, "Scale": 7.0, "Detail": 4.0})
    return k.fin(k.n("BsdfPrincipled", {"Base Color": k.mix(b, (0.01, 0.07, 0.10, 1), (0.06, 0.30, 0.34, 1)), "Roughness": 0.3, "Coat Weight": 0.9, "Coat Roughness": 0.08,
                                        "Subsurface Weight": 0.3, "Subsurface Radius": (0.2, 0.8, 1.0), "Subsurface Scale": 0.05}))


def mat_lueur(nom="Lueur", force=5.0):
    k = Noeuds(nom)
    return k.fin(k.n("BsdfPrincipled", {"Base Color": (0.1, 0.6, 0.7, 1), "Roughness": 0.15, "Coat Weight": 1.0,
                                        "Emission Color": (0.12, 0.85, 1.0, 1), "Emission Strength": force}))


def mat_oeil():
    """Grand oeil sombre : iris bleu nuit finement strié, anneau plus clair, large pupille."""
    k = Noeuds("Oeil_ithari")
    r = k.math("DIVIDE", k.attr("r"), 0.86)
    v = k.n("CombineXYZ", {0: k.attr("cx"), 1: k.attr("cy"), 2: 0.0})
    d = k.n("VectorMath", {0: v}, operation="NORMALIZE")
    fib = k.n("TexNoise", {"Vector": k.n("VectorMath", {0: d, 1: k.n("CombineXYZ", {2: k.math("MULTIPLY", r, 0.5)})}, operation="ADD"), "Scale": 15.0, "Detail": 7.0, "Roughness": 0.72})
    iris = k.rampe(fib, [(0.3, (0.002, 0.012, 0.022)), (0.5, (0.008, 0.075, 0.11)), (0.66, (0.015, 0.16, 0.22)), (0.82, (0.10, 0.42, 0.48))])
    iris = k.mix(k.math("MULTIPLY", k.plage(r, 0.74, 0.58), 0.35), iris, (0.06, 0.34, 0.36, 1), "ADD")
    iris = k.mix(k.plage(r, 0.68, 0.97), iris, (0.001, 0.004, 0.009, 1))
    pup = k.plage(r, 0.60, 0.55)
    c = k.mix(pup, iris, (0.0005, 0.0006, 0.001, 1))
    c = k.mix(k.plage(r, 0.98, 1.06), c, (0.02, 0.075, 0.10, 1))
    em = k.math("MULTIPLY", k.math("SUBTRACT", 1.0, pup), k.plage(r, 0.95, 0.5, 0.0, 0.22))
    return k.fin(k.n("BsdfPrincipled", {"Base Color": c, "Roughness": 0.3, "Normal": k.bump(fib, 0.012), "Emission Color": c, "Emission Strength": em}))


def mat_soie():
    k = Noeuds("Soie_abysse")
    pos = k.n("TexCoord", sortie="Object")
    f = k.n("TexNoise", {"Vector": k.n("VectorMath", {0: pos, 1: (150.0, 150.0, 25.0)}, operation="MULTIPLY"), "Scale": 1.0})
    lw = k.n("LayerWeight", {"Blend": 0.35}, sortie="Facing")
    return k.fin(k.n("BsdfPrincipled", {"Base Color": k.mix(lw, (0.006, 0.030, 0.055, 1), (0.03, 0.14, 0.22, 1)), "Roughness": 0.34, "Anisotropic": 0.5, "Metallic": 0.25,
                                        "Sheen Weight": 0.5, "Sheen Tint": (0.3, 0.8, 1.0, 1), "Normal": k.bump(f, 0.005, 0.5)}))


# ------------------------------------------------------------------ nageoires
def nageoire(nom, racine, pointe, nb, pose, m_voile, m_rayon, m_lueur, courbe=0.18, gonfle=0.045, gros=0.026, vers=(0, 1, 0), feston=0.16):
    """Voile tendue entre des rayons. racine, pointe : lignes de points 3D ; courbe : flexion des rayons dans le sens `vers`."""
    nu, nv = nb * 14 + 1 - 14, 40
    u, v = np.linspace(0, 1, nu), np.linspace(0, 1, nv)
    R, T = spline(racine, nu), spline(pointe, nu)
    ph = u * (nb - 1)
    entre = np.abs(np.sin(np.pi * ph))
    vers = np.array(vers, float)

    def surf(i, longueur):
        t = (v * longueur)[:, None]
        return R[i] + (T[i] - R[i]) * t + vers * courbe * np.linalg.norm(T[i] - R[i]) * (t ** 2 - t * 0.35)
    P = np.array([surf(i, 1 - feston * entre[i] ** 0.8) for i in range(nu)])
    Nn = np.cross(np.gradient(P, axis=0), np.gradient(P, axis=1))
    Nn /= np.maximum(np.linalg.norm(Nn, axis=2, keepdims=True), 1e-9)
    onde = np.sin(np.pi * ph)[:, None] * np.sin(np.pi * np.clip(v, 0, 1)) [None] + 0.35 * np.sin(ph * 9)[:, None] * v[None] ** 3 * entre[:, None]
    P = P + Nn * (gonfle * onde)[..., None]
    o = maillage(nom, pose(P.reshape(-1, 3)), grille(nu, nv), m_voile)
    attribut(o.data, "v", np.tile(v, nu))
    lignes, ray, bouts = [], [], []
    for j in range(nb):
        i = j * 14
        l = surf(i, 1.05)
        lignes.append(pose(l))
        ray.append(gros * (1.5 * np.exp(-v * 9) + 1 - 0.82 * v))
        bouts.append(pose(l[-1:])[0])
    tube(nom + "_rayons", lignes, ray, m_rayon, resol=5)
    billes(nom + "_bouts", bouts, gros * 0.85, m_lueur)
    return o


def build():
    peau = charger_humain(vieux=0.0)
    me = peau.data
    set_coords(me, forme(coords(me), aretes(me)))
    base = me.copy()
    me = subdiviser(peau, 4)
    v = details(hors_des_yeux(coords(me)), normales(me))
    set_coords(me, v)
    n = normales(me)
    ax = np.abs(v[:, 0])
    face = (v[:, 1] < 0.7) & (n[:, 1] < 0.35)
    tache, halo = np.zeros(len(v)), np.zeros(len(v))
    for x, z, r in semer_taches():
        d = np.hypot(ax - x, (v[:, 2] - z))
        # sur le crâne qui fuit vers l'arrière, la vue de face écrase : rayon mesuré en tenant compte de la pente
        tache = np.maximum(tache, lisse(r * 1.15, r * 0.6, d) * face)
        halo = np.maximum(halo, np.exp(-(d / (r * 2.2)) ** 2) * face)
    v = v + n * (tache * 0.010)[:, None]
    set_coords(me, v)
    attribut(me, "tache", tache)
    attribut(me, "halo", halo)
    centre = np.exp(-(v[:, 0] / 0.5) ** 2 - ((v[:, 2] + 0.45) / 0.75) ** 2) * (v[:, 1] < -0.2)
    gorge = np.exp(-(v[:, 0] / 0.45) ** 2) * lisse(-0.9, -1.3, v[:, 2]) * lisse(0.3, -0.2, v[:, 1])
    attribut(me, "dos", np.clip(0.95 - 0.95 * centre - 0.85 * gorge - 0.25 * lisse(-1.8, -2.4, v[:, 2]), 0, 1))
    attribut(me, "levre", np.exp(-(v[:, 0] / 0.34) ** 4 - ((v[:, 2] + 0.73) / 0.075) ** 2) * (v[:, 1] < -0.8))
    ouie = np.zeros(len(v))
    for l in OUIES:
        d, t = distance_ligne(np.stack([ax, v[:, 2]], 1), spline(l, 24))
        ouie = np.maximum(ouie, lisse(0.030, 0.008, d) * np.sin(np.pi * np.clip(t, 0, 1)) ** 0.5 * (v[:, 1] < 0.6))
    attribut(me, "ouie", ouie)
    me.materials.append(mat_peau())

    pose = pose_tete(-13, 2, 2, -2.4, -1.2)
    arbre = arbre_de(peau)
    set_coords(me, pose(v))
    bm = bmesh.new()                                   # peau cachée par la robe
    bm.from_mesh(me)
    bmesh.ops.delete(bm, geom=[x for x in bm.verts if -(x.co.z + 2.98) * 0.78 + abs(x.co.x) * 0.62 > 0.10], context="VERTS")
    bm.to_mesh(me)
    bm.free()

    mg, mc = mat_oeil(), mat_cornee(rug=0.02)
    for s in (1, -1):
        c = pose(np.array([YEUX * (s, 1, 1)]))[0]
        oeil("Oeil%d" % s, c, R_OEIL * GROSSI, (s * 0.4, -11.5, 0.1), mg, mc, ouverture=0.86, creux=0.10, bombe=0.07)

    m_v, m_r, m_l = mat_voile(), mat_rayon(), mat_lueur()

    def cote(s, y, z):
        q = arbre.ray_cast(Vector((s * 3, y, z)), Vector((-s, 0, 0)))[0]
        return np.array(q) - np.array([s * 0.02, 0, 0])
    for s in (1, -1):
        m = np.array([s, 1, 1.0])
        rac = [cote(s, y, z) for y, z in ((0.10, 0.55), (0.02, 0.30), (0.0, 0.02), (0.05, -0.25), (0.14, -0.48))]
        nageoire("Voile%d" % s, rac, [np.array(p) * m for p in ((1.12, 0.95, 1.42), (1.55, 0.85, 0.98), (1.72, 0.72, 0.38), (1.52, 0.60, -0.22), (1.12, 0.48, -0.72))],
                 7, pose, m_v, m_r, m_l)
        rac = [cote(s, y, z) for y, z in ((0.0, -0.58), (0.0, -0.72), (0.05, -0.86))]
        nageoire("Voilette%d" % s, rac, [np.array(p) * m for p in ((1.02, 0.30, -0.86), (0.92, 0.28, -1.12), (0.72, 0.26, -1.30))],
                 4, pose, m_v, m_r, m_l, gros=0.017, gonfle=0.02)

    def dessus(y):
        q = arbre.ray_cast(Vector((0.0, y, 4)), Vector((0, 0, -1)))[0]
        return np.array(q) - np.array([0, 0, 0.02])
    ys = np.linspace(-0.62, 1.1, 7)
    rac = [dessus(y) for y in ys]
    hau = [0.05, 0.15, 0.25, 0.32, 0.36, 0.34, 0.25]
    nageoire("Crete", rac, [r + np.array([0, 0.45 * h + 0.1, h]) for r, h in zip(rac, hau)], 7, pose, m_v, m_r, m_l, courbe=0.1, gonfle=0.03, gros=0.02)

    parure(base, arbre, pose, m_l)
    for nom, f in (("Contour_g", 0.75), ("Contour_d", 0.65)):
        bpy.data.lights[nom].energy *= f               # la peau humide renvoie beaucoup le contour
    common.area("Reflet_yeux", (-1.8, -10.0, 2.2), 1.2, 90, (0.9, 0.97, 1.0), (0, -1, 0))
    common.area("Dessous", (0.5, -5.0, -4.5), 2.5, 90, (0.35, 0.85, 1.0), (0, -0.8, -0.4))     # reflets d'eau par en dessous
    for l in bpy.data.lights:
        l.shape = "DISK"                               # reflets ronds dans les grands yeux


def parure(base, arbre, pose, m_l):
    argent = or_("Argent", (0.72, 0.78, 0.82), 0.22)
    # diadème : deux fils d'argent posés sur le front, goutte lumineuse au centre
    li, ra = [], []
    for dz, r in ((0.0, 0.012), (0.055, 0.007)):
        x = np.linspace(-0.62, 0.62, 120)
        z = 0.50 + dz + 0.42 * np.abs(x) ** 1.2 - 0.10 * np.exp(-(x / 0.07) ** 2)
        l = sur_surface(arbre, np.stack([x, z], 1), 0.012)
        li.append(pose(l)); ra.append(r)
    tube("Diademe", li, ra, argent)
    g = sur_surface(arbre, [(0, 0.40)], 0.02)
    billes("Goutte", list(pose(g)), 0.042, m_l, (0.75, 0.6, 1.35))
    a = np.linspace(0, 2 * np.pi, 50)
    tube("Serti", [pose(g[0] + np.stack([0.040 * np.cos(a), np.full(50, -0.002), 0.066 * np.sin(a)], 1))], 0.009, argent)

    # drapé de soie : encolure large qui laisse voir le cou et les clavicules
    robe = habit_de_corps(base, 0.07, 5, 3, -1.75)
    soie = mat_soie()
    plan_n = np.array([-0.62, 0.0, 0.78])
    for s in (1, -1):
        bm = bmesh.new()
        bm.from_mesh(robe.data)
        for co, no in (((s * 0.001, 0, 0), (s, 0, 0)), ((0, 0, -2.98), (s * plan_n[0], 0, plan_n[2]))):
            inner = co[2] == 0
            bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=1e-5, plane_co=co, plane_no=no, clear_inner=inner, clear_outer=not inner)
        me = bpy.data.meshes.new("Robe")
        bm.to_mesh(me)
        bm.free()
        v, n = coords(me), normales(me)
        nor = np.array([s * plan_n[0], 0, plan_n[2]])
        d = -(v - np.array([0, 0, -2.98])) @ nor                     # distance à l'encolure
        pl = np.sin(d * 17 + 1.8 * bruit(v * 1.1, 2) + 2.2 * np.abs(v[:, 0])) * 0.030 * lisse(0.02, 0.2, d) + bruit(v * 2.5, 7) * 0.03
        v2 = v + n * pl[:, None]
        set_coords(me, v2)
        bpy.context.collection.objects.link(bpy.data.objects.new("Robe%d" % s, me))
        me.materials.append(soie)
        b = v2[d < 0.004]
        an = np.arctan2(b[:, 0] * s, -(b[:, 1] - 0.25))
        o = np.argsort(an)
        an, b = an[o], b[o]
        cible = np.linspace(an[0], an[-1], 120)
        l = np.stack([np.interp(cible, an, b[:, i]) for i in range(3)], 1)
        for _ in range(5):
            l[1:-1] = (l[:-2] + l[2:] + 2 * l[1:-1]) / 4
        ray = np.full(120, 0.024)
        tube("Encolure%d" % s, [l, l - nor * 0.06 + np.array([0, -0.01, 0.0])], [ray, ray * 0.4], argent)
    bpy.data.objects.remove(robe)

    # collier de navigatrice : fils d'argent et perles de nacre, pierre centrale
    li, perles = [], []
    for k, (z0, lar) in enumerate(((-2.10, 0.60), (-2.27, 0.74))):
        x = np.linspace(-1.22 * lar, 1.22 * lar, 110)
        l = sur_surface(arbre, np.stack([x, z0 + 0.42 * (np.abs(x) / lar) ** 2.2], 1), 0.018)
        li.append(l)
        perles += list(l[4:-4:6] + np.array([0, -0.012, -0.02]))
    tube("Collier", li, 0.010, argent)
    nacre = Noeuds("Nacre")
    nacre = nacre.fin(nacre.n("BsdfPrincipled", {"Base Color": (0.55, 0.68, 0.70, 1), "Roughness": 0.18, "Coat Weight": 1.0, "Subsurface Weight": 0.2, "Subsurface Scale": 0.03,
                                                 "Thin Film Thickness": 420.0, "Thin Film IOR": 1.5}))
    billes("Perles", perles, 0.026, nacre)
    c = sur_surface(arbre, [(0, -2.40)], 0.05)
    billes("Pendentif", list(c), 0.075, m_l, (0.8, 0.5, 1.4))
    for r in (0.085, 0.125):
        tube("Pend%d" % (r * 1000), [c[0] + np.stack([r * 0.85 * np.cos(a), 0.012 - 0.1 * (r - 0.085) + 0 * a, r * 1.35 * np.sin(a)], 1)], 0.011, argent)
