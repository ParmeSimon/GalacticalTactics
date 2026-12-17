"""
Portrait nysseen (« Enfants des nébuleuses ») : un visage d'énergie pure. La peau est une fenêtre sur une nébuleuse
étoilée, dessinée par une lueur de contour ; le crâne, la nuque et les épaules s'effilochent en gaz et en filaments.
"""
import math
import os
import tempfile

import bpy
import numpy as np

from common import area
from synthari import Mat, adoucir, attribut, fbm, humain, lisse, maillage, subdiviser

VIOLET = (.42, .16, 1.0)
LILAS = (.78, .55, 1.0)
ANGLE = math.radians(8)
OEIL = np.array([.345, -.70, .13])


def forme():
    """Tête étirée, mâchoire fine, grands yeux obliques, cou mince, épaules tombantes."""
    co, f, oreilles = humain()
    voisins = oreilles.copy()
    for _ in range(2):
        voisins[f[voisins[f].any(1)]] = True
    co = adoucir(co, f, 260, voisins)
    x, y, z = co.T.astype(float)
    ax = np.abs(x)
    # Yeux agrandis et inclinés : on dilate la peau autour de chaque oeil.
    for s in (-1, 1):
        dx, dz = x - s * .311, z - .18
        w = np.exp(-((dx / .24) ** 2 + (dz / .20) ** 2)) * (y < -.35)
        a = -s * .20 * w
        ex, ez = dx * (1 + .42 * w), dz * (1 + .95 * w)
        x = s * .311 + ex * np.cos(a) + ez * np.sin(a) + s * .034 * w
        z = .18 - ex * np.sin(a) + ez * np.cos(a) - .05 * w
    # Nez et bouche plus discrets.
    nez = np.exp(-((x / .15) ** 2 + ((z + .27) / .17) ** 2)) * (y < -.8)
    x = x * (1 - .28 * nez)
    y = y + .07 * nez
    bouche = np.exp(-((x / .32) ** 2 + ((z + .62) / .15) ** 2)) * (y < -.5)
    x = x * (1 - .24 * bouche)
    y = y + .025 * bouche
    # Mâchoire, pommettes, crâne, cou.
    bas = lisse(-.15, -1.1, z) * lisse(-1.9, -1.2, z)
    x = x * (1 - .20 * bas)
    pom = np.exp(-(((ax - .56) / .17) ** 2 + ((z + .14) / .13) ** 2)) * (y < .1)
    x, y = x + np.sign(x) * .05 * pom, y - .05 * pom
    creux = np.exp(-(((ax - .48) / .15) ** 2 + ((z + .52) / .2) ** 2)) * (y < 0)
    x, y = x - np.sign(x) * .06 * creux, y + .06 * creux
    haut = np.clip(z - .35, 0, None)
    y = y + haut * .34
    z = z + haut * .24
    cou = lisse(-.95, -1.2, z) * lisse(-1.95, -1.45, z)
    x = x * (1 - .24 * cou)
    ep = lisse(-1.25, -2.0, z)
    x = x * (1 - .16 * ep)
    z = z - .28 * lisse(-.9, -1.7, z) - .10 * np.clip(np.abs(x) - .7, 0, 3) * ep
    # Tête tournée de quelques degrés ; le cou suit en douceur.
    a = ANGLE * lisse(-1.75, -1.05, z)
    x, y = x * np.cos(a) - y * np.sin(a), x * np.sin(a) + y * np.cos(a)
    co = np.stack([x, y, z], 1).astype(np.float32)
    return subdiviser(co, f, 4)


