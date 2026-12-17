"""
Base commune des portraits des dirigeants (écran de diplomatie) : scène, caméra, lumières, fond et rendu.
Chaque race a son fichier (<race>.py) avec une fonction build() qui crée le buste.

Lancement (depuis la racine du projet) :
    blender -b -P Tools/art/portraits/common.py -- <race> [--draft] [--out dossier]
Sans --out : écrit Assets/Resources/UI/portrait_<race>.png (1024 x 1024) et tete_<race>.png (256 x 256, la tête).

Repère : le personnage regarde vers -Y (la caméra), Z vers le haut. Centre du visage à l'origine,
tête d'environ 2,4 unités de haut (-1,2 à 1,2), épaules et buste jusqu'à z = -4,5 (ils sortent du cadre en bas).
"""
import importlib
import math
import os
import sys

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.dirname(HERE))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", ".."))

# Couleur de chaque peuple (RaceCatalog) : lumière de contour et fond.
COLORS = {
    "solarien": (1.0, 0.78, 0.35), "kraal": (0.95, 0.32, 0.3), "ithari": (0.3, 0.85, 1.0), "vex": (0.5, 0.95, 0.45),
    "orrhun": (0.9, 0.58, 0.32), "nysseen": (0.78, 0.55, 1.0), "synthari": (0.78, 0.84, 0.92),
}


def linear(c):
    return tuple(v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            if any(d.type == kind for d in prefs.devices):
                for d in prefs.devices:
                    d.use = d.type == kind
                sc.cycles.device = "GPU"
                break
        except TypeError:
            continue
    sc.view_settings.view_transform = "AgX"
    sc.view_settings.look = "AgX - Medium High Contrast"
    return sc


def area(name, loc, size, power, color, target=(0, 0, -0.2)):
    data = bpy.data.lights.new(name, "AREA")
    data.size, data.energy, data.color = size, power, color
    ob = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(ob)
    ob.location = loc
    ob.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    return ob


def stage(race):
    """Caméra, trois lumières (principale douce, appoint froid, contour à la couleur du peuple) et fond flou sombre."""
    sc = bpy.context.scene
    col = linear(COLORS[race])
    cam = bpy.data.cameras.new("Cam")
    cam.lens = 85
    cam.dof.use_dof = True
    cam.dof.focus_distance = 10.4
    cam.dof.aperture_fstop = 0.5
    ob = bpy.data.objects.new("Cam", cam)
    bpy.context.collection.objects.link(ob)
    ob.location = (0.0, -11.5, 0.1)
    ob.rotation_euler = (Vector((0, 0, -0.55)) - ob.location).to_track_quat("-Z", "Y").to_euler()
    sc.camera = ob

    area("Principale", (-4.5, -6.5, 4.5), 3.0, 900, (1.0, 0.95, 0.88))
    area("Appoint", (5.5, -6.0, 0.5), 4.0, 170, (0.6, 0.75, 1.0))
    area("Contour_g", (-4.0, 4.5, 3.0), 2.0, 900, col)
    area("Contour_d", (4.5, 4.0, 2.5), 2.0, 1100, col)

    world = bpy.data.worlds.new("Monde")
    sc.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.01, 0.013, 0.02, 1)

    # Fond : halo à la couleur du peuple derrière la tête, presque noir sur les bords.
    mesh = bpy.data.meshes.new("Fond")
    mesh.from_pydata([(-14, 9, -14), (14, 9, -14), (14, 9, 14), (-14, 9, 14)], [], [(0, 1, 2, 3)])
    back = bpy.data.objects.new("Fond", mesh)
    bpy.context.collection.objects.link(back)
    m = bpy.data.materials.new("Fond")
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    length = nt.nodes.new("ShaderNodeVectorMath")
    length.operation = "DISTANCE"
    length.inputs[1].default_value = (0, 9, 0.3)
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    fall = nt.nodes.new("ShaderNodeMath")
    fall.operation = "DIVIDE"
    fall.inputs[1].default_value = 7.0
    ramp.color_ramp.elements[0].color = tuple(c * 0.16 for c in col) + (1,)
    ramp.color_ramp.elements[1].color = tuple(c * 0.008 for c in col) + (1,)
    ramp.color_ramp.interpolation = "EASE"
    emit = nt.nodes.new("ShaderNodeEmission")
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(geo.outputs["Position"], length.inputs[0])
    nt.links.new(length.outputs["Value"], fall.inputs[0])
    nt.links.new(fall.outputs[0], ramp.inputs[0])
    nt.links.new(ramp.outputs[0], emit.inputs[0])
    nt.links.new(emit.outputs[0], out.inputs[0])
    mesh.materials.append(m)


def render(race, out_dir, draft):
    sc = bpy.context.scene
    sc.render.resolution_x = sc.render.resolution_y = 512 if draft else 1024
    sc.cycles.samples = 48 if draft else 384
    sc.cycles.use_denoising = True
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGB"
    path = os.path.join(out_dir, f"portrait_{race}.png")
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)

    # Vignette : la tête seule (cadre resserré du même rendu).
    sc.render.use_border = sc.render.use_crop_to_border = True
    sc.render.border_min_x, sc.render.border_max_x = 0.21, 0.79
    sc.render.border_min_y, sc.render.border_max_y = 0.37, 0.95
    sc.render.resolution_x = sc.render.resolution_y = round(256 / 0.58)
    sc.render.filepath = os.path.join(out_dir, f"tete_{race}.png")
    bpy.ops.render.render(write_still=True)
    print("PORTRAIT", path)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    race, draft = args[0], "--draft" in args
    out_dir = os.path.abspath(args[args.index("--out") + 1]) if "--out" in args else os.path.join(ROOT, "Assets", "Resources", "UI")
    os.makedirs(out_dir, exist_ok=True)
    reset()
    stage(race)
    importlib.import_module(race).build()
    render(race, out_dir, draft)
