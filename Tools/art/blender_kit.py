"""
Outils communs pour les rendus Blender des visuels du jeu (vue isométrique 2:1).

Conventions (identiques au jeu) :
- une case fait 256 x 128 px dans l'image ;
- coordonnées « jeu » : gx vers le bas à droite, gy vers le bas à gauche, z vers le haut (en cases) ;
- un objet de N x N cases est rendu dans une image de N*256 px de large ;
  le sommet bas de son emprise est au milieu du bord bas de l'image (pour les sols, l'emprise est le dessus de la case).
"""
import math
import os
import random

import bmesh
import bpy
from mathutils import Matrix, Vector, noise as mnoise

TW = 256
SKY_STRENGTH = 0.24
SUN_ENERGY = 5.0
PX_PER_UNIT = TW / math.sqrt(2)  # pixels par unité de Blender (le long de l'horizontale de l'écran)


# ---------------------------------------------------------------- Scène

def reset_scene(samples=48):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _mats.clear()
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = samples
    sc.cycles.use_denoising = True
    # Carte graphique si possible (OptiX puis CUDA) : rendus et cuissons beaucoup plus rapides.
    sc.cycles.device = "CPU"
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        for kind in ("OPTIX", "CUDA"):
            prefs.compute_device_type = kind
            prefs.get_devices()
            gpus = [d for d in prefs.devices if d.type == kind]
            if gpus:
                for d in prefs.devices:
                    d.use = d.type == kind
                sc.cycles.device = "GPU"
                break
    except Exception:
        pass
    sc.cycles.use_adaptive_sampling = True
    sc.cycles.adaptive_threshold = 0.01
    sc.cycles.max_bounces = 8
    sc.cycles.caustics_reflective = False
    sc.cycles.caustics_refractive = False
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    for vt in ("AgX", "Filmic", "Standard"):
        try:
            sc.view_settings.view_transform = vt
            break
        except Exception:
            continue
    for look in ("AgX - Punchy", "AgX - Medium High Contrast", "None"):
        try:
            sc.view_settings.look = look
            break
        except Exception:
            continue
    sc.view_settings.exposure = 0.0
    sc.render.resolution_percentage = 100

    # Ciel physique : lumière d'ambiance et reflets réalistes (le soleil vient d'une lampe pour des ombres nettes).
    world = bpy.data.worlds.new("World")
    sc.world = world
    world.use_nodes = True
    nt = world.node_tree
    bg = nt.nodes.get("Background")
    sky = nt.nodes.new("ShaderNodeTexSky")
    try:
        sky.sky_type = "MULTIPLE_SCATTERING"
    except Exception:
        pass
    sky.sun_disc = False
    sky.sun_elevation = math.radians(38)
    sky.sun_rotation = math.radians(220)
    nt.links.new(sky.outputs["Color"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = SKY_STRENGTH

    # Soleil : lumière venant du haut gauche de l'écran.
    sun_data = bpy.data.lights.new("Sun", "SUN")
    sun_data.energy = SUN_ENERGY
    sun_data.angle = math.radians(1.5)
    sun_data.color = (1.0, 0.95, 0.86)
    sun = bpy.data.objects.new("Sun", sun_data)
    sc.collection.objects.link(sun)
    src = Vector((-0.8, -1.0, 1.25)).normalized()
    sun.rotation_euler = src.to_track_quat("Z", "Y").to_euler()

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam = bpy.data.objects.new("Cam", cam_data)
    sc.collection.objects.link(cam)
    cam.rotation_euler = (math.radians(60), 0, math.radians(45))
    view = cam.rotation_euler.to_matrix() @ Vector((0, 0, -1))
    cam.location = -view * 40
    sc.camera = cam
    return sc


def frame(n, extra, ground_offset_px=0):
    """Cadre l'image pour un objet de n x n cases avec `extra` px au-dessus de l'emprise.
    ground_offset_px : px supplémentaires sous l'emprise (épaisseur des cases de sol)."""
    sc = bpy.context.scene
    W = n * TW
    H = n * TW // 2 + extra + ground_offset_px
    sc.render.resolution_x = W
    sc.render.resolution_y = H
    cam = sc.camera.data
    m = max(W, H)
    cam.ortho_scale = m / PX_PER_UNIT
    yc = H - ground_offset_px - n * TW / 4  # centre de l'emprise, en px depuis le haut
    cam.shift_x = 0
    cam.shift_y = (yc - H / 2) / m
    return W, H


def render(path):
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("rendu", os.path.basename(path))


# ---------------------------------------------------------------- Matériaux

_mats = {}
NO_BEVEL = set()  # matériaux dont la géométrie est déjà détaillée (rochers, montagnes, feuillages)


def mat(name, color, rough=0.6, metal=0.0, emit=0.0, alpha=1.0, emit_color=None, noise=0.0, noise_scale=8.0, color2=None, w=0.0, bump=0.25,
        grime=0.12, coat=0.0, transmission=0.0):
    """Matériau PBR. grime : légères variations de teinte et de rugosité (usure), pour éviter l'aspect « plastique »."""
    key = (name, tuple(color), rough, metal, emit, alpha, noise, color2, w, emit_color, noise_scale, bump, grime, coat, transmission)
    if key in _mats:
        return _mats[key]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    p = nt.nodes.get("Principled BSDF")
    c = tuple(color[:3]) + (1,)
    p.inputs["Base Color"].default_value = c
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    if emit > 0:
        ec = tuple((emit_color or color)[:3]) + (1,)
        for nm in ("Emission Color", "Emission"):
            if nm in p.inputs:
                p.inputs[nm].default_value = ec
                break
        p.inputs["Emission Strength"].default_value = emit
    if alpha < 1:
        p.inputs["Alpha"].default_value = alpha
        try:
            m.surface_render_method = "BLENDED"
        except Exception:
            pass
    if coat > 0:
        p.inputs["Coat Weight"].default_value = coat
        p.inputs["Coat Roughness"].default_value = 0.05
    if transmission > 0:
        p.inputs["Transmission Weight"].default_value = transmission
    if grime > 0 and emit == 0 and noise == 0 and color2 is None:
        # Usure : taches de saleté à grande échelle et grain fin (couleur, rugosité, relief).
        tc = nt.nodes.new("ShaderNodeTexCoord")
        big = nt.nodes.new("ShaderNodeTexNoise")
        big.inputs["Scale"].default_value = 6.0
        big.inputs["Detail"].default_value = 8
        big.inputs["Roughness"].default_value = 0.6
        fine = nt.nodes.new("ShaderNodeTexNoise")
        fine.inputs["Scale"].default_value = 140.0
        fine.inputs["Detail"].default_value = 4
        nt.links.new(tc.outputs["Object"], big.inputs["Vector"])
        nt.links.new(tc.outputs["Object"], fine.inputs["Vector"])
        ramp = nt.nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].position = 0.3
        ramp.color_ramp.elements[1].position = 0.75
        ramp.color_ramp.elements[0].color = tuple(v * (1 - grime) for v in c[:3]) + (1,)
        ramp.color_ramp.elements[1].color = tuple(min(1.0, v * (1 + grime * 0.4)) for v in c[:3]) + (1,)
        nt.links.new(big.outputs["Fac"], ramp.inputs["Fac"])
        nt.links.new(ramp.outputs["Color"], p.inputs["Base Color"])
        rr = nt.nodes.new("ShaderNodeMapRange")
        rr.inputs["To Min"].default_value = max(0.0, rough - 0.12)
        rr.inputs["To Max"].default_value = min(1.0, rough + 0.12)
        nt.links.new(big.outputs["Fac"], rr.inputs["Value"])
        nt.links.new(rr.outputs["Result"], p.inputs["Roughness"])
        bn = nt.nodes.new("ShaderNodeBump")
        bn.inputs["Strength"].default_value = 0.06
        bn.inputs["Distance"].default_value = 0.02
        nt.links.new(fine.outputs["Fac"], bn.inputs["Height"])
        nt.links.new(bn.outputs["Normal"], p.inputs["Normal"])
    if noise > 0 or color2 is not None:
        # Variation de couleur (sol, roche, herbe…).
        tex = nt.nodes.new("ShaderNodeTexNoise")
        tex.noise_dimensions = "4D"
        tex.inputs["W"].default_value = w
        tex.inputs["Scale"].default_value = noise_scale
        tex.inputs["Detail"].default_value = 6
        ramp = nt.nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].color = c
        c2 = tuple((color2 or [v * (1 - noise) for v in color])[:3]) + (1,)
        ramp.color_ramp.elements[1].color = c2
        ramp.color_ramp.elements[0].position = 0.35
        ramp.color_ramp.elements[1].position = 0.7
        nt.links.new(tex.outputs["Fac"], ramp.inputs["Fac"])
        nt.links.new(ramp.outputs["Color"], p.inputs["Base Color"])
        if emit > 0 and emit_color is None:
            # Émission modulée par le bruit (lave : croûte sombre et veines brillantes).
            for nm in ("Emission Color", "Emission"):
                if nm in p.inputs:
                    nt.links.new(ramp.outputs["Color"], p.inputs[nm])
                    break
        bn = nt.nodes.new("ShaderNodeBump")
        bn.inputs["Strength"].default_value = bump
        nt.links.new(tex.outputs["Fac"], bn.inputs["Height"])
        nt.links.new(bn.outputs["Normal"], p.inputs["Normal"])
    _mats[key] = m
    return m


