"""
Export des modèles 3D (bâtiments, arbres, rochers, cristaux) en FBX pour la vue 3D des colonies dans Unity,
et cuisson des textures raccordables du terrain (sols, roche, routes, dalles) en PNG.

Lancement (depuis la racine du projet) :
    blender -b -P Tools/art/blender_export.py -- [filtre]
Écrit Assets/Resources/Models/*.fbx et Assets/Resources/Textures/*.png.
Une unité = une case de la carte. L'origine d'un bâtiment est le centre de son emprise, au sol.
"""
import math
import os
import random
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blender_kit as K  # noqa: E402
import blender_render as R  # noqa: E402
from blender_kit import rgb, mat  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
MODELS = os.path.join(ROOT, "Assets", "Resources", "Models")
TEXTURES = os.path.join(ROOT, "Assets", "Resources", "Textures")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FILTER = ARGS[0] if ARGS else ""


def wanted(name):
    return any(f in name for f in FILTER.split(","))


def flatten_materials():
    """Le FBX ne garde que des couleurs unies : chaque matériau procédural reçoit la teinte moyenne de sa rampe."""
    for m in bpy.data.materials:
        if not m.use_nodes:
            continue
        p = m.node_tree.nodes.get("Principled BSDF")
        if p is None:
            continue
        ramps = [n for n in m.node_tree.nodes if n.type == "VALTORGB"]
        sock = p.inputs["Base Color"]
        if sock.is_linked and ramps:
            els = ramps[0].color_ramp.elements
            avg = [sum(e.color[i] for e in els) / len(els) for i in range(3)]
            for l in list(sock.links):
                m.node_tree.links.remove(l)
            sock.default_value = (avg[0], avg[1], avg[2], 1.0)
        for nm in ("Roughness", "Metallic"):
            for l in list(p.inputs[nm].links):
                m.node_tree.links.remove(l)


def export_fbx(name):
    """Applique les modificateurs, convertit les textes en maillages et exporte la scène en FBX."""
    sc = bpy.context.scene
    flatten_materials()
    for ob in list(sc.objects):
        if ob.type == "MESH" and ob.is_shadow_catcher:
            bpy.data.objects.remove(ob)
    bpy.ops.object.select_all(action="DESELECT")
    for ob in sc.objects:
        if ob.type == "FONT":
            ob.select_set(True)
            bpy.context.view_layer.objects.active = ob
    if bpy.context.selected_objects:
        bpy.ops.object.convert(target="MESH")
    bpy.ops.object.select_all(action="DESELECT")
    for ob in sc.objects:
        if ob.type == "MESH":
            ob.select_set(True)
    path = os.path.join(MODELS, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, use_mesh_modifiers=True,
                             apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, mesh_smooth_type="FACE", add_leaf_bones=False,
                             path_mode="STRIP", embed_textures=False)
    print("export", name)


BAKED = os.path.join(TEXTURES, "Batiments")
GLOW = ("vitre_eclairee", "lampe", "neon", "braise", "lave_crat")


def _select_meshes():
    sc = bpy.context.scene
    bpy.ops.object.select_all(action="DESELECT")
    obs = [o for o in sc.objects if o.type in ("MESH", "FONT") and not (o.type == "MESH" and o.is_shadow_catcher)]
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    return obs


