"""
Outils communs aux visuels de l'écran de recherche (Blender, Cycles) :
matériaux PBR avec arêtes usées, formes biseautées, studio d'éclairage relatif à la caméra.
Ce module ne fait rien à l'import.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blender_ships as SH  # noqa: E402

TEMP = os.environ.get("RECHERCHE_TMP", os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Temp", "recherche"))
rgb = SH.rgb
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))

# Couleur d'accent de chaque domaine (proche de ResearchSkin.Accent, plus saturée pour les rendus).
ACCENT = {"urbain": rgb(70, 190, 205), "spatial": rgb(105, 125, 255), "terrestre": rgb(255, 105, 60)}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    return bpy.context.scene


# ---------------------------------------------------------------- Matériaux

def new_mat(name):
    m = bpy.data.materials.new(name)
    if m.node_tree is None:
        m.use_nodes = True
    nt = m.node_tree
    return m, nt, next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")


def pbr(name, color, rough=0.4, metal=0.0, wear=0.5, wear_col=None, grime=0.35, scale=1.0, bump=0.08, coat=0.0,
        radius=0.04, brushed=None, hue2=None):
    """Matériau réaliste : taches et rugosité irrégulières, arêtes usées jusqu'au métal clair, grain fin.
    scale : taille de l'objet (1 = quelques unités) ; brushed : axe (0, 1, 2) du métal brossé."""
    m = bpy.data.materials.get(name)
    if m:
        return m
    m, nt, p = new_mat(name)
    N, L = nt.nodes.new, nt.links.new
    tc = N("ShaderNodeTexCoord")
    big = N("ShaderNodeTexNoise")
    big.inputs["Scale"].default_value = 1.6 * scale
    big.inputs["Detail"].default_value = 9
    big.inputs["Roughness"].default_value = 0.65
    L(tc.outputs["Object"], big.inputs["Vector"])
    ramp = N("ShaderNodeValToRGB")
    e = ramp.color_ramp.elements
    e[0].position, e[1].position = 0.32, 0.68
    dark = hue2 or [v * (1 - grime) for v in color]
    e[0].color = tuple(dark) + (1,)
    e[1].color = tuple(color) + (1,)
    L(big.outputs["Fac"], ramp.inputs["Fac"])
    col = ramp.outputs["Color"]
    mr = N("ShaderNodeMapRange")
    mr.inputs["From Min"].default_value, mr.inputs["From Max"].default_value = 0.3, 0.7
    mr.inputs["To Min"].default_value, mr.inputs["To Max"].default_value = min(1, rough + 0.14), max(0.04, rough - 0.08)
    L(big.outputs["Fac"], mr.inputs["Value"])
    if wear > 0:
        bev = N("ShaderNodeBevel")
        bev.samples = 6
        bev.inputs["Radius"].default_value = radius
        geo = N("ShaderNodeNewGeometry")
        dot = N("ShaderNodeVectorMath")
        dot.operation = "DOT_PRODUCT"
        L(bev.outputs["Normal"], dot.inputs[0])
        L(geo.outputs["Normal"], dot.inputs[1])
        wn = N("ShaderNodeTexNoise")
        wn.inputs["Scale"].default_value = 7 * scale
        wn.inputs["Detail"].default_value = 6
        L(tc.outputs["Object"], wn.inputs["Vector"])
        ed = N("ShaderNodeMapRange")       # 0 à plat -> 1 sur l'arête
        ed.inputs["From Min"].default_value, ed.inputs["From Max"].default_value = 0.998, 0.93
        L(dot.outputs["Value"], ed.inputs["Value"])
        th = N("ShaderNodeMapRange")
        th.inputs["From Min"].default_value, th.inputs["From Max"].default_value = 0.35, 0.6
        L(wn.outputs["Fac"], th.inputs["Value"])
        mul = N("ShaderNodeMath")
        mul.operation = "MULTIPLY"
        L(ed.outputs["Result"], mul.inputs[0])
        L(th.outputs["Result"], mul.inputs[1])
        mul2 = N("ShaderNodeMath")
        mul2.operation = "MULTIPLY"
        mul2.inputs[1].default_value = wear
        L(mul.outputs[0], mul2.inputs[0])
        mx = N("ShaderNodeMix")
        mx.data_type = "RGBA"
        L(mul2.outputs[0], mx.inputs["Factor"])
        L(col, mx.inputs[6])
        mx.inputs[7].default_value = tuple(wear_col or (0.55, 0.56, 0.58)) + (1,)
        col = mx.outputs[2]
        mm = N("ShaderNodeMapRange")
        mm.inputs["To Min"].default_value, mm.inputs["To Max"].default_value = metal, 1.0
        L(mul2.outputs[0], mm.inputs["Value"])
        L(mm.outputs["Result"], p.inputs["Metallic"])
    else:
        p.inputs["Metallic"].default_value = metal
    L(col, p.inputs["Base Color"])
    L(mr.outputs["Result"], p.inputs["Roughness"])
    if bump > 0:
        fine = N("ShaderNodeTexNoise")
        fine.inputs["Scale"].default_value = 40 * scale
        fine.inputs["Detail"].default_value = 3
        if brushed is not None:
            mp = N("ShaderNodeMapping")
            s = [1.0, 1.0, 1.0]
            s[brushed] = 0.03
            mp.inputs["Scale"].default_value = s
            L(tc.outputs["Object"], mp.inputs["Vector"])
            L(mp.outputs["Vector"], fine.inputs["Vector"])
        else:
            L(tc.outputs["Object"], fine.inputs["Vector"])
        bn = N("ShaderNodeBump")
        bn.inputs["Strength"].default_value = bump
        bn.inputs["Distance"].default_value = 0.02 / scale
        L(fine.outputs["Fac"], bn.inputs["Height"])
        L(bn.outputs["Normal"], p.inputs["Normal"])
    if coat:
        p.inputs["Coat Weight"].default_value = coat
        p.inputs["Coat Roughness"].default_value = 0.08
    return m