def rgb(r, g, b):
    """Couleur 0-255 (sRGB) vers linéaire."""
    def lin(v):
        v /= 255
        return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4
    return (lin(r), lin(g), lin(b))


def _window_frame():
    return mat("cadre_fenetre", (0.55, 0.56, 0.58), rough=0.45, metal=0.3)


# ---------------------------------------------------------------- Construction (coordonnées du jeu)

class Kit:
    """Assemble la géométrie d'un objet de n x n cases, en coordonnées du jeu (gx, gy, z en cases)."""

    def __init__(self, n):
        self.n = n
        self.meshes = {}  # matériau -> bmesh

    def W(self, gx, gy, z=0.0):
        return Vector((gx - self.n / 2, -(gy - self.n / 2), z))

    def bm(self, m):
        if m not in self.meshes:
            self.meshes[m] = bmesh.new()
        return self.meshes[m]

    def box(self, m, x0, y0, x1, y1, z0, z1):
        c = (self.W(x0, y0, z0) + self.W(x1, y1, z1)) / 2
        s = Matrix.Diagonal((abs(x1 - x0), abs(y1 - y0), abs(z1 - z0), 1))
        bmesh.ops.create_cube(self.bm(m), size=1, matrix=Matrix.Translation(c) @ s)

    def cyl(self, m, cx, cy, z0, z1, r, r2=None, seg=32):
        c = self.W(cx, cy, (z0 + z1) / 2)
        bmesh.ops.create_cone(self.bm(m), cap_ends=True, cap_tris=False, segments=seg,
                              radius1=r, radius2=r if r2 is None else r2, depth=z1 - z0, matrix=Matrix.Translation(c))

    def sphere(self, m, cx, cy, cz, r, sz=1.0, seg=32, half=False):
        b = bmesh.new()
        bmesh.ops.create_uvsphere(b, u_segments=seg, v_segments=seg // 2, radius=r)
        if half:
            bmesh.ops.delete(b, geom=[v for v in b.verts if v.co.z < -1e-4], context="VERTS")
        bmesh.ops.scale(b, vec=(1, 1, sz), verts=b.verts)
        bmesh.ops.translate(b, vec=self.W(cx, cy, cz), verts=b.verts)
        self._merge(m, b)

    def lathe(self, m, cx, cy, profile, seg=40):
        """Solide de révolution : profile = [(rayon, z), …] de bas en haut."""
        b = bmesh.new()
        rings = []
        for (r, z) in profile:
            ring = []
            for k in range(seg):
                a = 2 * math.pi * k / seg
                ring.append(b.verts.new(self.W(cx, cy, z) + Vector((math.cos(a) * r, math.sin(a) * r, 0))))
            rings.append(ring)
        for i in range(len(rings) - 1):
            for k in range(seg):
                b.faces.new((rings[i][k], rings[i][(k + 1) % seg], rings[i + 1][(k + 1) % seg], rings[i + 1][k]))
        self._merge(m, b, smooth=True)

    def torus(self, m, cx, cy, z, R, r, seg=48, seg2=16):
        b = bmesh.new()
        grid = []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            row = []
            for j in range(seg2):
                t = 2 * math.pi * j / seg2
                p = Vector((math.cos(a) * (R + r * math.cos(t)), math.sin(a) * (R + r * math.cos(t)), r * math.sin(t)))
                row.append(b.verts.new(self.W(cx, cy, z) + p))
            grid.append(row)
        for i in range(seg):
            for j in range(seg2):
                b.faces.new((grid[i][j], grid[(i + 1) % seg][j], grid[(i + 1) % seg][(j + 1) % seg2], grid[i][(j + 1) % seg2]))
        self._merge(m, b, smooth=True)

    def prism(self, m, pts, z0, z1):
        """Polygone (coordonnées du jeu) extrudé verticalement."""
        b = bmesh.new()
        bottom = [b.verts.new(self.W(x, y, z0)) for (x, y) in pts]
        top = [b.verts.new(self.W(x, y, z1)) for (x, y) in pts]
        b.faces.new(bottom[::-1])
        b.faces.new(top)
        for i in range(len(pts)):
            j = (i + 1) % len(pts)
            b.faces.new((bottom[i], bottom[j], top[j], top[i]))
        bmesh.ops.recalc_face_normals(b, faces=b.faces)
        self._merge(m, b)

    def poly(self, m, pts3):
        """Face libre (points du jeu (gx, gy, z))."""
        b = bmesh.new()
        b.faces.new([b.verts.new(self.W(*p)) for p in pts3])
        self._merge(m, b)

    def gable_roof(self, m, x0, y0, x1, y1, z, h, along_x=True):
        if along_x:
            ym = (y0 + y1) / 2
            pts = [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z), (x0, ym, z + h), (x1, ym, z + h)]
            faces = [(0, 1, 5, 4), (3, 4, 5, 2), (0, 4, 3), (1, 2, 5), (0, 3, 2, 1)]
        else:
            xm = (x0 + x1) / 2
            pts = [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z), (xm, y0, z + h), (xm, y1, z + h)]
            faces = [(0, 4, 5, 3), (1, 2, 5, 4), (0, 1, 4), (3, 5, 2), (0, 3, 2, 1)]
        b = bmesh.new()
        vs = [b.verts.new(self.W(*p)) for p in pts]
        for f in faces:
            b.faces.new([vs[i] for i in f])
        bmesh.ops.recalc_face_normals(b, faces=b.faces)
        self._merge(m, b)

    def windows_left(self, m, x0, x1, y, z0, z1, cols, rows, margin=0.1, gap=0.35, lit=None, dark=None, rnd=None, depth=0.012):
        """Fenêtres sur la face avant gauche (gy = y, normale vers +gy)."""
        rnd = rnd or random.Random(1)
        cw = (x1 - x0) * (1 - 2 * margin) / cols
        rh = (z1 - z0) / rows
        for c in range(cols):
            for r in range(rows):
                u0 = x0 + (x1 - x0) * margin + c * cw + cw * gap / 2
                u1 = u0 + cw * (1 - gap)
                v0 = z0 + r * rh + rh * gap / 2
                v1 = v0 + rh * (1 - gap)
                mm = lit if (dark is None or rnd.random() < 0.6) else dark
                fr = _window_frame()
                t = min(u1 - u0, v1 - v0) * 0.12
                self.box(fr, u0 - t, y - 0.001, u1 + t, y + depth + 0.004, v0 - t, v1 + t)
                self.box(mm, u0, y + 0.002, u1, y + depth + 0.006, v0, v1)
                if u1 - u0 > 0.05:
                    um = (u0 + u1) / 2
                    self.box(fr, um - t * 0.4, y + 0.002, um + t * 0.4, y + depth + 0.008, v0, v1)
                self.box(fr, u0 - t * 1.5, y - 0.001, u1 + t * 1.5, y + depth + 0.014, v0 - t * 2, v0 - t * 0.6)

    def windows_right(self, m, y0, y1, x, z0, z1, cols, rows, margin=0.1, gap=0.35, lit=None, dark=None, rnd=None, depth=0.012):
        """Fenêtres sur la face avant droite (gx = x, normale vers +gx)."""
        rnd = rnd or random.Random(2)
        cw = (y1 - y0) * (1 - 2 * margin) / cols
        rh = (z1 - z0) / rows
        for c in range(cols):
            for r in range(rows):
                u0 = y0 + (y1 - y0) * margin + c * cw + cw * gap / 2
                u1 = u0 + cw * (1 - gap)
                v0 = z0 + r * rh + rh * gap / 2
                v1 = v0 + rh * (1 - gap)
                mm = lit if (dark is None or rnd.random() < 0.6) else dark
                fr = _window_frame()
                t = min(u1 - u0, v1 - v0) * 0.12
                self.box(fr, x - 0.001, u0 - t, x + depth + 0.004, u1 + t, v0 - t, v1 + t)
                self.box(mm, x + 0.002, u0, x + depth + 0.006, u1, v0, v1)
                if u1 - u0 > 0.05:
                    um = (u0 + u1) / 2
                    self.box(fr, x + 0.002, um - t * 0.4, x + depth + 0.008, um + t * 0.4, v0, v1)
                self.box(fr, x - 0.001, u0 - t * 1.5, x + depth + 0.014, u1 + t * 1.5, v0 - t * 2, v0 - t * 0.6)

    def text(self, m, body, gx, gy, z, size, face="left", font_path=None, extrude=0.01):
        """Texte plaqué sur une face (left : normale +gy ; right : normale +gx ; top : à plat)."""
        cu = bpy.data.curves.new("T", "FONT")
        cu.body = body
        cu.size = size
        cu.extrude = extrude
        cu.align_x = "CENTER"
        cu.align_y = "CENTER"
        if font_path and os.path.exists(font_path):
            cu.font = bpy.data.fonts.load(font_path)
        ob = bpy.data.objects.new("T", cu)
        bpy.context.scene.collection.objects.link(ob)
        ob.location = self.W(gx, gy, z)
        if face == "left":
            ob.rotation_euler = (math.radians(90), 0, 0)
        elif face == "right":
            ob.rotation_euler = (math.radians(90), 0, math.radians(90))
        else:
            ob.rotation_euler = (0, 0, math.radians(45))
        ob.data.materials.append(m)

    def _merge(self, m, b, smooth=False):
        if smooth:
            for f in b.faces:
                f.smooth = True
        me = bpy.data.meshes.new("tmp")
        b.to_mesh(me)
        b.free()
        self.bm(m).from_mesh(me)
        bpy.data.meshes.remove(me)

    def build(self, bevel=0.012):
        """Crée les objets. bevel : arêtes adoucies (accroche la lumière, beaucoup plus réaliste que des arêtes vives)."""
        sc = bpy.context.scene
        for m, b in self.meshes.items():
            me = bpy.data.meshes.new(m.name)
            b.to_mesh(me)
            b.free()
            ob = bpy.data.objects.new(m.name, me)
            ob.data.materials.append(m)
            sc.collection.objects.link(ob)
            if bevel > 0 and m.name not in NO_BEVEL:
                mod = ob.modifiers.new("Bevel", "BEVEL")
                mod.width = bevel
                mod.segments = 2
                mod.limit_method = "ANGLE"
                mod.angle_limit = math.radians(40)
                mod.use_clamp_overlap = True
        self.meshes = {}