def mat_peau():
    m = Mat("Peau")
    tex = m.n("TexCoord")
    nor = m.n("VectorTransform", {"vector_type": "NORMAL", "convert_from": "WORLD", "convert_to": "CAMERA"}, i0=m.n("NewGeometry").outputs["Normal"]).outputs[0]
    # Le ciel intérieur est vu « à travers » la peau : coordonnées d'écran, décalées par la normale comme dans du verre.
    ecran = m.n("VectorMath", {"operation": "MULTIPLY_ADD"}, i0=nor, i1=(.30, .30, .30), i2=tex.outputs["Object"]).outputs[0]
    def brt(ech, det=7, rug=.58, dist=0.6, off=0.0):
        v = m.n("Mapping", Vector=ecran, Location=(off, off, off)).outputs[0]
        return m.n("TexNoise", Vector=v, Scale=ech, Detail=det, Roughness=rug, Distortion=dist).outputs[0]
    n1, n2, n3 = brt(.95, 6, .52), brt(1.15, 6, .52, off=7.1), brt(1.9, 8, .56, 1.0, 3.3)
    gaz = m.mix(m.plage(n1, .36, .66), (.012, .006, .07), (.17, .035, .55))
    gaz = m.mix(m.plage(n2, .52, .80), gaz, (.48, .07, .62))
    gaz = m.mix(m.plage(n3, .54, .82, 0, .8), gaz, (.10, .20, .95))
    gaz = m.mix(m.plage(n3, .46, .30, 0, .85), gaz, (.004, .002, .02))
    etoiles = None
    for ech, r, seuil in ((9, .055, .55), (22, .075, .6), (45, .10, .72)):
        v = m.n("TexVoronoi", Vector=ecran, Scale=ech)
        pt = m.plage(v.outputs["Distance"], 0, r, 1, 0)
        tir = m.n("SeparateColor", i0=v.outputs["Color"]).outputs[0]
        pt = m.mth("MULTIPLY", m.mth("POWER", pt, 2.0), m.plage(tir, seuil, 1.0, 0, 1))
        etoiles = pt if etoiles is None else m.mth("ADD", etoiles, pt)
    face = m.n("LayerWeight", Blend=.5).outputs["Facing"]
    bord = m.mth("POWER", face, 3.4)
    # Modelé : la nébuleuse est plus vive du côté éclairé (haut gauche), éteinte dans les creux.
    jour = m.n("VectorMath", {"operation": "DOT_PRODUCT"}, i0=m.n("NewGeometry").outputs["Normal"], i1=(-.50, -.55, .67)).outputs["Value"]
    ao = m.n("AmbientOcclusion", {"samples": 8}, Distance=.35).outputs["AO"]
    jour = m.mth("MULTIPLY", m.mth("ADD", m.plage(jour, -.20, 1.0, .13, 1.0), .0), m.plage(ao, .35, .95, .12, 1.0))
    # Veines d'énergie : lignes de niveau d'un bruit, sur la surface.
    veine = m.mth("ABSOLUTE", m.mth("SUBTRACT", m.bruit(2.6, 3, .5), .5))
    veine = m.mth("MULTIPLY", m.plage(veine, 0, .010, 1, 0), m.mth("MULTIPLY", m.plage(m.bruit(1.7, 2), .45, .65), m.attr("veine")))
    e1 = m.n("Emission", Color=gaz, Strength=m.mth("MULTIPLY", jour, 2.0)).outputs[0]
    e2 = m.n("Emission", Color=(.9, .85, 1, 1), Strength=m.mth("MULTIPLY", etoiles, 14)).outputs[0]
    e3 = m.n("Emission", Color=m.mix(bord, VIOLET, (.62, .36, 1.0)), Strength=m.mth("MULTIPLY", bord, 1.5)).outputs[0]
    e4 = m.n("Emission", Color=(.62, .45, 1, 1), Strength=m.mth("MULTIPLY", veine, .55)).outputs[0]
    som = m.n("AddShader", i0=m.n("AddShader", i0=e1, i1=e2), i1=m.n("AddShader", i0=e3, i1=e4))
    m.set(Base_Color=(.10, .035, .30, 1), Roughness=.42, Coat_Weight=.25, Coat_Roughness=.2)
    m.set(Normal=m.relief(m.bruit(5, 4), .12, .02))
    plein = m.n("AddShader", i0=som, i1=m.bsdf.outputs[0])
    # Dissolution : l'opacité vient du maillage, rongée par un bruit ; bord de rongement incandescent.
    op = m.mth("ADD", m.attr("opacite"), m.mth("MULTIPLY", m.mth("SUBTRACT", m.bruit(3.4, 8, .62), .5), 1.15))
    feu = m.n("AddShader", i0=plein, i1=m.n("Emission", Color=(*VIOLET, 1), Strength=m.plage(op, .80, .35, 0, .9)))
    fin = m.n("MixShader", i0=m.plage(op, .22, .85, 0, .96), i1=m.n("BsdfTransparent"), i2=feu)
    m.put(m.out.inputs[0], fin.outputs[0])
    return m.m


