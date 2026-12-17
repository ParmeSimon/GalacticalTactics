"""
Portrait orrhun (« Colosses minéraux ») : un géant de roche millénaire. Un visage massif est déformé depuis la tête
humaine CC0, fondu avec des colonnes de basalte (barbe, couronne) dans un champ de distance, puis sculpté :
éclats, strates d'érosion, fissures où luit le magma. Mousse, minerai et cristaux d'ambre par-dessus.
"""
import math

import bpy
import numpy as np
from mathutils import Matrix

from common import area
from synthari import Mat, _hash, adoucir, attribut, courbe, distance, fbm, humain, lisse, maillage, subdiviser

PAS = .020
ANGLE = math.radians(-8)


def forme():
    """Tête humaine poussée vers le colosse : arcade en surplomb, orbites profondes, nez large, mâchoire énorme."""
    co, f, oreilles = humain()
    vois = oreilles.copy()
    for _ in range(2):
        vois[f[vois[f].any(1)]] = True
    co = adoucir(co, f, 260, vois)
    x, y, z = co.T.astype(float)
    ax = np.abs(x)
    av = lisse(.2, -.5, y)                                                  # avant du visage
    orb = np.exp(-(((ax - .32) / .20) ** 2 + ((z - .15) / .13) ** 2)) * av
    pau = np.exp(-(((ax - .32) / .17) ** 2 + ((z - .235) / .05) ** 2)) * av  # paupière haute, lourde
    z = z - .045 * pau
    y = y + .17 * orb
    arc = np.exp(-((z - .40) / .13) ** 2) * lisse(.95, .55, ax) * av        # arcade
    y, z = y - .21 * arc, z - .07 * arc * lisse(.42, .05, ax)
    nez = np.exp(-((x / .20) ** 2 + ((z + .17) / .26) ** 2)) * av
    x, y = x * (1 + .60 * nez), y - .24 * nez
    pom = np.exp(-(((ax - .56) / .18) ** 2 + ((z + .12) / .13) ** 2)) * av  # pommettes
    x, y = x + np.sign(x) * .12 * pom, y - .13 * pom
    creux = np.exp(-(((ax - .52) / .13) ** 2 + ((z + .45) / .14) ** 2)) * av
    y = y + .15 * creux
    ma = lisse(-.30, -.80, z) * lisse(-2.0, -1.2, z)                       # mâchoire
    x = x * (1 + .42 * ma)
    y = y - .16 * ma * av
    lev = np.exp(-((x / .42) ** 4 + ((z + .60) / .13) ** 2)) * av            # lèvres de pierre, menton en bloc
    y = y - .10 * lev
    men = np.exp(-((x / .36) ** 4 + ((z + .95) / .15) ** 2)) * av
    y = y - .14 * men
    z = z - .16 * lisse(-.75, -1.15, z)
    x = x * (1 + .10 * lisse(-.1, .7, z))
    z = np.where(z > .5, .5 + (z - .5) * .82, z)                           # front bas et large
    b = lisse(-1.0, -1.7, z)
    x = x * (1 + .28 * b)
    z = z + .30 * b * lisse(.5, 1.6, np.abs(x))                            # trapèzes énormes
    y = y * (1 + .15 * b)
    return np.stack([x, y, z], 1).astype(np.float32), f


