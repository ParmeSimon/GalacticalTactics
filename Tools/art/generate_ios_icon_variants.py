"""Rend les variantes dans le dossier fourni, sans remplacer l'icone active.

Usage : blender -b --python Tools\\art\\generate_ios_icon_variants.py -- <dossier> [fleet|tactical|orbital]
"""
import argparse
import sys
from math import cos, radians, sin, tau
from pathlib import Path

import bpy
from mathutils import Euler, Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from blender_research_lib import area, glow, pbr, reset, rgb  # noqa: E402
from blender_ships import build_ship, ship_points  # noqa: E402
from generate_ios_icon import ROOT, starfield, title_crop, title_material  # noqa: E402


def setup(background, samples):
    scene = reset()
    scene.render.engine = "CYCLES"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "Standard"
    scene.world = bpy.data.worlds.new("Icon background")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (*rgb(*background), 1)
    bpy.ops.object.camera_add(location=(0, 0, 14))
    scene.camera = bpy.context.object
    scene.camera.data.type = "ORTHO"
    scene.camera.data.ortho_scale = 6.4
    scene.render.resolution_x = scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    return scene


def load_title():
    image = bpy.data.images.load(str(ROOT / "Assets" / "Resources" / "UI" / "title.png"))
    image_size = tuple(image.size)
    if image_size != (1578, 583):
        raise ValueError(f"Unexpected title atlas dimensions: {image_size}")
    return title_material(image), image_size


def monogram(width, bottom, hologram=False):
    material, image_size = load_title()
    if hologram:
        nodes, links = material.node_tree.nodes, material.node_tree.links
        texture = nodes.get("Image Texture")
        grayscale = nodes.new("ShaderNodeRGBToBW")
        links.new(texture.outputs["Color"], grayscale.inputs["Color"])
        # L'ombre noire de l'atlas ne doit pas devenir un aplat cyan aux bords des decoupes.
        ink = nodes.new("ShaderNodeMath")
        ink.operation = "GREATER_THAN"
        ink.inputs[1].default_value = 0.00005
        links.new(grayscale.outputs[0], ink.inputs[0])
        alpha = nodes.new("ShaderNodeMath")
        alpha.operation = "MULTIPLY"
        links.new(ink.outputs[0], alpha.inputs[0])
        links.new(texture.outputs["Alpha"], alpha.inputs[1])
        links.new(alpha.outputs[0], nodes.get("Mix Shader").inputs[0])
        palette = nodes.new("ShaderNodeValToRGB")
        palette.color_ramp.elements[0].color = (0.005, 0.13, 0.23, 1)
        palette.color_ramp.elements[1].position = 0.28
        palette.color_ramp.elements[1].color = (0.62, 0.91, 1.0, 1)
        links.new(grayscale.outputs[0], palette.inputs["Fac"])
        emission = nodes.get("Emission")
        links.new(palette.outputs["Color"], emission.inputs["Color"])
        emission.inputs["Strength"].default_value = 0.9
    scale = width / 313
    title_crop("Original G", (54, 57, 219, 207), -width / 2, bottom, scale, material, image_size)
    title_crop("Original T", (243, 222, 384, 371), -width / 2 + 172 * scale, bottom, scale, material, image_size)


def place_ship(kind, width, position, angles):
    root = build_ship(kind, "joueur")
    root.rotation_euler = Euler(tuple(radians(angle) for angle in angles))
    bpy.context.view_layer.update()
    points = ship_points(root)
    low = Vector(tuple(min(p[i] for p in points) for i in range(3)))
    high = Vector(tuple(max(p[i] for p in points) for i in range(3)))
    scale = width / (high.x - low.x)
    root.scale = (scale,) * 3
    root.location = Vector(position) - (low + high) * (scale * 0.5)
    return root


def full_game_title():
    material, image_size = load_title()
    material.node_tree.nodes["Emission"].inputs["Strength"].default_value = 3.2
    scale = 5.60 / 1474
    for word, box, bottom in [
        ("GALACTICAL", (52, 54, 1526, 207), 0.07),
        ("TACTICS", (242, 222, 1337, 375), -0.61),
    ]:
        width = (box[2] - box[0]) * scale
        title_crop(word, box, -width / 2, bottom, scale, material, image_size)


def nebula_backdrop():
    bpy.ops.mesh.primitive_plane_add(size=7, location=(0, 0, -9))
    backdrop = bpy.context.object
    material = bpy.data.materials.new("Indigo nebula")
    material.use_nodes = True
    nodes, links = material.node_tree.nodes, material.node_tree.links
    nodes.clear()
    noise = nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 3.8
    noise.inputs["Detail"].default_value = 6
    palette = nodes.new("ShaderNodeValToRGB")
    palette.color_ramp.elements[0].position = 0.32
    palette.color_ramp.elements[0].color = (*rgb(5, 9, 20), 1)
    palette.color_ramp.elements[1].position = 0.78
    palette.color_ramp.elements[1].color = (*rgb(48, 29, 68), 1)
    emission = nodes.new("ShaderNodeEmission")
    links.new(noise.outputs["Fac"], palette.inputs["Fac"])
    links.new(palette.outputs["Color"], emission.inputs["Color"])
    links.new(emission.outputs[0], nodes.new("ShaderNodeOutputMaterial").inputs["Surface"])
    backdrop.data.materials.append(material)
    backdrop.visible_diffuse = False