def mat_ruban():
    m = Mat("Filament")
    t, teinte = m.attr("t"), m.attr("teinte")
    c = m.mix(m.plage(teinte, 0, .5), (.35, .14, 1.0), (.62, .34, 1.0))
    c = m.mix(m.plage(teinte, .6, 1.0), c, (1.0, .35, .85))
    f = m.mth("MULTIPLY", m.mth("MULTIPLY", m.plage(t, 0, .12), m.plage(t, .25, 1.0, 1, 0)), m.attr("force"))
    e = m.n("Emission", Color=c, Strength=f)
    m.put(m.out.inputs[0], m.n("AddShader", i0=e, i1=m.n("BsdfTransparent")).outputs[0])
    return m.m


def filaments(co, no, mat):
    """Rubans très fins qui partent du crâne, de la nuque et des épaules, portés par un courant tourbillonnant."""
    rng = np.random.default_rng(7)
    x, y, z = co.T
    tete = (z > -.2) * lisse(-.15, .9, y + .55 * np.clip(z - .5, 0, 2)) * (no[:, 1] > .0) * lisse(-.1, .9, z)
    epaules = (z < -1.45) * (z > -3.4) * (no[:, 2] > .05) * lisse(.35, 1.3, np.abs(x)) * .45
    poids = tete + epaules * .25
    n, pas = 3400, 60
    i = rng.choice(len(co), n, p=poids / poids.sum())
    # Mèches : les départs sont groupés autour de quelques centaines de guides.
    p = co[i].astype(float)
    haut = z[i] > -.5
    long = rng.uniform(.4, 1.0, n) * np.where(haut, 2.5, 1.1)
    v = no[i].astype(float)
    traj = [p.copy()]
    for k in range(pas):
        s = k / pas
        q = p * .95
        tour = np.stack([fbm(q + 11, 2, 3), fbm(q + 31, 2, 5), fbm(q + 57, 2, 8)], 1)
        fin = np.stack([fbm(q * 3.1, 2, 13), fbm(q * 3.1 + 9, 2, 15), fbm(q * 3.1 + 5, 2, 18)], 1)
        vent = np.where(haut[:, None], np.array([0, 1.0, .55]), np.array([0, .25, .75])) + p * np.where(haut[:, None], np.array([.45, 0, 0]), np.array([.30, 0, 0]))
        v = v * .88 + .12 * (vent + 3.6 * tour * (.25 + s) + .8 * fin * s)
        p = p + v / (np.linalg.norm(v, axis=1, keepdims=True) + .2) * (long / pas)[:, None] * 1.5
        traj.append(p.copy())
    tr = np.stack(traj, 1)
    m = tr.shape[1]
    d = np.gradient(tr, axis=1)
    vue = tr - np.array([0, -11.5, .1])
    cote = np.cross(d, vue)
    cote /= np.linalg.norm(cote, axis=2, keepdims=True) + 1e-9
    larg = rng.choice([.0016, .0028, .012], n, p=[.60, .32, .08])[:, None, None] * (1 - .6 * np.linspace(0, 1, m))[None, :, None]
    pts = np.stack([tr - cote * larg, tr + cote * larg], 2).reshape(-1, 3)
    a = (np.arange(n)[:, None] * m + np.arange(m - 1)[None]).ravel() * 2
    ob = maillage("Filaments", pts, np.stack([a, a + 1, a + 3, a + 2], 1), [mat])
    attribut(ob, "t", np.tile(np.repeat(np.linspace(0, 1, m), 2), n))
    attribut(ob, "teinte", np.repeat(rng.random(n), m * 2))
    attribut(ob, "force", np.repeat(rng.uniform(.15, 1.0, n) ** 3 * np.where(haut, .60, .30), m * 2))
    ob.visible_shadow = False


