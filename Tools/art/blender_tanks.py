"""
Blindés et tourelle des stations de défense pour les combats terrestres (Blender 5.3, Python).

Lancement (depuis la racine du projet) :
    blender -b -P Tools/art/blender_tanks.py -- [export|apercu] [filtre]
- export (par défaut) : écrit Assets/Resources/Models/Blindes/<nom>.fbx ;
- apercu : rend chaque modèle (Cycles) dans le dossier donné par la variable d'environnement APERCU (PNG).
Le filtre (facultatif) : noms séparés par des virgules (ex. « char_lourd,tourelle_defense »).

Modèles : blinde_leger, char_lourd, artillerie, tourelle_defense.
Conventions (comme les vaisseaux) : modelés en mètres, avant vers +Y et haut +Z dans Blender (→ +Z et +Y dans Unity),
puis ramenés à l'échelle de la carte (1 case = 16 m). Deux objets par blindé :
- « caisse » : châssis, chenilles, roues (origine au sol, au centre) ;
- « tourelle » : tourelle et canon, origine sur son pivot (elle tourne autour de l'axe vertical).
La tourelle de station n'a qu'un objet, « tourelle », origine sur son pivot (posé sur le socle du bâtiment).
Matériaux reconnus par le jeu (début du nom) : « peinture » (prend la couleur du camp), « chenille », « metal »,
« canon », « feu » et « optique » (lumineux).
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blender_kit as K  # noqa: E402
from blender_kit import rgb, mat  # noqa: E402

TILE = 16.0  # mètres par case de la carte
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
MODE = ARGS[0] if ARGS and ARGS[0] in ("export", "apercu") else "export"
FILTER = [f for f in (ARGS[1] if len(ARGS) > 1 else (ARGS[0] if ARGS and ARGS[0] not in ("export", "apercu") else "")).split(",") if f]


# ---------------------------------------------------------------- Matériaux

def materials():
    return {
        "peinture": mat("peinture", rgb(92, 102, 84), rough=0.55, metal=0.25, grime=0.3),
        "peinture2": mat("peinture_sombre", rgb(62, 68, 58), rough=0.6, metal=0.25, grime=0.3),
        "metal": mat("metal", rgb(70, 72, 76), rough=0.4, metal=0.85, grime=0.25),
        "metal_clair": mat("metal_clair", rgb(140, 142, 146), rough=0.3, metal=0.9, grime=0.15),
        "chenille": mat("chenille", rgb(34, 33, 31), rough=0.85, metal=0.4, grime=0.35),
        "caoutchouc": mat("chenille_roue", rgb(28, 28, 28), rough=0.9, grime=0.1),
        "canon": mat("canon", rgb(58, 60, 62), rough=0.35, metal=0.8, grime=0.2),
        "optique": mat("optique", rgb(50, 130, 190), emit=1.2, grime=0),
        "feu": mat("feu", rgb(255, 190, 120), emit=4.0, grime=0),
        "feu_rouge": mat("feu_rouge", rgb(255, 60, 40), emit=4.0, grime=0),
        "rayure": mat("metal_rayure", rgb(200, 160, 40), rough=0.5, metal=0.2, grime=0.2),
    }


# ---------------------------------------------------------------- Géométrie

class Part:
    """Un objet exporté : morceaux de géométrie regroupés par matériau, en mètres (x droite, y avant, z haut)."""

    def __init__(self, name, origin=(0, 0, 0)):
        self.name = name
        self.origin = Vector(origin)
        self.meshes = {}

    def bm(self, m):
        if m not in self.meshes:
            self.meshes[m] = bmesh.new()
        return self.meshes[m]

    def _add(self, m, b, smooth=False):
        if smooth:
            for f in b.faces:
                f.smooth = True
        me = bpy.data.meshes.new("tmp")
        b.to_mesh(me)
        b.free()
        self.bm(m).from_mesh(me)
        bpy.data.meshes.remove(me)

    def box(self, m, c, s, rx=0.0, ry=0.0, rz=0.0):
        """Boîte de centre c et de taille s, tournée (degrés) autour de x, puis y, puis z."""
        rot = (Matrix.Rotation(math.radians(rz), 4, "Z") @ Matrix.Rotation(math.radians(ry), 4, "Y")
               @ Matrix.Rotation(math.radians(rx), 4, "X"))
        mt = Matrix.Translation(Vector(c)) @ rot @ Matrix.Diagonal((s[0], s[1], s[2], 1))
        bmesh.ops.create_cube(self.bm(m), size=1, matrix=mt)

    def cyl(self, m, a, b, r, r2=None, seg=16, smooth=True):
        """Cylindre (ou cône) entre deux points."""
        a, b = Vector(a), Vector(b)
        d = b - a
        q = d.normalized().to_track_quat("Z", "Y")
        mt = Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4()
        bb = bmesh.new()
        bmesh.ops.create_cone(bb, cap_ends=True, cap_tris=False, segments=seg, radius1=r,
                              radius2=r if r2 is None else r2, depth=d.length, matrix=mt)
        self._add(m, bb, smooth)

    def sphere(self, m, c, r, sz=1.0, seg=24, half=False):
        bb = bmesh.new()
        bmesh.ops.create_uvsphere(bb, u_segments=seg, v_segments=seg // 2, radius=r)
        if half:
            bmesh.ops.delete(bb, geom=[v for v in bb.verts if v.co.z < -1e-4], context="VERTS")
        bmesh.ops.scale(bb, vec=(1, 1, sz), verts=bb.verts)
        bmesh.ops.translate(bb, vec=Vector(c), verts=bb.verts)
        self._add(m, bb, smooth=True)

    def loft(self, m, section):
        """Volume blindé : section = [(y, z, demi-largeur), …] dans l'ordre du contour (vue de côté).
        Chaque point a sa propre largeur : flancs inclinés, glacis, toits rétrécis."""
        bb = bmesh.new()
        left = [bb.verts.new((-w, y, z)) for (y, z, w) in section]
        right = [bb.verts.new((w, y, z)) for (y, z, w) in section]
        bb.faces.new(left)
        bb.faces.new(right[::-1])
        n = len(section)
        for i in range(n):
            j = (i + 1) % n
            bb.faces.new((left[i], left[j], right[j], right[i]))
        bmesh.ops.recalc_face_normals(bb, faces=bb.faces)
        self._add(m, bb)

    def build(self, bevel=0.035):
        """Crée l'objet (tous les matériaux dans un seul maillage), origine sur self.origin, arêtes adoucies."""
        sc = bpy.context.scene
        obs = []
        for m, b in self.meshes.items():
            me = bpy.data.meshes.new(self.name + "_" + m.name)
            bmesh.ops.translate(b, vec=-self.origin, verts=b.verts)
            b.to_mesh(me)
            b.free()
            ob = bpy.data.objects.new(self.name + "_" + m.name, me)
            ob.data.materials.append(m)
            sc.collection.objects.link(ob)
            obs.append(ob)
        self.meshes = {}
        bpy.ops.object.select_all(action="DESELECT")
        for ob in obs:
            ob.select_set(True)
        bpy.context.view_layer.objects.active = obs[0]
        if len(obs) > 1:
            bpy.ops.object.join()
        ob = bpy.context.view_layer.objects.active
        ob.name = self.name
        ob.data.name = self.name
        ob.location = self.origin
        if bevel > 0:
            mod = ob.modifiers.new("Bevel", "BEVEL")
            mod.width = bevel
            mod.segments = 2
            mod.limit_method = "ANGLE"
            mod.angle_limit = math.radians(35)
            mod.use_clamp_overlap = True
        return ob


