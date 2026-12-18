"""
Rend les Cristaux (monnaie de la boutique) dans Blender : des cristaux bleus d'une planète extraterrestre,
hexagonaux, translucides et lumineux de l'intérieur, poussant sur un éclat de roche violette sombre
parsemé de points bioluminescents.

Lancement (depuis la racine du projet) :
    "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" -b --python Tools/art/generate_crystals.py
Images écrites dans Assets/Resources/UI (fond transparent) :
    icon_cristal.png        256 x 256   petit cristal (soldes, prix, récompenses)
    cristal_pack_0..3.png   512 x 512   les 4 packs de la boutique, de plus en plus fournis
"""
import math
import os
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

OUT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Resources", "UI"))


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 160
    scene.cycles.use_denoising = True
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard" # garde le bleu saturé (AgX le blanchit)
    world = bpy.data.worlds.new("Espace")
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.01, 0.012, 0.03, 1)
    bg.inputs["Strength"].default_value = 1.0
    scene.world = world
    return scene


# ---------------------------------------------------------------- Matériaux

def crystal_material():
    m = bpy.data.materials.new("Cristal")
    m.use_nodes = True
    nt = m.node_tree
    p = nt.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (0.01, 0.16, 0.9, 1)
    p.inputs["Roughness"].default_value = 0.04
    p.inputs["IOR"].default_value = 1.62
    p.inputs["Transmission Weight"].default_value = 0.55
    p.inputs["Coat Weight"].default_value = 0.6
    p.inputs["Emission Color"].default_value = (0.02, 0.35, 1.0, 1)
    # Lueur plus forte vers la pointe : dégradé selon la hauteur de l'objet.
    coord = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.0
    ramp.color_ramp.elements[0].color = (0.05, 0.05, 0.05, 1)
    ramp.color_ramp.elements[1].position = 1.0
    ramp.color_ramp.elements[1].color = (0.9, 0.9, 0.9, 1)
    nt.links.new(coord.outputs["Generated"], sep.inputs[0])
    nt.links.new(sep.outputs["Z"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], p.inputs["Emission Strength"])
    return m


def core_material():
    m = bpy.data.materials.new("Coeur")
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.remove(nt.nodes["Principled BSDF"])
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = (0.1, 0.55, 1.0, 1)
    em.inputs["Strength"].default_value = 3.5
    nt.links.new(em.outputs[0], nt.nodes["Material Output"].inputs["Surface"])
    return m


def rock_material():
    m = bpy.data.materials.new("Roche")
    m.use_nodes = True
    nt = m.node_tree
    p = nt.nodes["Principled BSDF"]
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 6.0
    noise.inputs["Detail"].default_value = 8.0
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].color = (0.012, 0.006, 0.02, 1)
    ramp.color_ramp.elements[1].color = (0.07, 0.035, 0.11, 1)
    nt.links.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], p.inputs["Base Color"])
    p.inputs["Roughness"].default_value = 0.75
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.5
    nt.links.new(noise.outputs["Fac"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], p.inputs["Normal"])
    return m


def spore_material():
    m = bpy.data.materials.new("Spores")
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.remove(nt.nodes["Principled BSDF"])
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = (0.2, 1.0, 0.9, 1)
    em.inputs["Strength"].default_value = 6.0
    nt.links.new(em.outputs[0], nt.nodes["Material Output"].inputs["Surface"])
    return m


# ---------------------------------------------------------------- Formes

def crystal_mesh(name, radius, height, tip, material, sides=6, twist=0.0, taper=0.85):
    """Prisme hexagonal à pointe, base en z = 0, le long de +Z."""
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bottom, top = [], []
    for i in range(sides):
        a = i / sides * math.tau + twist
        bottom.append(bm.verts.new((math.cos(a) * radius, math.sin(a) * radius, 0)))
        top.append(bm.verts.new((math.cos(a) * radius * taper, math.sin(a) * radius * taper, height)))
    apex = bm.verts.new((radius * 0.08, 0, height + tip))
    for i in range(sides):
        j = (i + 1) % sides
        bm.faces.new((bottom[i], bottom[j], top[j], top[i]))
        bm.faces.new((top[i], top[j], apex))
    bm.faces.new(list(reversed(bottom)))
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    ob.data.materials.append(material)
    bpy.context.collection.objects.link(ob)
    bevel = ob.modifiers.new("Arêtes", "BEVEL")
    bevel.width = radius * 0.06
    bevel.segments = 2
    bevel.limit_method = "ANGLE"
    return ob