def colonnes():
    """Colonnes de basalte : (centre haut, axe, longueur, rayon, angle)."""
    rng = np.random.default_rng(12)
    out = []
    # Barbe : trois rangs suspendus à la mâchoire, les plus longues au milieu.
    for rang, (ry, dz, n) in enumerate([(0, 0, 10), (.15, .05, 9), (.30, .08, 9)]):
        for i in range(n):
            t = (i - (n - 1) / 2) / ((n - 1) / 2)
            a = t * 1.12
            x = math.sin(a) * .80
            y = -1.00 * math.cos(a) + .10 + ry + rng.normal(0, .02)
            haut = -1.26 + .52 * abs(t) ** 1.6 + dz
            long = (.34 + .42 * (1 - abs(t) ** 1.3)) * rng.uniform(.55, 1.25) + .06
            out.append((np.array([x, y, haut]), np.array([-.08 * t, .02, -1.0]), long, rng.uniform(.080, .098), rng.uniform(0, 1), 0))
    # Couronne : affleurements dressés sur le crâne, inclinés vers l'arrière et l'extérieur.
    for i in range(34):
        a = rng.uniform(-1.5, 1.5)
        r = rng.uniform(.45, .86)
        p = np.array([math.sin(a) * r * .92, .18 + math.cos(a) * r * .45 - .10, 1.12 - .62 * r * r])
        out.append((p - np.array([0, 0, .25]), np.array([p[0] * .75, .30, 1.0]), rng.uniform(.40, .85) * (.80 + .40 * abs(math.sin(a))), rng.uniform(.085, .15), rng.uniform(0, 1), 1))
    # Épaules.
    for s in (-1, 1):
        for i in range(15):
            x = s * rng.uniform(1.25, 2.35)
            p = np.array([x, rng.uniform(.0, .65), -1.55 - .34 * (abs(x) - 1.2)])
            out.append((p, np.array([s * rng.uniform(.15, .6), rng.uniform(-.1, .3), 1.0]), rng.uniform(.25, .75), rng.uniform(.08, .17), rng.uniform(0, 1), 1))
    return out


def boucher(co, f):
    """Triangles du corps, trous fermés par un éventail (le champ de distance exige un volume clos)."""
    ar = np.concatenate([f[:, [k, (k + 1) % 4]] for k in range(4)])
    cle = np.sort(ar, 1)
    _, inv, nb = np.unique(cle, axis=0, return_inverse=True, return_counts=True)
    bord = ar[nb[inv.ravel()] == 1]
    suite = {int(a): int(b) for a, b in bord}
    pts, tri = list(co), [f[:, [0, 1, 2]], f[:, [0, 2, 3]]]
    while suite:
        a = next(iter(suite))
        boucle = [a]
        while boucle[-1] in suite:
            boucle.append(suite.pop(boucle[-1]))
        c = len(pts)
        pts.append(co[boucle].mean(0))
        tri.append(np.array([[boucle[i + 1], boucle[i], c] for i in range(len(boucle) - 1)]))
    return np.array(pts, np.float32), np.concatenate(tri)


def champ(co, f):
    """Champ de distance corps + colonnes, ramené en maillage régulier."""
    import openvdb as vdb
    co, tri = boucher(co, f)
    tr = vdb.createLinearTransform(PAS)
    ls = vdb.FloatGrid.createLevelSetFromPolygons(co, triangles=tri.astype(np.uint32), transform=tr, halfWidth=9)
    lo, hi = np.array([-3.1, -1.9, -3.5]), np.array([3.1, 1.9, 2.1])
    i0 = np.round(lo / PAS).astype(int)
    n = np.round((hi - lo) / PAS).astype(int)
    d = np.zeros(tuple(n), np.float32)
    ls.copyToArray(d, ijk=tuple(int(v) for v in i0))
    for c, axe, lg, r, rot, _ in colonnes():
        axe = axe / np.linalg.norm(axe)
        e1 = np.cross(axe, [0, 1, .01])
        e1 /= np.linalg.norm(e1)
        e2 = np.cross(axe, e1)
        bout = c + axe * lg
        a = np.maximum(np.floor((np.minimum(c, bout) - r - .12) / PAS).astype(int) - i0, 0)
        b = np.minimum(np.ceil((np.maximum(c, bout) + r + .12) / PAS).astype(int) - i0, n)
        if (b <= a).any():
            continue
        g = np.stack(np.meshgrid(*[np.arange(a[k], b[k]) for k in range(3)], indexing="ij"), -1) * PAS + i0 * PAS - c
        h = g @ axe
        u, v = g @ e1, g @ e2
        rr = r * (1 - .12 * np.clip(h / lg, 0, 1))
        hexa = np.max([np.abs(u * math.cos(t + rot) + v * math.sin(t + rot)) for t in (0, math.pi / 3, 2 * math.pi / 3)], 0) - rr
        # Bout cassé en biais.
        coupe = h - lg + (u * math.cos(rot * 9) + v * math.sin(rot * 9)) * .55
        s = np.maximum(np.maximum(hexa, coupe), -h - .05).astype(np.float32)
        z = d[a[0]:b[0], a[1]:b[1], a[2]:b[2]]
        k = .02
        m = np.clip(.5 + .5 * (z - s) / k, 0, 1)
        z[...] = z * (1 - m) + s * m - k * m * (1 - m)
    grid = vdb.FloatGrid(9 * PAS)
    grid.copyFromArray(d, ijk=tuple(int(v) for v in i0))
    grid.transform = tr
    p, q = grid.convertToQuads(0.0)
    return np.asarray(p, np.float32), np.asarray(q).astype(np.int64)


