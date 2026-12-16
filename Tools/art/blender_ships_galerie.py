"""
Galerie des vaisseaux : construit tous les modèles (joueur et ennemi) côte à côte et enregistre un .blend.
Aucun rendu : on ouvre le fichier dans Blender pour regarder les modèles.

Lancement (depuis la racine du projet) :
    blender -b -P Tools/art/blender_ships_galerie.py -- [filtre]
- filtre (facultatif) : types séparés par des virgules (ex. "corvette,corvette_lourde").
Sortie : Tools/art/galerie_vaisseaux.blend
Disposition : une rangée par faction (joueur devant, ennemi derrière), du plus petit au plus grand ;
chaque version lourde est posée juste à côté de sa version de base pour comparer.
"""
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blender_ships as S  # noqa: E402

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "galerie_vaisseaux.blend")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FILTER = [f for f in (ARGS[0].split(",") if ARGS else []) if f]
ORDER = ["chasseur", "super_chasseur", "intercepteur", "corvette", "corvette_lourde", "destroyer", "destroyer_lourd",
         "amiral", "colon"]


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    kinds = [k for k in ORDER if not FILTER or k in FILTER]
    for row, fac in enumerate(S.list_factions()):
        col = bpy.data.collections.new("vaisseaux_" + fac)
        bpy.context.scene.collection.children.link(col)
        x = 0.0
        for k in kinds:
            w = S.KINDS[k] * 0.6  # les coques font environ 0,3 L de large, ailes et nacelles comprises
            root = S.build_ship(k, fac, name="%s_%s" % (k, fac), collection=col, reuse=False)
            root.location = (x + w / 2, row * 600.0, 0.0)
            x += w + 20.0
            print("construit", k, fac)
    bpy.ops.wm.save_as_mainfile(filepath=OUT)
    print("galerie enregistrée :", OUT)


main()