def rock(radius, seed, material):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=5, radius=radius)
    ob = bpy.context.active_object
    ob.name = "Roche"
    ob.scale = (1.25, 1.0, 0.5)
    tex = bpy.data.textures.new("Relief", "VORONOI")
    tex.noise_scale = 0.45
    disp = ob.modifiers.new("Relief", "DISPLACE")
    disp.texture = tex
    disp.strength = radius * 0.35
    tex2 = bpy.data.textures.new("Grain", "CLOUDS")
    tex2.noise_scale = 0.15
    disp2 = ob.modifiers.new("Grain", "DISPLACE")
    disp2.texture = tex2
    disp2.strength = radius * 0.06
    ob.data.materials.append(material)
    bpy.ops.object.shade_smooth()
    ob.location = (0, 0, -radius * 0.3)
    return ob


def place(ob, base, direction):
    """Pose l'objet sur la roche, orienté selon direction (vecteur unitaire)."""
    rot = Vector((0, 0, 1)).rotation_difference(direction.normalized()).to_matrix().to_4x4()
    ob.matrix_world = Matrix.Translation(base) @ rot


def cluster(count, seed, size, mats, rock_mat, spore_mat, spread_k=1.0):
    rnd = random.Random(seed)
    rock_r = size * (0.55 + 0.05 * count ** 0.5) * spread_k
    rock(rock_r, seed, rock_mat)
    crystal_mat, core_mat = mats
    objects = []
    for i in range(count):
        main = i == 0
        h = size * (1.25 if main else rnd.uniform(0.45, 0.95))
        r = size * (0.22 if main else rnd.uniform(0.09, 0.16))
        if main:
            direction = Vector((rnd.uniform(-0.12, 0.12), rnd.uniform(-0.1, 0.1), 1))
            base = Vector((0, 0, rock_r * 0.1))
        else:
            a = i / max(1, count - 1) * math.tau + rnd.uniform(-0.4, 0.4)
            spread = rock_r * rnd.uniform(0.35, 0.8)
            base = Vector((math.cos(a) * spread * 1.2, math.sin(a) * spread * 0.8, rock_r * 0.02))
            direction = Vector((math.cos(a) * rnd.uniform(0.35, 0.8), math.sin(a) * rnd.uniform(0.35, 0.8), 1))
        ob = crystal_mesh(f"Cristal{i}", r, h, r * 1.6, crystal_mat, twist=rnd.uniform(0, 1))
        place(ob, base, direction)
        core = crystal_mesh(f"Coeur{i}", r * 0.35, h * 0.85, r * 0.5, core_mat)
        place(core, base + direction.normalized() * r * 0.2, direction)
        objects.append(ob)
    for i in range(int(6 + count * 1.5)):  # spores bioluminescentes sur la roche
        a = rnd.uniform(0, math.tau)
        d = rock_r * rnd.uniform(0.5, 1.15)
        bpy.ops.mesh.primitive_uv_sphere_add(radius=size * rnd.uniform(0.012, 0.025), segments=10, ring_count=6,
                                             location=(math.cos(a) * d * 1.2, math.sin(a) * d * 0.9, rock_r * rnd.uniform(-0.05, 0.12)))
        bpy.context.active_object.data.materials.append(spore_mat)
    return rock_r


def lights(size):
    def area(name, loc, energy, color, s):
        data = bpy.data.lights.new(name, "AREA")
        data.energy = energy
        data.color = color
        data.size = s
        ob = bpy.data.objects.new(name, data)
        ob.location = loc
        ob.rotation_euler = (Vector((0, 0, size * 0.6)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        bpy.context.collection.objects.link(ob)

    area("Clé", (size * 3, -size * 3, size * 4), 420 * size * size, (0.85, 0.92, 1.0), size * 2)
    area("Contre", (-size * 3, size * 3, size * 2.5), 500 * size * size, (0.55, 0.3, 1.0), size * 1.5)
    area("Rebond", (0, -size * 2, -size), 60 * size * size, (0.3, 0.7, 1.0), size * 3)


def camera(size, rock_r, zoom=1.0):
    data = bpy.data.cameras.new("Caméra")
    data.type = "ORTHO"
    data.ortho_scale = max(size * 2.4, rock_r * 2.9) / zoom
    ob = bpy.data.objects.new("Caméra", data)
    ob.location = (0, -size * 10, size * 4.2)
    ob.rotation_euler = (Vector((0, 0, size * 0.55)) - ob.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(ob)
    bpy.context.scene.camera = ob


def render(name, count, seed, px, zoom=1.0, spread=1.0):
    scene = reset()
    size = 1.0
    mats = (crystal_material(), core_material())
    rock_r = cluster(count, seed, size, mats, rock_material(), spore_material(), spread)
    lights(size)
    camera(size, rock_r, zoom)
    scene.render.resolution_x = scene.render.resolution_y = px
    scene.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("Écrit :", scene.render.filepath)


if __name__ == "__main__":
    render("icon_cristal", 4, 7, 256, zoom=1.15, spread=0.7)
    for i, n in enumerate((3, 5, 8, 13)):
        render(f"cristal_pack_{i}", n, 11 + i, 512)
