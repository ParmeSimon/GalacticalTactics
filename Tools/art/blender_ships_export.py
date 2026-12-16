"""
Export des vaisseaux en FBX allégés (iPhone) pour Unity.

Lancement (depuis la racine du projet) :
    blender -b -P Tools/art/blender_ships_export.py -- [filtre]
- filtre (facultatif) : noms séparés par des virgules (ex. "amiral,marqueur_vaisseau").
Écrit Assets/Resources/Models/Vaisseaux/ :
- vaisseau_<type>.fbx : le vrai modèle de chaque vaisseau (faction joueur), pour la fenêtre de flotte ;
- marqueur_vaisseau.fbx / marqueur_chasseur.fbx : petits modèles très légers pour la carte galactique.

Allègement : sans chanfreins (modificateurs), sans panaches ni petits détails de surface (« greebles »),
puis réduction (Decimate) jusqu'au nombre de triangles visé. Matériaux : une couleur unie par matériau,
le jeu reconnaît les matériaux lumineux (feux, hublots, réacteurs) à leur nom.
Repère : le nez du vaisseau reste vers +Y dans Blender, ce qui donne +Z (avant) dans Unity (constaté en jeu) ;
échelle réelle (1 m = 1 unité).
"""
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blender_ships as S  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Resources", "Models", "Vaisseaux")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FILTER = [f for f in (ARGS[0].split(",") if ARGS else []) if f]

# (nom du fichier, type, triangles visés, garder les détails moyens « details »)
JOBS = [
    ("vaisseau_chasseur", "chasseur", 4000, True),
    ("vaisseau_super_chasseur", "super_chasseur", 4000, True),
    ("vaisseau_intercepteur", "intercepteur", 4000, True),
    ("vaisseau_corvette", "corvette", 9000, True),
    ("vaisseau_corvette_lourde", "corvette_lourde", 10000, True),
    ("vaisseau_destroyer", "destroyer", 16000, True),
    ("vaisseau_destroyer_lourd", "destroyer_lourd", 18000, True),
    ("vaisseau_amiral", "amiral", 30000, True),
    ("vaisseau_colon", "colon", 12000, True),
    ("marqueur_vaisseau", "corvette", 1200, False),
    ("marqueur_chasseur", "chasseur", 700, False),
]


def tris(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def flat_color(m):
    """Couleur unie représentative d'un matériau procédural (rampe, émission ou couleur de base)."""
    if not m.use_nodes:
        return tuple(m.diffuse_color)
    nodes = m.node_tree.nodes
    p = next((n for n in nodes if n.type == "BSDF_PRINCIPLED"), None)
    if p is not None:
        es = p.inputs.get("Emission Strength")
        ec = p.inputs.get("Emission Color")
        if es is not None and ec is not None and not ec.is_linked and (es.is_linked or es.default_value > 0.5):
            c = ec.default_value
            return (c[0], c[1], c[2], 1.0)
        sock = p.inputs["Base Color"]
        if not sock.is_linked:
            c = sock.default_value
            return (c[0], c[1], c[2], 1.0)
    ramps = [n for n in nodes if n.type == "VALTORGB"]
    if ramps:
        els = ramps[0].color_ramp.elements
        c = [sum(e.color[i] for e in els) / len(els) for i in range(3)]
        return (c[0], c[1], c[2], 1.0)
    em = next((n for n in nodes if n.type == "EMISSION"), None)
    if em is not None and not em.inputs["Color"].is_linked:
        c = em.inputs["Color"].default_value
        return (c[0], c[1], c[2], 1.0)
    return (0.6, 0.6, 0.62, 1.0)


def flatten_materials():
    """Le FBX ne garde que des couleurs unies : chaque matériau devient un Principled de couleur fixe."""
    for m in bpy.data.materials:
        col = flat_color(m)
        m.use_nodes = True
        nt = m.node_tree
        nt.nodes.clear()
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        p = nt.nodes.new("ShaderNodeBsdfPrincipled")
        p.inputs["Base Color"].default_value = col
        p.inputs["Roughness"].default_value = 0.5
        nt.links.new(p.outputs["BSDF"], out.inputs["Surface"])
        m.diffuse_color = col


def build_joined(kind, keep_details):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    S.build_ship(kind, "joueur", name="v", reuse=False)
    for ob in list(bpy.data.objects):
        drop = "_flamme_" in ob.name or ob.name.endswith("_greebles") or (not keep_details and ob.name.endswith("_details"))
        if drop and ob.type == "MESH":
            bpy.data.objects.remove(ob, do_unlink=True)
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    for o in meshes:
        o.modifiers.clear()  # pas de chanfreins : trop lourd pour un téléphone
        if o.data.users > 1:
            o.data = o.data.copy()
        mw = o.matrix_world.copy()
        o.parent = None
        o.matrix_world = mw
    for o in list(bpy.data.objects):
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    ob.name = "vaisseau"
    return ob


def decimate(ob, target):
    n = tris(ob)
    if n > target:
        md = ob.modifiers.new("Allegement", "DECIMATE")
        md.ratio = max(0.002, target / n)
        md.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.modifier_apply(modifier=md.name)
    return n, tris(ob)


def export(name, ob):
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, use_mesh_modifiers=True,
                             apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, mesh_smooth_type="FACE", add_leaf_bones=False,
                             path_mode="STRIP", embed_textures=False)
    return path


def main():
    for name, kind, target, keep in JOBS:
        if FILTER and name not in FILTER and kind not in FILTER:
            continue
        ob = build_joined(kind, keep)
        before, after = decimate(ob, target)
        flatten_materials()
        export(name, ob)
        print("EXPORT %s (%s) : %d -> %d triangles" % (name, kind, before, after))


main()