def bake_building(name, n):
    """Fusionne le bâtiment en un seul objet, le déplie (UV) et cuit ses textures :
    A = couleur (usure comprise) + brillance ; B = occlusion ambiante + masque des lumières de nuit."""
    sc = bpy.context.scene
    for ob in list(sc.objects):
        if ob.type == "MESH" and ob.is_shadow_catcher:
            bpy.data.objects.remove(ob)
    _select_meshes()
    bpy.ops.object.convert(target="MESH")  # applique les biseaux, convertit les textes
    _select_meshes()
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    # L'objet fusionné hérite de la pose de l'objet actif (parfois un texte tourné) : on l'applique,
    # pour que l'origine soit le centre de l'emprise et que les normales soient en coordonnées du monde.
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # Les faces tournées vers le sol ne se voient jamais : supprimées pour ne pas gaspiller la texture.
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -0.95], context="FACES")
    bm.to_mesh(ob.data)
    bm.free()
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.002, correct_aspect=True)
    bpy.ops.object.mode_set(mode="OBJECT")
    # Fenêtres, appuis et bandeaux : des milliers de petites faces de couleur unie. On réduit leur place
    # dans la texture (chaque face rétrécie autour de son centre) pour donner la résolution aux murs.
    small = {i for i, s in enumerate(ob.material_slots)
             if s.material and s.material.name.split(".")[0] in ("vitre", "vitre_eclairee", "appui", "bandeau", "cadre_fenetre", "vitrine")}
    if small:
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        uv = bm.loops.layers.uv.active
        for f in bm.faces:
            if f.material_index not in small:
                continue
            c = Vector((0.0, 0.0))
            for l in f.loops:
                c += l[uv].uv
            c /= len(f.loops)
            for l in f.loops:
                l[uv].uv = c + (l[uv].uv - c) * 0.12
        bm.to_mesh(ob.data)
        bm.free()
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    try:
        bpy.ops.uv.pack_islands(rotate=True, margin=0.001)
    except Exception:
        pass
    bpy.ops.object.mode_set(mode="OBJECT")

    size = 2048
    sc.cycles.samples = 64
    sc.render.bake.margin = 6
    mats = [s.material for s in ob.material_slots if s.material]

    def target(img):
        for m in mats:
            nt = m.node_tree
            node = nt.nodes.get("_bake") or nt.nodes.new("ShaderNodeTexImage")
            node.name = "_bake"
            node.image = img
            nt.nodes.active = node

    def bake(kind, **kw):
        img = bpy.data.images.new(f"{name}_{kind}", size, size, alpha=False, float_buffer=False)
        if kind in ("ROUGHNESS", "AO", "EMIT"):
            img.colorspace_settings.name = "Non-Color"
        target(img)
        bpy.ops.object.bake(type=kind, **kw)
        return img

    albedo = bake("DIFFUSE", pass_filter={"COLOR"})
    rough = bake("ROUGHNESS")
    ao = bake("AO")
    # Masque de nuit : seules les fenêtres éclairées et les lampes émettent.
    for m in mats:
        p = m.node_tree.nodes.get("Principled BSDF")
        if p is None:
            continue
        lit = any(m.name.startswith(g) for g in GLOW)
        for l in list(p.inputs["Emission Strength"].links):
            m.node_tree.links.remove(l)
        p.inputs["Emission Strength"].default_value = 1.0 if lit else 0.0
        for l in list(p.inputs["Emission Color"].links):
            m.node_tree.links.remove(l)
        p.inputs["Emission Color"].default_value = (1, 1, 1, 1)
    emit = bake("EMIT")

    import numpy as np
    def px(img):
        a = np.empty(size * size * 4, dtype=np.float32)
        img.pixels.foreach_get(a)
        return a.reshape(size, size, 4)
    A = px(albedo)
    A[..., 3] = 1.0 - px(rough)[..., 0]
    B = np.zeros((size, size, 4), dtype=np.float32)
    B[..., 0] = px(ao)[..., 0]
    B[..., 1] = np.clip(px(emit)[..., 0], 0, 1)
    B[..., 3] = 1.0
    os.makedirs(BAKED, exist_ok=True)
    for arr, suffix, cs in ((A, "a", "sRGB"), (B, "b", "Non-Color")):
        out = bpy.data.images.new(f"{name}_{suffix}", size, size, alpha=True)
        out.colorspace_settings.name = cs
        out.pixels.foreach_set(arr.ravel())
        out.filepath_raw = os.path.join(BAKED, f"{name}_{suffix}.png")
        out.file_format = "PNG"
        out.save()

    # Un seul matériau pour l'export (les textures cuites portent tout le détail).
    ob.data.materials.clear()
    ob.data.materials.append(bpy.data.materials.new(name))
    print("cuisson", name)


def export_buildings():
    R.EXPORT = True
    R.NIGHT = False
    for name, (n, fn) in R.BUILDINGS.items():
        full = f"bat_{name}"
        if not wanted(full):
            continue
        K.reset_scene(16)
        R.common()
        k = K.Kit(n)
        R.EMITTERS.clear()
        fn(k, random.Random(name))
        k.build()
        bake_building(full, n)
        add_emitters()
        export_fbx(full)


def add_emitters():
    """Repères de fumée : minuscules objets séparés (non cuits) nommés fumee_* ou vapeur_*.
    Le jeu les cache et place à leur centre un panache de particules."""
    for i, (kind, p) in enumerate(R.EMITTERS):
        me = bpy.data.meshes.new(f"{kind}_{i}")
        d = 0.01
        me.from_pydata([(-d, -d, 0), (d, -d, 0), (0, d, 0), (0, 0, d)], [], [(0, 1, 2), (0, 1, 3), (1, 2, 3), (2, 0, 3)])
        ob = bpy.data.objects.new(f"{kind}_{i}", me)
        ob.location = p
        bpy.context.scene.collection.objects.link(ob)