# ---------------------------------------------------------------- Pièces communes

def tracks(P, M, length, x, z_axle, wheel_r, n_wheels, width=0.6, skirt=True, skirt_top=None):
    """Train de roulement d'un côté (x : centre de la chenille) : barbotin, roue de tension, galets, patins et jupe."""
    half = length / 2
    front, back = half - wheel_r * 1.1, -half + wheel_r * 1.1
    sprocket_r, idler_r = wheel_r * 0.9, wheel_r * 0.85
    zs, zi = z_axle + wheel_r * 0.35, z_axle + wheel_r * 0.3
    # Roues : galets porteurs en ligne, barbotin (arrière) et roue de tension (avant) un peu relevés.
    for i in range(n_wheels):
        y = back + wheel_r * 0.9 + (front - back - wheel_r * 1.8) * i / max(1, n_wheels - 1)
        P.cyl(M["caoutchouc"], (x - width * 0.45, y, z_axle), (x + width * 0.45, y, z_axle), wheel_r, seg=20)
        P.cyl(M["metal"], (x - width * 0.5, y, z_axle), (x + width * 0.5, y, z_axle), wheel_r * 0.45, seg=12)
    P.cyl(M["metal"], (x - width * 0.45, back, zs), (x + width * 0.45, back, zs), sprocket_r, seg=12)
    P.cyl(M["metal"], (x - width * 0.45, front, zi), (x + width * 0.45, front, zi), idler_r, seg=20)
    # Chenille : patins en dessous, au-dessus et autour des roues d'extrémité.
    t = 0.07
    bottom = z_axle - wheel_r - t / 2
    top = max(zs + sprocket_r, zi + idler_r) + t / 2
    pads = int(length / 0.32)
    for i in range(pads):
        y = back + (front - back) * (i + 0.5) / pads
        P.box(M["chenille"], (x, y, bottom), (width, 0.26, t))
        P.box(M["chenille"], (x, y, top), (width, 0.26, t))
        P.box(M["metal"], (x, y, bottom - t * 0.55), (width * 0.25, 0.08, 0.04))  # crampons
    for (yc, zc, r, a0) in ((back, zs, sprocket_r, 90.0), (front, zi, idler_r, -90.0)):
        # Demi-tour de la chenille autour des roues d'extrémité (patins tangents au cercle).
        for k in range(7):
            a = math.radians(a0 + (k + 0.5) * 180.0 / 7)
            R = r + t / 2
            P.box(M["chenille"], (x, yc + math.cos(a) * R, zc + math.sin(a) * R), (width, 0.24, t), rx=math.degrees(a) - 90)
    if skirt:
        zt = skirt_top if skirt_top is not None else top + 0.12
        side = 1 if x > 0 else -1
        P.box(M["peinture"], (x + side * (width / 2 + 0.04), (front + back) / 2 + 0.1, zt - 0.3),
              (0.06, front - back + wheel_r * 1.2, 0.6))
    return top