def pres_colonnes(co):
    """1 sur les colonnes de basalte (à ne pas retailler comme le reste)."""
    out = np.zeros(len(co), np.float32)
    for c, axe, lg, r, _, _ in colonnes():
        axe = axe / np.linalg.norm(axe)
        i = np.flatnonzero((np.abs(co - (c + axe * lg / 2)) < lg / 2 + r + .05).all(1))
        g = co[i] - c
        h = g @ axe
        d = np.linalg.norm(g - h[:, None] * axe, axis=1)
        out[i] = np.maximum(out[i], lisse(r * 1.35, r * 1.16, d) * lisse(-.02, .08, h))
    return out


def voronoi(p, graine):
    """Cellules de Voronoï 3D (grille décalée) : indice des deux plus proches et leurs distances."""
    i = np.floor(p).astype(np.int64)
    f1, f2 = np.full(len(p), 9., np.float32), np.full(len(p), 9., np.float32)
    c1, c2 = np.zeros(len(p), np.int64), np.zeros(len(p), np.int64)
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            for dz in (-1, 0, 1):
                j = i + np.array([dx, dy, dz])
                s = np.stack([j[:, k] + .08 + .84 * _hash(j[:, 0], j[:, 1], j[:, 2], graine + k) for k in range(3)], 1)
                d = np.linalg.norm(p - s, axis=1).astype(np.float32)
                cle = (j[:, 0] + 500) * 1000003 + (j[:, 1] + 500) * 1009 + j[:, 2] + 500
                pr = d < f1
                se = ~pr & (d < f2)
                f2 = np.where(pr, f1, np.where(se, d, f2))
                c2 = np.where(pr, c1, np.where(se, cle, c2))
                f1, c1 = np.where(pr, d, f1), np.where(pr, cle, c1)
    return f1, f2, c1, c2


def eclats(co, no, taille, force, graine):
    """Taille de pierre : chaque cellule est aplatie sur son plan moyen, avec une arête vive entre voisines."""
    f1, f2, c1, c2 = voronoi(co / taille + .15 * fbm(co * 2 / taille, 2, graine + 7)[:, None], graine)
    cles, inv = np.unique(c1, return_inverse=True)
    nb = np.bincount(inv)[:, None]
    cen = np.stack([np.bincount(inv, co[:, k]) for k in range(3)], 1) / nb
    nor = np.stack([np.bincount(inv, no[:, k]) for k in range(3)], 1)
    nor /= np.linalg.norm(nor, axis=1, keepdims=True) + 1e-9
    # Légère bascule au hasard : les facettes n'accrochent pas toutes la lumière pareil.
    nor += np.random.default_rng(graine).normal(0, .10, nor.shape)
    nor /= np.linalg.norm(nor, axis=1, keepdims=True)
    j2 = np.clip(np.searchsorted(cles, c2), 0, len(cles) - 1)
    ok2 = cles[j2] == c2

    def vers(j):
        n = nor[j]
        d = -((co - cen[j]) * n).sum(1)
        c = (n * no).sum(1)
        return np.clip(d, -taille * .30, taille * .30) * lisse(.15, .6, c), n
    d1, n1 = vers(inv)
    d2, n2 = vers(j2)
    w = .5 - .5 * np.clip((f2 - f1) / .10, 0, 1)
    w = np.where(ok2, w, 0)
    return co + ((d1 * (1 - w))[:, None] * n1 + (d2 * w)[:, None] * n2) * np.asarray(force)[:, None]