def export_decor():
    for b, B in R.BIOMES.items():
        kind = B["forest"]
        for v in range(3):
            name = f"arbre_{b}_{v}"
            if not wanted(name):
                continue
            K.reset_scene(16)
            k = K.Kit(1)
            rnd = random.Random(500 + v)
            s = 1.0 + 0.15 * v
            x = y = 0.5
            if kind == "feuillus":
                if v < 2:
                    R.tree_leafy(k, x, y, s * 1.2, rnd, [(84, 128, 46), (104, 140, 52), (70, 112, 44)][v])
                else:
                    R.tree_pine(k, x, y, s * 1.2, (46, 86, 50), rnd=rnd)
            elif kind == "sapins":
                R.tree_pine(k, x, y, s * 1.25, (44, 80, 66), snow=True, rnd=rnd)
            elif kind == "palmiers":
                if b == "desert" and v == 2:
                    R.cactus(k, x, y, s * 1.2)
                else:
                    R.tree_palm(k, x, y, s * 1.2, rnd)
            elif kind == "morts":
                R.dead_tree(k, x, y, s * 1.2, rnd)
            elif kind == "cristaux":
                cm = R.crystal_mat()
                for _ in range(4):
                    a = rnd.uniform(0, 2 * math.pi)
                    tilt = rnd.uniform(0, 0.1)
                    R.crystal(k, cm, (x, y, 0), (x + math.cos(a) * tilt, y + math.sin(a) * tilt, rnd.uniform(0.2, 0.42) * s), 0.04 * s)
            elif kind == "fumerolles":
                K.heightfield(k, R.rock_mat(b), x, y, 0.09 * s, 0.12 * s, seed=v, res=24, crater=0.25)
                k.cyl(mat("braise", rgb(255, 110, 20), emit=4, grime=0), x, y, 0.07 * s, 0.075 * s, 0.022 * s)
            k.build(bevel=0)
            export_fbx(name)
        name = f"rocher_{b}"
        if wanted(name):
            K.reset_scene(16)
            k = K.Kit(1)
            K.blob(k, R.rock_mat(b), 0.5, 0.5, 0, 0.2, 0.75, seed=3, amp=0.45, freq=1.8, subdiv=3, flat_bottom=-0.05)
            k.build(bevel=0)
            export_fbx(name)


# ---------------------------------------------------------------- Textures du terrain (cuisson)

def bake_texture(name, make_material, size=512):
    """Cuit la couleur d'un matériau raccordable (période 1 unité) sur une image carrée."""
    K.reset_scene(16)
    material = make_material()
    sc = bpy.context.scene
    bpy.ops.mesh.primitive_plane_add(size=1.0, location=(0, 0, 0))
    plane = bpy.context.active_object
    plane.data.materials.append(material)
    img = bpy.data.images.new(name, size, size, alpha=False)
    nt = material.node_tree
    node = nt.nodes.new("ShaderNodeTexImage")
    node.image = img
    nt.nodes.active = node
    sc.cycles.bake_type = "DIFFUSE"
    sc.render.bake.use_pass_direct = False
    sc.render.bake.use_pass_indirect = False
    sc.render.bake.use_pass_color = True
    sc.render.bake.margin = 0
    bpy.ops.object.bake(type="DIFFUSE")
    img.filepath_raw = os.path.join(TEXTURES, name + ".png")
    img.file_format = "PNG"
    img.save()
    nt.nodes.remove(node)
    print("texture", name)


def export_textures():
    for b, B in R.BIOMES.items():
        if wanted(f"sol_{b}"):
            bake_texture(f"sol_{b}", lambda: R.ground_mat(b))
        if wanted(f"roche_{b}"):
            bake_texture(f"roche_{b}", lambda: K.tile_mat(f"roche_t_{b}", B["rock"], scales=(0.8, 3.0, 9.0)))
        if wanted(f"eau_{b}"):
            bake_texture(f"eau_{b}", lambda: R.water_mat(b))
    if wanted("neige"):
        bake_texture("neige", lambda: K.tile_mat("neige_t", R.C((200, 214, 230), (226, 234, 244), (240, 245, 250), (252, 253, 255)), scales=(0.6, 2.0, 8.0)))
    if wanted("sable"):
        bake_texture("sable", lambda: K.tile_mat("sable_t", R.C((176, 150, 106), (198, 176, 130), (214, 196, 152), (226, 210, 170)), scales=(0.6, 3.0, 12.0)))
    if wanted("asphalte"):
        bake_texture("asphalte", lambda: K.tile_mat("asphalte_t", R.C((34, 35, 38), (44, 45, 48), (54, 55, 58), (66, 66, 68)), scales=(1.0, 6.0, 30.0)))
    if wanted("dalle"):
        bake_texture("dalle", lambda: K.tile_mat("dalle_t", R.C((120, 120, 116), (138, 138, 134), (152, 152, 148), (166, 166, 160)), scales=(0.8, 4.0, 24.0)))


if __name__ == "__main__":
    os.makedirs(MODELS, exist_ok=True)
    os.makedirs(TEXTURES, exist_ok=True)
    export_textures()
    export_decor()
    export_buildings()
    print("TERMINÉ")