def glow(name, color, strength=8.0):
    """Matériau lumineux ; strength est ramené à une échelle où la couleur reste lisible (AgX blanchit les fortes lumières)."""
    strength *= 0.3
    m = bpy.data.materials.get(name)
    if m:
        return m
    m, nt, p = new_mat(name)
    p.inputs["Base Color"].default_value = tuple(color) + (1,)
    p.inputs["Emission Color"].default_value = tuple(color) + (1,)
    p.inputs["Emission Strength"].default_value = strength
    return m


def glass(name, color=(0.8, 0.9, 1.0), rough=0.03, alpha=0.22, emit=0.0, rim=0.8, ecol=None):
    """Verre léger pour fond transparent : reflets nets, bords plus denses (Fresnel), lueur facultative."""
    m = bpy.data.materials.get(name)
    if m:
        return m
    m, nt, p = new_mat(name)
    N, L = nt.nodes.new, nt.links.new
    p.inputs["Base Color"].default_value = tuple(color) + (1,)
    p.inputs["Roughness"].default_value = rough
    p.inputs["Coat Weight"].default_value = 1.0
    lw = N("ShaderNodeLayerWeight")
    lw.inputs["Blend"].default_value = 0.35
    mr = N("ShaderNodeMapRange")
    mr.inputs["To Min"].default_value, mr.inputs["To Max"].default_value = alpha, rim
    L(lw.outputs["Facing"], mr.inputs["Value"])
    L(mr.outputs["Result"], p.inputs["Alpha"])
    emit *= 0.4
    if emit > 0:
        p.inputs["Emission Color"].default_value = tuple(ecol or color) + (1,)
        me = N("ShaderNodeMapRange")
        me.inputs["To Min"].default_value, me.inputs["To Max"].default_value = emit * 0.12, emit
        L(lw.outputs["Facing"], me.inputs["Value"])
        L(me.outputs["Result"], p.inputs["Emission Strength"])
    return m