def fleet(full_title=False):
    scene = setup((5, 11, 25), 48)
    starfield()
    planet_position = (-2.05, -3.40, -4.6) if full_title else (0.2, -6.13, -7)
    planet_radius = 2.26 if full_title else 4.4
    bpy.ops.mesh.primitive_uv_sphere_add(segments=128, ring_count=64, radius=planet_radius, location=planet_position)
    bpy.ops.object.shade_smooth()
    bpy.context.object.data.materials.append(
        pbr("Ice world", rgb(121, 177, 225), hue2=rgb(23, 47, 105),
            rough=0.63, wear=0, bump=0.15, scale=1.2)
    )
    if full_title:
        nebula_backdrop()
        fighter = place_ship("chasseur", 2.40, (1.36, 1.99, -0.6), (23, -15, 101))
        # Le chasseur et la planete sont a des echelles differentes dans ce cadrage.
        for part in fighter.children_recursive:
            part.visible_shadow = False
        full_game_title()
    else:
        place_ship("amiral", 5.15, (0.04, -0.97, -1.55), (27, -12, 57))
        place_ship("chasseur", 0.65, (2.12, -0.24, -2.4), (25, -14, 57))
        place_ship("chasseur", 0.54, (-2.32, -1.79, -2.4), (25, -14, 57))
        monogram(3.55, 1.30)
    sunward = Vector((-0.57, 0.61, 0.56))
    bpy.ops.object.light_add(type="SUN", rotation=sunward.to_track_quat("Z", "Y").to_euler())
    bpy.context.object.data.energy = 2.3
    bpy.context.object.data.color = (0.72, 0.86, 1.0)
    area("Warm rim", (3, -1.8, 0.9), (0, -0.8, -1.5), 170, 2.2, (1.0, 0.48, 0.24))
    return scene


def trace(points, material, thickness):
    curve = bpy.data.curves.new("Chart trace", "CURVE")
    curve.dimensions = "3D"
    curve.bevel_depth = thickness
    curve.bevel_resolution = 2
    spline = curve.splines.new("POLY")
    spline.points.add(len(points) - 1)
    for point, (x, y) in zip(spline.points, points):
        point.co = (x, y, -0.2, 1)
    obj = bpy.data.objects.new("Chart trace", curve)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(material)


def orbit(center, radius, start=0, end=tau):
    angles = (start + (end - start) * i / 128 for i in range(129))
    return [(center[0] + radius * cos(a), center[1] + radius * sin(a)) for a in angles]


def tactical():
    scene = setup((5, 21, 33), 24)
    subdued = glow("Grid", rgb(31, 83, 121), strength=0.85)
    cyan = glow("Orbital paths", rgb(67, 204, 245), strength=2.1)
    gold = glow("Priority routes", rgb(255, 158, 74), strength=2.4)
    for i in range(-5, 6):
        v = i * 0.47
        trace([(-2.78, v), (2.78, v)], subdued, 0.005)
        trace([(v, -2.78), (v, 2.78)], subdued, 0.005)
    for x, y in [(-2.68, -2.68), (-2.68, 2.68), (2.68, -2.68), (2.68, 2.68)]:
        trace([(0.78 * x, y), (x, y), (x, 0.78 * y)], cyan, 0.021)
    for r in (1.76, 2.04, 2.36):
        trace(orbit((0, 0), r), subdued, 0.010)
    trace(orbit((0, 0), 2.22, 0.17, 2.74), cyan, 0.018)
    trace(orbit((0, 0), 2.22, 3.25, 5.96), cyan, 0.018)
    trace(orbit((0, 0), 2.48, 3.7, 4.65), gold, 0.023)
    route = [(-2.23, -1.40), (-1.02, -2.06), (0.73, -1.60), (2.29, -0.96)]
    trace(route, gold, 0.018)
    for x, y in [*route, (-1.82, 1.39), (1.93, 1.61), (0.90, 2.28)]:
        trace(orbit((x, y), 0.09), cyan, 0.025)
    monogram(3.45, -0.77, hologram=True)
    return scene


if __name__ == "__main__":
    variants = {
        "fleet": (fleet, "gt_flotte_orbitale.png"),
        "tactical": (tactical, "gt_carte_tactique.png"),
        "orbital": (lambda: fleet(full_title=True), "galactical_tactics_cinematique.png"),
    }
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("variant", nargs="?", choices=variants)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    for variant in (args.variant,) if args.variant else variants:
        style, name = variants[variant]
        scene = style()
        scene.render.filepath = str(args.folder.resolve() / name)
        bpy.ops.render.render(write_still=True)
