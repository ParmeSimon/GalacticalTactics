"""
Fond de l'écran de chargement : la flotte du joueur au-dessus de la planète, devant la nébuleuse.
Mêmes décors, vaisseaux et lumières que la cinématique d'introduction (intro_cinematic.py), une seule image.

Lancement (depuis la racine du projet) :
    blender -b -P Tools/art/loading_background.py -- [--res 0.4] [--samples 64] [--sortie image.png]
Écrit Assets/Resources/UI/chargement_fond.png en 2340x1080 (19,5:9 ; les écrans moins larges la recadrent).
"""
import math
import os
import sys

import bpy
from mathutils import Quaternion, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import intro_cinematic as IC  # noqa: E402

# type, position, cap (degrés vers la droite), roulis
FLOTTE = [
    ("amiral", (40, 1050, 150), 62, -6),
    ("destroyer_lourd", (-400, 1150, 75), 62, -5),
    ("destroyer", (560, 1500, 230), 62, -6),
    ("corvette_lourde", (-95, 700, 22), 62, -8),
    ("corvette", (330, 900, 62), 62, -7),
    ("chasseur", (34, 200, 5), 64, -24),
    ("chasseur", (19, 212, -2), 64, -20),
    ("super_chasseur", (52, 225, -3), 64, -26),
]


def main():
    sc = IC.setup_scene()
    sc.render.resolution_x = int(2340 * IC._arg("--res", default=1.0, cast=float))
    sc.render.resolution_y = int(1080 * IC._arg("--res", default=1.0, cast=float))
    sc.render.use_motion_blur = False
    IC.build_world(sc)
    IC.build_planet()
    bpy.data.objects["Atmosphere2"].hide_render = True  # image fixe : son bord net se verrait comme un anneau
    for i, (kind, pos, yaw, roll) in enumerate(FLOTTE):
        ship = IC.get_ship(kind, "joueur", "P_%s_%d" % (kind, i))
        ship.rotation_mode = "QUATERNION"
        ship.location = pos
        ship.rotation_quaternion = Quaternion((0, 0, 1), math.radians(-yaw)) @ Quaternion((0, 1, 0), math.radians(roll))
        try:
            ship["poussee"] = 0.8
        except Exception as ex:
            print("poussee", ex)
    bpy.context.view_layer.update()
    IC.fix_coplanar_hulls()

    cd = bpy.data.cameras.new("Chargement")
    cd.lens = 27.0
    cd.clip_start, cd.clip_end = 1.0, 300000.0
    cam = IC.link(bpy.data.objects.new("Chargement", cd))
    cam.rotation_mode = "QUATERNION"
    cam.rotation_quaternion = IC.cam_quat(Vector((0, 0, 0)), Vector((0.0, 1000.0, 62.0)), roll=math.radians(-3))
    sc.camera = cam
    IC.setup_compositor(sc)
    sc.render.filepath = os.path.abspath(IC._arg("--sortie", default=IC.ROOT + "/Assets/Resources/UI/chargement_fond.png"))
    bpy.ops.render.render(write_still=True)


main()