def normales(co, f):
    n = np.cross(co[f[:, 2]] - co[f[:, 0]], co[f[:, 3]] - co[f[:, 1]])
    out = np.stack([sum(np.bincount(f[:, c], n[:, k], len(co)) for c in range(4)) for k in range(3)], 1)
    return (out / (np.linalg.norm(out, axis=1, keepdims=True) + 1e-12)).astype(np.float32)


# Grandes fissures du visage (x, z), tracées à la main : front, oeil gauche, joue, mâchoire, buste.
FISSURES = [
    ([(-.16, 1.25), (-.10, .95), (-.22, .72), (-.14, .52), (-.24, .40)], .016),
    ([(-.22, .72), (-.42, .80), (-.60, .70)], .010),
    ([(.46, .62), (.50, .45), (.60, .25), (.56, .02), (.66, -.18), (.60, -.42), (.70, -.66), (.62, -.95)], .018),
    ([(.60, -.42), (.46, -.50), (.36, -.62)], .010),
    ([(-.66, -.30), (-.58, -.52), (-.66, -.80), (-.50, -1.0)], .013),
    ([(.30, -2.1), (.55, -2.4), (.48, -2.75), (.80, -3.1), (.75, -3.5)], .028),
    ([(-.9, -1.75), (-1.0, -2.2), (-.78, -2.5), (-.95, -2.9), (-.85, -3.4)], .026),
    ([(-1.0, -2.2), (-1.4, -2.3), (-1.7, -2.7)], .020),
    ([(1.3, -1.8), (1.25, -2.2), (1.5, -2.5), (1.45, -3.1)], .024),
]