def fender(P, M, x, z1, y0, y1, w):
    """Garde-boue au-dessus d'une chenille, arrêté avant le glacis, avec un petit retour incliné à l'avant."""
    P.box(M["peinture"], (x, (y0 + y1) / 2, z1 - 0.05), (w, y1 - y0, 0.1))
    P.box(M["peinture"], (x, y1 + 0.35, z1 - 0.28), (w, 0.8, 0.08), rx=-35)


def lights(P, M, y, z, xs, rear=False):
    for x in xs:
        P.box(M["metal"], (x, y, z), (0.22, 0.12, 0.16))
        P.box(M["feu_rouge" if rear else "feu"], (x, y + (-0.07 if rear else 0.07), z), (0.16, 0.03, 0.1))


def smoke_launchers(P, M, x, y, z, n=3, outward=1):
    for i in range(n):
        a = math.radians(20 + i * 18)
        P.cyl(M["metal"], (x, y + i * 0.14, z), (x + outward * math.cos(a) * 0.35, y + i * 0.14 + 0.12, z + math.sin(a) * 0.35), 0.055, seg=10)


def hatch(P, M, x, y, z, r=0.36):
    P.cyl(M["peinture2"], (x, y, z), (x, y, z + 0.08), r, seg=20)
    P.cyl(M["metal"], (x, y, z + 0.08), (x, y, z + 0.14), r * 0.8, seg=20)
    for k in range(4):
        a = k * math.pi / 2 + 0.4
        P.box(M["optique"], (x + math.cos(a) * r * 0.95, y + math.sin(a) * r * 0.95, z + 0.06), (0.1, 0.05, 0.05), rz=math.degrees(a) + 90)


