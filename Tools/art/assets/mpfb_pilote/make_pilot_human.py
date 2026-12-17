"""Génère le pilote humain (MPFB2 + MakeHuman system assets CC0) et l'enregistre dans pilote_mpfb.blend.

Usage (profil Blender séparé où l'extension MPFB est installée et les assets système extraits) :
  set BLENDER_USER_RESOURCES=<profil>
  blender -b -P make_pilot_human.py -- <dossier_sortie> [--preview]
Le maillage est cuit (cibles de morphologie + pose assise) : aucune dépendance à MPFB au moment du rendu.
"""
import bpy, sys, os, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.dirname(os.path.abspath(__file__))
PREVIEW = "--preview" in argv

from bl_ext.user_default.mpfb.services.humanservice import HumanService
from bl_ext.user_default.mpfb.services.targetservice import TargetService

for ob in list(bpy.data.objects):
    bpy.data.objects.remove(ob)

info = HumanService._create_default_human_info_dict()
ph = TargetService.get_default_macro_info_dict()
ph.update(gender=1.0, age=0.56, muscle=0.62, weight=0.48, proportions=0.6, height=0.55)
ph["race"] = {"asian": 0.05, "caucasian": 0.9, "african": 0.05}
info["phenotype"] = ph
info["name"] = "pilote"
info["rig"] = "game_engine"
info["eyes"] = "high-poly/high-poly.mhclo"
info["eyebrows"] = "eyebrow001/eyebrow001.mhclo"
info["eyelashes"] = "eyelashes01/eyelashes01.mhclo"
info["clothes"] = ["male_worksuit01/male_worksuit01.mhclo"]
info["skin_mhmat"] = "middleage_caucasian_male/middleage_caucasian_male.mhmat"
info["skin_material_type"] = "ENHANCED_SSS"
info["eyes_material_type"] = "MAKESKIN"
info["eyes_material_settings"] = {}
st = HumanService.get_default_deserialization_settings()
st["subdiv_levels"] = 0
st["material_instances"] = "NEVER"
body = HumanService.deserialize_from_dict(info, st)
rig = body.parent if body.parent and body.parent.type == "ARMATURE" else next((o for o in bpy.data.objects if o.type == "ARMATURE"), None)
print("[pilote] objets", [(o.name, o.type) for o in bpy.data.objects])
if rig:
    print("[pilote] os", [b.name for b in rig.data.bones][:80])
for ob in bpy.data.objects:
    if ob.type == "MESH":
        print("[pilote] maillage", ob.name, len(ob.data.vertices), "cles", len(ob.data.shape_keys.key_blocks) if ob.data.shape_keys else 0,
              "mods", [(m.type, m.name) for m in ob.modifiers], "mats", [s.material.name for s in ob.material_slots if s.material])
for im in bpy.data.images:
    if im.source == "FILE":
        print("[pilote] image", im.name, im.size[:], im.filepath)
        if im.size[0] > 2048 or (im.size[0] > 1024 and "worksuit" in im.name):
            im.scale(1024, 1024)   # combinaison : textures réduites (fichier plus léger)
        im.pack()
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "pilote_mpfb.blend"), compress=True)
print("[pilote] enregistre", os.path.join(OUT, "pilote_mpfb.blend"))