def sculpter(co, f):
    co, f, no = subdiviser(co, f, 2)
    x, y, z = co.T
    visage = np.exp(-((x / .70) ** 6 + ((z + .28) / .95) ** 6)) * lisse(-.2, -.5, y)
    col = pres_colonnes(co)
    reste = 1 - .9 * col
    buste = lisse(-1.5, -2.0, z)
    co = eclats(co, no, 1.05, .9 * buste * reste, 2)
    co = eclats(co, no, .46, .85 * (1 - .86 * visage) * reste, 3)
    co = eclats(co, normales(co, f), .19, .75 * (1 - .55 * visage) * reste, 11)
    no = normales(co, f)
    x, y, z = co.T
    # Strates : bancs d'épaisseur inégale, les plus tendres creusés par l'érosion.
    h = z + .10 * x + .06 * y + .07 * fbm(co * 1.6, 3, 51)
    banc = h * 11 + 1.3 * np.sin(h * 7.3)
    k = np.floor(banc)
    fr = banc - k
    dur = _hash(k.astype(np.int64), k.astype(np.int64) * 0, k.astype(np.int64) * 0, 5)
    dur2 = _hash(k.astype(np.int64) + 1, k.astype(np.int64) * 0, k.astype(np.int64) * 0, 5)
    strate = dur + (dur2 - dur) * lisse(.80, 1.0, fr) - .45 * np.exp(-((fr - .88) / .07) ** 2)
    ou = lisse(-.25, .30, fbm(co * 1.1 + 5, 3, 61))
    cote = 1 - np.abs(no[:, 2]) ** 2
    co = co + no * (.040 * (strate - .5) * (.35 + .65 * ou) * cote * (1 - .70 * visage) * (1 - .75 * col) * (1 - .45 * buste))[:, None]
    co = eclats(co, normales(co, f), .075, .60 * (1 - .25 * visage) * (1 - .5 * col), 23)
    no = normales(co, f)
    # Grain, piqûres d'érosion.
    co = co + no * (.016 * (1 - .5 * col) * fbm(co * 6, 4, 71) + .012 * fbm(co * 24, 4, 81))[:, None]
    piq = lisse(.42, .62, fbm(co * 9 + 3, 3, 91))
    co = co - no * (.022 * piq)[:, None]
    # Fissures : réseau naturel rare + tracés principaux.
    q = co * 1.55 + .22 * np.stack([fbm(co * 3 + s, 3, 100 + s) for s in (1, 2, 3)], 1)
    f1, f2, _, _ = voronoi(q, 41)
    res = (f2 - f1) * .40
    rare = lisse(.02, .30, fbm(co * .8 + 8, 2, 111)) * (1 - visage)
    fis = lisse(.016, .003, res) * rare * .75
    # Le buste est un empilement de blocs : joints sombres et profonds entre eux.
    f1, f2, _, _ = voronoi(co / np.array([.95, .95, .62]) + .16 * np.stack([fbm(co * 2 + s, 3, 140 + s) for s in (1, 2, 3)], 1), 47)
    bloc = lisse(.085, .012, f2 - f1) * lisse(-1.55, -1.95, co[:, 2]) * reste * lisse(-.35, .05, fbm(co * .9 + 2, 2, 151))
    co = co - no * (.10 * bloc + .03 * lisse(.22, .05, f2 - f1) * buste * reste)[:, None]
    x, y, z = co.T
    jx = x + .045 * fbm(co * 5, 4, 121) + .012 * fbm(co * 22, 2, 123)
    jz = z + .045 * fbm(co * 5 + 9, 4, 122)
    for pts, larg in FISSURES:
        l = courbe(pts, 5)
        d = distance(jx, jz, 1.0, l)
        larg = larg * (.55 + .9 * lisse(-.3, .4, fbm(co * 3 + 4, 2, 131)))
        fis = np.maximum(fis, lisse(larg * 1.6, larg * .35, d) * (y < .1) * lisse(-.1, .25, -no[:, 1]))
    # Bouche : une entaille sombre ; plis creusés de part et d'autre du nez et sur le front.
    sec = np.zeros(len(co), np.float32)
    for pts, larg, fond in [([(-.46, -.70), (-.30, -.655), (0, -.665), (.30, -.655), (.46, -.70)], .030, .13), ([(.27, -.22), (.42, -.42), (.52, -.66), (.48, -.86)], .030, .05),
                            ([(-.50, .78), (-.2, .74), (.2, .77), (.50, .74)], .022, .035), ([(-.38, .95), (0, .92), (.40, .96)], .018, .03), ([(-.2, -.90), (0, -.87), (.2, -.90)], .03, .04)]:
        u = np.abs(jx) if pts[0][0] > 0 else jx
        sec = np.maximum(sec, fond * lisse(larg * 1.7, larg * .3, distance(u, jz, 1.0, courbe(pts, 5))) * lisse(-.35, -.55, y))
    co = co - no * (.085 * fis + sec)[:, None]
    return co, f, fis, piq