def antenna(P, M, x, y, z, h):
    P.cyl(M["metal"], (x, y, z), (x, y, z + 0.12), 0.07, seg=10)
    P.cyl(M["metal"], (x, y, z + 0.12), (x, y, z + h), 0.018, 0.008, seg=6)


# ---------------------------------------------------------------- Blindé léger

def blinde_leger(M):
    """Blindé de reconnaissance : caisse basse en coin, petite tourelle à canon automatique, mât de capteurs."""
    L, W = 7.0, 3.3
    hullP = Part("caisse")
    z0, z1 = 0.55, 1.55
    hullP.loft(M["peinture"], [
        (-L / 2, z0 + 0.15, 1.2), (L / 2 - 1.3, z0, 1.2), (L / 2, z0 + 0.45, 1.15),
        (L / 2 - 1.5, z1, 1.25), (-L / 2 + 0.3, z1, 1.25), (-L / 2, z1 - 0.3, 1.2),
    ])
    # Garde-boue / plages avant et arrière au-dessus des chenilles.
    for s in (-1, 1):
        fender(hullP, M, s * 1.25, z1, -L / 2 + 0.2, L / 2 - 1.2, 0.85)
        top = tracks(hullP, M, L - 0.2, s * 1.25, 0.42, 0.34, 5, width=0.66, skirt_top=z1 - 0.1)
        hullP.box(M["peinture2"], (s * 1.25, -L / 2 + 0.8, z1 + 0.18), (0.6, 1.0, 0.35))  # coffres
    lights(hullP, M, L / 2 - 0.45, z0 + 0.65, (-1.0, 1.0))
    lights(hullP, M, -L / 2 + 0.02, z1 - 0.45, (-0.9, 0.9), rear=True)
    hullP.box(M["metal"], (0, -L / 2 + 0.6, z1 + 0.06), (1.4, 0.9, 0.12))  # grille moteur
    for i in range(6):
        hullP.box(M["metal_clair"], (0, -L / 2 + 0.25 + i * 0.14, z1 + 0.13), (1.3, 0.05, 0.03))
    hullP.box(M["peinture2"], (0.7, L / 2 - 1.5, z1 + 0.05), (0.7, 0.6, 0.12))  # trappe pilote
    hullP.box(M["optique"], (0.7, L / 2 - 1.22, z1 + 0.1), (0.4, 0.05, 0.06))
    hull = hullP.build()

    pivot = (0, -0.3, z1)
    tur = Part("tourelle", origin=pivot)
    tz = z1
    tur.cyl(M["metal"], (0, -0.3, tz), (0, -0.3, tz + 0.12), 1.05, seg=32)
    tur.loft(M["peinture"], [
        (-1.4, tz + 0.1, 0.95), (0.9, tz + 0.1, 0.95), (1.3, tz + 0.45, 0.7),
        (0.9, tz + 0.85, 0.6), (-1.3, tz + 0.85, 0.75), (-1.55, tz + 0.5, 0.85),
    ])
    tur.box(M["peinture2"], (0, -1.55, tz + 0.45), (1.3, 0.5, 0.55))  # panier arrière
    tur.box(M["peinture"], (0, 1.28, tz + 0.45), (0.55, 0.35, 0.45))  # masque
    tur.cyl(M["canon"], (0, 1.4, tz + 0.45), (0, 3.6, tz + 0.45), 0.09, seg=14)
    tur.cyl(M["canon"], (0, 3.3, tz + 0.45), (0, 3.75, tz + 0.45), 0.13, seg=14)  # frein de bouche
    tur.cyl(M["canon"], (0.38, 1.3, tz + 0.62), (0.38, 2.0, tz + 0.62), 0.04, seg=8)  # mitrailleuse coaxiale
    hatch(tur, M, -0.35, -0.5, tz + 0.85, 0.3)
    tur.box(M["metal"], (0.45, -0.9, tz + 1.1), (0.08, 0.08, 0.5))                     # mât de capteurs
    tur.box(M["peinture2"], (0.45, -0.9, tz + 1.42), (0.5, 0.25, 0.22))
    tur.box(M["optique"], (0.45, -0.77, tz + 1.42), (0.38, 0.02, 0.12))
    smoke_launchers(tur, M, 0.7, 0.4, tz + 0.6, outward=1)
    smoke_launchers(tur, M, -0.7, 0.4, tz + 0.6, outward=-1)
    antenna(tur, M, -0.6, -1.6, tz + 0.7, 2.2)
    turret = tur.build()
    return [hull, turret]