def poussiere(co, no):
    """Étincelles qui se détachent des zones dissoutes."""
    rng = np.random.default_rng(3)
    x, y, z = co.T
    w = lisse(.1, .9, y) * (z > 0) + lisse(-1.6, -2.2, z) * lisse(.6, 1.6, np.abs(x)) * .6
    i = rng.choice(len(co), 1100, p=w / w.sum())
    c = co[i] + no[i] * rng.gamma(1.6, .22, len(i))[:, None] + rng.normal(0, .12, (len(i), 3)) + np.array([0, 0, .12])
    r = rng.choice([.003, .005, .009], len(i), p=[.66, .30, .04])
    base = np.array([[1, 0, 0], [0, 1, 0], [-1, 0, 0], [0, -1, 0], [0, 0, 1], [0, 0, -1]], float)
    tri = np.array([[0, 1, 4], [1, 2, 4], [2, 3, 4], [3, 0, 4], [1, 0, 5], [2, 1, 5], [3, 2, 5], [0, 3, 5]])
    m = Mat("Etincelle")
    m.put(m.out.inputs[0], m.n("Emission", Color=(.72, .52, 1, 1), Strength=5).outputs[0])
    maillage("Poussiere", (c[:, None] + base[None] * r[:, None, None]).reshape(-1, 3), (tri[None] + np.arange(len(i))[:, None, None] * 6).reshape(-1, 3), [m.m])


def nuee(co, f):
    """Gaz autour du corps : volume calculé d'après la distance à la peau, absent devant le visage."""
    import openvdb as vdb
    pas = .035
    tri = np.concatenate([f[:, [0, 1, 2]], f[:, [0, 2, 3]]])
    ls = vdb.FloatGrid.createLevelSetFromPolygons(co, triangles=tri.astype(np.uint32), transform=vdb.createLinearTransform(pas), halfWidth=26)
    lo, hi = np.array([-3.2, -1.3, -3.4]), np.array([3.2, 2.6, 2.9])
    i0 = np.round(lo / pas).astype(int)
    forme_ = tuple(np.round((hi - lo) / pas).astype(int))
    d = np.zeros(forme_, np.float32)
    ls.copyToArray(d, ijk=tuple(int(v) for v in i0))
    g = np.stack(np.meshgrid(*[np.arange(n) for n in forme_], indexing="ij"), -1).reshape(-1, 3) * pas + i0 * pas
    d = d.ravel()
    x, y, z = g.T
    q = g * np.array([1, 1, .72])
    warp = np.stack([fbm(q * 1.1 + 3, 2, 21), fbm(q * 1.1 + 13, 2, 22), fbm(q * 1.1 + 23, 2, 23)], 1)
    b = 1 - np.abs(fbm(q * 1.5 + warp * 1.3, 5, 31)) * 2.6
    b = np.clip(b, 0, 1) ** 3
    gros = lisse(-.25, .45, fbm(q * .8 + 40, 3, 41))
    haut = lisse(.0, 1.3, y + .7 * np.clip(z - .2, 0, 3))
    bas = lisse(-1.3, -2.2, z) * lisse(.2, 1.2, np.abs(x))
    portee = .10 + .75 * np.clip(haut + bas * .6, 0, 1)
    dens = np.exp(-np.clip(d, 0, None) / (portee * .45)) * lisse(-.06, .02, d) * (d < .88)
    dens = dens * (.12 + b * gros * 1.6) * np.clip(haut * 1.3 + bas * .7, .0, 1.3)
    bords = np.minimum.reduce([x - lo[0], hi[0] - x, z - lo[2], hi[2] - z, hi[1] - y])
    dens = (dens * lisse(0, .5, bords)).reshape(forme_)
    dens[dens < .004] = 0
    grid = vdb.FloatGrid()
    grid.copyFromArray(dens.astype(np.float32), ijk=tuple(int(v) for v in i0))
    grid.transform = vdb.createLinearTransform(pas)
    grid.name = "density"
    chemin = os.path.join(tempfile.gettempdir(), "nysseen_gaz.vdb")
    vdb.write(chemin, grids=[grid])
    vol = bpy.data.volumes.new("Gaz")
    vol.filepath = chemin
    ob = bpy.data.objects.new("Gaz", vol)
    bpy.context.collection.objects.link(ob)
    m = Mat("Gaz")
    m.t.nodes.remove(m.bsdf)
    den = m.attr("density")
    c = m.mix(m.plage(m.bruit(.9, 2), .42, .60), (.20, .10, 1.0), (.72, .16, .9))
    vs = m.n("VolumePrincipled", Color=(.6, .45, 1, 1), Density=m.mth("MULTIPLY", den, .5), Emission_Color=c, Emission_Strength=m.mth("MULTIPLY", den, 1.9))
    vs.inputs["Density Attribute"].default_value = ""
    m.t.links.new(vs.outputs[0], m.out.inputs["Volume"])
    vol.materials.append(m.m)