# ---------------------------------------------------------------- Formes supplémentaires

def _rod_matrix(p0, p1):
    d = p1 - p0
    q = d.normalized().to_track_quat("Z", "Y")
    return Matrix.Translation((p0 + p1) / 2) @ q.to_matrix().to_4x4(), d.length


def rod(k, m, a, b, r, r2=None, seg=12):
    """Cylindre (ou cône) entre deux points du jeu a=(gx,gy,z) et b."""
    mt, ln = _rod_matrix(k.W(*a), k.W(*b))
    bmesh.ops.create_cone(k.bm(m), cap_ends=True, cap_tris=False, segments=seg,
                          radius1=r, radius2=r if r2 is None else r2, depth=ln, matrix=mt)


def crystal(k, m, base, tip, r, seg=6):
    """Cristal : prisme hexagonal terminé en pointe."""
    a = Vector(base)
    b = Vector(tip)
    mid = a + (b - a) * 0.72
    rod(k, m, tuple(a), tuple(mid), r, r, seg)
    rod(k, m, tuple(mid), tuple(b), r, 0.0, seg)


def rock(k, m, cx, cy, r, h, seed=0, rings=5, seg=14, jag=0.25, z0=0.0, flat=0.0):
    """Rocher / montagne irrégulière (base (cx, cy), rayon r, hauteur h). flat : sommet tronqué (0..1)."""
    rnd = random.Random(seed)
    noise = [1 + rnd.uniform(-jag, jag) for _ in range(seg)]
    b = bmesh.new()
    levels = []
    for i in range(rings):
        t = i / (rings - 1)
        z = z0 + h * t * (1 - flat * 0.0)
        rr = r * (1 - t) ** 0.9 if flat == 0 else r * (1 - t * (1 - flat))
        ring = []
        for j in range(seg):
            a = 2 * math.pi * j / seg
            n = noise[j] * (1 + rnd.uniform(-jag, jag) * 0.6 * t)
            ring.append(b.verts.new(k.W(cx, cy, z) + Vector((math.cos(a) * rr * n, math.sin(a) * rr * n, 0))))
        levels.append(ring)
    for i in range(rings - 1):
        for j in range(seg):
            b.faces.new((levels[i][j], levels[i][(j + 1) % seg], levels[i + 1][(j + 1) % seg], levels[i + 1][j]))
    b.faces.new(levels[-1])
    bmesh.ops.recalc_face_normals(b, faces=b.faces)
    k._merge(m, b)