# ---------------------------------------------------------------- Char lourd

def char_lourd(M):
    """Char de bataille : caisse massive à glacis, briques de blindage réactif, grosse tourelle et long canon."""
    L, W = 9.6, 3.8
    hullP = Part("caisse")
    z0, z1 = 0.6, 1.85
    hullP.loft(M["peinture"], [
        (-L / 2, z0 + 0.2, 1.35), (L / 2 - 1.8, z0, 1.35), (L / 2, z0 + 0.55, 1.3),
        (L / 2 - 1.9, z1, 1.45), (-L / 2 + 0.35, z1, 1.45), (-L / 2, z1 - 0.4, 1.35),
    ])
    for s in (-1, 1):
        fender(hullP, M, s * 1.5, z1, -L / 2 + 0.2, L / 2 - 1.6, 0.85)
        tracks(hullP, M, L - 0.2, s * 1.5, 0.46, 0.38, 7, width=0.72, skirt_top=z1 - 0.1)
        # Briques de blindage réactif sur les jupes.
        for i in range(8):
            y = -L / 2 + 1.4 + i * 0.95
            hullP.box(M["peinture2"], (s * 1.92, y, z1 - 0.42), (0.16, 0.85, 0.5))
        hullP.box(M["peinture2"], (s * 1.45, -L / 2 + 1.0, z1 + 0.22), (0.7, 1.4, 0.42))
    # Glacis : blindage réactif en écailles.
    for i in range(4):
        for j in range(2):
            hullP.box(M["peinture2"], (-1.05 + i * 0.7, L / 2 - 1.2 + j * 0.45, z1 - 0.25 - j * 0.42), (0.62, 0.5, 0.12), rx=-35)
    lights(hullP, M, L / 2 - 0.5, z0 + 0.8, (-1.2, 1.2))
    lights(hullP, M, -L / 2 + 0.02, z1 - 0.55, (-1.1, 1.1), rear=True)
    for i in range(9):
        hullP.box(M["metal_clair"], (0, -L / 2 + 0.3 + i * 0.16, z1 + 0.06), (1.9, 0.06, 0.04))
    hullP.box(M["optique"], (0.0, L / 2 - 1.95, z1 + 0.1), (0.6, 0.05, 0.08))
    hull = hullP.build()

    tz = z1
    pivot = (0, -0.6, tz)
    tur = Part("tourelle", origin=pivot)
    tur.cyl(M["metal"], (0, -0.6, tz), (0, -0.6, tz + 0.12), 1.35, seg=36)
    # Tourelle à faces planes : nez en flèche, flancs inclinés, nuque en panier.
    tur.loft(M["peinture"], [
        (-2.3, tz + 0.1, 1.3), (1.0, tz + 0.1, 1.35), (1.9, tz + 0.45, 0.9),
        (1.2, tz + 1.05, 0.85), (-2.1, tz + 1.05, 1.0), (-2.5, tz + 0.55, 1.15),
    ])
    for s in (-1, 1):
        tur.box(M["peinture2"], (s * 1.05, 1.05, tz + 0.55), (0.75, 0.9, 0.85), rz=s * 32)  # blindage additionnel en coin
    tur.box(M["peinture"], (0, 1.75, tz + 0.6), (0.8, 0.5, 0.65))                         # masque
    tur.cyl(M["canon"], (0, 1.9, tz + 0.6), (0, 6.2, tz + 0.6), 0.15, 0.13, seg=18)
    tur.cyl(M["peinture2"], (0, 3.0, tz + 0.6), (0, 4.0, tz + 0.6), 0.22, seg=18)          # manchon thermique
    tur.cyl(M["canon"], (0, 6.0, tz + 0.6), (0, 6.55, tz + 0.6), 0.22, seg=12)              # frein de bouche
    hatch(tur, M, -0.55, -0.6, tz + 1.05, 0.38)
    hatch(tur, M, 0.6, -0.2, tz + 1.05, 0.3)
    tur.cyl(M["canon"], (-0.55, -0.2, tz + 1.35), (-0.55, 0.8, tz + 1.35), 0.045, seg=8)    # mitrailleuse du chef
    tur.box(M["metal"], (-0.55, -0.4, tz + 1.3), (0.16, 0.5, 0.16))
    tur.box(M["peinture2"], (0.9, 0.3, tz + 1.25), (0.55, 0.5, 0.4))                         # viseur du tireur
    tur.box(M["optique"], (0.9, 0.56, tz + 1.27), (0.42, 0.02, 0.22))
    tur.box(M["peinture2"], (0, -2.45, tz + 0.6), (2.0, 0.4, 0.7))                           # panier
    smoke_launchers(tur, M, 1.15, -0.6, tz + 0.95, n=4, outward=1)
    smoke_launchers(tur, M, -1.15, -0.6, tz + 0.95, n=4, outward=-1)
    antenna(tur, M, -0.9, -2.0, tz + 1.05, 2.6)
    antenna(tur, M, 0.9, -2.0, tz + 1.05, 1.8)
    turret = tur.build()
    return [hull, turret]


