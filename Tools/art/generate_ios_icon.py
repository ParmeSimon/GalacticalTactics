"""Rend l'icone iOS avec les lettres originales et une eclipse dans Blender.

Usage : blender -b --python Tools\\art\\generate_ios_icon.py  (ancienne icône « éclipse », remplacée par icon_swap_planet.py)
Apercu : blender -b --python Tools\\art\\generate_ios_icon.py -- <sortie.png> 512
Sortie : Assets\\Icons\\app_icon_ios.png (1024 x 1024, RGB opaque).
"""
import random
import sys
from math import cos, exp, sin, tau
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(HERE))
from blender_research_lib import glow, pbr, reset, rgb  # noqa: E402


def title_material(image):
    material = bpy.data.materials.new("Original stone and bronze")
    material.use_nodes = True
    nodes, links = material.node_tree.nodes, material.node_tree.links
    nodes.clear()
    texture = nodes.new("ShaderNodeTexImage")
    texture.image = image
    texture.extension = "CLIP"
    emission = nodes.new("ShaderNodeEmission")
    emission.inputs["Strength"].default_value = 2.0
    links.new(texture.outputs["Color"], emission.inputs["Color"])
    mix = nodes.new("ShaderNodeMixShader")
    links.new(texture.outputs["Alpha"], mix.inputs[0])
    links.new(nodes.new("ShaderNodeBsdfTransparent").outputs[0], mix.inputs[1])
    links.new(emission.outputs[0], mix.inputs[2])
    links.new(mix.outputs[0], nodes.new("ShaderNodeOutputMaterial").inputs["Surface"])
    return material


def title_crop(name, box, left, bottom, scale, material, image_size, depth=1):
    x0, y0, x1, y1 = box
    right, top = left + (x1 - x0) * scale, bottom + (y1 - y0) * scale
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([(left, bottom, depth), (right, bottom, depth), (right, top, depth), (left, top, depth)],
                     [], [(0, 1, 2, 3)])
    w, h = image_size
    uv = mesh.uv_layers.new()
    for corner, (x, y) in zip(uv.data, [(x0, y1), (x1, y1), (x1, y0), (x0, y0)]):
        corner.uv = (x / w, 1 - y / h)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(material)