# ---------------------------------------------------------------- Cadrage automatique

def fit_and_render(n, path, margin=6, below=0):
    """Cadre l'image d'un objet n x n d'après sa géométrie (hauteur et largeur) puis la rend.
    below : px gardés sous le sommet bas de l'emprise (0 pour les objets posés au sol)."""
    sc = bpy.context.scene
    bpy.context.view_layer.update()
    cam = sc.camera
    right = cam.matrix_world.to_3x3() @ Vector((1, 0, 0))
    up = cam.matrix_world.to_3x3() @ Vector((0, 1, 0))
    top, half = 0.0, n * TW / 2
    for ob in sc.objects:
        if ob.type == "MESH" and not ob.is_shadow_catcher:
            pts = [ob.matrix_world @ Vector(c) for c in ob.bound_box] if len(ob.data.vertices) > 20000 else [ob.matrix_world @ v.co for v in ob.data.vertices]
        elif ob.type == "FONT":
            pts = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
        else:
            continue
        for p in pts:
            top = max(top, p.dot(up) * PX_PER_UNIT)
            half = max(half, abs(p.dot(right)) * PX_PER_UNIT + 2)
    extra = max(0, int(math.ceil(top - n * TW / 4)) + margin)
    W = int(math.ceil(half)) * 2
    W += W % 2
    H = n * TW // 2 + extra + below
    sc.render.resolution_x = W
    sc.render.resolution_y = H
    m = max(W, H)
    sc.camera.data.ortho_scale = m / PX_PER_UNIT
    yc = H - below - n * TW / 4
    sc.camera.data.shift_x = 0
    sc.camera.data.shift_y = (yc - H / 2) / m
    render(path)