# ---------------------------------------------------------------- Artillerie mobile

def artillerie(M):
    """Obusier automoteur : caisse longue, grande casemate pivotante à l'arrière, très long tube relevé."""
    L, W = 9.2, 3.6
    hullP = Part("caisse")
    z0, z1 = 0.6, 1.65
    hullP.loft(M["peinture"], [
        (-L / 2, z0 + 0.1, 1.3), (L / 2 - 1.4, z0, 1.3), (L / 2, z0 + 0.5, 1.25),
        (L / 2 - 1.6, z1, 1.4), (-L / 2 + 0.2, z1, 1.4), (-L / 2, z1 - 0.25, 1.3),
    ])
    for s in (-1, 1):
        fender(hullP, M, s * 1.42, z1, -L / 2 + 0.2, L / 2 - 1.3, 0.8)
        tracks(hullP, M, L - 0.2, s * 1.42, 0.45, 0.36, 7, width=0.66, skirt_top=z1 - 0.1)
    hullP.box(M["metal"], (0, L / 2 - 2.0, z1 + 0.05), (1.6, 0.8, 0.1))                 # grille moteur (avant)
    for i in range(5):
        hullP.box(M["metal_clair"], (0, L / 2 - 2.3 + i * 0.15, z1 + 0.11), (1.5, 0.05, 0.03))
    hullP.box(M["peinture2"], (-0.8, L / 2 - 1.5, z1 + 0.06), (0.7, 0.6, 0.12))
    hullP.box(M["optique"], (-0.8, L / 2 - 1.22, z1 + 0.1), (0.4, 0.05, 0.06))
    # Bêche de recul et bacs à munitions à l'arrière.
    hullP.box(M["metal"], (0, -L / 2 - 0.1, z0 + 0.25), (2.2, 0.15, 0.6), rx=20)
    lights(hullP, M, L / 2 - 0.4, z0 + 0.7, (-1.1, 1.1))
    lights(hullP, M, -L / 2 + 0.02, z1 - 0.4, (-1.15, 1.15), rear=True)
    # Support de tube (avant), replié.
    hullP.box(M["metal"], (0, L / 2 - 0.75, z1 + 0.35), (0.12, 0.12, 0.7))
    hullP.box(M["metal"], (0, L / 2 - 0.75, z1 + 0.72), (0.5, 0.25, 0.12))
    hull = hullP.build()

    tz = z1
    pivot = (0, -1.6, tz)
    tur = Part("tourelle", origin=pivot)
    tur.cyl(M["metal"], (0, -1.6, tz), (0, -1.6, tz + 0.12), 1.4, seg=36)
    # Casemate haute et longue.
    tur.loft(M["peinture"], [
        (-4.3, tz + 0.1, 1.35), (0.4, tz + 0.1, 1.35), (0.9, tz + 0.5, 1.2),
        (0.6, tz + 1.55, 1.1), (-4.0, tz + 1.55, 1.25), (-4.4, tz + 1.0, 1.3),
    ])
    tur.box(M["peinture2"], (0, 0.85, tz + 0.9), (1.0, 0.45, 0.9))                       # masque
    elev = math.radians(14)  # tube relevé
    base = Vector((0, 1.0, tz + 0.95))
    direction = Vector((0, math.cos(elev), math.sin(elev)))
    tur.cyl(M["canon"], base, base + direction * 8.0, 0.16, 0.13, seg=18)
    tur.cyl(M["peinture2"], base + direction * 0.2, base + direction * 1.6, 0.3, seg=18)     # berceau
    tur.cyl(M["canon"], base + direction * 7.7, base + direction * 8.4, 0.24, seg=12)        # frein de bouche
    for s in (-1, 1):
        tur.box(M["metal"], (s * 1.3, -1.0, tz + 0.75), (0.08, 0.9, 0.55))                 # porte de soute
    hatch(tur, M, -0.6, -1.0, tz + 1.55, 0.36)
    tur.cyl(M["canon"], (-0.6, -0.7, tz + 1.85), (-0.6, 0.3, tz + 1.85), 0.045, seg=8)
    tur.box(M["peinture2"], (0.7, -2.6, tz + 1.72), (0.9, 1.4, 0.32))                      # calculateur de tir
    tur.box(M["optique"], (0.7, -1.88, tz + 1.74), (0.6, 0.02, 0.15))
    tur.box(M["metal"], (0, -4.35, tz + 0.75), (1.6, 0.1, 1.0))                            # porte arrière
    antenna(tur, M, -1.0, -3.8, tz + 1.55, 2.8)
    turret = tur.build()
    return [hull, turret]