def starfield():
    rng = random.Random(217)
    verts, faces = [], []
    for _ in range(260):
        x, y = rng.uniform(-3.2, 3.2), rng.uniform(-3.2, 3.2)
        r = 0.003 + rng.random() ** 3 * 0.009
        start = len(verts)
        verts.extend([(x - r, y, -7), (x, y - r, -7), (x + r, y, -7), (x, y + r, -7)])
        faces.append(tuple(range(start, start + 4)))
    mesh = bpy.data.meshes.new("Distant stars")
    mesh.from_pydata(verts, [], faces)
    obj = bpy.data.objects.new("Distant stars", mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(glow("Warm starlight", rgb(165, 149, 135), strength=0.68))


def solar_corona(center_y, radius, space_color):
    angular_steps = 512
    offsets = [-0.025, 0, 0.008, 0.016, 0.03, 0.05, 0.075, 0.1, 0.14, 0.19,
               0.25, 0.33, 0.43, 0.54, 0.67, 0.83, 1.02, 1.25, 1.55, 1.9, 2.3, 2.7]
    verts, faces, colors = [], [], []
    for z in offsets:
        for i in range(angular_steps):
            angle = tau * i / angular_steps
            flare = exp(85 * (cos(angle - 2.22) - 1))
            prominence = exp(10 * (cos(angle - 2.22) - 1)) + 0.56 * exp(12 * (cos(angle - 5.2) - 1))
            drift = angle + z * (0.32 + 0.27 * sin(5 * angle))
            strands = (0.56 + 0.25 * sin(31 * drift) + 0.12 * sin(63 * drift + 0.9)
                       + 0.07 * sin(123 * drift))
            ray = (0.018 + 0.21 * prominence) * strands**2 * exp(-z / (0.14 + 0.66 * prominence))
            core = (0.16 + 0.35 * prominence) * exp(-z / 0.042)
            flash = 1.25 * flare * exp(-((z - 0.03) / 0.045)**2)
            glow_amount = (0.012 + 0.035 * prominence) * exp(-z / 0.30)
            intensity = (core + ray + flash + glow_amount) * max(0, 1 - (z / offsets[-1])**4)
            warmth = (1.0, 0.26 + 0.47 * (core + flash), 0.045 + 0.44 * (core + flash))
            colors.append(tuple(base + v * intensity for base, v in zip(space_color, warmth)) + (1,))
            r = radius + z
            verts.append((r * cos(angle), center_y + r * sin(angle), -8))
    for j in range(len(offsets) - 1):
        for i in range(angular_steps):
            here = j * angular_steps + i
            adjacent = j * angular_steps + (i + 1) % angular_steps
            faces.append((here, here + angular_steps, adjacent + angular_steps, adjacent))

    mesh = bpy.data.meshes.new("Solar corona")
    mesh.from_pydata(verts, [], faces)
    radiance = mesh.color_attributes.new(name="Radiance", type="FLOAT_COLOR", domain="POINT")
    radiance.data.foreach_set("color", [v for color in colors for v in color])
    obj = bpy.data.objects.new("Solar corona", mesh)
    bpy.context.collection.objects.link(obj)
    obj.visible_diffuse = False

    material = bpy.data.materials.new("Coronal plasma")
    material.use_nodes = True
    nodes, links = material.node_tree.nodes, material.node_tree.links
    nodes.clear()
    attribute = nodes.new("ShaderNodeVertexColor")
    attribute.layer_name = radiance.name
    emission = nodes.new("ShaderNodeEmission")
    links.new(attribute.outputs["Color"], emission.inputs["Color"])
    links.new(emission.outputs[0], nodes.new("ShaderNodeOutputMaterial").inputs["Surface"])
    obj.data.materials.append(material)


def build(output, size):
    scene = reset()
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "Standard"
    scene.world = bpy.data.worlds.new("Deep space")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes.get("Background")
    space_color = rgb(10, 9, 16)
    background.inputs["Color"].default_value = (*space_color, 1)

    starfield()
    eclipse_y, eclipse_radius = 0.22, 2.55
    solar_corona(eclipse_y, eclipse_radius, space_color)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=192, ring_count=96, radius=eclipse_radius,
                                         location=(0, eclipse_y, -4))
    bpy.ops.object.shade_smooth()
    bpy.context.object.data.materials.append(
        pbr("Rocky world", rgb(40, 35, 36), hue2=rgb(18, 19, 26), rough=0.88,
            wear=0, grime=0.35, bump=0.28, scale=1.6)
    )
    sunward = Vector((-0.76, 0.56, -0.72))
    bpy.ops.object.light_add(type="SUN", rotation=sunward.to_track_quat("Z", "Y").to_euler())
    bpy.context.object.data.energy = 0.60
    bpy.context.object.data.color = (1.0, 0.69, 0.41)

    image = bpy.data.images.load(str(ROOT / "Assets" / "Resources" / "UI" / "title.png"))
    image_size = tuple(image.size)
    if image_size != (1578, 583):
        raise ValueError(f"Title atlas dimensions changed: {image_size}. Update the letter crops.")
    material = title_material(image)
    # G et T du titre existant, avec la meme echelle et une ligne de base commune.
    title_crop("G from GALACTICAL", (54, 57, 219, 207), -2.18, -0.59, 0.0139, material, image_size)
    title_crop("T from TACTICS", (243, 222, 384, 371), 0.20, -0.59, 0.0139, material, image_size)
    title_crop("Original bronze divider", (208, 399, 1370, 440), -1.44, -0.97, 0.00248, material, image_size)

    bpy.ops.object.camera_add(location=(0, 0, 12))
    scene.camera = bpy.context.object
    scene.camera.data.type = "ORTHO"
    scene.camera.data.ortho_scale = 6.4
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.filepath = str(output)
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    output = Path(args[0]).resolve() if args else ROOT / "Assets" / "Icons" / "app_icon_ios.png"
    build(output, int(args[1]) if len(args) > 1 else 1024)