def mat_roche():
    m = Mat("Roche")
    fis = m.attr("fissure")
    gros, moyen, fin = m.bruit(1.3, 6, .6), m.bruit(6, 8, .62), m.bruit(42, 6, .7)
    strat = m.n("TexNoise", Vector=m.pos(1, (.7, .7, 5)), Scale=2.2, Detail=10, Roughness=.68, Distortion=.35).outputs[0]
    c = m.mix(m.plage(gros, .34, .66), (.095, .066, .046), (.235, .160, .100))
    c = m.mix(m.mth("MULTIPLY", m.plage(strat, .50, .60), .45), c, (.38, .225, .115))
    c = m.mix(m.mth("MULTIPLY", m.plage(strat, .45, .36), .4), c, (.045, .040, .038))
    c = m.mix(m.mth("MULTIPLY", m.plage(moyen, .58, .72), .55), c, (.36, .28, .20))
    c = m.mix(m.mth("MULTIPLY", m.plage(moyen, .44, .30), .6), c, (.035, .030, .028))
    # Arêtes éclaircies, creux sombres.
    pte = m.n("NewGeometry").outputs["Pointiness"]
    c = m.mix(m.mth("MULTIPLY", m.plage(pte, .515, .60), .55), c, (.42, .33, .24))
    ao = m.n("AmbientOcclusion", {"samples": 8}, Distance=.25).outputs["AO"]
    c = m.mix(m.plage(ao, .20, .85, .80, 0), c, (.012, .010, .009))
    # Paillettes de minerai.
    v = m.n("TexVoronoi", Vector=m.pos(), Scale=70)
    tir = m.n("SeparateColor", i0=v.outputs["Color"]).outputs[0]
    ore = m.mth("MULTIPLY", m.plage(tir, .86, .88), m.plage(m.bruit(2.1, 4), .55, .62))
    c = m.mix(ore, c, (.85, .48, .16))
    # Mousse et lichen sur ce qui regarde le ciel.
    nz = m.n("SeparateXYZ", i0=m.n("NewGeometry").outputs["Normal"]).outputs["Z"]
    mou = m.mth("MULTIPLY", m.plage(m.mth("ADD", nz, m.mth("MULTIPLY", m.mth("SUBTRACT", moyen, .5), 1.4)), .50, .78), m.plage(m.bruit(1.1, 3), .44, .58))
    mou = m.mth("MULTIPLY", mou, m.attr("mousse"))
    c = m.mix(mou, c, m.mix(m.plage(fin, .35, .65), (.022, .032, .008), (.095, .115, .028)))
    lic = m.mth("MULTIPLY", m.plage(m.bruit(4.2, 9, .72), .61, .64), m.plage(m.bruit(.9, 2), .48, .6))
    c = m.mix(m.mth("MULTIPLY", lic, .65), c, (.40, .40, .30))
    # Magma au fond des fissures, roche rougie autour.
    chaud = m.mth("MULTIPLY", m.plage(fis, .45, .95), m.plage(m.bruit(3.0, 4), .30, .60, .25, 1))
    cm = m.mix(m.plage(chaud, .25, .95), (.95, .07, .002), (1.0, .30, .02))
    c = m.mix(m.plage(fis, .12, .5), c, (.02, .010, .006))
    m.set(Base_Color=c, Roughness=m.mth("SUBTRACT", .92, m.mth("MULTIPLY", m.mth("ADD", ore, m.plage(moyen, .4, .7, 0, .25)), .7)), Metallic=ore, Specular_IOR_Level=.4,
          Emission_Color=cm, Emission_Strength=m.mth("MULTIPLY", m.mth("POWER", chaud, 1.8), 1.9))
    h = m.mth("ADD", m.mth("ADD", m.mth("MULTIPLY", fin, .5), m.mth("MULTIPLY", moyen, .8)), m.mth("MULTIPLY", m.mth("MULTIPLY", m.bruit(95, 3, .7), mou), 1.6))
    m.set(Normal=m.relief(h, .7, .032))
    return m.m


def yeux():
    """Braises sous l'arcade : coeur clair, iris ambré, bord presque éteint."""
    m = Mat("Braise")
    p = m.n("SeparateXYZ", i0=m.n("TexCoord").outputs["Object"])
    r = m.mth("SQRT", m.mth("ADD", m.mth("POWER", p.outputs["X"], 2), m.mth("POWER", p.outputs["Z"], 2)))
    c = m.mix(m.plage(r, .022, .045), (1.0, .55, .12), (1.0, .19, .004))
    st = m.mth("MULTIPLY", m.mth("ADD", m.plage(r, .016, .034, 3.2, 0), m.plage(r, .045, .115, .95, .05)), m.plage(m.bruit(22, 4), .3, .6, .55, 1))
    m.set(Base_Color=(.03, .015, .008, 1), Roughness=.2, Coat_Weight=.6, Emission_Color=c, Emission_Strength=st)
    for s in (-1, 1):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=64, ring_count=32, radius=.165, location=(s * .312, -.640, .145))
        bpy.ops.object.shade_smooth()
        bpy.context.object.data.materials.append(m.m)