def shadow_catcher(k, inset=0.0):
    """Plan qui reçoit les ombres (limité à l'emprise)."""
    me = bpy.data.meshes.new("catcher")
    b = bmesh.new()
    n = k.n
    vs = [b.verts.new(k.W(x, y, 0.0005)) for (x, y) in ((inset, inset), (n - inset, inset), (n - inset, n - inset), (inset, n - inset))]
    b.faces.new(vs)
    b.to_mesh(me)
    ob = bpy.data.objects.new("catcher", me)
    ob.is_shadow_catcher = True
    bpy.context.scene.collection.objects.link(ob)


def set_night(on):
    """Éclairage de nuit : ciel très sombre et clair de lune bleuté (les lumières artificielles font le reste)."""
    sc = bpy.context.scene
    bg = sc.world.node_tree.nodes.get("Background")
    sun = bpy.data.objects["Sun"].data
    if on:
        bg.inputs["Strength"].default_value = 0.03
        sun.energy = 0.35
        sun.color = (0.55, 0.65, 1.0)
    else:
        bg.inputs["Strength"].default_value = SKY_STRENGTH
        sun.energy = SUN_ENERGY
        sun.color = (1.0, 0.95, 0.86)


# ---------------------------------------------------------------- Réalisme : sols raccordables, relief, végétation

