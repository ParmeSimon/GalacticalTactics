"""
Illustrations des technologies (écran de recherche) : une scène 3D par identifiant de Research.Techs, même
cadrage et même lumière partout. Les bâtiments, vaisseaux et blindés viennent des modèles du jeu.

Lancement (depuis la racine du projet) :
    blender -b -P Tools/art/blender_research.py -- [ids séparés par des virgules] [échantillons]
Sortie brute : $RECHERCHE_TMP/<id>.png (objet) et <id>_lum.png (lumières seules, pour le halo).
Tools/art/generate_research.py en fait ensuite les images du jeu (Assets/Resources/UI/tech_<id>.png).
"""
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blender_research_lib as R  # noqa: E402
import blender_research_urbain as U  # noqa: E402
import blender_research_spatial as SP  # noqa: E402
import blender_research_terrestre as TE  # noqa: E402

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FILTER = [f for f in ARGS[0].split(",") if f] if ARGS else []
SAMPLES = int(ARGS[1]) if len(ARGS) > 1 else 128
SIZE = 512

DOMAINS = {"urbain": U.TECHS, "spatial": SP.TECHS, "terrestre": TE.TECHS}


def shoot(tech, build, domain):
    """build() renvoie {obs, view, power, fill, pts} (tout sauf obs est facultatif)."""
    R.reset()
    o = build()
    sc = R.studio(SAMPLES)
    pts = o.get("pts") or R.points(o["obs"])
    view = o.get("view", (0.75, -1.3, 0.62))
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    R.SH.frame_camera(cam, pts, view, fill=o.get("fill", 0.94))
    lamps = R.light_rig(pts, view, R.ACCENT[domain], o.get("power", 1.0))
    R.render(os.path.join(R.TEMP, tech + ".png"), SIZE, SIZE)
    # Lumières seules : sans lampe ni ciel, seuls les matériaux lumineux restent.
    for lamp in lamps:
        lamp.hide_render = True
    for n in sc.world.node_tree.nodes:
        if n.type == "BACKGROUND":
            n.inputs["Strength"].default_value = 0
    sc.cycles.samples = 32
    sc.view_settings.view_transform = "Standard"
    sc.view_settings.look = "None"
    R.render(os.path.join(R.TEMP, tech + "_lum.png"), SIZE // 2, SIZE // 2)
    if "ghost" in o:                       # seconde version de l'objet (furtivité)
        o["ghost"](sc)
        R.render(os.path.join(R.TEMP, tech + "_fantome.png"), SIZE, SIZE)


if __name__ == "__main__":
    os.makedirs(R.TEMP, exist_ok=True)
    for domain, techs in DOMAINS.items():
        for tech, build in techs.items():
            if FILTER and tech not in FILTER:
                continue
            try:
                shoot(tech, build, domain)
                print("FAIT", tech)
            except Exception:
                import traceback
                print("ERREUR", tech)
                traceback.print_exc(file=sys.stdout)
    print("TERMINÉ")
