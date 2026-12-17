"""
Textures de la planète de l'écran d'accueil : la même planète que la cinématique d'introduction
(mêmes matériaux procéduraux que intro_cinematic.build_planet), cuite une fois pour toutes
en projection équirectangulaire, pour que le jeu n'ait plus qu'à charger deux images.

Lancement (depuis la racine du projet) :
    blender -b -P Tools/art/hub_planet.py
Écrit Assets/Resources/Textures/hub_planete_surface.png (RVB : sol, A : océan pour le reflet du soleil)
et hub_planete_nuages.png (R : nuages, V : lumières des villes), comme l'attend le shader Planet3D.
"""
import os
import sys

import bmesh
import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blender_kit as K  # noqa: E402
import intro_cinematic as IC  # noqa: E402

W, H = 4096, 2048
EXPOSURE = 1.7  # la cinématique éclaire fort ; la planète du hub est éclairée par son shader
OUT = os.path.join(IC.ROOT, "Assets", "Resources", "Textures")


def surface_nodes(nb):
    """Copie de intro_cinematic.build_planet (couleur du sol, masques terre / glace / villes), sans l'éclairage."""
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
    sea = nb.math("MULTIPLY", nb.math("SUBTRACT", 1.0, land), nb.math("SUBTRACT", 1.0, ice))
    city = nb.math("MULTIPLY", nb.maprange(nb.noise(nrm, scale=40.0, detail=8.0, rough=0.7).outputs["Fac"], 0.58, 0.72), land)
    city = nb.math("MULTIPLY", city, nb.math("SUBTRACT", 1.0, ice))
    # Nuages (intro_cinematic : M_clouds).
    warp = nb.noise(nrm, scale=2.0, detail=3.0).outputs["Color"]
    cw = nb.vmath("ADD", nrm, nb.vmath("SCALE", nb.vmath("SUBTRACT", warp, (0.5, 0.5, 0.5)), scale=0.6))
    cl = nb.noise(cw, scale=11.0, detail=15.0, rough=0.66, dist=0.5).outputs["Fac"]
    clouds = nb.math("MULTIPLY", nb.math("POWER", nb.maprange(cl, 0.55, 0.78), 1.5), 0.85)
    return col, sea, city, clouds


def bake(ob, nb, out, value, name):
    """Cuit une couleur ou une valeur (branchée en émission) dans une image W x H."""
    for nd in [n for n in nb.nodes if n.type in ("EMISSION", "TEX_IMAGE")]:
        nb.nodes.remove(nd)
    nb.nt.links.new(nb.emission(value, 1.0), out.inputs["Surface"])
    img = bpy.data.images.new(name, W, H, alpha=False, float_buffer=True)
    tex = nb.n("ShaderNodeTexImage")
    tex.image = img
    nb.nodes.active = tex
    bpy.ops.object.bake(type="EMIT", margin=4)
    a = np.empty(W * H * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(H, W, 4)


def to_srgb(x):
    x = np.clip(x, 0, 1)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1 / 2.4) - 0.055)


def save(arr, name):
    img = bpy.data.images.new(name, W, H, alpha=True)
    img.colorspace_settings.name = "Non-Color"  # valeurs déjà converties : écrites telles quelles
    img.pixels.foreach_set(np.ascontiguousarray(arr, dtype=np.float32).ravel())
    img.filepath_raw = os.path.join(OUT, name + ".png")
    img.file_format = "PNG"
    img.save()
    print("texture", name)


def main():
    K.reset_scene(1)
    sc = bpy.context.scene
    sc.cycles.samples = 1
    sc.render.bake.use_pass_direct = False
    sc.render.bake.use_pass_indirect = False
    bm = bmesh.new()
    bm.loops.layers.uv.new("UVMap")
    bmesh.ops.create_uvsphere(bm, u_segments=512, v_segments=256, radius=1.0, calc_uvs=True)
    me = bpy.data.meshes.new("Planete")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("Planete", me)
    sc.collection.objects.link(ob)
    m, nb, out = IC.new_mat("M_planete_hub")
    me.materials.append(m)
    for p in me.polygons:
        p.use_smooth = True
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)

    col, sea, city, clouds = surface_nodes(nb)
    c = bake(ob, nb, out, col, "couleur")[..., :3] * EXPOSURE
    s = bake(ob, nb, out, sea, "ocean")[..., 0]
    v = bake(ob, nb, out, city, "villes")[..., 0]
    n = bake(ob, nb, out, clouds, "nuages")[..., 0]

    surf = np.zeros((H, W, 4), dtype=np.float32)
    surf[..., :3] = to_srgb(c)
    surf[..., 3] = np.clip(s, 0, 1)
    save(surf, "hub_planete_surface")
    cl = np.zeros((H, W, 4), dtype=np.float32)
    cl[..., 0] = np.clip(n, 0, 1)
    cl[..., 1] = np.clip(v, 0, 1)
    cl[..., 3] = 1.0
    save(cl, "hub_planete_nuages")


main()