def cristaux():
    """Cristaux d'ambre en grappes : tempe, couronne, épaules, joue."""
    m = Mat("Cristal")
    n = m.bruit(5, 5)
    m.set(Base_Color=(1.0, .50, .09, 1), Roughness=m.plage(n, .3, .7, .03, .16), Transmission_Weight=.94, IOR=1.55,
          Emission_Color=(1.0, .28, .02, 1), Emission_Strength=m.plage(n, .45, .75, .04, .45))
    rng = np.random.default_rng(5)
    grappes = [((.80, -.05, .62), (.75, -.35, .65), 9, .30), ((-.62, .0, .98), (-.45, -.3, .9), 8, .34), ((-1.75, -.12, -1.72), (-.2, -.45, 1), 12, .46),
               ((1.62, -.05, -1.66), (.3, -.45, 1), 9, .40), ((-.80, -.32, -.62), (-.8, -.6, .15), 6, .17)]
    for p, axe, nb, taille in grappes:
        p, axe = np.array(p), np.array(axe) / np.linalg.norm(axe)
        for i in range(nb):
            d = axe + rng.normal(0, .30, 3)
            d /= np.linalg.norm(d)
            e1 = np.cross(d, [.3, 1, .2])
            e1 /= np.linalg.norm(e1)
            e2 = np.cross(d, e1)
            lg = taille * rng.uniform(.45, 1.1)
            r = lg * rng.uniform(.11, .18)
            o = p + rng.normal(0, taille * .20, 3) - d * taille * .25
            a = np.arange(6) * math.pi / 3 + rng.random()
            irr = rng.uniform(.8, 1.2, 6)
            an = [o + (e1 * math.cos(t) + e2 * math.sin(t)) * r * k for t, k in zip(a, irr)]
            hb = [q + d * (lg * .78 + rng.uniform(-.05, .05) * lg) for q in an]
            co = an + hb + [o + d * lg * 1.02 + e1 * r * .25, o - d * .01]
            me = bpy.data.meshes.new("Cristal")
            me.from_pydata([tuple(v) for v in co], [], [(j, (j + 1) % 6, 6 + (j + 1) % 6, 6 + j) for j in range(6)] + [(6 + j, 6 + (j + 1) % 6, 12) for j in range(6)] + [((j + 1) % 6, j, 13) for j in range(6)])
            me.materials.append(m.m)
            ob = bpy.data.objects.new("Cristal", me)
            bpy.context.collection.objects.link(ob)
            b = ob.modifiers.new("b", "BEVEL")
            b.width, b.segments = r * .06, 2


def build():
    co, f = forme()
    co, f, _ = subdiviser(co, f, 2)
    co, f = champ(co, f)
    co, f, fis, piq = sculpter(co, f)
    tourne = ANGLE * lisse(-2.2, -1.2, co[:, 2])
    pose = np.stack([co[:, 0] * np.cos(tourne) - co[:, 1] * np.sin(tourne), co[:, 0] * np.sin(tourne) + co[:, 1] * np.cos(tourne), co[:, 2]], 1)
    ob = maillage("Colosse", pose, f, [mat_roche()])
    attribut(ob, "fissure", fis)
    x, y, z = co.T
    attribut(ob, "mousse", 1 - .85 * np.exp(-((x / .7) ** 4 + ((z + .25) / .75) ** 4)) * (y < 0))
    yeux()
    cristaux()
    for o in bpy.data.objects:                                              # yeux et cristaux suivent la tête
        if o.type == "MESH" and o.name.split(".")[0] in ("Sphere", "Cristal"):
            haut = o.location.z if o.name.startswith("Sphere") else o.data.vertices[0].co.z
            if haut > -1.2:
                o.matrix_world = Matrix.Rotation(ANGLE, 4, "Z") @ Matrix.Translation(o.location)
    bpy.data.objects["Principale"].data.energy = 820
    # Lumière rasante chaude pour faire parler les strates.
    area("Rasante", (-5.5, -2.0, 3.5), 1.2, 420, (1.0, .80, .58))