# ---------------------------------------------------------------- Tourelle de station de défense

def tourelle_defense(M):
    """Tourelle double de station de défense : dôme blindé, deux canons lourds, radar de conduite de tir."""
    tur = Part("tourelle", origin=(0, 0, 0))
    tur.cyl(M["metal"], (0, 0, 0), (0, 0, 0.35), 3.2, seg=48)                              # couronne
    tur.loft(M["peinture"], [
        (-3.4, 0.3, 3.0), (2.0, 0.3, 3.0), (3.4, 1.2, 2.4),
        (2.4, 2.6, 2.0), (-2.6, 2.6, 2.4), (-3.6, 1.5, 2.8),
    ])
    tur.box(M["peinture2"], (0, 2.9, 1.5), (3.2, 1.6, 1.0))                                 # masque des canons
    for s in (-1, 1):
        x = s * 0.9
        tur.cyl(M["canon"], (x, 3.2, 1.5), (x, 9.5, 1.5), 0.28, 0.24, seg=18)
        tur.cyl(M["peinture2"], (x, 4.0, 1.5), (x, 5.6, 1.5), 0.38, seg=18)
        tur.cyl(M["canon"], (x, 9.2, 1.5), (x, 10.0, 1.5), 0.38, seg=12)
        tur.box(M["rayure"], (s * 2.95, 0.5, 1.2), (0.1, 3.0, 0.35))                       # bandes d'avertissement
    tur.cyl(M["metal"], (0, -2.0, 2.6), (0, -2.0, 3.3), 0.18, seg=10)                       # mât radar
    tur.cyl(M["metal_clair"], (0, -2.05, 3.7), (0, -1.85, 3.75), 0.95, 0.75, seg=28)        # parabole de conduite de tir
    tur.cyl(M["metal"], (0, -1.85, 3.74), (0, -1.35, 3.8), 0.06, seg=8)
    tur.box(M["peinture2"], (1.8, 0.6, 2.75), (1.0, 1.2, 0.5))                              # viseur
    tur.box(M["optique"], (1.8, 1.22, 2.78), (0.8, 0.03, 0.3))
    for k in range(6):
        a = k * math.pi / 3
        tur.sphere(M["feu_rouge"], (math.cos(a) * 3.05, math.sin(a) * 3.05, 0.42), 0.12, seg=10)
    return [tur.build(bevel=0.05)]