def yeux():
    m = Mat("Oeil")
    # Regard : coeur blanc, couronne lilas plus sombre, blanc de l'oeil laiteux qui s'éteint sous les paupières.
    p = m.n("SeparateXYZ", i0=m.n("TexCoord").outputs["Object"])
    ray = m.mth("SQRT", m.mth("ADD", m.mth("POWER", p.outputs["X"], 2), m.mth("POWER", p.outputs["Z"], 2)))
    ao = m.n("AmbientOcclusion", {"samples": 8}, Distance=.12).outputs["AO"]
    iris = m.mth("MULTIPLY", m.plage(ray, .030, .055), m.plage(ray, .085, .110, 1, 0))
    c = m.mix(iris, (.80, .72, 1.0), (.34, .10, 1.0))
    force = m.mth("ADD", m.plage(ray, .0, .055, 12, 2.0), m.plage(ray, .10, .20, 1.4, -1.75))
    m.put(m.out.inputs[0], m.n("Emission", Color=c, Strength=m.mth("MULTIPLY", force, m.plage(ao, .15, .8, .12, 1))).outputs[0])
    for s in (-1, 1):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=64, ring_count=32, radius=.21, location=(
            s * OEIL[0] * math.cos(ANGLE) - OEIL[1] * math.sin(ANGLE), s * OEIL[0] * math.sin(ANGLE) + OEIL[1] * math.cos(ANGLE), OEIL[2]))
        bpy.ops.object.shade_smooth()
        bpy.context.object.data.materials.append(m.m)


def halo():
    """Léger débordement de lumière (nœuds de composition)."""
    sc = bpy.context.scene
    ng = bpy.data.node_groups.new("Halo", "CompositorNodeTree")
    ng.interface.new_socket("Image", in_out="OUTPUT", socket_type="NodeSocketColor")
    rl, gl, out = ng.nodes.new("CompositorNodeRLayers"), ng.nodes.new("CompositorNodeGlare"), ng.nodes.new("NodeGroupOutput")
    for nom, v in (("Type", "Bloom"), ("Quality", "High"), ("Threshold", 1.2), ("Strength", .22), ("Size", .5), ("Smoothness", .5)):
        try:
            gl.inputs[nom].default_value = v
        except (KeyError, TypeError) as e:
            print("Halo : réglage absent", nom, e)
    ng.links.new(rl.outputs["Image"], gl.inputs["Image"])
    ng.links.new(gl.outputs[0], out.inputs[0])
    sc.compositing_node_group = ng
    sc.render.use_compositing = True


def build():
    co, f, no = forme()
    ob = maillage("Corps", co, f, [mat_peau()])
    x, y, z = co.T
    arriere = lisse(.15, 1.15, y + .45 * np.clip(z - .9, 0, 2))
    bas = lisse(-2.0, -3.3, z + .25 * fbm(co * 1.5, 3, 5)) + lisse(1.2, 2.2, np.abs(x))
    attribut(ob, "opacite", np.clip(1.25 - 1.05 * arriere - .85 * bas - 1.30 * lisse(.50, 1.75, z + .40 * fbm(co * 1.3 + 9, 3, 6)), -.4, 1.3))
    attribut(ob, "veine", lisse(.55, .95, np.hypot(x / .9, (z + .25) / .9)) * (z > -1) + (z <= -1))
    yeux()
    filaments(co, no, mat_ruban())
    poussiere(co, no)
    nuee(co, f)
    bpy.context.scene.cycles.transparent_max_bounces = 48
    halo()
    # Lumières du décor teintées : une peau de lumière n'a pas de reflet blanc.
    for nom, e, c in (("Principale", 330, (.62, .50, 1.0)), ("Appoint", 170, (.50, .35, 1.0)), ("Contour_g", 200, (.45, .22, 1.0)), ("Contour_d", 240, (.95, .30, .85))):
        l = bpy.data.objects[nom].data
        l.energy, l.color = e, c