def plume(name, color, core=(1, 1, 1), strength=12.0, axis=1, y0=0.0, y1=-3.0, power=1.4):
    """Jet de plasma : émission qui s'éteint le long d'un axe (coordonnées de l'objet, de y0 à y1) et sur les bords."""
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name)
    if m.node_tree is None:
        m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    N, L = nt.nodes.new, nt.links.new
    out = N("ShaderNodeOutputMaterial")
    tc = N("ShaderNodeTexCoord")
    sep = N("ShaderNodeSeparateXYZ")
    L(tc.outputs["Object"], sep.inputs[0])
    fade = N("ShaderNodeMapRange")
    fade.inputs["From Min"].default_value, fade.inputs["From Max"].default_value = y0, y1
    fade.inputs["To Min"].default_value, fade.inputs["To Max"].default_value = 1.0, 0.0
    L(sep.outputs[axis], fade.inputs["Value"])
    pw = N("ShaderNodeMath")
    pw.operation = "POWER"
    pw.inputs[1].default_value = power
    L(fade.outputs["Result"], pw.inputs[0])
    lw = N("ShaderNodeLayerWeight")
    lw.inputs["Blend"].default_value = 0.4
    inv = N("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    L(lw.outputs["Facing"], inv.inputs[1])
    inv2 = N("ShaderNodeMath")
    inv2.operation = "POWER"
    inv2.inputs[1].default_value = 1.6
    L(inv.outputs[0], inv2.inputs[0])
    mul = N("ShaderNodeMath")
    mul.operation = "MULTIPLY"
    L(pw.outputs[0], mul.inputs[0])
    L(inv2.outputs[0], mul.inputs[1])
    mx = N("ShaderNodeMix")
    mx.data_type = "RGBA"
    L(mul.outputs[0], mx.inputs["Factor"])
    mx.inputs[6].default_value = tuple(color) + (1,)
    mx.inputs[7].default_value = tuple(core) + (1,)
    em = N("ShaderNodeEmission")
    em.inputs["Strength"].default_value = strength * 0.42
    L(mx.outputs[2], em.inputs["Color"])
    tr = N("ShaderNodeBsdfTransparent")
    ms = N("ShaderNodeMixShader")
    L(mul.outputs[0], ms.inputs[0])
    L(tr.outputs[0], ms.inputs[1])
    L(em.outputs[0], ms.inputs[2])
    L(ms.outputs[0], out.inputs["Surface"])
    return m


def palette():
    """Matériaux communs des équipements."""
    return {
        "acier": pbr("r_acier", rgb(150, 156, 166), 0.3, 0.95, grime=0.45, wear=0.4, wear_col=(0.8, 0.82, 0.85)),
        "chrome": pbr("r_chrome", rgb(205, 210, 216), 0.14, 1.0, grime=0.2, wear=0),
        "canon": pbr("r_canon", rgb(74, 79, 88), 0.34, 0.9, wear=0.8),
        "sombre": pbr("r_sombre", rgb(40, 43, 50), 0.45, 0.7, wear=0.9),
        "noir": pbr("r_noir", rgb(18, 19, 22), 0.55, 0.2, wear=0.5),
        "blanc": pbr("r_blanc", rgb(176, 181, 187), 0.4, 0.1, wear=0.8, wear_col=(0.2, 0.21, 0.23), grime=0.3),
        "bleu": pbr("r_bleu", rgb(34, 74, 132), 0.4, 0.2, wear=0.9, coat=0.3),
        "vert": pbr("r_vert", rgb(92, 104, 78), 0.5, 0.25, wear=0.9),
        "vert2": pbr("r_vert2", rgb(58, 66, 52), 0.55, 0.25, wear=0.9),
        "sable": pbr("r_sable", rgb(168, 148, 112), 0.5, 0.2, wear=0.9, wear_col=(0.25, 0.24, 0.22)),
        "orange": pbr("r_orange", rgb(214, 104, 26), 0.38, 0.15, wear=0.8, wear_col=(0.3, 0.3, 0.32), coat=0.3),
        "jaune": pbr("r_jaune", rgb(214, 164, 38), 0.42, 0.15, wear=0.8, wear_col=(0.25, 0.25, 0.27)),
        "rouge": pbr("r_rouge", rgb(160, 34, 26), 0.4, 0.15, wear=0.8),
        "or": pbr("r_or", (0.90, 0.55, 0.17), 0.28, 1.0, grime=0.3, wear=0.3, wear_col=(1.0, 0.78, 0.4)),
        "laiton": pbr("r_laiton", (0.56, 0.37, 0.15), 0.3, 1.0, grime=0.45, wear=0.6, wear_col=(0.95, 0.75, 0.42)),
        "cuivre": pbr("r_cuivre", (0.72, 0.29, 0.14), 0.26, 1.0, grime=0.45, wear=0.5, wear_col=(1.0, 0.6, 0.4)),
        "pierre": pbr("r_pierre", rgb(62, 64, 72), 0.55, 0.0, wear=0.5, wear_col=(0.2, 0.2, 0.22), bump=0.25, grime=0.55),
        "caout": pbr("r_caout", rgb(26, 26, 27), 0.8, 0.0, wear=0),
        "beton": pbr("r_beton", rgb(188, 186, 180), 0.8, 0.0, wear=0.2, grime=0.35, bump=0.2),
        "feu": glow("r_feu", (1.0, 0.72, 0.42), 14),
        "cyan": glow("r_cyan", (0.12, 0.62, 1.0), 12),
        "violet": glow("r_violet", (0.5, 0.16, 1.0), 14),
        "magenta": glow("r_magenta", (1.0, 0.16, 0.62), 12),
        "vertlum": glow("r_vertlum", (0.12, 1.0, 0.3), 9),
        "rougelum": glow("r_rougelum", (1.0, 0.06, 0.03), 16),
        "ambre": glow("r_ambre", (1.0, 0.36, 0.05), 12),
        "blanclum": glow("r_blanclum", (1.0, 0.95, 0.88), 16),
        "optique": pbr("r_optique", rgb(20, 40, 80), 0.05, 0.3, wear=0, grime=0.5, coat=1.0, bump=0),
    }


# ---------------------------------------------------------------- Formes

def basis(axis):
    """Matrice de rotation qui amène Z sur axis."""
    return Vector(axis).normalized().to_track_quat("Z", "Y").to_matrix().to_4x4()


class Shape:
    """Assemble des pièces par matériau ; self.xf : transformation appliquée aux pièces suivantes."""

    def __init__(self, name="objet"):
        self.name, self.meshes, self.xf = name, {}, Matrix.Identity(4)

    def _add(self, m, b):
        b.transform(self.xf)
        if self.xf.determinant() < 0:
            bmesh.ops.reverse_faces(b, faces=b.faces)
        me = bpy.data.meshes.new("tmp")
        b.to_mesh(me)
        b.free()
        if m not in self.meshes:
            self.meshes[m] = bmesh.new()
        self.meshes[m].from_mesh(me)
        bpy.data.meshes.remove(me)

    def box(self, m, c, s, rx=0.0, ry=0.0, rz=0.0):
        rot = (Matrix.Rotation(math.radians(rz), 4, "Z") @ Matrix.Rotation(math.radians(ry), 4, "Y")
               @ Matrix.Rotation(math.radians(rx), 4, "X"))
        b = bmesh.new()
        bmesh.ops.create_cube(b, size=1, matrix=Matrix.Translation(Vector(c)) @ rot @ Matrix.Diagonal((s[0], s[1], s[2], 1)))
        self._add(m, b)

    def cyl(self, m, a, b, r, r2=None, seg=40):
        a, b = Vector(a), Vector(b)
        bb = bmesh.new()
        bmesh.ops.create_cone(bb, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r if r2 is None else r2,
                              depth=(b - a).length, matrix=Matrix.Translation((a + b) / 2) @ basis(b - a))
        self._add(m, bb)

    def sphere(self, m, c, r, s=(1, 1, 1), seg=40):
        bb = bmesh.new()
        bmesh.ops.create_uvsphere(bb, u_segments=seg, v_segments=seg // 2, radius=r,
                                  matrix=Matrix.Translation(Vector(c)) @ Matrix.Diagonal((*s, 1)))
        self._add(m, bb)

    def lathe(self, m, o, axis, prof, seg=64, a0=0.0, a1=360.0):
        """Révolution autour de axis passant par o ; prof = [(rayon, distance le long de l'axe)…]."""
        bb = bmesh.new()
        M = Matrix.Translation(Vector(o)) @ basis(axis)
        full = abs(a1 - a0) >= 359.99
        n = seg if full else seg + 1
        rings = []
        for k in range(n):
            a = math.radians(a0 + (a1 - a0) * k / seg)
            rings.append([bb.verts.new(M @ Vector((math.cos(a) * r, math.sin(a) * r, z))) for (r, z) in prof])
        for k in range(seg):
            A, B = rings[k], rings[(k + 1) % n]
            for i in range(len(prof) - 1):
                bb.faces.new((A[i], B[i], B[i + 1], A[i + 1]))
        bmesh.ops.remove_doubles(bb, verts=bb.verts, dist=1e-5)
        self._add(m, bb)

    def torus(self, m, c, axis, R, r, seg=72, seg2=20, a0=0.0, a1=360.0, flat=1.0):
        prof = [(R + r * math.cos(2 * math.pi * j / seg2), r * flat * math.sin(2 * math.pi * j / seg2)) for j in range(seg2 + 1)]
        self.lathe(m, c, axis, prof, seg, a0, a1)

    def tube(self, m, pts, r, seg=12, smooth=True):
        """Câble ou tuyau le long de points (lissé par Catmull-Rom)."""
        P = [Vector(p) for p in pts]
        if smooth and len(P) > 2:
            Q = []
            for i in range(len(P) - 1):
                p0, p1, p2, p3 = P[max(0, i - 1)], P[i], P[i + 1], P[min(len(P) - 1, i + 2)]
                for k in range(8):
                    t = k / 8
                    Q.append(0.5 * ((2 * p1) + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t
                                    + (3 * p1 - p0 - 3 * p2 + p3) * t ** 3))
            P = Q + [P[-1]]
        bb = bmesh.new()
        rings = []
        ref = None
        for i, p in enumerate(P):
            t = (P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]).normalized()
            if ref is None:
                ref = t.orthogonal().normalized()
            ref = (ref - t * ref.dot(t)).normalized()
            o = t.cross(ref)
            rings.append([bb.verts.new(p + (ref * math.cos(2 * math.pi * k / seg) + o * math.sin(2 * math.pi * k / seg)) * r)
                          for k in range(seg)])
        for a, b in zip(rings, rings[1:]):
            for k in range(seg):
                bb.faces.new((a[k], a[(k + 1) % seg], b[(k + 1) % seg], b[k]))
        bb.faces.new(rings[0][::-1])
        bb.faces.new(rings[-1])
        bmesh.ops.recalc_face_normals(bb, faces=bb.faces)
        self._add(m, bb)

    def prism(self, m, pts, d0, d1, plane="xy"):
        """Polygone extrudé ; plane : xy (extrusion z), xz (extrusion y), yz (extrusion x)."""
        f = {"xy": lambda u, v, d: (u, v, d), "xz": lambda u, v, d: (u, d, v), "yz": lambda u, v, d: (d, u, v)}[plane]
        bb = bmesh.new()
        A = [bb.verts.new(f(u, v, d0)) for u, v in pts]
        B = [bb.verts.new(f(u, v, d1)) for u, v in pts]
        bb.faces.new(A)
        bb.faces.new(B[::-1])
        for i in range(len(pts)):
            j = (i + 1) % len(pts)
            bb.faces.new((A[i], B[i], B[j], A[j]))
        bmesh.ops.recalc_face_normals(bb, faces=bb.faces)
        self._add(m, bb)

    def mesh(self, m, verts, faces):
        bb = bmesh.new()
        vs = [bb.verts.new(v) for v in verts]
        for f in faces:
            bb.faces.new([vs[i] for i in f])
        self._add(m, bb)

    def bolts(self, m, c, axis, R, n, r=0.04, h=0.04, a0=0.0):
        M = Matrix.Translation(Vector(c)) @ basis(axis)
        for k in range(n):
            a = math.radians(a0) + 2 * math.pi * k / n
            p = M @ Vector((math.cos(a) * R, math.sin(a) * R, 0))
            self.cyl(m, p, p + Vector(axis).normalized() * h, r, seg=6)

    def build(self, bevel=0.025, segs=3, angle=35):
        obs = []
        for m, b in self.meshes.items():
            me = bpy.data.meshes.new(self.name + "_" + m.name)
            for f in b.faces:
                f.smooth = True
            b.to_mesh(me)
            b.free()
            me.set_sharp_from_angle(angle=math.radians(angle))
            me.materials.append(m)
            ob = bpy.data.objects.new(me.name, me)
            bpy.context.scene.collection.objects.link(ob)
            if bevel > 0 and not any(s in m.name for s in ("plume", "verre", "champ")):
                mod = ob.modifiers.new("Bevel", "BEVEL")
                mod.width, mod.segments, mod.limit_method, mod.angle_limit = bevel, segs, "ANGLE", math.radians(angle)
                mod.use_clamp_overlap = True
                mod.harden_normals = True
            obs.append(ob)
        self.meshes = {}
        return obs