MODELS = {
    "blinde_leger": blinde_leger,
    "char_lourd": char_lourd,
    "artillerie": artillerie,
    "tourelle_defense": tourelle_defense,
}


# ---------------------------------------------------------------- Export et aperçu

def to_tiles(obs):
    """Échelle de la carte (1 case = 16 m), appliquée aux maillages ; les origines suivent."""
    for ob in obs:
        ob.location = ob.location / TILE
        ob.scale = (1 / TILE,) * 3
        bpy.ops.object.select_all(action="DESELECT")
        ob.select_set(True)
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        for mod in ob.modifiers:
            if mod.type == "BEVEL":
                mod.width /= TILE


def export(name, build):
    import blender_export as E
    K.reset_scene(16)
    obs = build(materials())
    to_tiles(obs)
    os.makedirs(os.path.join(E.MODELS, "Blindes"), exist_ok=True)
    E.export_fbx("Blindes/" + name)


def preview(name, build, folder):
    K.reset_scene(64)
    obs = build(materials())
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y = 900, 600
    sc.render.film_transparent = False
    world = bpy.data.worlds.new("ciel")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.32, 0.36, 0.42, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.6
    sc.world = world
    bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, 0))
    bpy.context.active_object.data.materials.append(mat("sol_apercu", rgb(120, 112, 98), rough=0.95, grime=0.3))
    sun = bpy.data.objects.new("soleil", bpy.data.lights.new("soleil", "SUN"))
    sun.data.energy = 4.0
    sun.data.angle = math.radians(3)
    sun.rotation_euler = (math.radians(50), 0, math.radians(35))
    sc.collection.objects.link(sun)
    cam = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    cam.data.lens = 50
    size = 14 if name != "tourelle_defense" else 18
    cam.location = (size * 0.85, size * 0.95, size * 0.62)
    sc.collection.objects.link(cam)
    target = bpy.data.objects.new("cible", None)
    target.location = (0, 0.6, 1.2)
    sc.collection.objects.link(target)
    c = cam.constraints.new("TRACK_TO")
    c.target = target
    c.track_axis = "TRACK_NEGATIVE_Z"
    c.up_axis = "UP_Y"
    sc.camera = cam
    for ob in obs:
        if ob.name == "tourelle":
            ob.rotation_euler = (0, 0, math.radians(-25))  # tourelle braquée : on voit qu'elle pivote
    sc.render.filepath = os.path.join(folder, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("apercu", sc.render.filepath)


if __name__ == "__main__":
    folder = os.environ.get("APERCU", os.getcwd())
    for name, build in MODELS.items():
        if FILTER and name not in FILTER:
            continue
        if MODE == "apercu":
            preview(name, build, folder)
        else:
            export(name, build)
    print("TERMINÉ")