def _torus_coords(nt, tc_out, radius):
    """Coordonnées 4D sur un tore : un bruit échantillonné ici se répète exactement à chaque case (aucune couture)."""
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc_out, sep.inputs["Vector"])
    outs = []
    for axis in ("X", "Y"):
        ang = nt.nodes.new("ShaderNodeMath")
        ang.operation = "MULTIPLY"
        ang.inputs[1].default_value = 2 * math.pi
        nt.links.new(sep.outputs[axis], ang.inputs[0])
        for op in ("COSINE", "SINE"):
            f = nt.nodes.new("ShaderNodeMath")
            f.operation = op
            nt.links.new(ang.outputs[0], f.inputs[0])
            g = nt.nodes.new("ShaderNodeMath")
            g.operation = "MULTIPLY"
            g.inputs[1].default_value = radius
            nt.links.new(f.outputs[0], g.inputs[0])
            outs.append(g.outputs[0])
    comb = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(outs[0], comb.inputs["X"])
    nt.links.new(outs[1], comb.inputs["Y"])
    nt.links.new(outs[2], comb.inputs["Z"])
    return comb.outputs["Vector"], outs[3]


def tile_mat(name, colors, rough=0.9, bump=0.5, scales=(0.35, 1.4, 6.0), emit=0.0, metal=0.0, spec_rough=None):
    """Sol réaliste qui se raccorde parfaitement d'une case à l'autre.
    colors : 4 couleurs (sombre → claire) réparties par un bruit multi-échelles."""
    key = ("tile", name, tuple(map(tuple, colors)), rough, bump, scales, emit)
    if key in _mats:
        return _mats[key]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    p = nt.nodes.get("Principled BSDF")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    vec, w = _torus_coords(nt, tc.outputs["Object"], 1.0)
    facs = []
    for sc_ in scales:
        n = nt.nodes.new("ShaderNodeTexNoise")
        n.noise_dimensions = "4D"
        n.inputs["Scale"].default_value = sc_
        n.inputs["Detail"].default_value = 10
        n.inputs["Roughness"].default_value = 0.62
        nt.links.new(vec, n.inputs["Vector"])
        nt.links.new(w, n.inputs["W"])
        facs.append(n.outputs["Fac"])
    # Mélange : grande échelle (taches) + moyenne + fine (grain).
    mix1 = nt.nodes.new("ShaderNodeMix")
    mix1.data_type = "FLOAT"
    mix1.inputs["Factor"].default_value = 0.35
    nt.links.new(facs[0], mix1.inputs["A"])
    nt.links.new(facs[1], mix1.inputs["B"])
    mix2 = nt.nodes.new("ShaderNodeMix")
    mix2.data_type = "FLOAT"
    mix2.inputs["Factor"].default_value = 0.25
    nt.links.new(mix1.outputs["Result"], mix2.inputs["A"])
    nt.links.new(facs[2], mix2.inputs["B"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[1].position = 0.3, 0.7
    els[0].color = tuple(colors[0]) + (1,)
    els[1].color = tuple(colors[-1]) + (1,)
    for i, c in enumerate(colors[1:-1]):
        e = els.new(0.3 + 0.4 * (i + 1) / (len(colors) - 1))
        e.color = tuple(c) + (1,)
    nt.links.new(mix2.outputs["Result"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], p.inputs["Base Color"])
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    if emit > 0:
        nt.links.new(ramp.outputs["Color"], p.inputs["Emission Color"])
        p.inputs["Emission Strength"].default_value = emit
    bn = nt.nodes.new("ShaderNodeBump")
    bn.inputs["Strength"].default_value = bump
    bn.inputs["Distance"].default_value = 0.03
    nt.links.new(facs[2], bn.inputs["Height"])
    nt.links.new(bn.outputs["Normal"], p.inputs["Normal"])
    _mats[key] = m
    return m


def terrain_mat(name, rock_cols, top_col=None, top_from=0.78, height_from=None, height_col=None, grass_col=None, grass_to=0.55, emit_top=0.0):
    """Roche dont la couleur dépend de la pente et de l'altitude : neige (ou herbe) sur les replats, roche nue sur les pentes."""
    key = ("terrain", name, tuple(map(tuple, rock_cols)), top_col, top_from, height_from, height_col, grass_col, grass_to, emit_top)
    if key in _mats:
        return _mats[key]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    p = nt.nodes.get("Principled BSDF")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    n = nt.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = 9
    n.inputs["Detail"].default_value = 12
    n.inputs["Roughness"].default_value = 0.65
    nt.links.new(tc.outputs["Object"], n.inputs["Vector"])
    strata = nt.nodes.new("ShaderNodeTexWave")
    strata.wave_type = "BANDS"
    strata.bands_direction = "Z"
    strata.inputs["Scale"].default_value = 5
    strata.inputs["Distortion"].default_value = 6
    strata.inputs["Detail"].default_value = 4
    nt.links.new(tc.outputs["Object"], strata.inputs["Vector"])
    mixf = nt.nodes.new("ShaderNodeMix")
    mixf.data_type = "FLOAT"
    mixf.inputs["Factor"].default_value = 0.12
    nt.links.new(n.outputs["Fac"], mixf.inputs["A"])
    nt.links.new(strata.outputs["Fac"], mixf.inputs["B"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[1].position = 0.3, 0.72
    els[0].color = tuple(rock_cols[0]) + (1,)
    els[1].color = tuple(rock_cols[-1]) + (1,)
    for i, c in enumerate(rock_cols[1:-1]):
        els.new(0.3 + 0.42 * (i + 1) / (len(rock_cols) - 1)).color = tuple(c) + (1,)
    nt.links.new(mixf.outputs["Result"], ramp.inputs["Fac"])
    color = ramp.outputs["Color"]

    geo = nt.nodes.new("ShaderNodeNewGeometry")
    sep_n = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geo.outputs["Normal"], sep_n.inputs["Vector"])
    sep_p = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geo.outputs["Position"], sep_p.inputs["Vector"])

    def layer(color_in, col, from_slope, height=None, below=None, emit=0.0):
        slope = nt.nodes.new("ShaderNodeMapRange")
        slope.inputs["From Min"].default_value = from_slope - 0.08
        slope.inputs["From Max"].default_value = from_slope + 0.06
        nt.links.new(sep_n.outputs["Z"], slope.inputs["Value"])
        fac = slope.outputs["Result"]
        if height is not None or below is not None:
            hr = nt.nodes.new("ShaderNodeMapRange")
            if height is not None:
                hr.inputs["From Min"].default_value = height - 0.05
                hr.inputs["From Max"].default_value = height + 0.05
            else:
                hr.inputs["From Min"].default_value = below + 0.05
                hr.inputs["From Max"].default_value = below - 0.05
            # Bord irrégulier.
            jit = nt.nodes.new("ShaderNodeMath")
            jit.operation = "MULTIPLY_ADD"
            jit.inputs[1].default_value = 0.12
            nt.links.new(n.outputs["Fac"], jit.inputs[0])
            nt.links.new(sep_p.outputs["Z"], jit.inputs[2])
            nt.links.new(jit.outputs[0], hr.inputs["Value"])
            mul = nt.nodes.new("ShaderNodeMath")
            mul.operation = "MULTIPLY"
            nt.links.new(fac, mul.inputs[0])
            nt.links.new(hr.outputs["Result"], mul.inputs[1])
            fac = mul.outputs[0]
        mx = nt.nodes.new("ShaderNodeMix")
        mx.data_type = "RGBA"
        nt.links.new(fac, mx.inputs["Factor"])
        nt.links.new(color_in, mx.inputs[6])
        mx.inputs[7].default_value = tuple(col) + (1,)
        return mx.outputs[2], fac

    top_fac = None
    if grass_col is not None:
        color, _ = layer(color, grass_col, 0.7, below=grass_to)
    if top_col is not None:
        color, top_fac = layer(color, top_col, top_from, height=height_from)
    nt.links.new(color, p.inputs["Base Color"])
    p.inputs["Roughness"].default_value = 0.85
    if emit_top > 0 and top_fac is not None:
        nt.links.new(color, p.inputs["Emission Color"])
        em = nt.nodes.new("ShaderNodeMath")
        em.operation = "MULTIPLY"
        em.inputs[1].default_value = emit_top
        nt.links.new(top_fac, em.inputs[0])
        nt.links.new(em.outputs[0], p.inputs["Emission Strength"])
    fine = nt.nodes.new("ShaderNodeTexNoise")
    fine.inputs["Scale"].default_value = 45
    fine.inputs["Detail"].default_value = 8
    fine.inputs["Roughness"].default_value = 0.7
    nt.links.new(tc.outputs["Object"], fine.inputs["Vector"])
    bn = nt.nodes.new("ShaderNodeBump")
    bn.inputs["Strength"].default_value = 0.8
    bn.inputs["Distance"].default_value = 0.015
    nt.links.new(fine.outputs["Fac"], bn.inputs["Height"])
    nt.links.new(bn.outputs["Normal"], p.inputs["Normal"])
    _mats[key] = m
    NO_BEVEL.add(m.name)
    return m


def foliage_mat(name, dark, light, rough=0.75, translucent=0.25):
    """Feuillage : touffes de feuilles (Voronoi) avec variations de teinte, un peu de lumière qui traverse."""
    key = ("foliage", name, tuple(dark), tuple(light))
    if key in _mats:
        return _mats[key]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    p = nt.nodes.get("Principled BSDF")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.inputs["Scale"].default_value = 60
    nt.links.new(tc.outputs["Object"], vor.inputs["Vector"])
    n = nt.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = 12
    n.inputs["Detail"].default_value = 6
    nt.links.new(tc.outputs["Object"], n.inputs["Vector"])
    mixf = nt.nodes.new("ShaderNodeMix")
    mixf.data_type = "FLOAT"
    mixf.inputs["Factor"].default_value = 0.5
    nt.links.new(vor.outputs["Distance"], mixf.inputs["A"])
    nt.links.new(n.outputs["Fac"], mixf.inputs["B"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].color = tuple(light) + (1,)
    ramp.color_ramp.elements[1].color = tuple(dark) + (1,)
    ramp.color_ramp.elements[0].position = 0.2
    ramp.color_ramp.elements[1].position = 0.75
    nt.links.new(mixf.outputs["Result"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], p.inputs["Base Color"])
    p.inputs["Roughness"].default_value = rough
    try:
        p.inputs["Subsurface Weight"].default_value = translucent
    except Exception:
        pass
    bn = nt.nodes.new("ShaderNodeBump")
    bn.inputs["Strength"].default_value = 0.9
    bn.inputs["Distance"].default_value = 0.03
    nt.links.new(vor.outputs["Distance"], bn.inputs["Height"])
    nt.links.new(bn.outputs["Normal"], p.inputs["Normal"])
    _mats[key] = m
    NO_BEVEL.add(m.name)
    return m


def blob(k, m, cx, cy, cz, r, sz=1.0, seed=0, amp=0.35, freq=2.5, subdiv=3, flat_bottom=None):
    """Forme organique : icosphère déformée par un bruit fractal (rochers, houppiers, buissons)."""
    b = bmesh.new()
    bmesh.ops.create_icosphere(b, subdivisions=subdiv, radius=1.0)
    off = Vector((seed * 7.31, seed * 3.17, seed * 5.53))
    for v in b.verts:
        d = v.co.normalized()
        f = 1 + amp * mnoise.fractal(d * freq + off, 0.6, 2.0, 4)
        v.co = Vector((d.x * r * f, d.y * r * f, d.z * r * sz * f))
        if flat_bottom is not None and v.co.z < flat_bottom:
            v.co.z = flat_bottom
    bmesh.ops.translate(b, vec=k.W(cx, cy, cz), verts=b.verts)
    k._merge(m, b, smooth=True)


def heightfield(k, m, cx, cy, radius, height, seed=0, res=96, ridged=0.6, plateau=0.0, crater=0.0):
    """Montagne réaliste : grille déformée (pic principal + bruit « crêtes » multi-échelles), base à z=0."""
    b = bmesh.new()
    grid = []
    off = Vector((seed * 13.7, seed * 5.1, 0))
    for j in range(res + 1):
        row = []
        for i in range(res + 1):
            u = -1 + 2 * i / res
            v = -1 + 2 * j / res
            d = math.sqrt(u * u + v * v)
            p = Vector((u * 2.1, v * 2.1, 0)) + off
            warp = mnoise.fractal(p * 0.8, 0.5, 2.0, 3) * 0.25
            dd = d + warp
            fall = max(0.0, 1 - dd) ** 1.6
            rid = mnoise.ridged_multi_fractal(p, 0.9, 2.1, 6, 1.0, 2.0) * 0.5
            h = fall * (1 - ridged + ridged * rid) * height * 1.5 - 0.012
            if plateau > 0:
                h = min(h, height * (1 - plateau))
            if crater > 0 and dd < crater:
                h -= (crater - dd) / crater * height * 0.35
            h = max(0.0, h)
            row.append(b.verts.new(k.W(cx + u * radius, cy + v * radius, h)))
        grid.append(row)
    for j in range(res):
        for i in range(res):
            b.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
    # Ne garder que ce qui dépasse du sol (pas de jupe plate autour).
    bmesh.ops.delete(b, geom=[f for f in b.faces if all(v.co.z < 0.004 for v in f.verts)], context="FACES")
    k._merge(m, b, smooth=True)
