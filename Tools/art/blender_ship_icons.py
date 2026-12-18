"""
Icônes des vaisseaux (faction « joueur ») pour l'interface Unity : PNG 512 x 512 transparents.

Lancement (depuis la racine du projet) :
    blender -b -P Tools/art/blender_ship_icons.py -- [filtre] [faction] [echantillons] [taille] [dossier]
- filtre (facultatif) : noms de types séparés par des virgules (ex. "chasseur,amiral") ; "tout" ou vide = tous ;
- faction (facultatif) : joueur (défaut) ou ennemi (les icônes ennemies sont suffixées « _ennemi ») ;
- echantillons (facultatif) : échantillons Cycles (défaut 96).
- taille et dossier (facultatifs) : résolution carrée et dossier de sortie.
Sortie : Assets/Resources/UI/vaisseau_<kind>.png
"""
import os
import sys
import time

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blender_ships as S  # noqa: E402

OUT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Resources", "UI"))
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FILTER = [f for f in (ARGS[0].split(",") if ARGS and ARGS[0] not in ("", "tout") else []) if f]
FACTION = ARGS[1] if len(ARGS) > 1 else "joueur"
SAMPLES = int(ARGS[2]) if len(ARGS) > 2 else 96
SIZE = int(ARGS[3]) if len(ARGS) > 3 else 512
OUT = os.path.abspath(ARGS[4]) if len(ARGS) > 4 else OUT

# Vue 3/4 avant, légèrement au-dessus (vecteur vers la caméra, repère du vaisseau : +Y avant, +Z haut).
VIEW = (-1.0, 1.3, 0.62)


def render_icon(kind):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    t0 = time.time()
    root = S.build_ship(kind, FACTION, name="icone_" + kind)
    root["poussee"] = 0.55
    sc = S.setup_studio(samples=SAMPLES, transparent=True)
    sc.render.resolution_x = SIZE
    sc.render.resolution_y = SIZE
    sc.render.resolution_percentage = 100
    cd = bpy.data.cameras.new("icone_cam")
    cam = bpy.data.objects.new("icone_cam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    S.frame_camera(cam, S.ship_points(root), VIEW, fill=0.9, lens=60.0, aspect=1.0)
    suffix = "" if FACTION == "joueur" else "_ennemi"
    path = os.path.join(OUT, "vaisseau_%s%s.png" % (kind, suffix))
    sc.render.filepath = path
    t1 = time.time()
    bpy.ops.render.render(write_still=True)
    t2 = time.time()
    print("ICONE %s : construction %.1f s, rendu %.1f s -> %s" % (kind, t1 - t0, t2 - t1, path))
    return t2 - t1


def main():
    os.makedirs(OUT, exist_ok=True)
    kinds = [k for k in S.list_kinds() if not FILTER or k in FILTER]
    times = {}
    for k in kinds:
        times[k] = render_icon(k)
    print("TEMPS", ", ".join("%s=%.1fs" % kv for kv in times.items()))


main()