# ---------------------------------------------------------------- Studio

def points(obs, skip=("plume", "champ", "flamme", "panache")):
    bpy.context.view_layer.update()
    pts = []
    for ob in obs:
        if ob.type != "MESH" or any(s in ob.name for s in skip):
            continue
        vs = ob.data.vertices
        st = max(1, len(vs) // 3000)
        pts += [ob.matrix_world @ vs[i].co for i in range(0, len(vs), st)]
    return pts


def studio(samples=96, world=1.8):
    sc = bpy.context.scene
    SH.setup_studio(sc, samples=samples, transparent=True, world_strength=world)
    for nm in ("GT_cle", "GT_contre", "GT_debouche"):
        bpy.data.objects.remove(bpy.data.objects[nm])
    sc.cycles.max_bounces = 8
    sc.cycles.volume_bounces = 5
    sc.cycles.transparent_max_bounces = 24
    sc.view_settings.look = "AgX - Punchy"
    return sc


def area(name, loc, target, energy, size, color):
    ld = bpy.data.lights.new(name, "AREA")
    ld.energy, ld.size, ld.color = energy, size, color
    ob = bpy.data.objects.new(name, ld)
    ob.location = loc
    ob.rotation_euler = (Vector(loc) - Vector(target)).to_track_quat("Z", "Y").to_euler()
    bpy.context.scene.collection.objects.link(ob)
    return ob


def light_rig(pts, view, accent, power=1.0):
    """Lumière identique pour toutes les images, placée par rapport à la caméra :
    clé chaude en haut à gauche, contre-jour froid à droite, liseré coloré du domaine à gauche, débouchage doux."""
    c = (Vector([min(p[i] for p in pts) for i in range(3)]) + Vector([max(p[i] for p in pts) for i in range(3)])) / 2
    R = max((p - c).length for p in pts)
    d = Vector(view).normalized()
    r = Z.cross(d).normalized()
    u = d.cross(r)
    E = R * R * power
    return [
        area("cle", c + (d * 1.1 - r * 1.6 + u * 2.0) * R, c, 330 * E, 1.6 * R, (1.0, 0.93, 0.84)),
        area("contre", c + (-d * 1.5 + r * 1.7 + u * 1.0) * R, c, 460 * E, 1.3 * R, (0.66, 0.8, 1.0)),
        area("lisere", c + (-d * 1.3 - r * 1.9 + u * 0.2) * R, c, 260 * E, 1.2 * R, [0.35 + 0.65 * v for v in accent]),
        area("debouche", c + (d * 2.4 + r * 1.3 - u * 0.3) * R, c, 120 * E, 3.0 * R, (0.8, 0.88, 1.0)),
        area("dessus", c + (u * 2.6 + d * 0.2) * R, c, 120 * E, 2.4 * R, (1.0, 0.97, 0.92)),
    ]


def render(path, w, h):
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = w, h, 100
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
