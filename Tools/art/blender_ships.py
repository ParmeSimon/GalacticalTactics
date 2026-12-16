"""
Vaisseaux spatiaux procéduraux « hyper réalistes » pour Galactical Tactics (Blender 5.3, Python).

Utilisation (dans Blender) :
    import sys; sys.path.insert(0, "C:/Developement/projects/galactical tactics/Tools/art")
    import blender_ships as S
    root = S.build_ship("destroyer", "joueur", name="D1")
    root["poussee"] = 0.8          # poussée des moteurs (0..1), animable (keyframe)

Conventions :
- la racine renvoyée est un EMPTY au centre du vaisseau, +Y = avant (nez), +Z = haut, 1 unité = 1 mètre ;
- toutes les pièces sont parentées (directement ou non) à la racine ;
- "<nom>_tourelle_<i>" : tourelles, origine au pivot (tourner autour de Z local), canons vers +Y local ;
- "<nom>_canon_<i>" : empties à la bouche des canons (parentés à leur tourelle ; chasseurs : à la racine) ;
- "<nom>_moteur_<i>" : tuyères émissives, l'intensité suit root["poussee"] (pilote) ;
  "<nom>_flamme_<i>" : panache (enfant du moteur), longueur pilotée aussi par root["poussee"] ;
- chasseurs : "<nom>_cockpit" (verrière), "<nom>_camera_cockpit" (yeux du pilote, regarde +Y),
  "<nom>_camera_poursuite" (derrière / au-dessus, regarde le vaisseau).
- propriétés de la racine : longueur (m), kind, faction, poussee (0..1).

Modèles (un design par type ; une version « lourde » garde le design de sa version de base, avec une petite modification) :
- chasseur, super_chasseur, intercepteur : trois chasseurs différents ;
- corvette : « fer de lance » (joueur) / « dague » à ailes en faucille (ennemi) ;
  corvette_lourde : même coque + surblindage, sponsons armés (joueur) / tourelles d'aile (ennemi) ;
- destroyer : coque étagée à pont et gaillard (joueur) / lame à proue fourchue (ennemi) ;
  destroyer_lourd : même coque + sponsons, canon axial, ceinture blindée (joueur) / lames latérales armées (ennemi) ;
- amiral : « Cuirassé », coque massive, superstructure en gradins et tourelles triples (joueur) /
  « Cathédrale », lame géante à trois flèches, quille et lames latérales armées (ennemi) ;
- colon : vaisseau civil (poutre treillis, conteneurs, anneau d'habitat).

Ce module ne fait rien à l'import (il définit seulement des fonctions).
"""
import math
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

KINDS = {
    "chasseur": 12.0,
    "super_chasseur": 16.0,
    "intercepteur": 14.0,
    "corvette": 60.0,
    "corvette_lourde": 90.0,
    "destroyer": 150.0,
    "destroyer_lourd": 220.0,
    "amiral": 450.0,
    "colon": 120.0,
}
FACTIONS = ("joueur", "ennemi")
FIGHTERS = ("chasseur", "super_chasseur", "intercepteur")


def list_kinds():
    return list(KINDS.keys())


def list_factions():
    return list(FACTIONS)


def rgb(r, g, b):
    """Couleur 0-255 (sRGB) vers linéaire."""
    def lin(v):
        v /= 255
        return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4
    return (lin(r), lin(g), lin(b))


# =====================================================================================
# Palettes
# =====================================================================================

PALETTES = {
    "joueur": dict(
        hull=rgb(104, 116, 132), hull2=rgb(84, 96, 112),       # acier gris bleu
        plate=rgb(214, 219, 224), plate2=rgb(190, 196, 204),   # panneaux blancs
        accent=rgb(28, 74, 128), accent2=rgb(20, 56, 100),     # bleu profond
        stripe=rgb(214, 160, 40),                              # repères jaunes (marquages)
        dark=rgb(54, 58, 66), mech=rgb(78, 84, 92),
        glow=(0.18, 0.72, 1.0), core=(0.85, 0.97, 1.0),
        window=(0.70, 0.88, 1.0), glass=rgb(18, 34, 48), glass_tint=(0.2, 0.7, 1.0),
        metal=0.55, rough=0.36,
    ),
    "ennemi": dict(
        hull=rgb(74, 76, 82), hull2=rgb(58, 60, 66),           # gris acier canon
        plate=rgb(48, 49, 53), plate2=rgb(38, 39, 43),         # anthracite
        accent=rgb(132, 40, 22), accent2=rgb(96, 30, 18),      # rouge oxydé
        stripe=rgb(160, 52, 26),
        dark=rgb(24, 24, 26), mech=rgb(44, 42, 42),
        glow=(1.0, 0.30, 0.05), core=(1.0, 0.85, 0.55),
        window=(1.0, 0.50, 0.18), glass=rgb(40, 16, 10), glass_tint=(1.0, 0.35, 0.1),
        metal=0.7, rough=0.42,
    ),
}


# =====================================================================================
# Petits outils pour les nœuds
# =====================================================================================

class _NB:
    def __init__(self, nt):
        self.nt = nt

    def n(self, typ, **kw):
        node = self.nt.nodes.new(typ)
        for k, v in kw.items():
            setattr(node, k, v)
        return node

    def link(self, a, b):
        self.nt.links.new(a, b)

    def _set(self, sock, v):
        if isinstance(v, bpy.types.NodeSocket):
            self.link(v, sock)
        elif v is not None:
            sock.default_value = v

    def math(self, op, a, b=None, c=None, clamp=False):
        m = self.n("ShaderNodeMath", operation=op, use_clamp=clamp)
        self._set(m.inputs[0], a)
        if b is not None:
            self._set(m.inputs[1], b)
        if c is not None:
            self._set(m.inputs[2], c)
        return m.outputs[0]

    def vmath(self, op, a, b=None, out="Vector"):
        m = self.n("ShaderNodeVectorMath", operation=op)
        self._set(m.inputs[0], a)
        if b is not None:
            self._set(m.inputs[1], b)
        return m.outputs[out]

    def mixc(self, fac, a, b):
        m = self.n("ShaderNodeMix", data_type="RGBA")
        self._set(m.inputs[0], fac)
        self._set(m.inputs[6], a)
        self._set(m.inputs[7], b)
        return m.outputs[2]

    def mixf(self, fac, a, b):
        m = self.n("ShaderNodeMix", data_type="FLOAT")
        self._set(m.inputs[0], fac)
        self._set(m.inputs[2], a)
        self._set(m.inputs[3], b)
        return m.outputs[0]

    def sep(self, v):
        s = self.n("ShaderNodeSeparateXYZ")
        self.link(v, s.inputs[0])
        return s.outputs

    def comb(self, x, y, z):
        c = self.n("ShaderNodeCombineXYZ")
        for i, v in enumerate((x, y, z)):
            self._set(c.inputs[i], v)
        return c.outputs[0]

    def attr(self, name, typ="OBJECT"):
        a = self.n("ShaderNodeAttribute", attribute_type=typ, attribute_name=name)
        return a.outputs["Fac"]


def _new_mat(name):
    m = bpy.data.materials.new(name)
    if m.node_tree is None:
        m.use_nodes = True
    return m


def _out_node(nt):
    for nd in nt.nodes:
        if nd.bl_idname == "ShaderNodeOutputMaterial":
            return nd
    return nt.nodes.new("ShaderNodeOutputMaterial")


def _principled(nt):
    p = nt.nodes.get("Principled BSDF")
    if p is None:
        p = nt.nodes.new("ShaderNodeBsdfPrincipled")
        nt.links.new(p.outputs[0], _out_node(nt).inputs["Surface"])
    return p


# =====================================================================================
# Groupe de nœuds : panneaux de coque (projection triplanaire de motifs « briques »)
# =====================================================================================

def _panel_group():
    """Groupe GT_panneaux : entrée Vecteur (coordonnées en « panneaux »), sorties Joint (0..1), Variation (0..1).
    Projection triplanaire sur les axes de l'objet : panneaux allongés le long du vaisseau (+Y)."""
    ng = bpy.data.node_groups.get("GT_panneaux")
    if ng is not None:
        return ng
    ng = bpy.data.node_groups.new("GT_panneaux", "ShaderNodeTree")
    ng.interface.new_socket("Vecteur", in_out="INPUT", socket_type="NodeSocketVector")
    ng.interface.new_socket("Joint", in_out="OUTPUT", socket_type="NodeSocketFloat")
    ng.interface.new_socket("Variation", in_out="OUTPUT", socket_type="NodeSocketFloat")
    b = _NB(ng)
    gi = b.n("NodeGroupInput")
    go = b.n("NodeGroupOutput")
    vec = gi.outputs[0]
    geo = b.n("ShaderNodeNewGeometry")
    vt = b.n("ShaderNodeVectorTransform", vector_type="NORMAL", convert_from="WORLD", convert_to="OBJECT")
    b.link(geo.outputs["Normal"], vt.inputs[0])
    an = b.vmath("ABSOLUTE", vt.outputs[0])
    nx, ny, nz = b.sep(an)
    wx = b.math("POWER", nx, 6.0)
    wy = b.math("POWER", ny, 6.0)
    wz = b.math("POWER", nz, 6.0)
    ws = b.math("ADD", b.math("ADD", wx, wy), wz)

    def proj(v):
        x, y, z = b.sep(v)
        return (b.comb(y, z, 0.0), b.comb(x, z, 0.0), b.comb(y, x, 0.0))  # normale X, Y, Z

    def bricks(v, width, row, mortar, seed_off):
        outs = []
        for pv in proj(v):
            pv2 = b.vmath("ADD", pv, seed_off)
            br = b.n("ShaderNodeTexBrick", offset=0.5, offset_frequency=2, squash=1.0, squash_frequency=2)
            b.link(pv2, br.inputs["Vector"])
            br.inputs["Scale"].default_value = 1.0
            br.inputs["Brick Width"].default_value = width
            br.inputs["Row Height"].default_value = row
            br.inputs["Mortar Size"].default_value = mortar
            br.inputs["Mortar Smooth"].default_value = 0.25
            br.inputs["Bias"].default_value = 0.0
            br.inputs["Color1"].default_value = (0, 0, 0, 1)
            br.inputs["Color2"].default_value = (1, 1, 1, 1)
            br.inputs["Mortar"].default_value = (0.5, 0.5, 0.5, 1)
            col = b.n("ShaderNodeRGBToBW")
            b.link(br.outputs["Color"], col.inputs[0])
            outs.append((br.outputs["Fac"], col.outputs[0]))
        return outs

    def blend(vals):
        s = b.math("ADD", b.math("ADD", b.math("MULTIPLY", vals[0], wx), b.math("MULTIPLY", vals[1], wy)), b.math("MULTIPLY", vals[2], wz))
        return b.math("DIVIDE", s, ws)

    big = bricks(vec, 2.2, 1.0, 0.018, (0.0, 0.0, 0.0))
    small = bricks(b.vmath("MULTIPLY", vec, (2.0, 3.0, 2.0)), 1.3, 0.55, 0.035, (0.37, 0.11, 0.0))
    seam_big = blend([o[0] for o in big])
    seam_small = blend([o[0] for o in small])
    var_big = blend([o[1] for o in big])
    var_small = blend([o[1] for o in small])
    seam = b.math("MAXIMUM", seam_big, b.math("MULTIPLY", seam_small, 0.3))
    var = b.mixf(0.3, var_big, var_small)
    b.link(seam, go.inputs[0])
    b.link(var, go.inputs[1])
    return ng


# =====================================================================================
# Matériaux (réutilisés par nom)
# =====================================================================================

def _get(name):
    return bpy.data.materials.get(name)


def _hull_mat(name, c1, c2, metal, rough, grime=0.35, panel_contrast=0.55, var_amt=1.0, dirt_col=None, edge_streaks=True):
    m = _get(name)
    if m:
        return m
    m = _new_mat(name)
    nt = m.node_tree
    b = _NB(nt)
    p = _principled(nt)
    tc = b.n("ShaderNodeTexCoord")
    psize = b.attr("panneau")
    psize = b.math("MAXIMUM", psize, 0.05)
    vec = b.vmath("DIVIDE", tc.outputs["Object"], b.comb(psize, psize, psize))
    g = b.n("ShaderNodeGroup")
    g.node_tree = _panel_group()
    b.link(vec, g.inputs[0])
    seam, var = g.outputs[0], g.outputs[1]
    # Couleur : variation d'un panneau à l'autre, joints sombres.
    vv = b.math("MULTIPLY_ADD", var, var_amt, 0.5 * (1 - var_amt))
    col = b.mixc(vv, tuple(c2) + (1,), tuple(c1) + (1,))
    # Salissures à grande échelle (taches, coulures le long de Z local).
    n1 = b.n("ShaderNodeTexNoise")
    n1.inputs["Scale"].default_value = 0.35
    n1.inputs["Detail"].default_value = 8.0
    n1.inputs["Roughness"].default_value = 0.62
    b.link(b.vmath("MULTIPLY", vec, (1.0, 0.45, 2.5)), n1.inputs["Vector"])
    mr = b.n("ShaderNodeMapRange")
    mr.inputs["From Min"].default_value = 0.45
    mr.inputs["From Max"].default_value = 0.75
    b.link(n1.outputs["Fac"], mr.inputs["Value"])
    dirt = b.math("MULTIPLY", mr.outputs["Result"], grime)
    dcol = tuple(dirt_col or [v * 0.45 for v in c2]) + (1,)
    col = b.mixc(dirt, col, dcol)
    # Joints : assombris.
    col = b.mixc(b.math("MULTIPLY", seam, panel_contrast), col, (0.01, 0.01, 0.012, 1))
    b.link(col, p.inputs["Base Color"])
    p.inputs["Metallic"].default_value = metal
    r = b.math("ADD", rough - 0.06, b.math("MULTIPLY", var, 0.14))
    r = b.math("ADD", r, b.math("MULTIPLY", dirt, 0.6))
    r = b.math("ADD", r, b.math("MULTIPLY", seam, 0.25), clamp=True)
    b.link(r, p.inputs["Roughness"])
    # Relief : rainures des joints + grain fin.
    fine = b.n("ShaderNodeTexNoise")
    fine.inputs["Scale"].default_value = 60.0
    fine.inputs["Detail"].default_value = 3.0
    b.link(vec, fine.inputs["Vector"])
    h = b.math("ADD", b.math("SUBTRACT", 1.0, seam), b.math("MULTIPLY", fine.outputs["Fac"], 0.04))
    bump = b.n("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.6
    b.link(b.math("MULTIPLY", psize, 0.012), bump.inputs["Distance"])
    b.link(h, bump.inputs["Height"])
    b.link(bump.outputs["Normal"], p.inputs["Normal"])
    p.inputs["Specular IOR Level"].default_value = 0.5
    return m


def _emit_mat(name, color, strength):
    m = _get(name)
    if m:
        return m
    m = _new_mat(name)
    nt = m.node_tree
    p = _principled(nt)
    p.inputs["Base Color"].default_value = tuple(color) + (1,)
    p.inputs["Emission Color"].default_value = tuple(color) + (1,)
    p.inputs["Emission Strength"].default_value = strength
    p.inputs["Roughness"].default_value = 0.3
    return m


def _engine_mat(faction):
    """Lueur de tuyère : cœur très chaud au centre (UV radial), intensité = propriété d'objet « poussee »."""
    name = "GT_%s_reacteur" % faction
    m = _get(name)
    if m:
        return m
    P = PALETTES[faction]
    m = _new_mat(name)
    nt = m.node_tree
    b = _NB(nt)
    for nd in list(nt.nodes):
        nt.nodes.remove(nd)
    out = b.n("ShaderNodeOutputMaterial")
    uv = b.n("ShaderNodeUVMap")
    d = b.vmath("DISTANCE", uv.outputs[0], (0.5, 0.5, 0.0), out="Value")
    d = b.math("MULTIPLY", d, 2.0)
    ramp = b.n("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[0].color = 0.0, tuple(P["core"]) + (1,)
    els[1].position, els[1].color = 1.0, tuple(v * 0.6 for v in P["glow"]) + (1,)
    e = els.new(0.45)
    e.color = tuple(P["glow"]) + (1,)
    b.link(d, ramp.inputs[0])
    thrust = b.attr("poussee")
    hot = b.math("SUBTRACT", 1.0, b.math("MULTIPLY", d, 0.55))
    strength = b.math("MULTIPLY", b.math("MULTIPLY_ADD", thrust, 1.0, 0.04), b.math("MULTIPLY", hot, 60.0))
    em = b.n("ShaderNodeEmission")
    b.link(ramp.outputs[0], em.inputs["Color"])
    b.link(strength, em.inputs["Strength"])
    b.link(em.outputs[0], out.inputs["Surface"])
    return m


def _plume_mat(faction):
    """Panache additif (transparent + émission), s'estompe vers l'arrière et sur les bords."""
    name = "GT_%s_panache" % faction
    m = _get(name)
    if m:
        return m
    P = PALETTES[faction]
    m = _new_mat(name)
    try:
        m.surface_render_method = "BLENDED"
    except Exception:
        pass
    try:
        m.use_transparency_overlap = False
    except Exception:
        pass
    nt = m.node_tree
    b = _NB(nt)
    for nd in list(nt.nodes):
        nt.nodes.remove(nd)
    out = b.n("ShaderNodeOutputMaterial")
    uv = b.n("ShaderNodeUVMap")
    u, v, _ = b.sep(uv.outputs[0])
    lw = b.n("ShaderNodeLayerWeight")
    lw.inputs["Blend"].default_value = 0.5
    facing = b.math("SUBTRACT", 1.0, lw.outputs["Facing"])
    facing = b.math("POWER", facing, 2.5)
    along = b.math("POWER", b.math("SUBTRACT", 1.0, v), 1.6)  # v = 0 à la tuyère, 1 au bout
    thrust = b.attr("poussee")
    f = b.math("MULTIPLY", b.math("MULTIPLY", facing, along), thrust)
    col = b.mixc(b.math("POWER", b.math("SUBTRACT", 1.0, v), 6.0), tuple(P["glow"]) + (1,), tuple(P["core"]) + (1,))
    em = b.n("ShaderNodeEmission")
    b.link(col, em.inputs["Color"])
    b.link(b.math("MULTIPLY", f, 9.0), em.inputs["Strength"])
    tr = b.n("ShaderNodeBsdfTransparent")
    add = b.n("ShaderNodeAddShader")
    b.link(tr.outputs[0], add.inputs[0])
    b.link(em.outputs[0], add.inputs[1])
    b.link(add.outputs[0], out.inputs["Surface"])
    return m


def _window_mat(faction):
    """Hublots allumés : petits rectangles émissifs (motif briques en mètres), une partie éteinte."""
    name = "GT_%s_hublots" % faction
    m = _get(name)
    if m:
        return m
    P = PALETTES[faction]
    m = _new_mat(name)
    nt = m.node_tree
    b = _NB(nt)
    p = _principled(nt)
    tc = b.n("ShaderNodeTexCoord")
    x, y, z = b.sep(tc.outputs["Object"])
    br = b.n("ShaderNodeTexBrick", offset=0.0, offset_frequency=1)
    b.link(b.comb(y, b.math("ADD", z, x), 0.0), br.inputs["Vector"])
    br.inputs["Scale"].default_value = 1.0
    br.inputs["Brick Width"].default_value = 1.6
    br.inputs["Row Height"].default_value = 2.6
    br.inputs["Mortar Size"].default_value = 0.5
    br.inputs["Mortar Smooth"].default_value = 0.0
    br.inputs["Color1"].default_value = (0, 0, 0, 1)
    br.inputs["Color2"].default_value = (1, 1, 1, 1)
    bw = b.n("ShaderNodeRGBToBW")
    b.link(br.outputs["Color"], bw.inputs[0])
    lit = b.math("GREATER_THAN", bw.outputs[0], 0.42)
    win = b.math("MULTIPLY", b.math("SUBTRACT", 1.0, br.outputs["Fac"]), lit)
    p.inputs["Base Color"].default_value = tuple(P["glass"]) + (1,)
    p.inputs["Roughness"].default_value = 0.2
    p.inputs["Metallic"].default_value = 0.3
    p.inputs["Emission Color"].default_value = tuple(P["window"]) + (1,)
    b.link(b.math("MULTIPLY", win, 6.0), p.inputs["Emission Strength"])
    return m


def _glass_mat(faction):
    """Verrière : reflets nets à l'extérieur, presque transparente vue de l'intérieur (plan caméra cockpit)."""
    name = "GT_%s_verriere" % faction
    m = _get(name)
    if m:
        return m
    P = PALETTES[faction]
    m = _new_mat(name)
    nt = m.node_tree
    b = _NB(nt)
    p = _principled(nt)
    p.inputs["Base Color"].default_value = tuple(P["glass"]) + (1,)
    p.inputs["Roughness"].default_value = 0.04
    p.inputs["Metallic"].default_value = 0.0
    p.inputs["Coat Weight"].default_value = 1.0
    p.inputs["Coat Roughness"].default_value = 0.02
    p.inputs["Specular IOR Level"].default_value = 1.0
    p.inputs["Emission Color"].default_value = tuple(P["glass_tint"]) + (1,)
    p.inputs["Emission Strength"].default_value = 0.08
    out = _out_node(nt)
    geo = b.n("ShaderNodeNewGeometry")
    fr = b.n("ShaderNodeFresnel")
    fr.inputs["IOR"].default_value = 1.5
    fac = b.math("MULTIPLY_ADD", fr.outputs[0], 0.7, 0.55)
    fac = b.mixf(geo.outputs["Backfacing"], fac, 0.06)
    tr = b.n("ShaderNodeBsdfTransparent")
    mix = b.n("ShaderNodeMixShader")
    b.link(fac, mix.inputs[0])
    b.link(tr.outputs[0], mix.inputs[1])
    b.link(p.outputs[0], mix.inputs[2])
    b.link(mix.outputs[0], out.inputs["Surface"])
    return m


def _simple_mat(name, color, rough=0.5, metal=0.0, emit=0.0, emit_color=None):
    m = _get(name)
    if m:
        return m
    m = _new_mat(name)
    p = _principled(m.node_tree)
    p.inputs["Base Color"].default_value = tuple(color) + (1,)
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    if emit > 0:
        p.inputs["Emission Color"].default_value = tuple(emit_color or color) + (1,)
        p.inputs["Emission Strength"].default_value = emit
    return m


def _nozzle_mat(faction):
    """Métal de tuyère : bleui / bruni par la chaleur vers l'arrière."""
    name = "GT_%s_tuyere" % faction
    m = _get(name)
    if m:
        return m
    m = _new_mat(name)
    nt = m.node_tree
    b = _NB(nt)
    p = _principled(nt)
    tc = b.n("ShaderNodeTexCoord")
    n = b.n("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = 3.0
    n.inputs["Detail"].default_value = 6.0
    b.link(tc.outputs["Generated"], n.inputs["Vector"])
    ramp = b.n("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    if faction == "joueur":
        cols = (rgb(70, 74, 82), rgb(104, 96, 120), rgb(150, 140, 120))
    else:
        cols = (rgb(52, 46, 44), rgb(96, 64, 52), rgb(130, 110, 90))
    els[0].position, els[0].color = 0.3, tuple(cols[0]) + (1,)
    els[1].position, els[1].color = 0.7, tuple(cols[2]) + (1,)
    els.new(0.5).color = tuple(cols[1]) + (1,)
    b.link(n.outputs["Fac"], ramp.inputs[0])
    b.link(ramp.outputs[0], p.inputs["Base Color"])
    p.inputs["Metallic"].default_value = 1.0
    p.inputs["Roughness"].default_value = 0.32
    return m


def make_materials(faction):
    """Dictionnaire des matériaux d'une faction (créés une seule fois, réutilisés par nom)."""
    P = PALETTES[faction]
    f = faction
    M = {}
    M["coque"] = _hull_mat("GT_%s_coque" % f, P["hull"], P["hull2"], P["metal"], P["rough"], grime=0.35)
    M["blindage"] = _hull_mat("GT_%s_blindage" % f, P["plate"], P["plate2"], 0.0 if f == "joueur" else 0.5,
                              0.42 if f == "joueur" else 0.45, grime=0.28 if f == "joueur" else 0.4,
                              panel_contrast=0.5, dirt_col=rgb(120, 118, 112) if f == "joueur" else None)
    M["accent"] = _hull_mat("GT_%s_accent" % f, P["accent"], P["accent2"], 0.1 if f == "joueur" else 0.35, 0.45, grime=0.3,
                            panel_contrast=0.4, var_amt=0.5)
    M["marquage"] = _hull_mat("GT_%s_marquage" % f, P["stripe"], [v * 0.85 for v in P["stripe"]], 0.0, 0.5, grime=0.3,
                              panel_contrast=0.3, var_amt=0.3)
    M["sombre"] = _hull_mat("GT_%s_sombre" % f, P["dark"], [v * 0.8 for v in P["dark"]], 0.8, 0.45, grime=0.2, panel_contrast=0.3)
    M["meca"] = _hull_mat("GT_%s_meca" % f, P["mech"], [v * 0.75 for v in P["mech"]], 0.9, 0.38, grime=0.3, panel_contrast=0.25)
    M["tuyere"] = _nozzle_mat(f)
    M["reacteur"] = _engine_mat(f)
    M["panache"] = _plume_mat(f)
    M["hublots"] = _window_mat(f)
    M["verriere"] = _glass_mat(f)
    M["feu_rouge"] = _emit_mat("GT_feu_rouge", (1.0, 0.05, 0.03), 40.0)
    M["feu_vert"] = _emit_mat("GT_feu_vert", (0.05, 1.0, 0.2), 40.0)
    M["feu_blanc"] = _emit_mat("GT_feu_blanc", (1.0, 1.0, 1.0), 40.0)
    M["feu_faction"] = _emit_mat("GT_%s_feu" % f, P["glow"], 25.0)
    M["ecran"] = _emit_mat("GT_%s_ecran" % f, P["glow"], 2.0)
    M["interieur"] = _simple_mat("GT_interieur", rgb(30, 31, 34), rough=0.7, metal=0.2)
    # Conteneurs civils (vaisseau colon).
    for i, c in enumerate((rgb(186, 98, 38), rgb(200, 200, 196), rgb(60, 90, 120), rgb(150, 140, 110), rgb(90, 100, 92))):
        M["conteneur%d" % i] = _hull_mat("GT_conteneur_%d" % i, c, [v * 0.8 for v in c], 0.1, 0.55, grime=0.45, panel_contrast=0.35)
    return M


# =====================================================================================
# Géométrie : sections de coque (profil octogonal chanfreiné), lissage, extrusion
# =====================================================================================

class Sec:
    """Section transversale d'une coque à la position y.
    w, h : demi-largeur et demi-hauteur ; x, z : centre ; t, b : demi-largeur du dessus / dessous (fraction de w) ;
    ct, cb : hauteur des chanfreins du haut / bas (fraction de h)."""
    __slots__ = ("y", "w", "h", "x", "z", "t", "b", "ct", "cb")

    def __init__(self, y, w, h, z=0.0, t=0.7, b=0.7, ct=0.35, cb=0.35, x=0.0):
        self.y, self.w, self.h, self.x, self.z = y, w, h, x, z
        self.t, self.b, self.ct, self.cb = t, b, ct, cb

    def lerp(self, o, f):
        g = 1 - f
        return Sec(self.y * g + o.y * f, self.w * g + o.w * f, self.h * g + o.h * f, self.z * g + o.z * f,
                   self.t * g + o.t * f, self.b * g + o.b * f, self.ct * g + o.ct * f, self.cb * g + o.cb * f,
                   self.x * g + o.x * f)

    def corners(self, inflate=0.0):
        w, h = self.w + inflate, self.h + inflate
        tw, bw = max(self.t * w, 0.03 * w), max(self.b * w, 0.03 * w)
        zt, zb = h - self.ct * h, -h + self.cb * h
        pts = [(-tw, h), (tw, h), (w, zt), (w, zb), (bw, -h), (-bw, -h), (-w, zb), (-w, zt)]
        return [(self.x + px, self.z + pz) for (px, pz) in pts]


def sec_at(secs, y):
    if y <= secs[0].y:
        return secs[0]
    for a, c in zip(secs, secs[1:]):
        if a.y <= y <= c.y:
            f = 0 if c.y == a.y else (y - a.y) / (c.y - a.y)
            return a.lerp(c, f)
    return secs[-1]


def prof_pt(sec, u, inflate=0.0):
    cs = sec.corners(inflate)
    u = u % 8.0
    i = int(math.floor(u)) % 8
    f = u - math.floor(u)
    a, c = cs[i], cs[(i + 1) % 8]
    return Vector((a[0] + (c[0] - a[0]) * f, sec.y, a[1] + (c[1] - a[1]) * f))


def surf(secs, y, u, inflate=0.0):
    """Point, normale et tangente (vers +Y) de la surface d'une coque en (y, u)."""
    s = sec_at(secs, y)
    p = prof_pt(s, u, inflate)
    e = 0.01
    fl = math.floor(u)
    ua, ub = max(fl + 1e-4, u - e), min(fl + 1 - 1e-4, u + e)
    du = prof_pt(s, ub, inflate) - prof_pt(s, ua, inflate)
    dy_ = max(0.01, abs(secs[-1].y - secs[0].y) * 0.002)
    y0, y1 = max(secs[0].y, y - dy_), min(secs[-1].y, y + dy_)
    dy = prof_pt(sec_at(secs, y1), u, inflate) - prof_pt(sec_at(secs, y0), u, inflate)
    n = dy.cross(du)
    if n.length < 1e-9:
        n = Vector((0, 0, 1))
    n.normalize()
    c = Vector((s.x, s.y, s.z))
    if n.dot(p - c) < 0:
        n = -n
    t = dy.normalized() if dy.length > 1e-9 else Vector((0, 1, 0))
    return p, n, t


def frame_mat(p, n, t=None, scale=None):
    """Matrice locale : Z = normale, Y = tangente (vers l'avant), X = Y x Z."""
    n = n.normalized()
    t = Vector((0, 1, 0)) if t is None else Vector(t)
    t = t - n * t.dot(n)
    if t.length < 1e-6:
        t = Vector((1, 0, 0)) - n * n.x
    t.normalize()
    x = t.cross(n)
    m = Matrix((x, t, n)).transposed().to_4x4()
    m.translation = p
    if scale is not None:
        m = m @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    return m


class Builder:
    """Accumule la géométrie par objet (clé) et par matériau, puis crée les objets."""

    STAGE = 600  # les opérateurs bmesh coûtent O(taille du bmesh) : on construit par petits lots

    def __init__(self):
        self.bms = {}

    def _flush(self, e):
        if len(e[0].verts) == 0:
            return
        me = bpy.data.meshes.new("_gt_tmp")
        e[0].to_mesh(me)
        e[0].free()
        e[2].from_mesh(me)
        bpy.data.meshes.remove(me)
        e[0] = bmesh.new()

    def _bm(self, key, m):
        e = self.bms.get(key)
        if e is None:
            e = [bmesh.new(), [], bmesh.new()]  # [lot en cours, matériaux, bmesh principal]
            self.bms[key] = e
        elif len(e[0].verts) > self.STAGE:
            self._flush(e)
        if m not in e[1]:
            e[1].append(m)
        return e[0], e[1].index(m)

    def take(self, key):
        """Retire et renvoie (bmesh complet, matériaux) d'une clé."""
        e = self.bms.pop(key)
        self._flush(e)
        e[0].free()
        return e[2], e[1]

    @staticmethod
    def _tag(verts, idx, smooth=True):
        faces = set()
        for v in verts:
            faces.update(v.link_faces)
        for f in faces:
            f.material_index = idx
            f.smooth = smooth
        return faces

    # ---- primitives
    def box(self, key, m, M, size=(1, 1, 1)):
        bm, i = self._bm(key, m)
        r = bmesh.ops.create_cube(bm, size=1.0, matrix=M @ Matrix.Diagonal((size[0], size[1], size[2], 1.0)))
        return self._tag(r["verts"], i)

    def boxc(self, key, m, center, size, rot=None):
        M = Matrix.Translation(Vector(center))
        if rot is not None:
            M = M @ rot.to_4x4()
        return self.box(key, m, M, size)

    def cyl(self, key, m, p0, p1, r0, r1=None, seg=16, cap=True):
        bm, i = self._bm(key, m)
        p0, p1 = Vector(p0), Vector(p1)
        d = p1 - p0
        if d.length < 1e-6:
            return set()
        q = d.normalized().to_track_quat("Z", "Y")
        M = Matrix.Translation((p0 + p1) / 2) @ q.to_matrix().to_4x4()
        r = bmesh.ops.create_cone(bm, cap_ends=cap, cap_tris=False, segments=seg, radius1=r0,
                                  radius2=r0 if r1 is None else r1, depth=d.length, matrix=M)
        return self._tag(r["verts"], i)

    def sphere(self, key, m, c, r, seg=12, sz=1.0, M=None):
        bm, i = self._bm(key, m)
        T = Matrix.Translation(Vector(c)) if M is None else M
        res = bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=max(4, seg // 2), radius=r,
                                        matrix=T @ Matrix.Diagonal((1, 1, sz, 1)))
        return self._tag(res["verts"], i)

    def ico(self, key, m, c, r, sub=1):
        bm, i = self._bm(key, m)
        res = bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r, matrix=Matrix.Translation(Vector(c)))
        return self._tag(res["verts"], i)

    def loft(self, key, m, secs, cap0=True, cap1=True, inflate=0.0):
        """Coque : sections successives (le long de Y) reliées par des quads, extrémités fermées."""
        bm, i = self._bm(key, m)
        rings = []
        for s in secs:
            rings.append([bm.verts.new((x, s.y, z)) for (x, z) in s.corners(inflate)])
        faces = []
        for a, c in zip(rings, rings[1:]):
            for k in range(8):
                faces.append(bm.faces.new((a[k], a[(k + 1) % 8], c[(k + 1) % 8], c[k])))
        if cap0:
            faces.append(bm.faces.new(rings[0][::-1]))
        if cap1:
            faces.append(bm.faces.new(rings[-1]))
        bmesh.ops.recalc_face_normals(bm, faces=faces)
        for f in faces:
            f.material_index = i
            f.smooth = True
        return faces

    def shell(self, key, m, secs, y0, y1, u0, u1, d, th):
        """Plaque de blindage épousant la coque : zone [y0,y1] x [u0,u1], décollée de d, épaisseur th."""
        bm, i = self._bm(key, m)
        ys = [y0] + [s.y for s in secs if y0 < s.y < y1] + [y1]
        us = [u0] + [float(k) for k in range(int(math.floor(u0)) + 1, int(math.ceil(u1)))] + [u1]
        outer = [[bm.verts.new(prof_pt(sec_at(secs, y), u, d + th)) for u in us] for y in ys]
        inner = [[bm.verts.new(prof_pt(sec_at(secs, y), u, d)) for u in us] for y in ys]
        ny, nu = len(ys), len(us)
        faces = []

        def q(a, b_, c, e):
            try:
                faces.append(bm.faces.new((a, b_, c, e)))
            except ValueError:
                pass
        for a in range(ny - 1):
            for k in range(nu - 1):
                q(outer[a][k], outer[a][k + 1], outer[a + 1][k + 1], outer[a + 1][k])
                q(inner[a][k], inner[a + 1][k], inner[a + 1][k + 1], inner[a][k + 1])
        for a in range(ny - 1):
            q(outer[a][0], outer[a + 1][0], inner[a + 1][0], inner[a][0])
            q(outer[a][-1], inner[a][-1], inner[a + 1][-1], outer[a + 1][-1])
        for k in range(nu - 1):
            q(outer[0][k], inner[0][k], inner[0][k + 1], outer[0][k + 1])
            q(outer[-1][k], outer[-1][k + 1], inner[-1][k + 1], inner[-1][k])
        bmesh.ops.recalc_face_normals(bm, faces=faces)
        for f in faces:
            f.material_index = i
            f.smooth = True
        return faces

    def slab(self, key, m, pts, th, M=Matrix(), taper=1.0, bevel_top=0.0):
        """Polygone (x, y) extrudé en épaisseur th (Z local, centré), placé par M. taper : réduction du dessus.
        bevel_top : retrait du contour supérieur (bord biseauté, aile profilée)."""
        bm, i = self._bm(key, m)
        cx = sum(p[0] for p in pts) / len(pts)
        cy = sum(p[1] for p in pts) / len(pts)
        bot = [bm.verts.new(M @ Vector((x, y, -th / 2))) for (x, y) in pts]

        def shrink(x, y, f):
            return (cx + (x - cx) * f, cy + (y - cy) * f)
        top = [bm.verts.new(M @ Vector((*shrink(x, y, taper), th / 2))) for (x, y) in pts]
        faces = [bm.faces.new(bot[::-1]), bm.faces.new(top)]
        n = len(pts)
        for k in range(n):
            j = (k + 1) % n
            faces.append(bm.faces.new((bot[k], bot[j], top[j], top[k])))
        bmesh.ops.recalc_face_normals(bm, faces=faces)
        for f in faces:
            f.material_index = i
            f.smooth = True
        return faces

    def wing(self, key, m, pts, th_root, th_tip, M=Matrix(), root_x=None):
        """Aile profilée : épaisseur variable (de th_root à l'emplanture à th_tip au saumon), bords biseautés.
        pts : contour (x, y) ; l'emplanture est à x minimal (ou root_x)."""
        bm, i = self._bm(key, m)
        xs = [abs(p[0]) for p in pts]
        x0, x1 = (min(xs) if root_x is None else abs(root_x)), max(xs)

        def th(x):
            x = abs(x)
            f = 0 if x1 == x0 else (x - x0) / (x1 - x0)
            return th_root + (th_tip - th_root) * max(0, min(1, f))
        cy = sum(p[1] for p in pts) / len(pts)
        # contour extérieur à mi-épaisseur (bord), dessus et dessous rétrécis vers la corde (biseau)
        mid = [bm.verts.new(M @ Vector((x, y, 0))) for (x, y) in pts]
        top = [bm.verts.new(M @ Vector((x, y + (cy - y) * 0.12, th(x) / 2))) for (x, y) in pts]
        bot = [bm.verts.new(M @ Vector((x, y + (cy - y) * 0.12, -th(x) / 2))) for (x, y) in pts]
        n = len(pts)
        faces = [bm.faces.new(top), bm.faces.new(bot[::-1])]
        for k in range(n):
            j = (k + 1) % n
            faces.append(bm.faces.new((mid[k], mid[j], top[j], top[k])))
            faces.append(bm.faces.new((bot[k], bot[j], mid[j], mid[k])))
        bmesh.ops.recalc_face_normals(bm, faces=faces)
        for f in faces:
            f.material_index = i
            f.smooth = True
        return faces

    def lathe(self, key, m, prof, seg=24, M=Matrix(), closed=True, uv_rad=None):
        """Solide de révolution autour de Y local : prof = [(r, y), …]. closed : profil fermé (anneau épais)."""
        bm, i = self._bm(key, m)
        rings = []
        for (r, y) in prof:
            rings.append([bm.verts.new(M @ Vector((math.cos(2 * math.pi * k / seg) * r, y, math.sin(2 * math.pi * k / seg) * r)))
                          for k in range(seg)])
        faces = []
        pairs = list(zip(rings, rings[1:]))
        if closed:
            pairs.append((rings[-1], rings[0]))
        for a, c in pairs:
            for k in range(seg):
                faces.append(bm.faces.new((a[k], a[(k + 1) % seg], c[(k + 1) % seg], c[k])))
        bmesh.ops.recalc_face_normals(bm, faces=faces)
        for f in faces:
            f.material_index = i
            f.smooth = True
        return faces

    def disc(self, key, m, M, r, seg=24, rect=None):
        """Disque (ou rectangle rect=(w,h)) dans le plan XZ local, normale -Y, avec UV centrées (lueur radiale)."""
        bm, i = self._bm(key, m)
        uvl = bm.loops.layers.uv.verify()
        if rect:
            w, h = rect
            vs = [bm.verts.new(M @ Vector(p)) for p in ((-w, 0, -h), (w, 0, -h), (w, 0, h), (-w, 0, h))]
            uvs = [(0, 0), (1, 0), (1, 1), (0, 1)]
        else:
            vs, uvs = [], []
            for k in range(seg):
                a = 2 * math.pi * k / seg
                vs.append(bm.verts.new(M @ Vector((math.cos(a) * r, 0, math.sin(a) * r))))
                uvs.append((0.5 + 0.5 * math.cos(a), 0.5 + 0.5 * math.sin(a)))
        f = bm.faces.new(vs)
        for lp, uv in zip(f.loops, uvs):
            lp[uvl].uv = uv
        f.material_index = i
        f.smooth = True
        # Normale vers -Y local (vers l'arrière).
        nrm = (M.to_3x3() @ Vector((0, -1, 0)))
        f.normal_update()
        if f.normal.dot(nrm) < 0:
            f.normal_flip()
        return {f}

    def plume(self, key, m, M, r, length, seg=16, rect=None):
        """Panache : cône (ou pyramide) ouvert vers -Y, UV v = 0 à la tuyère, 1 au bout."""
        bm, i = self._bm(key, m)
        uvl = bm.loops.layers.uv.verify()
        rings = []
        steps = [(0.0, 1.0), (0.15, 0.95), (0.45, 0.7), (1.0, 0.15)]
        for (t, rf) in steps:
            ring = []
            for k in range(seg):
                a = 2 * math.pi * k / seg
                if rect:
                    cx, cz = math.cos(a), math.sin(a)
                    s = max(abs(cx), abs(cz))
                    px, pz = cx / s * rect[0] * rf, cz / s * rect[1] * rf
                else:
                    px, pz = math.cos(a) * r * rf, math.sin(a) * r * rf
                ring.append(bm.verts.new(M @ Vector((px, -t * length, pz))))
            rings.append((t, ring))
        for (ta, a), (tb, c) in zip(rings, rings[1:]):
            for k in range(seg):
                kk = (k + 1) % seg
                f = bm.faces.new((a[k], a[kk], c[kk], c[k]))
                for lp, uv in zip(f.loops, ((k / seg, ta), ((k + 1) / seg, ta), ((k + 1) / seg, tb), (k / seg, tb))):
                    lp[uvl].uv = uv
                f.material_index = i
                f.smooth = True

    # ---- création des objets
    def build(self, key, name, parent, bevel=0.0, segs=2, angle=30.0, panel=1.0, harden=True, collection=None,
              smooth_angle=30.0):
        if key not in self.bms:
            return None
        bm, mats = self.take(key)
        lim = math.radians(smooth_angle)
        for ed in bm.edges:
            if len(ed.link_faces) == 2 and ed.calc_face_angle(0.0) > lim:
                ed.smooth = False
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bm.free()
        for m in mats:
            me.materials.append(m)
        return _make_obj(name, me, parent, bevel, segs, angle, panel, harden, collection)


def _make_obj(name, me, parent, bevel=0.0, segs=2, angle=30.0, panel=1.0, harden=True, collection=None):
    ob = bpy.data.objects.new(name, me)
    (collection or bpy.context.collection).objects.link(ob)
    ob.parent = parent
    ob["panneau"] = float(panel)
    if bevel > 0:
        md = ob.modifiers.new("Chanfrein", "BEVEL")
        md.width = bevel
        md.segments = segs
        md.limit_method = "ANGLE"
        md.angle_limit = math.radians(angle)
        md.use_clamp_overlap = True
        md.harden_normals = harden
        md.miter_outer = "MITER_ARC"
    return ob


def _empty(name, parent, loc=(0, 0, 0), rot=None, size=1.0, kind="PLAIN_AXES", collection=None):
    ob = bpy.data.objects.new(name, None)
    ob.empty_display_type = kind
    ob.empty_display_size = size
    (collection or bpy.context.collection).objects.link(ob)
    ob.parent = parent
    ob.location = loc
    if rot is not None:
        ob.rotation_euler = rot
    return ob


def _drive_thrust(ob, root):
    """Propriété d'objet « poussee » (lue par les matériaux) pilotée par root["poussee"]."""
    ob["poussee"] = 0.5
    fc = ob.driver_add('["poussee"]')
    drv = fc.driver
    drv.type = "SCRIPTED"
    while drv.variables:
        drv.variables.remove(drv.variables[0])
    v = drv.variables.new()
    v.name = "p"
    v.type = "SINGLE_PROP"
    v.targets[0].id_type = "OBJECT"
    v.targets[0].id = root
    v.targets[0].data_path = '["poussee"]'
    drv.expression = "max(0.0, min(1.0, p))"
    return fc


def _drive_plume_scale(ob, root):
    fc = ob.driver_add("scale", 1)
    drv = fc.driver
    drv.type = "SCRIPTED"
    v = drv.variables.new()
    v.name = "p"
    v.type = "SINGLE_PROP"
    v.targets[0].id_type = "OBJECT"
    v.targets[0].id = root
    v.targets[0].data_path = '["poussee"]'
    drv.expression = "0.15 + 0.85 * max(0.0, min(1.0, p))"


# =====================================================================================
# Assemblage d'un vaisseau : détails (« greebles »), tourelles, moteurs, feux
# =====================================================================================

def _mirror_u(u):
    return (9.0 - u) % 8.0


class Ship:
    def __init__(self, kind, faction, name, collection=None):
        self.kind, self.f, self.name = kind, faction, name
        self.L = KINDS[kind]
        self.P = PALETTES[faction]
        self.M = make_materials(faction)
        self.B = Builder()
        self.col = collection or bpy.context.collection
        self.rng = random.Random(sum(ord(c) * (i + 1) for i, c in enumerate(kind + faction)))
        self.root = _empty(name, None, size=self.L * 0.3, kind="ARROWS", collection=self.col)
        self.root["longueur"] = float(self.L)
        self.root["kind"] = kind
        self.root["faction"] = faction
        self.root["poussee"] = 0.6
        try:
            ui = self.root.id_properties_ui("poussee")
            ui.update(min=0.0, max=1.0, soft_min=0.0, soft_max=1.0, description="Poussée des moteurs (0..1)")
        except Exception:
            pass
        self.n_tur = 0
        self.n_can = 0
        self.n_mot = 0
        fighter = kind in FIGHTERS
        self.panel = 0.75 if fighter else max(1.4, min(6.0, self.L / 70.0))
        self.bev = 0.018 if fighter else max(0.04, min(0.4, self.L * 0.0012))
        self.objs = []

    # ------------------------------------------------------------------ détails de surface
    def greeble(self, M, s, rng, kind=None, mat=None):
        """Détail mécanique posé sur une surface (repère M : Z = normale), taille caractéristique s."""
        B, Mm = self.B, self.M
        k = kind or rng.choice(("bloc", "bloc", "bloc", "events", "tuyaux", "radiateur", "dome", "rcs", "bloc2", "trappe"))
        if self.f == "joueur":
            pal = (Mm["coque"], Mm["coque"], Mm["coque"], Mm["meca"], Mm["blindage"], Mm["meca"], Mm["sombre"])
        else:
            pal = (Mm["coque"], Mm["coque"], Mm["meca"], Mm["blindage"], Mm["blindage"], Mm["sombre"])
        m1 = mat or rng.choice(pal)
        key = "details" if self.kind in FIGHTERS else "greebles"
        if k == "bloc" or k == "bloc2":
            w, l, h = s * rng.uniform(0.4, 1.0), s * rng.uniform(0.6, 1.8), s * rng.uniform(0.12, 0.45)
            B.box(key, m1, M @ Matrix.Translation((0, 0, h / 2 - s * 0.1)), (w, l, h + s * 0.2))
            if k == "bloc2" or rng.random() < 0.4:
                w2, l2, h2 = w * rng.uniform(0.3, 0.7), l * rng.uniform(0.3, 0.7), h * rng.uniform(0.4, 1.0)
                ox = rng.uniform(-(w - w2) / 2, (w - w2) / 2)
                B.box(key, rng.choice((Mm["meca"], m1)), M @ Matrix.Translation((ox, 0, h + h2 / 2 - s * 0.02)), (w2, l2, h2))
        elif k == "events":
            w, l, h = s * rng.uniform(0.5, 0.9), s * rng.uniform(0.8, 1.6), s * 0.12
            B.box(key, Mm["sombre"], M @ Matrix.Translation((0, 0, h / 2 - s * 0.05)), (w, l, h + s * 0.1))
            n = rng.randint(4, 7)
            for i in range(n):
                y = -l / 2 + l * (i + 0.5) / n
                B.box(key, Mm["meca"], M @ Matrix.Translation((0, y, h + s * 0.02)), (w * 0.85, l / n * 0.45, s * 0.05))
        elif k == "tuyaux":
            l = s * rng.uniform(1.5, 3.5)
            n = rng.randint(2, 4)
            r = s * rng.uniform(0.05, 0.09)
            for i in range(n):
                x = (i - (n - 1) / 2) * r * 2.6
                p0 = M @ Vector((x, -l / 2, r))
                p1 = M @ Vector((x, l / 2, r))
                B.cyl(key, Mm["meca"], p0, p1, r, seg=6)
            for yy in (-l * 0.4, 0.0, l * 0.4):
                B.box(key, Mm["sombre"], M @ Matrix.Translation((0, yy, r)), (n * r * 2.6 + r, r * 1.2, r * 2.4))
        elif k == "radiateur":
            n = rng.randint(4, 8)
            l, h = s * rng.uniform(0.8, 1.6), s * rng.uniform(0.25, 0.5)
            for i in range(n):
                x = (i - (n - 1) / 2) * s * 0.11
                B.box(key, Mm["meca"], M @ Matrix.Translation((x, 0, h / 2)), (s * 0.03, l, h))
            B.box(key, Mm["sombre"], M @ Matrix.Translation((0, 0, s * 0.03)), (n * s * 0.11 + s * 0.05, l * 1.05, s * 0.08))
        elif k == "dome":
            r = s * rng.uniform(0.18, 0.32)
            B.cyl(key, Mm["sombre"], M @ Vector((0, 0, -s * 0.05)), M @ Vector((0, 0, r * 0.4)), r * 1.25, seg=10)
            B.sphere(key, Mm["blindage"], (0, 0, 0), r, seg=10, M=M @ Matrix.Translation((0, 0, r * 0.4)))
        elif k == "rcs":
            w = s * 0.35
            B.box(key, Mm["sombre"], M @ Matrix.Translation((0, 0, w * 0.4)), (w, w, w))
            for d in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0)):
                p0 = M @ Vector((d[0] * w * 0.5, d[1] * w * 0.5, w * 0.5))
                p1 = M @ Vector((d[0] * w * 0.85, d[1] * w * 0.85, w * 0.5))
                B.cyl(key, Mm["tuyere"], p0, p1, w * 0.12, w * 0.2, seg=6)
        elif k == "trappe":
            w, l = s * rng.uniform(0.5, 1.0), s * rng.uniform(0.5, 1.2)
            B.box(key, Mm["accent"] if rng.random() < 0.3 else Mm["sombre"], M @ Matrix.Translation((0, 0, s * 0.01)), (w, l, s * 0.06))
        elif k == "antenne":
            h = s * rng.uniform(1.0, 2.5)
            B.cyl(key, Mm["sombre"], M @ Vector((0, 0, -s * 0.05)), M @ Vector((0, 0, s * 0.15)), s * 0.12, seg=6)
            B.cyl(key, Mm["meca"], M @ Vector((0, 0, 0)), M @ Vector((0, 0, h)), s * 0.025, s * 0.012, seg=6)
            for t in (0.45, 0.7):
                B.cyl(key, Mm["meca"], M @ Vector((-s * 0.18, 0, h * t)), M @ Vector((s * 0.18, 0, h * t)), s * 0.01, seg=4)
        return k

    def scatter(self, secs, y0, y1, u0, u1, n, smin, smax, inflate=0.0, sym=True, kinds=None, seed=0, sink=0.0, mat=None):
        """Répartit n détails sur la coque (zone [y0,y1] x [u0,u1]), en symétrie miroir si sym."""
        rng = random.Random(seed * 7919 + n)
        for _ in range(n):
            y = rng.uniform(y0, y1)
            u = rng.uniform(u0, u1)
            s = rng.uniform(smin, smax)
            k = rng.choice(kinds) if kinds else None
            sd = rng.randrange(1 << 30)
            rot = rng.choice((0.0, 0.0, math.pi / 2)) if (k in (None, "bloc", "bloc2", "trappe")) else 0.0
            for uu in ((u, _mirror_u(u)) if sym else (u,)):
                p, nrm, t = surf(secs, y, uu, inflate)
                M = frame_mat(p - nrm * sink, nrm, t) @ Matrix.Rotation(rot, 4, "Z")
                self.greeble(M, s, random.Random(sd), k, mat)

    # ------------------------------------------------------------------ feux de navigation
    def light(self, pos, color="blanc", r=None):
        r = r or (0.06 if self.kind in FIGHTERS else max(0.25, self.L * 0.0022))
        self.B.ico("lum", self.M["feu_" + color], pos, r, sub=1)

    # ------------------------------------------------------------------ hublots
    def windows(self, secs, y0, y1, u0, u1, inflate, sym=True, th=0.08):
        for (a, b) in (((u0, u1), (_mirror_u(u1), _mirror_u(u0))) if sym else ((u0, u1),)):
            self.B.shell("lum", self.M["hublots"], secs, y0, y1, a, b, inflate, th)

    # ------------------------------------------------------------------ tourelles
    def turret(self, M, size, barrels=2, style=None):
        """Tourelle (origine au pivot, rotation autour de Z local, canons vers +Y). M : repère de pose."""
        style = style or ("rond" if self.f == "joueur" else "angle")
        mname = "GT_%s_tourelle_%s_%d_%.2f" % (self.f, style, barrels, size)
        me = bpy.data.meshes.get(mname)
        muzzles = []
        s = size
        bl = 2.6 * s  # longueur des canons
        xs = [(i - (barrels - 1) / 2) * 0.34 * s for i in range(barrels)]
        zb = 0.52 * s
        for x in xs:
            muzzles.append(Vector((x, 0.55 * s + bl, zb)))
        if me is None:
            B = Builder()
            Mm = self.M
            k = "t"
            if style == "rond":
                B.cyl(k, Mm["sombre"], (0, 0, -0.2 * s), (0, 0, 0.22 * s), 0.95 * s, seg=32)
                B.cyl(k, Mm["meca"], (0, 0, 0.2 * s), (0, 0, 0.28 * s), 0.88 * s, seg=32)
                secs = [Sec(-0.95 * s, 0.62 * s, 0.24 * s, 0.5 * s, t=0.7, b=0.95, ct=0.5, cb=0.1),
                        Sec(-0.7 * s, 0.75 * s, 0.30 * s, 0.55 * s, t=0.75, b=0.95, ct=0.45, cb=0.1),
                        Sec(0.3 * s, 0.75 * s, 0.30 * s, 0.55 * s, t=0.75, b=0.95, ct=0.45, cb=0.1),
                        Sec(0.75 * s, 0.5 * s, 0.2 * s, 0.5 * s, t=0.6, b=0.9, ct=0.5, cb=0.1)]
                B.loft(k, Mm["blindage"], secs)
                B.shell(k, Mm["accent"], secs, -0.9 * s, -0.5 * s, 7.2, 9.8, 0.0, 0.03 * s)
                B.box(k, Mm["sombre"], Matrix.Translation((0, 0.72 * s, zb)), ((len(xs) * 0.34 + 0.1) * s, 0.25 * s, 0.32 * s))
                B.box(k, Mm["meca"], Matrix.Translation((0.55 * s, -0.3 * s, 0.9 * s)), (0.18 * s, 0.4 * s, 0.14 * s))
                B.sphere(k, Mm["verriere"], (0.55 * s, -0.08 * s, 0.9 * s), 0.07 * s, seg=12)
                for x in xs:
                    B.cyl(k, Mm["meca"], (x, 0.55 * s, zb), (x, 0.55 * s + bl * 0.35, zb), 0.12 * s, 0.11 * s, seg=16)
                    B.cyl(k, Mm["sombre"], (x, 0.55 * s, zb), (x, 0.55 * s + bl, zb), 0.075 * s, 0.065 * s, seg=16)
                    B.cyl(k, Mm["meca"], (x, 0.55 * s + bl * 0.88, zb), (x, 0.55 * s + bl, zb), 0.095 * s, seg=16)
            else:
                B.cyl(k, Mm["sombre"], (0, 0, -0.2 * s), (0, 0, 0.2 * s), 0.9 * s, seg=8)
                secs = [Sec(-1.1 * s, 0.5 * s, 0.22 * s, 0.45 * s, t=0.3, b=0.9, ct=0.75, cb=0.1),
                        Sec(-0.6 * s, 0.82 * s, 0.32 * s, 0.52 * s, t=0.25, b=0.95, ct=0.8, cb=0.1),
                        Sec(0.2 * s, 0.82 * s, 0.32 * s, 0.52 * s, t=0.25, b=0.95, ct=0.8, cb=0.1),
                        Sec(0.85 * s, 0.38 * s, 0.18 * s, 0.48 * s, t=0.2, b=0.9, ct=0.8, cb=0.1)]
                B.loft(k, Mm["blindage"], secs)
                B.shell(k, Mm["accent"], secs, -0.2 * s, 0.6 * s, 0.6, 1.4, 0.0, 0.03 * s)
                for sx in (-1, 1):
                    B.slab(k, Mm["coque"], [(0, -0.9 * s), (0.25 * s, -0.4 * s), (0.25 * s, 0.6 * s), (0, 0.9 * s)], 0.06 * s,
                           Matrix.Translation((sx * 0.84 * s, 0, 0.52 * s)) @ Matrix.Rotation(sx * math.pi / 2, 4, "Y"))
                for x in xs:
                    B.box(k, Mm["meca"], Matrix.Translation((x, 0.55 * s + bl * 0.2, zb)), (0.2 * s, bl * 0.4, 0.2 * s))
                    B.cyl(k, Mm["sombre"], (x, 0.55 * s, zb), (x, 0.55 * s + bl, zb), 0.07 * s, 0.06 * s, seg=8)
                    B.box(k, Mm["meca"], Matrix.Translation((x, 0.55 * s + bl * 0.93, zb)), (0.17 * s, bl * 0.14, 0.17 * s))
            bm, tmats = B.take("t")
            lim = math.radians(30)
            for ed in bm.edges:
                if len(ed.link_faces) == 2 and ed.calc_face_angle(0.0) > lim:
                    ed.smooth = False
            me = bpy.data.meshes.new(mname)
            bm.to_mesh(me)
            bm.free()
            for m in tmats:
                me.materials.append(m)
        i = self.n_tur
        self.n_tur += 1
        ob = _make_obj("%s_tourelle_%d" % (self.name, i), me, self.root, bevel=min(self.bev, 0.03 * s), segs=2,
                       panel=max(0.4, s * 0.6), collection=self.col)
        ob.matrix_basis = M
        ob["taille"] = float(size)
        for mz in muzzles:
            e = _empty("%s_canon_%d" % (self.name, self.n_can), ob, loc=mz, size=0.3 * s, kind="SINGLE_ARROW", collection=self.col)
            e.rotation_euler = (-math.pi / 2, 0, 0)  # flèche (Z local) vers +Y
            e["tourelle"] = i
            self.n_can += 1
        return ob

    def turret_on(self, secs, y, u=0.5, size=1.0, barrels=2, inflate=0.0, side="haut", x=None):
        """Pose une tourelle sur la coque. side : haut (Z+), bas (Z-), droite (X+), gauche (X-)."""
        p, n, t = surf(secs, y, u, inflate)
        if x is not None:
            p.x = x
        rot = {"haut": Matrix(), "bas": Matrix.Rotation(math.pi, 4, "Y"),
               "droite": Matrix.Rotation(math.pi / 2, 4, "Y"), "gauche": Matrix.Rotation(-math.pi / 2, 4, "Y")}[side]
        M = Matrix.Translation(p) @ rot
        # Socle : anneau blindé qui fait la jonction avec la coque.
        a = {"haut": Vector((0, 0, 1)), "bas": Vector((0, 0, -1)), "droite": Vector((1, 0, 0)), "gauche": Vector((-1, 0, 0))}[side]
        self.B.cyl("details", self.M["sombre"], p - a * size * 0.6, p + a * size * 0.05, size * 1.12, seg=24)
        return self.turret(M, size, barrels)

    # ------------------------------------------------------------------ moteurs
    def engine(self, pos, r, style=None, rect=None, plume_len=None, collar=True):
        """Tuyère (sortie au point pos, éjection vers -Y). rect=(demi-largeur, demi-hauteur) pour une tuyère rectangulaire."""
        style = style or ("rond" if rect is None else "rect")
        key = "%s_%s_%.2f_%s" % (self.f, style, r, "x".join("%.2f" % v for v in rect) if rect else "")
        mname = "GT_moteur_" + key
        me = bpy.data.meshes.get(mname)
        Mm = self.M
        if me is None:
            B = Builder()
            k = "m"
            if style == "rond":
                d = r * 1.1
                B.lathe(k, Mm["tuyere"], [(r * 0.98, 0.0), (r * 0.82, d * 0.45), (r * 0.66, d), (r * 0.58, d),
                                          (r * 0.72, d * 0.5), (r * 0.88, d * 0.05)], seg=32)
                if collar:
                    B.lathe(k, Mm["meca"], [(r * 0.74, d * 0.95), (r * 0.86, d * 0.95), (r * 0.86, d * 1.35), (r * 0.74, d * 1.35)], seg=32)
                    for a in range(8):
                        ang = 2 * math.pi * (a + 0.5) / 8
                        c = Vector((math.cos(ang) * r * 0.8, d * 0.5, math.sin(ang) * r * 0.8))
                        B.box(k, Mm["sombre"], Matrix.Translation(c) @ Matrix.Rotation(-ang, 4, "Y"), (r * 0.12, d * 0.7, r * 0.08))
                B.disc(k, Mm["reacteur"], Matrix.Translation((0, d * 0.9, 0)), r * 0.62, seg=32)
                B.lathe(k, Mm["reacteur"], [(r * 0.6, d * 0.92), (r * 0.25, d * 0.6), (r * 0.02, d * 0.5)], seg=24, closed=False)
            else:
                w, h = rect
                d = max(w, h) * 0.8
                for sx in (-1, 1):
                    B.box(k, Mm["tuyere"], Matrix.Translation((sx * (w + 0.06 * h), d / 2, 0)), (0.12 * h, d, 2 * h + 0.24 * h))
                for sz in (-1, 1):
                    B.box(k, Mm["tuyere"], Matrix.Translation((0, d / 2, sz * (h + 0.06 * h))), (2 * w, d, 0.12 * h))
                nv = max(2, int(w / h * 2))
                for i in range(1, nv):
                    x = -w + 2 * w * i / nv
                    B.box(k, Mm["sombre"], Matrix.Translation((x, d * 0.55, 0)), (0.05 * h, d * 0.8, 2 * h))
                B.disc(k, Mm["reacteur"], Matrix.Translation((0, d * 0.85, 0)), 0, rect=(w, h))
            bm, mats = B.take(k)
            lim = math.radians(30)
            for ed in bm.edges:
                if len(ed.link_faces) == 2 and ed.calc_face_angle(0.0) > lim:
                    ed.smooth = False
            me = bpy.data.meshes.new(mname)
            bm.to_mesh(me)
            bm.free()
            for m in mats:
                me.materials.append(m)
        i = self.n_mot
        self.n_mot += 1
        ob = _make_obj("%s_moteur_%d" % (self.name, i), me, self.root, bevel=min(self.bev * 0.5, r * 0.03), segs=1,
                       panel=max(0.3, r), collection=self.col)
        ob.location = pos
        _drive_thrust(ob, self.root)
        # Panache
        pl = plume_len or r * (7.0 if self.kind in FIGHTERS else 5.0)
        pname = "GT_panache_%s_%s_%.2f" % (self.f, key, pl)
        pme = bpy.data.meshes.get(pname)
        if pme is None:
            B = Builder()
            if rect:
                B.plume("p", Mm["panache"], Matrix(), 0, pl, seg=24, rect=(rect[0] * 0.95, rect[1] * 0.95))
            else:
                B.plume("p", Mm["panache"], Matrix(), r * 0.75, pl, seg=24)
            bm, mats = B.take("p")
            pme = bpy.data.meshes.new(pname)
            bm.to_mesh(pme)
            bm.free()
            for m in mats:
                pme.materials.append(m)
        po = _make_obj("%s_flamme_%d" % (self.name, i), pme, ob, collection=self.col)
        po.visible_shadow = False
        try:
            po.visible_volume_scatter = False
        except Exception:
            pass
        _drive_thrust(po, self.root)
        _drive_plume_scale(po, self.root)
        return ob

    # ------------------------------------------------------------------ finalisation
    def finish(self):
        Bd = self.B
        if "coque" in Bd.bms:
            self.objs.append(Bd.build("coque", self.name + "_coque", self.root, bevel=self.bev, segs=2, panel=self.panel,
                                      collection=self.col))
        if "details" in Bd.bms:
            self.objs.append(Bd.build("details", self.name + "_details", self.root, bevel=self.bev * 0.5, segs=1,
                                      panel=self.panel * 0.6, collection=self.col))
        if "verriere" in Bd.bms:
            self.objs.append(Bd.build("verriere", self.name + "_cockpit", self.root, bevel=self.bev * 0.5, segs=2,
                                      panel=self.panel, collection=self.col, smooth_angle=60))
        if "greebles" in Bd.bms:
            self.objs.append(Bd.build("greebles", self.name + "_greebles", self.root, panel=self.panel * 0.6,
                                      collection=self.col))
        if "lum" in Bd.bms:
            ob = Bd.build("lum", self.name + "_lumieres", self.root, panel=self.panel, collection=self.col)
            ob.visible_shadow = False
            self.objs.append(ob)
        for key in list(Bd.bms.keys()):
            self.objs.append(Bd.build(key, "%s_%s" % (self.name, key), self.root, bevel=self.bev, panel=self.panel,
                                      collection=self.col))
        return self.root


# =====================================================================================
# Chasseurs
# =====================================================================================

def _mirror_pts(pts):
    return [(-x, y) for (x, y) in pts][::-1]


def _wing_pair(S, pts, th_root, th_tip, z, dihedral_deg, mat, x_off=0.0, y_off=0.0):
    """Aile droite (pts, x > 0) + aile gauche miroir. dihedral < 0 : ailes tombantes. Renvoie (Mdroite, Mgauche)."""
    a = math.radians(-dihedral_deg)
    Mr = Matrix.Translation((x_off, y_off, z)) @ Matrix.Rotation(a, 4, "Y")
    Ml = Matrix.Translation((-x_off, y_off, z)) @ Matrix.Rotation(-a, 4, "Y")
    S.B.wing("coque", mat, pts, th_root, th_tip, Mr)
    S.B.wing("coque", mat, _mirror_pts(pts), th_root, th_tip, Ml, root_x=-min(p[0] for p in pts))
    return Mr, Ml


def _fin(S, pts, M, th, mat):
    S.B.wing("coque", mat, pts, th, th * 0.5, M, root_x=0.0)


def _cockpit(S, y0, y1, zb, w, h, style):
    """Verrière + intérieur (siège, tableau de bord) + caméras. zb : hauteur du dessus de coque sous la verrière."""
    Mm, B = S.M, S.B
    L = y1 - y0
    if style == "rond":
        secs = [Sec(y0, w * 0.45, h * 0.35, zb + h * 0.05, t=0.5, b=1.0, ct=0.6, cb=0.05),
                Sec(y0 + L * 0.25, w * 0.95, h * 0.9, zb + h * 0.1, t=0.55, b=1.0, ct=0.55, cb=0.05),
                Sec(y0 + L * 0.55, w, h, zb + h * 0.05, t=0.55, b=1.0, ct=0.55, cb=0.05),
                Sec(y0 + L * 0.85, w * 0.7, h * 0.6, zb - h * 0.05, t=0.5, b=1.0, ct=0.6, cb=0.05),
                Sec(y1, w * 0.15, h * 0.12, zb - h * 0.25, t=0.5, b=1.0, ct=0.6, cb=0.05)]
    else:
        secs = [Sec(y0, w * 0.35, h * 0.3, zb, t=0.12, b=1.0, ct=0.85, cb=0.05),
                Sec(y0 + L * 0.3, w, h, zb + h * 0.05, t=0.12, b=1.0, ct=0.85, cb=0.05),
                Sec(y0 + L * 0.7, w * 0.8, h * 0.8, zb, t=0.12, b=1.0, ct=0.85, cb=0.05),
                Sec(y1, w * 0.08, h * 0.1, zb - h * 0.2, t=0.12, b=1.0, ct=0.85, cb=0.05)]
    B.loft("verriere", Mm["verriere"], secs)
    # Montants de la verrière.
    for t in (0.2, 0.8):
        yy = y0 + L * t
        B.shell("details", Mm["meca"], secs, yy - L * 0.015, yy + L * 0.015, 6.6, 10.4, 0.0, h * 0.05)
    B.shell("details", Mm["meca"], secs, y0 + L * 0.02, y0 + L * 0.3, 7.9, 9.1, 0.0, h * 0.04)
    # Intérieur : siège, appui-tête, tableau de bord avec écrans (bas, pour dégager la vue du pilote).
    ye = y0 + L * 0.4
    eye = Vector((0, ye, zb + h * 0.78))
    B.box("details", Mm["interieur"], Matrix.Translation((0, ye - L * 0.1, zb + h * 0.3)), (w * 0.7, L * 0.06, h * 1.0))
    B.box("details", Mm["interieur"], Matrix.Translation((0, ye - L * 0.02, zb + h * 0.05)), (w * 0.7, L * 0.16, h * 0.12))
    B.box("details", Mm["interieur"], Matrix.Translation((0, ye + L * 0.3, zb + h * 0.1)), (w * 1.2, L * 0.14, h * 0.3))
    B.box("details", Mm["ecran"], Matrix.Translation((0, ye + L * 0.25, zb + h * 0.27)) @ Matrix.Rotation(math.radians(-50), 4, "X"),
          (w * 0.9, L * 0.004, h * 0.14))
    S.cockpit_secs = secs
    cam = _empty(S.name + "_camera_cockpit", S.root, loc=eye, rot=(math.pi / 2, 0, 0), size=0.25, kind="ARROWS", collection=S.col)
    cam["note"] = "orientation prete pour une camera (regarde +Y, haut +Z)"
    return eye


def _chase_cam(S):
    L = S.L
    p = Vector((0, -L * 1.15, L * 0.32))
    tgt = Vector((0, L * 0.15, 0))
    q = (tgt - p).to_track_quat("-Z", "Y")
    e = _empty(S.name + "_camera_poursuite", S.root, loc=p, size=L * 0.05, kind="ARROWS", collection=S.col)
    e.rotation_mode = "XYZ"
    e.rotation_euler = q.to_euler()
    return e


def _gun(S, p0, p1, r, mat=None):
    """Canon fixe (chasseurs) : fût, frein de bouche, empty de bouche « canon_i » parenté à la racine."""
    Mm, B = S.M, S.B
    p0, p1 = Vector(p0), Vector(p1)
    d = (p1 - p0).normalized()
    B.cyl("details", mat or Mm["sombre"], p0, p1, r, r * 0.9, seg=12)
    B.cyl("details", Mm["meca"], p1 - d * r * 5, p1, r * 1.35, seg=12)
    B.cyl("details", Mm["meca"], p0, p0 + d * (p1 - p0).length * 0.3, r * 1.6, r * 1.4, seg=12)
    e = _empty("%s_canon_%d" % (S.name, S.n_can), S.root, loc=p1, rot=(-math.pi / 2, 0, 0), size=0.4, kind="SINGLE_ARROW", collection=S.col)
    S.n_can += 1
    return e


def _flap(S, M, pts, th=0.05):
    """Gouverne (volet) : plaque légèrement décalée sous l'aile, avec vérins."""
    S.B.slab("details", S.M["sombre"], pts, th, M @ Matrix.Translation((0, 0, -0.02)), taper=0.97)
    S.B.slab("coque", S.M["coque"], pts, th * 0.8, M @ Matrix.Translation((0, 0, 0.03)), taper=0.96)


def _missiles(S, M, xs, y, r, length, angular=False):
    """Missiles sous voilure : pylône, corps, ogive, ailettes."""
    Mm, B = S.M, S.B
    for x in xs:
        base = M @ Vector((x, y, -0.05))
        dn = (M.to_3x3() @ Vector((0, 0, -1))).normalized()
        c = base + dn * (r * 2.2)
        B.box("details", Mm["sombre"], frame_mat(base + dn * r * 0.9, -dn, Vector((0, 1, 0))), (r * 0.5, length * 0.5, r * 1.8))
        p0 = c + Vector((0, -length * 0.5, 0))
        p1 = c + Vector((0, length * 0.3, 0))
        seg = 6 if angular else 12
        B.cyl("details", Mm["blindage"], p0, p1, r, seg=seg)
        B.cyl("details", Mm["accent"], p1, p1 + Vector((0, length * 0.12, 0)), r, seg=seg)
        B.cyl("details", Mm["meca"], p1 + Vector((0, length * 0.12, 0)), p1 + Vector((0, length * 0.32, 0)), r, r * 0.08, seg=seg)
        B.cyl("details", Mm["tuyere"], p0 - Vector((0, r * 0.4, 0)), p0, r * 0.6, r * 0.9, seg=seg)
        for a in range(4):
            ang = math.pi / 4 + a * math.pi / 2
            d = Vector((math.cos(ang), 0, math.sin(ang)))
            B.box("details", Mm["sombre"], frame_mat(p0 + Vector((0, length * 0.08, 0)) + d * r * 1.3, d, Vector((0, 1, 0))),
                  (r * 0.08, length * 0.18, r * 1.4))


def _fighter_common_lights(S, left, right, tail):
    S.light(left, "rouge")
    S.light(right, "vert")
    S.light(tail, "blanc")


def build_chasseur_joueur(S):
    Mm, B = S.M, S.B
    F = [Sec(-5.6, 0.60, 0.42, 0.02, t=0.6, b=0.6, ct=0.45, cb=0.4),
         Sec(-4.7, 0.80, 0.52, 0.04, t=0.6, b=0.6, ct=0.45, cb=0.4),
         Sec(-1.4, 0.86, 0.58, 0.06, t=0.6, b=0.62, ct=0.45, cb=0.4),
         Sec(1.4, 0.72, 0.55, 0.06, t=0.55, b=0.62, ct=0.5, cb=0.4),
         Sec(3.3, 0.46, 0.40, 0.0, t=0.5, b=0.6, ct=0.5, cb=0.45),
         Sec(5.1, 0.20, 0.18, -0.12, t=0.5, b=0.6, ct=0.5, cb=0.45),
         Sec(6.0, 0.04, 0.04, -0.18, t=0.5, b=0.6, ct=0.5, cb=0.45)]
    B.loft("coque", Mm["coque"], F)
    # Nacelles moteurs
    for sx in (-1, 1):
        N = [Sec(-5.75, 0.36, 0.36, 0.0, x=sx * 0.66, t=0.55, b=0.55, ct=0.45, cb=0.45),
             Sec(-4.0, 0.42, 0.40, 0.02, x=sx * 0.70, t=0.55, b=0.55, ct=0.45, cb=0.45),
             Sec(-1.2, 0.38, 0.36, 0.02, x=sx * 0.70, t=0.55, b=0.55, ct=0.45, cb=0.45),
             Sec(-0.6, 0.30, 0.28, 0.0, x=sx * 0.66, t=0.55, b=0.55, ct=0.45, cb=0.45)]
        B.loft("coque", Mm["coque"], N)
        B.shell("coque", Mm["blindage"], N, -4.9, -1.3, 7.3, 9.7, 0.0, 0.035)
        B.box("coque", Mm["sombre"], Matrix.Translation((sx * 0.66, -0.55, 0.0)), (0.42, 0.2, 0.36))  # entrée d'air
        for k in range(4):
            B.box("details", Mm["meca"], Matrix.Translation((sx * 0.66, -0.47, -0.12 + k * 0.08)), (0.38, 0.06, 0.02))
        S.engine(Vector((sx * 0.66, -5.78, 0.0)), 0.3)
    # Blindage, bandes
    B.shell("coque", Mm["blindage"], F, -4.5, -1.8, 7.35, 9.65, 0.0, 0.04)
    B.shell("coque", Mm["blindage"], F, -1.6, 0.4, 7.35, 9.65, 0.0, 0.04)
    B.shell("coque", Mm["blindage"], F, 3.2, 5.2, 7.2, 9.8, 0.0, 0.035)
    B.shell("coque", Mm["accent"], F, -4.4, 3.0, 2.05, 2.45, 0.0, 0.025)
    B.shell("coque", Mm["accent"], F, -4.4, 3.0, _mirror_u(2.45), _mirror_u(2.05), 0.0, 0.025)
    B.shell("coque", Mm["marquage"], F, 3.0, 3.15, 7.2, 9.8, 0.035, 0.012)
    # Ailes : flèche, légère retombée, plaques blanches, pods canons en bout d'aile.
    wpts = [(0.7, -4.3), (3.9, -4.45), (4.25, -3.7), (0.7, -0.4)]
    Mr, Ml = _wing_pair(S, wpts, 0.17, 0.07, -0.05, -6, Mm["coque"])
    ppts = [(0.8, -4.0), (3.2, -4.15), (3.3, -3.75), (0.8, -1.2)]
    for M, pts in ((Mr, ppts), (Ml, _mirror_pts(ppts))):
        B.slab("coque", Mm["blindage"], pts, 0.03, M @ Matrix.Translation((0, 0, 0.075)), taper=0.97)
    spts = [(2.6, -4.2), (3.6, -4.35), (3.7, -4.1), (2.7, -3.0)]
    for M, pts in ((Mr, spts), (Ml, _mirror_pts(spts))):
        B.slab("coque", Mm["accent"], pts, 0.02, M @ Matrix.Translation((0, 0, 0.085)), taper=0.97)
    for M, sx in ((Mr, 1), (Ml, -1)):
        tip = M @ Vector((sx * 4.1, 0, 0))
        B.cyl("coque", Mm["meca"], tip + Vector((0, -4.5, 0)), tip + Vector((0, -1.6, 0)), 0.15, 0.13, seg=16)
        B.cyl("coque", Mm["blindage"], tip + Vector((0, -4.3, 0)), tip + Vector((0, -2.6, 0)), 0.165, seg=16)
        _gun(S, tip + Vector((0, -1.6, 0)), tip + Vector((0, 0.5, 0)), 0.065)
        S.light(tip + Vector((sx * 0.12, -4.2, 0.12)), "vert" if sx > 0 else "rouge")
    for M, sx in ((Mr, 1), (Ml, -1)):
        _flap(S, M, [(sx * 1.2, -4.32), (sx * 2.6, -4.39), (sx * 2.6, -4.0), (sx * 1.2, -3.95)])
        _missiles(S, M, [sx * 2.0, sx * 2.9], -3.2, 0.09, 1.7)
    # Dérives inclinées
    fpts = [(0.0, -5.7), (0.0, -3.7), (1.25, -5.2), (1.35, -5.9)]
    for sx in (-1, 1):
        M = Matrix.Translation((sx * 0.7, 0, 0.3)) @ Matrix.Rotation(math.radians(-90 + sx * 22), 4, "Y")
        _fin(S, fpts, M, 0.09, Mm["coque"])
        B.slab("coque", Mm["accent"], [(1.0, -5.75), (1.0, -5.0), (1.3, -5.25), (1.33, -5.85)], 0.1, M)
        S.light(M @ Vector((1.33, -5.85, 0)), "blanc")
    # Verrière
    _cockpit(S, 0.4, 3.0, 0.58, 0.42, 0.34, "rond")
    # Détails
    S.scatter(F, -5.0, -1.9, 7.6, 8.0, 10, 0.18, 0.4, inflate=0.04, seed=1, sink=0.05)
    S.scatter(F, -4.5, 0.0, 2.0, 2.3, 6, 0.15, 0.3, seed=2, kinds=("rcs", "trappe", "events"), sink=0.03)
    S.scatter(F, -4.0, 1.5, 4.2, 4.8, 6, 0.2, 0.4, seed=3, sym=False, sink=0.05)
    S.greeble(frame_mat(Vector((0, -2.6, 0.64)), Vector((0, 0, 1))), 0.4, random.Random(4), "antenne")
    p, n, t = surf(F, 4.2, 4.5)
    S.B.sphere("details", Mm["verriere"], p - n * 0.02, 0.09, seg=12)
    S.light(Vector((0, -5.0, -0.42)), "blanc")


def build_chasseur_ennemi(S):
    Mm, B = S.M, S.B
    F = [Sec(-5.5, 0.85, 0.30, 0.0, t=0.15, b=0.35, ct=0.75, cb=0.6),
         Sec(-3.8, 1.15, 0.42, 0.02, t=0.12, b=0.3, ct=0.8, cb=0.6),
         Sec(0.0, 0.95, 0.46, 0.06, t=0.12, b=0.3, ct=0.8, cb=0.6),
         Sec(2.6, 0.55, 0.36, 0.04, t=0.12, b=0.3, ct=0.8, cb=0.6),
         Sec(3.9, 0.12, 0.10, -0.04, t=0.12, b=0.3, ct=0.8, cb=0.6)]
    B.loft("coque", Mm["coque"], F)
    B.shell("coque", Mm["blindage"], F, -4.6, -0.6, 7.0, 10.0, 0.0, 0.04)
    B.shell("coque", Mm["blindage"], F, -0.4, 2.8, 7.0, 10.0, 0.0, 0.04)
    # Mandibules avant (porte-canons)
    for sx in (-1, 1):
        P = [Sec(-3.2, 0.22, 0.20, -0.05, x=sx * 1.0, t=0.1, b=0.3, ct=0.8, cb=0.6),
             Sec(-1.5, 0.30, 0.26, -0.04, x=sx * 1.12, t=0.1, b=0.3, ct=0.8, cb=0.6),
             Sec(3.0, 0.24, 0.22, -0.04, x=sx * 1.05, t=0.1, b=0.3, ct=0.8, cb=0.6),
             Sec(5.2, 0.12, 0.12, -0.08, x=sx * 0.82, t=0.1, b=0.3, ct=0.8, cb=0.6),
             Sec(6.0, 0.03, 0.03, -0.1, x=sx * 0.72, t=0.1, b=0.3, ct=0.8, cb=0.6)]
        B.loft("coque", Mm["coque"], P)
        B.shell("coque", Mm["accent"], P, -1.2, 4.6, 7.2, 9.8, 0.0, 0.03)
        B.shell("coque", Mm["blindage"], P, -3.0, -1.4, 7.0, 10.0, 0.0, 0.03)
        _gun(S, (sx * 1.1, 2.0, -0.22), (sx * 0.95, 5.6, -0.22), 0.05)
        B.box("details", Mm["sombre"], Matrix.Translation((sx * 0.98, -0.8, 0.0)), (0.12, 1.6, 0.25))
    # Ailes en flèche inversée, retombantes, avec lames verticales en bout
    wpts = [(0.9, -5.0), (4.4, -2.7), (4.3, -1.9), (0.9, -2.4)]
    Mr, Ml = _wing_pair(S, wpts, 0.16, 0.06, -0.05, -14, Mm["coque"])
    spts = [(1.4, -4.4), (4.0, -2.65), (4.0, -2.3), (1.4, -3.9)]
    for M, pts in ((Mr, spts), (Ml, _mirror_pts(spts))):
        B.slab("coque", Mm["accent"], pts, 0.02, M @ Matrix.Translation((0, 0, 0.075)), taper=0.97)
    for M, sx in ((Mr, 1), (Ml, -1)):
        _flap(S, M, [(sx * 1.3, -4.75), (sx * 2.8, -3.75), (sx * 2.95, -3.45), (sx * 1.3, -4.4)])
        _missiles(S, M, [sx * 2.3], -2.5, 0.1, 1.6, angular=True)
    bpts = [(0.0, -3.1), (0.0, -1.7), (-1.0, -2.6), (-1.1, -3.3)]
    for M, sx in ((Mr, 1), (Ml, -1)):
        Mt = M @ Matrix.Translation((sx * 4.35, 0, 0)) @ Matrix.Rotation(math.radians(-90), 4, "Y")
        _fin(S, bpts, Mt, 0.07, Mm["blindage"])
        S.light(M @ Vector((sx * 4.35, -2.0, 0.05)), "vert" if sx > 0 else "rouge")
    # Dérive dorsale unique, en lame
    M = Matrix.Translation((0, 0, 0.32)) @ Matrix.Rotation(math.radians(-90), 4, "Y")
    _fin(S, [(0.0, -5.4), (0.0, -2.8), (0.9, -4.9), (1.1, -5.7)], M, 0.08, Mm["coque"])
    B.slab("coque", Mm["accent"], [(0.6, -5.5), (0.6, -4.5), (0.95, -5.05), (1.08, -5.65)], 0.09, M)
    S.light(M @ Vector((1.05, -5.6, 0)), "blanc")
    # Moteur rectangulaire + deux auxiliaires
    B.box("coque", Mm["sombre"], Matrix.Translation((0, -5.45, 0.0)), (1.3, 0.3, 0.42))
    S.engine(Vector((0, -5.6, 0.0)), 0.5, rect=(0.55, 0.16))
    for sx in (-1, 1):
        S.engine(Vector((sx * 0.75, -5.25, -0.08)), 0.2, rect=(0.16, 0.1))
    _cockpit(S, -0.2, 2.6, 0.48, 0.36, 0.26, "angle")
    S.scatter(F, -5.0, -0.8, 7.3, 8.0, 9, 0.16, 0.36, inflate=0.04, seed=11, sink=0.05)
    S.scatter(F, -4.5, 1.0, 4.2, 4.8, 6, 0.2, 0.4, seed=12, sym=False, sink=0.05)
    S.greeble(frame_mat(Vector((0.3, -1.5, 0.5)), Vector((0, 0, 1))), 0.35, random.Random(5), "antenne")



def build_super_chasseur_joueur(S):
    Mm, B = S.M, S.B
    kw = dict(t=0.62, b=0.7, ct=0.42, cb=0.35)
    F = [Sec(-7.4, 0.95, 0.55, 0.0, **kw), Sec(-6.0, 1.25, 0.72, 0.05, **kw), Sec(-1.0, 1.3, 0.78, 0.1, **kw),
         Sec(2.5, 1.05, 0.72, 0.1, **kw), Sec(5.2, 0.62, 0.48, 0.0, **kw), Sec(7.2, 0.26, 0.22, -0.15, **kw),
         Sec(8.0, 0.05, 0.05, -0.2, **kw)]
    B.loft("coque", Mm["coque"], F)
    for (a, c) in ((-6.6, -3.4), (-3.2, -0.2), (0.0, 2.2), (5.0, 7.0)):
        B.shell("coque", Mm["blindage"], F, a, c, 7.3, 9.7, 0.0, 0.05)
    B.shell("coque", Mm["accent"], F, -6.5, 4.0, 2.0, 2.55, 0.0, 0.03)
    B.shell("coque", Mm["accent"], F, -6.5, 4.0, _mirror_u(2.55), _mirror_u(2.0), 0.0, 0.03)
    B.shell("coque", Mm["blindage"], F, -5.5, 1.0, 4.2, 4.8, 0.0, 0.04)
    B.shell("coque", Mm["marquage"], F, 4.7, 4.85, 7.2, 9.8, 0.05, 0.012)
    # Aile principale épaisse portant les nacelles
    wpts = [(1.1, -6.9), (4.7, -6.4), (4.9, -5.6), (1.1, -2.4)]
    Mr, Ml = _wing_pair(S, wpts, 0.26, 0.1, -0.1, -3, Mm["coque"])
    ppts = [(1.2, -6.5), (4.2, -6.1), (4.3, -5.7), (1.2, -3.2)]
    for M, pts in ((Mr, ppts), (Ml, _mirror_pts(ppts))):
        B.slab("coque", Mm["blindage"], pts, 0.03, M @ Matrix.Translation((0, 0, 0.12)), taper=0.97)
    for M, sx in ((Mr, 1), (Ml, -1)):
        _flap(S, M, [(sx * 2.8, -6.55), (sx * 4.3, -6.35), (sx * 4.3, -6.0), (sx * 2.8, -6.1)])
        _missiles(S, M, [sx * 3.3, sx * 4.1], -4.6, 0.1, 1.9)
        tip = M @ Vector((sx * 4.85, -6.0, 0))
        S.light(tip + Vector((sx * 0.05, 0, 0.06)), "vert" if sx > 0 else "rouge")
        # Nacelle
        cx = sx * 2.15
        N = [Sec(-7.7, 0.5, 0.5, 0.05, x=cx, t=0.55, b=0.55, ct=0.45, cb=0.45),
             Sec(-6.0, 0.6, 0.58, 0.08, x=cx, t=0.55, b=0.55, ct=0.45, cb=0.45),
             Sec(-2.0, 0.55, 0.52, 0.08, x=cx, t=0.55, b=0.55, ct=0.45, cb=0.45),
             Sec(-1.0, 0.44, 0.42, 0.06, x=cx, t=0.55, b=0.55, ct=0.45, cb=0.45)]
        B.loft("coque", Mm["coque"], N)
        B.shell("coque", Mm["blindage"], N, -6.8, -2.2, 7.2, 9.8, 0.0, 0.04)
        B.shell("coque", Mm["accent"], N, -7.4, -7.0, 0, 8, 0.0, 0.03)
        B.box("coque", Mm["sombre"], Matrix.Translation((cx, -0.95, 0.06)), (0.7, 0.14, 0.62))
        S.engine(Vector((cx, -7.75, 0.05)), 0.44)
        fM = Matrix.Translation((cx, 0, 0.55)) @ Matrix.Rotation(math.radians(-90 + sx * 10), 4, "Y")
        _fin(S, [(0.0, -7.6), (0.0, -5.3), (1.3, -7.0), (1.4, -7.8)], fM, 0.1, Mm["coque"])
        B.slab("coque", Mm["accent"], [(1.05, -7.7), (1.05, -6.9), (1.32, -7.05), (1.38, -7.75)], 0.11, fM)
        S.light(fM @ Vector((1.38, -7.75, 0)), "blanc")
        S.scatter(N, -6.8, -2.0, 2.0, 2.6, 4, 0.18, 0.35, seed=40 + sx, sym=False, sink=0.04,
                  kinds=("rcs", "events", "tuyaux"))
        _gun(S, (sx * 1.05, 2.0, -0.35), (sx * 1.0, 6.2, -0.35), 0.07)
    S.engine(Vector((0, -7.45, 0.0)), 0.3)
    _cockpit(S, 1.6, 4.9, 0.84, 0.5, 0.4, "rond")
    S.turret_on(F, -2.0, 0.5, size=0.42, barrels=2)
    S.scatter(F, -6.8, -2.8, 7.5, 8.1, 14, 0.2, 0.45, inflate=0.05, seed=31, sink=0.06)
    S.scatter(F, -6.0, 2.0, 4.1, 4.9, 10, 0.2, 0.45, seed=32, sym=False, sink=0.05)
    S.greeble(frame_mat(Vector((0.4, -4.8, 0.86)), Vector((0, 0, 1))), 0.45, random.Random(7), "antenne")
    S.greeble(frame_mat(Vector((-0.4, 0.8, 0.9)), Vector((0, 0, 1))), 0.5, random.Random(8), "dome")


def build_intercepteur_joueur(S):
    Mm, B = S.M, S.B
    kw = dict(t=0.55, b=0.6, ct=0.45, cb=0.4)
    F = [Sec(-6.6, 0.58, 0.5, 0.0, **kw), Sec(-5.0, 0.66, 0.55, 0.02, **kw), Sec(-1.0, 0.58, 0.5, 0.05, **kw),
         Sec(2.5, 0.4, 0.4, 0.03, **kw), Sec(5.5, 0.15, 0.14, -0.05, **kw), Sec(7.0, 0.02, 0.02, -0.08, **kw)]
    B.loft("coque", Mm["coque"], F)
    for (a, c) in ((-5.8, -3.6), (-3.4, -1.0), (-0.8, 1.0), (3.8, 5.8)):
        B.shell("coque", Mm["blindage"], F, a, c, 7.2, 9.8, 0.0, 0.035)
    B.shell("coque", Mm["accent"], F, -6.0, 5.0, 3.6, 4.0, 0.0, 0.025)
    B.shell("coque", Mm["accent"], F, -6.0, 5.0, _mirror_u(4.0), _mirror_u(3.6), 0.0, 0.025)
    B.shell("coque", Mm["accent"], F, 3.5, 3.7, 7.0, 10.0, 0.035, 0.01)
    # Épine dorsale (carénage)
    D = [Sec(-6.4, 0.18, 0.12, 0.55, t=0.4, b=1.0, ct=0.6, cb=0.1), Sec(-3.0, 0.22, 0.16, 0.6, t=0.4, b=1.0, ct=0.6, cb=0.1),
         Sec(0.6, 0.16, 0.1, 0.56, t=0.4, b=1.0, ct=0.6, cb=0.1)]
    B.loft("coque", Mm["blindage"], D)
    # Ailes très en flèche, à l'arrière, avec dérives en bout
    wpts = [(0.5, -6.2), (3.4, -6.45), (3.55, -5.9), (0.5, -2.0)]
    Mr, Ml = _wing_pair(S, wpts, 0.13, 0.05, -0.05, 2, Mm["coque"])
    ppts = [(0.6, -5.9), (2.8, -6.1), (2.9, -5.8), (0.6, -3.2)]
    for M, sx in ((Mr, 1), (Ml, -1)):
        pts = ppts if sx > 0 else _mirror_pts(ppts)
        B.slab("coque", Mm["blindage"], pts, 0.025, M @ Matrix.Translation((0, 0, 0.06)), taper=0.97)
        _flap(S, M, [(sx * 1.0, -6.3), (sx * 2.6, -6.4), (sx * 2.6, -6.1), (sx * 1.0, -5.95)], th=0.035)
        tip = M @ Vector((sx * 3.45, 0, 0))
        fM = Matrix.Translation(tip) @ Matrix.Rotation(math.radians(-90 - sx * 8), 4, "Y")
        _fin(S, [(-0.4, -6.6), (-0.4, -5.6), (0.9, -6.4), (0.95, -6.9)], fM, 0.06, Mm["coque"])
        B.slab("coque", Mm["accent"], [(0.55, -6.75), (0.55, -6.2), (0.88, -6.4), (0.93, -6.85)], 0.07, fM)
        S.light(fM @ Vector((0.95, -6.85, 0)), "vert" if sx > 0 else "rouge")
        # Canards
        cpts = [(0.3, 2.5), (1.15, 2.0), (1.2, 2.25), (0.3, 3.3)]
        B.wing("coque", Mm["blindage"], cpts if sx > 0 else _mirror_pts(cpts), 0.06, 0.03, Matrix.Translation((0, 0, 0.0)))
        # Petites nacelles latérales
        cx = sx * 0.72
        N = [Sec(-6.7, 0.2, 0.2, -0.1, x=cx, t=0.55, b=0.55, ct=0.45, cb=0.45),
             Sec(-5.6, 0.24, 0.24, -0.1, x=cx, t=0.55, b=0.55, ct=0.45, cb=0.45),
             Sec(-3.4, 0.18, 0.18, -0.08, x=cx, t=0.55, b=0.55, ct=0.45, cb=0.45)]
        B.loft("coque", Mm["meca"], N)
        S.engine(Vector((cx, -6.72, -0.1)), 0.17)
        _gun(S, (sx * 0.5, -1.5, -0.15), (sx * 0.45, 4.0, -0.15), 0.045)
    S.engine(Vector((0, -6.65, 0.0)), 0.42)
    _cockpit(S, 1.0, 3.6, 0.42, 0.3, 0.27, "rond")
    S.scatter(F, -6.0, -1.5, 7.6, 8.0, 8, 0.14, 0.3, inflate=0.035, seed=21, sink=0.04)
    S.scatter(F, -5.0, 1.0, 2.0, 2.4, 5, 0.14, 0.26, seed=22, kinds=("rcs", "trappe", "events"), sink=0.03)
    S.light(Vector((0, -6.4, 0.66)), "blanc")


def build_super_chasseur_ennemi(S):
    Mm, B = S.M, S.B
    kw = dict(t=0.14, b=0.35, ct=0.8, cb=0.6)
    F = [Sec(-7.4, 1.3, 0.45, 0.0, **kw), Sec(-5.5, 1.7, 0.6, 0.03, **kw), Sec(0.0, 1.5, 0.66, 0.06, **kw),
         Sec(3.2, 0.95, 0.5, 0.04, **kw), Sec(5.8, 0.3, 0.2, -0.04, **kw), Sec(6.8, 0.06, 0.05, -0.06, **kw)]
    B.loft("coque", Mm["coque"], F)
    # Blindage empilé (deux couches)
    for (a, c) in ((-6.6, -3.0), (-2.8, 0.6), (0.8, 3.4)):
        B.shell("coque", Mm["blindage"], F, a, c, 6.9, 10.1, 0.0, 0.05)
        B.shell("coque", Mm["blindage"], F, a + 0.4, c - 0.4, 7.4, 9.6, 0.05, 0.04)
    B.shell("coque", Mm["accent"], F, -6.0, 2.8, 7.92, 8.08, 0.09, 0.02)
    for sx in (-1, 1):
        P = [Sec(-4.5, 0.3, 0.3, -0.08, x=sx * 1.5, t=0.1, b=0.3, ct=0.8, cb=0.6),
             Sec(-2.0, 0.42, 0.38, -0.06, x=sx * 1.65, t=0.1, b=0.3, ct=0.8, cb=0.6),
             Sec(4.0, 0.36, 0.33, -0.06, x=sx * 1.55, t=0.1, b=0.3, ct=0.8, cb=0.6),
             Sec(6.6, 0.16, 0.16, -0.1, x=sx * 1.3, t=0.1, b=0.3, ct=0.8, cb=0.6),
             Sec(7.4, 0.04, 0.04, -0.12, x=sx * 1.2, t=0.1, b=0.3, ct=0.8, cb=0.6)]
        B.loft("coque", Mm["coque"], P)
        B.shell("coque", Mm["accent"], P, -1.5, 5.8, 7.2, 9.8, 0.0, 0.035)
        B.shell("coque", Mm["blindage"], P, -4.2, -1.7, 6.9, 10.1, 0.0, 0.035)
        _gun(S, (sx * 1.62, 2.5, -0.4), (sx * 1.4, 7.4, -0.4), 0.08)
        _gun(S, (sx * 1.75, 0.5, -0.25), (sx * 1.65, 5.8, -0.3), 0.05)
    wpts = [(1.5, -6.9), (5.0, -4.6), (4.9, -3.8), (1.5, -3.5)]
    Mr, Ml = _wing_pair(S, wpts, 0.22, 0.08, -0.1, -26, Mm["coque"])
    spts = [(2.0, -6.2), (4.6, -4.5), (4.6, -4.15), (2.0, -5.7)]
    bpts = [(0.0, -4.9), (0.0, -3.5), (-1.2, -4.4), (-1.3, -5.1)]
    for M, sx in ((Mr, 1), (Ml, -1)):
        B.slab("coque", Mm["accent"], spts if sx > 0 else _mirror_pts(spts), 0.02, M @ Matrix.Translation((0, 0, 0.1)), taper=0.97)
        _flap(S, M, [(sx * 1.8, -6.85), (sx * 3.2, -5.9), (sx * 3.3, -5.6), (sx * 1.8, -6.5)])
        _missiles(S, M, [sx * 2.6, sx * 3.5], -4.2, 0.11, 1.8, angular=True)
        Mt = M @ Matrix.Translation((sx * 4.95, 0, 0)) @ Matrix.Rotation(math.radians(-90), 4, "Y")
        _fin(S, bpts, Mt, 0.08, Mm["blindage"])
        S.light(M @ Vector((sx * 4.95, -3.9, 0.06)), "vert" if sx > 0 else "rouge")
    M = Matrix.Translation((0, 0, 0.55)) @ Matrix.Rotation(math.radians(-90), 4, "Y")
    _fin(S, [(0.0, -7.3), (0.0, -3.6), (1.4, -6.6), (1.6, -7.6)], M, 0.1, Mm["coque"])
    B.slab("coque", Mm["accent"], [(0.9, -7.4), (0.9, -6.2), (1.4, -6.65), (1.58, -7.55)], 0.11, M)
    S.light(M @ Vector((1.55, -7.5, 0)), "blanc")
    B.box("coque", Mm["sombre"], Matrix.Translation((0, -7.3, 0.0)), (2.4, 0.3, 0.6))
    for sx in (-1, 1):
        S.engine(Vector((sx * 0.62, -7.45, 0.0)), 0.5, rect=(0.48, 0.2))
    S.engine(Vector((0, -7.1, -0.38)), 0.2, rect=(0.3, 0.08))
    _cockpit(S, 1.4, 4.2, 0.66, 0.42, 0.3, "angle")
    S.turret_on(F, -2.4, 0.5, size=0.45, barrels=2, inflate=0.09)
    S.scatter(F, -6.8, -3.4, 7.2, 8.0, 12, 0.2, 0.45, inflate=0.09, seed=51, sink=0.06)
    S.scatter(F, -6.0, 2.5, 4.2, 4.8, 10, 0.22, 0.45, seed=52, sym=False, sink=0.06)


def build_intercepteur_ennemi(S):
    Mm, B = S.M, S.B
    kw = dict(t=0.1, b=0.2, ct=0.85, cb=0.7)
    F = [Sec(-6.6, 0.8, 0.28, 0.0, **kw), Sec(-4.0, 1.0, 0.34, 0.02, **kw), Sec(0.0, 0.72, 0.32, 0.03, **kw),
         Sec(4.0, 0.34, 0.2, 0.0, **kw), Sec(7.0, 0.02, 0.02, -0.02, **kw)]
    B.loft("coque", Mm["coque"], F)
    for (a, c) in ((-6.0, -2.6), (-2.4, 0.8), (2.6, 5.4)):
        B.shell("coque", Mm["blindage"], F, a, c, 6.8, 10.2, 0.0, 0.035)
    B.shell("coque", Mm["accent"], F, -5.5, 6.2, 7.93, 8.07, 0.035, 0.015)
    B.shell("coque", Mm["accent"], F, -3.0, 3.0, 2.0, 2.6, 0.0, 0.025)
    B.shell("coque", Mm["accent"], F, -3.0, 3.0, _mirror_u(2.6), _mirror_u(2.0), 0.0, 0.025)
    # Ailes en mouette inversée
    ipts = [(0.6, -6.1), (1.9, -5.5), (1.9, -3.7), (0.6, -2.8)]
    a_in = math.radians(25)
    for sx in (-1, 1):
        Mi = Matrix.Translation((0, 0, -0.02)) @ Matrix.Rotation(sx * a_in, 4, "Y")
        B.wing("coque", Mm["coque"], ipts if sx > 0 else _mirror_pts(ipts), 0.14, 0.11, Mi)
        j = Mi @ Vector((sx * 1.88, 0, 0))
        Mo = Matrix.Translation(j) @ Matrix.Rotation(-sx * math.radians(12), 4, "Y")
        opts = [(0.0, -5.5), (2.5, -4.9), (2.5, -4.3), (0.0, -3.7)]
        B.wing("coque", Mm["coque"], opts if sx > 0 else _mirror_pts(opts), 0.11, 0.05, Mo, root_x=0.0)
        B.slab("coque", Mm["accent"], [(sx * 1.6, -5.3), (sx * 2.4, -4.9), (sx * 2.4, -4.6), (sx * 1.6, -4.95)][::sx], 0.02,
               Mo @ Matrix.Translation((0, 0, 0.05)))
        B.cyl("coque", Mm["meca"], j + Vector((0, -5.9, 0)), j + Vector((0, -3.3, 0)), 0.14, seg=8)
        _gun(S, j + Vector((0, -3.3, 0)), j + Vector((0, -0.6, 0)), 0.05)
        S.light(Mo @ Vector((sx * 2.5, -4.4, 0.04)), "vert" if sx > 0 else "rouge")
        _flap(S, Mi, [(sx * 0.8, -6.0), (sx * 1.8, -5.5), (sx * 1.8, -5.2), (sx * 0.8, -5.6)], th=0.04)
    M = Matrix.Translation((0, 0, 0.3)) @ Matrix.Rotation(math.radians(-90), 4, "Y")
    _fin(S, [(0.0, -6.4), (0.0, -3.4), (1.0, -5.8), (1.2, -6.8)], M, 0.07, Mm["coque"])
    B.slab("coque", Mm["accent"], [(0.7, -6.6), (0.7, -5.6), (1.0, -5.85), (1.18, -6.75)], 0.08, M)
    S.light(M @ Vector((1.15, -6.7, 0)), "blanc")
    B.box("coque", Mm["sombre"], Matrix.Translation((0, -6.5, 0.0)), (1.4, 0.3, 0.38))
    S.engine(Vector((0, -6.65, 0.0)), 0.55, rect=(0.55, 0.15))
    for sx in (-1, 1):
        S.engine(Vector((sx * 0.85, -6.35, -0.05)), 0.15, rect=(0.14, 0.08))
    _cockpit(S, 0.6, 3.0, 0.34, 0.3, 0.22, "angle")
    S.scatter(F, -6.0, -1.0, 7.2, 8.0, 8, 0.14, 0.3, inflate=0.035, seed=61, sink=0.04)
    S.scatter(F, -5.0, 2.0, 4.2, 4.8, 6, 0.18, 0.35, seed=62, sym=False, sink=0.05)



# =====================================================================================
# Vaisseaux de ligne : outils communs
# =====================================================================================

def _plates(S, secs, y0, y1, u0, u1, d, th, mat, seg=None, gap=None, sym=True, seed=0, jag=0.0, skip=0.0, alt=None, alt_p=0.0):
    """Rangée de plaques de blindage le long de Y (longueurs aléatoires, joints creux entre elles).
    jag : décalage aléatoire des bords en u (blindage « en dents de scie »)."""
    rng = random.Random(seed)
    seg = seg or S.L * 0.07
    gap = gap or S.L * 0.004
    y = y0
    while y < y1 - gap:
        ln = seg * rng.uniform(0.6, 1.4)
        ya, yb = y, min(y1, y + ln)
        if rng.random() >= skip and yb - ya > gap * 2:
            a = u0 + rng.uniform(0, jag)
            b = u1 - rng.uniform(0, jag)
            m = alt if (alt is not None and rng.random() < alt_p) else mat
            S.B.shell("coque", m, secs, ya, yb - gap, a, b, d, th)
            if sym:
                S.B.shell("coque", m, secs, ya, yb - gap, _mirror_u(b), _mirror_u(a), d, th)
        y = yb


def _hangar(S, secs, y0, y1, u, hgt, depth, sym=True):
    """Baie de hangar sur le flanc : ouverture sombre, encadrement, éclairage intérieur, balisage."""
    Mm, B = S.M, S.B
    for uu in ((u, _mirror_u(u)) if sym else (u,)):
        p0, n, t = surf(secs, y0, uu)
        p1, _, _ = surf(secs, y1, uu)
        c = (p0 + p1) / 2
        ln = (p1 - p0).length
        M = frame_mat(c, n, t)
        B.box("details", Mm["interieur"], M @ Matrix.Translation((0, 0, -depth / 2 + hgt * 0.05)), (hgt, ln, depth))
        fr = hgt * 0.12
        for sx in (-1, 1):
            B.box("details", Mm["blindage"], M @ Matrix.Translation((sx * (hgt / 2 + fr / 2), 0, fr * 0.3)), (fr, ln + fr * 2, fr * 1.6))
        for sy in (-1, 1):
            B.box("details", Mm["blindage"], M @ Matrix.Translation((0, sy * (ln / 2 + fr / 2), fr * 0.3)), (hgt + fr * 2, fr, fr * 1.6))
        B.box("lum", Mm["feu_faction"], M @ Matrix.Translation((hgt * 0.46, 0, -fr)), (hgt * 0.03, ln * 0.96, fr * 0.3))
        B.box("lum", Mm["hublots"], M @ Matrix.Translation((0, 0, -depth * 0.9)), (hgt * 0.9, ln * 0.9, hgt * 0.02))
        n_l = max(4, int(ln / (hgt * 0.5)))
        for i in range(n_l):
            yy = -ln / 2 + ln * (i + 0.5) / n_l
            B.box("lum", Mm["feu_blanc"], M @ Matrix.Translation((-hgt * 0.44, yy, -fr * 0.5)), (hgt * 0.04, hgt * 0.04, hgt * 0.04))


def _dish(S, M, r, key="details"):
    """Antenne parabolique sur mât."""
    Mm, B = S.M, S.B
    B.cyl(key, Mm["meca"], M @ Vector((0, 0, -r * 0.2)), M @ Vector((0, 0, r * 0.9)), r * 0.08, seg=8)
    Md = M @ Matrix.Translation((0, 0, r * 1.0)) @ Matrix.Rotation(math.radians(-60), 4, "X")
    B.lathe(key, Mm["blindage"], [(r * 0.05, 0.0), (r * 0.5, -r * 0.06), (r, -r * 0.25), (r * 0.96, -r * 0.27),
                                  (r * 0.48, -r * 0.1), (r * 0.03, -r * 0.03)], seg=24, M=Md)
    B.cyl(key, Mm["meca"], Md @ Vector((0, 0, 0)), Md @ Vector((0, -r * 0.6, 0)), r * 0.03, seg=6)


def _radiator(S, p, side, ln, wd, n=8):
    """Panneau radiateur déployé sur le flanc (side = +1 droite / -1 gauche)."""
    Mm, B = S.M, S.B
    M = Matrix.Translation(p)
    B.box("details", Mm["meca"], M @ Matrix.Translation((side * wd / 2, 0, 0)), (wd, ln, wd * 0.03))
    for i in range(n):
        y = -ln / 2 + ln * (i + 0.5) / n
        B.box("details", Mm["sombre"], M @ Matrix.Translation((side * wd / 2, y, 0)), (wd * 1.02, ln / n * 0.18, wd * 0.07))
    B.box("details", Mm["sombre"], M @ Matrix.Translation((side * wd * 0.02, 0, 0)), (wd * 0.08, ln * 1.04, wd * 0.12))


def _engine_grid(S, y, pts, r, rect=None, plume_len=None):
    for (x, z) in pts:
        S.engine(Vector((x, y, z)), r, rect=rect, plume_len=plume_len)


def _detail_pass(S, secs, y0, y1, zones, dens, seed, inflate=0.0, sizes=None, kinds=None):
    """Plusieurs zones (u0, u1, poids, sym) de détails ; dens = nombre de détails pour 100 m²·(L/100)."""
    L = S.L
    smin, smax = sizes or (max(0.5, L * 0.003), L * 0.009)
    k = min(1.0, (L / 150.0) ** 0.6)  # les petits vaisseaux ont moins de détails
    for i, (u0, u1, w, sym) in enumerate(zones):
        n = int(dens * w * k)
        if n > 0:
            S.scatter(secs, y0, y1, u0, u1, n, smin, smax, inflate=inflate, sym=sym, seed=seed + i * 13, sink=smax * 0.1,
                      kinds=kinds)


def _windows_rows(S, secs, y0, y1, us, th=None, sym=True):
    for u in us:
        S.windows(secs, y0, y1, u - 0.012, u + 0.012, 0.0, sym=sym, th=th or S.L * 0.0015)


def _nav_lights(S, secs, y, u_side=2.5, top=None, tail=None):
    pr, _, _ = surf(secs, y, u_side)
    pl, _, _ = surf(secs, y, _mirror_u(u_side))
    S.light(pr + Vector((S.L * 0.003, 0, 0)), "vert")
    S.light(pl - Vector((S.L * 0.003, 0, 0)), "rouge")
    if top is not None:
        S.light(top, "blanc")
    if tail is not None:
        S.light(tail, "blanc")


def _running_lights(S, secs, y0, y1, u, n, sym=True):
    for i in range(n):
        y = y0 + (y1 - y0) * i / max(1, n - 1)
        for uu in ((u, _mirror_u(u)) if sym else (u,)):
            p, nn, _ = surf(secs, y, uu)
            S.B.ico("lum", S.M["feu_faction"], p + nn * S.L * 0.0008, S.L * 0.001, sub=1)


def _side_pods(S, x, z, y0, y1, r, rect=False, pylon_x=None, n_eng=1):
    """Nacelles moteurs latérales sur pylônes (paire symétrique)."""
    L, Mm, B = S.L, S.M, S.B
    kw = dict(t=0.6, b=0.6, ct=0.4, cb=0.4) if not rect else dict(t=0.15, b=0.3, ct=0.8, cb=0.6)
    for sx in (-1, 1):
        cx = sx * x
        N = [Sec(y0, r * 0.9, r * 0.9, z, x=cx, **kw), Sec(y0 + (y1 - y0) * 0.12, r * 1.1, r, z, x=cx, **kw),
             Sec(y1 - (y1 - y0) * 0.25, r, r * 0.95, z, x=cx, **kw), Sec(y1, r * 0.55, r * 0.5, z, x=cx, **kw)]
        B.loft("coque", Mm["coque"], N)
        _plates(S, N, y0 + (y1 - y0) * 0.1, y1 - (y1 - y0) * 0.2, 7.2, 9.8, 0.0, r * 0.05, Mm["blindage"], sym=False,
                seed=int(80 + sx), seg=(y1 - y0) * 0.3, gap=(y1 - y0) * 0.015)
        B.shell("coque", Mm["accent"], N, y1 - (y1 - y0) * 0.24, y1 - (y1 - y0) * 0.2, 0, 8, 0.0, r * 0.05)
        px = pylon_x if pylon_x is not None else x * 0.5
        pts = [(px * 0.6, y0 + (y1 - y0) * 0.2), (px * 0.6, y0 + (y1 - y0) * 0.7), (x, y0 + (y1 - y0) * 0.6), (x, y0 + (y1 - y0) * 0.15)]
        B.slab("coque", Mm["coque"], pts if sx > 0 else _mirror_pts(pts), r * 0.35, Matrix.Translation((0, 0, z)))
        S.scatter(N, y0, y1, 3.2, 4.8, int(12 + S.L * 0.05), r * 0.15, r * 0.4, sym=False, seed=90 + sx, sink=r * 0.04)
        if rect:
            for k in range(n_eng):
                zz = z + (k - (n_eng - 1) / 2) * r * 0.9
                S.engine(Vector((cx, y0 - r * 0.05, zz)), r * 0.6, rect=(r * 0.75, r * 0.32 / max(1, n_eng * 0.6)))
        else:
            S.engine(Vector((cx, y0 - r * 0.05, z)), r * 0.8)


# =====================================================================================
# Langage « joueur » : coque étagée élégante, blindage blanc segmenté, tuyères rondes
# =====================================================================================

CAP_J = {
    "destroyer": dict(W=1.0, H=1.0, deck=(-0.38, 0.18), tower=-0.26, tower_h=0.06, fc=True, pods=None, ts=1.0,
                      tur=[("D", 0.12, "haut", 3.6), ("D", 0.0, "haut", 3.6), ("F", 0.32, "haut", 3.0), ("D", -0.33, "haut", 3.2),
                           ("F", 0.2, "bas", 3.0), ("F", -0.05, "bas", 3.0)],
                      eng=[(-0.05, 0.022, 0.024), (0.05, 0.022, 0.024), (-0.05, -0.024, 0.024), (0.05, -0.024, 0.024),
                           (0.0, 0.0, 0.03)],
                      rad=(-0.33, 0.14), hangar=(-0.12, 0.02), sponson=False, outrig=False, spinal=False, win=4, dens=1.8),
}
# Destroyer lourd = le même modèle que le destroyer, avec une petite modification : sponsons armés sur les flancs,
# canon axial dans la proue, ceinture de surblindage et une tourelle ventrale de plus.
CAP_J["destroyer_lourd"] = dict(CAP_J["destroyer"], tur=CAP_J["destroyer"]["tur"] + [("F", -0.25, "bas", 3.0)],
                                sponson=True, spinal=True, armor=True, win=5)


def _cap_joueur(S):
    c = CAP_J[S.kind]
    L, Mm, B = S.L, S.M, S.B
    W, H = c["W"], c["H"]
    rng = random.Random(len(S.kind) * 31)

    def sec(yf, wf, hf, zf=0.0, xf=0.0, **kw):
        return Sec(yf * L, wf * L * W, hf * L * H, zf * L * H, x=xf * L, **kw)
    kw = dict(t=0.72, b=0.62, ct=0.34, cb=0.4)
    th = L * 0.0028
    F = [sec(-0.5, 0.078, 0.056, **kw), sec(-0.44, 0.088, 0.062, **kw), sec(-0.2, 0.092, 0.066, **kw), sec(0.1, 0.088, 0.063, **kw),
         sec(0.3, 0.068, 0.05, -0.004, **kw), sec(0.44, 0.036, 0.032, -0.01, **kw), sec(0.5, 0.014, 0.014, -0.014, **kw)]
    B.loft("coque", Mm["coque"], F)
    top = 0.066 * L * H
    # Pont supérieur (superstructure étagée)
    d0, d1 = c["deck"]
    kd = dict(t=0.75, b=1.0, ct=0.45, cb=0.05)
    zd = (0.062 + 0.012) * H
    D = [sec(d0, 0.05, 0.016, zd - 0.002, **kd), sec(d0 + 0.03, 0.058, 0.02, zd, **kd), sec(d1 - 0.08, 0.055, 0.02, zd, **kd),
         sec(d1, 0.02, 0.008, zd - 0.01, **kd)]
    B.loft("coque", Mm["coque"], D)
    # Quille ventrale (coque inférieure étagée) et gaillard avant surélevé
    zk = -0.062 * H
    kk = dict(t=1.0, b=0.7, ct=0.05, cb=0.45)
    K = [sec(-0.42, 0.05, 0.014, zk, **kk), sec(-0.38, 0.06, 0.02, zk - 0.004, **kk), sec(0.2, 0.055, 0.02, zk - 0.004, **kk),
         sec(0.32, 0.03, 0.012, zk + 0.004, **kk)]
    B.loft("coque", Mm["coque"], K)
    _plates(S, K, -0.37 * L, 0.24 * L, 3.2, 5.8, 0.0, L * 0.002, Mm["accent"], sym=False, seed=15, skip=0.4)
    if c.get("tier2"):
        z2 = zd + 0.02 * H + 0.012 * H
        T2_ = [sec(-0.36, 0.03, 0.01, z2 - 0.002, **kd), sec(-0.33, 0.04, 0.013, z2, **kd), sec(-0.06, 0.036, 0.013, z2, **kd),
               sec(0.0, 0.012, 0.006, z2 - 0.006, **kd)]
        B.loft("coque", Mm["coque"], T2_)
        _plates(S, T2_, -0.35 * L, -0.02 * L, 7.3, 9.7, 0.0, th * 0.8, Mm["blindage"], sym=False, seed=18, seg=L * 0.04)
        _plates(S, T2_, -0.34 * L, -0.04 * L, 1.2, 2.6, 0.0, th * 0.8, Mm["accent"], seed=19, seg=L * 0.04, skip=0.3)
        _windows_rows(S, T2_, -0.33 * L, -0.05 * L, [2.4, 2.6])
        S.turret_on(T2_, -0.12 * L, 0.5, size=7.0, inflate=th)
        _detail_pass(S, T2_, -0.34 * L, -0.03 * L, [(1.0, 2.0, 0.3, True)], c["dens"] * 220, 480)
    if c["pods"]:
        px, pz, pr = c["pods"]
        _side_pods(S, px * L * W, pz * L, -0.46 * L, -0.1 * L, pr * L, pylon_x=0.08 * L * W)
    zf = (0.06 + 0.008) * H
    kf = dict(t=0.7, b=1.0, ct=0.5, cb=0.05)
    if not c["fc"]:
        kf = None
    if kf:
        FC = [sec(0.2, 0.034, 0.008, zf - 0.002, **kf), sec(0.24, 0.044, 0.012, zf, **kf), sec(0.36, 0.034, 0.01, zf - 0.005, **kf),
              sec(0.41, 0.016, 0.005, zf - 0.01, **kf)]
        B.loft("coque", Mm["coque"], FC)
        _plates(S, FC, 0.205 * L, 0.4 * L, 7.2, 9.8, 0.0, L * 0.0015, Mm["blindage"], sym=False, seed=17, seg=L * 0.04)
        B.shell("coque", Mm["accent"], FC, 0.24 * L, 0.34 * L, 1.4, 2.0, 0.0, L * 0.0015)
        B.shell("coque", Mm["accent"], FC, 0.24 * L, 0.34 * L, _mirror_u(2.0), _mirror_u(1.4), 0.0, L * 0.0015)
        _detail_pass(S, FC, 0.22 * L, 0.38 * L, [(1.0, 2.0, 0.15, True)], c["dens"] * 220, 470)
    # Bloc moteurs arrière
    E = [sec(-0.505, 0.084, 0.062, **kw), sec(-0.43, 0.094, 0.068, **kw), sec(-0.4, 0.09, 0.066, **kw)]
    B.loft("coque", Mm["sombre"], E)
    _plates(S, E, -0.5 * L, -0.405 * L, 7.2, 9.8, 0.0, L * 0.003, Mm["blindage"], seg=L * 0.05, sym=False, seed=3)
    _plates(S, E, -0.5 * L, -0.405 * L, 1.3, 2.7, 0.0, L * 0.003, Mm["accent"], seg=L * 0.05, seed=4)
    # Blindage segmenté (dessus, flancs hauts, flancs bas)
    th = L * 0.0028
    _plates(S, F, -0.4 * L, 0.46 * L, 7.25, 9.75, 0.0, th, Mm["blindage"], sym=False, seed=10, alt=Mm["coque"], alt_p=0.25)
    _plates(S, F, -0.4 * L, 0.44 * L, 1.3, 2.35, 0.0, th, Mm["blindage"], seed=11, jag=0.2, alt=Mm["accent"], alt_p=0.15)
    _plates(S, F, -0.38 * L, 0.3 * L, 2.62, 3.6, 0.0, th * 0.8, Mm["coque"], seed=12, skip=0.25)
    _plates(S, F, -0.35 * L, 0.38 * L, 4.15, 4.85, 0.0, th, Mm["blindage"], sym=False, seed=13)
    _plates(S, D, d0 * L, d1 * L, 7.3, 9.7, 0.0, th * 0.8, Mm["blindage"], sym=False, seed=14, seg=L * 0.05)
    # Bandes de couleur (bleu de flotte) et marquages
    B.shell("coque", Mm["accent"], F, -0.38 * L, 0.42 * L, 2.4, 2.56, 0.0, th * 0.6)
    B.shell("coque", Mm["accent"], F, -0.38 * L, 0.42 * L, _mirror_u(2.56), _mirror_u(2.4), 0.0, th * 0.6)
    B.shell("coque", Mm["accent"], F, 0.36 * L, 0.4 * L, 7.1, 9.9, th, th * 0.5)
    B.shell("coque", Mm["marquage"], F, 0.405 * L, 0.412 * L, 7.1, 9.9, th, th * 0.5)
    # Version lourde : ceinture de surblindage sur le bas des flancs, avec un liseré de couleur
    if c.get("armor"):
        _plates(S, F, -0.36 * L, 0.34 * L, 2.86, 3.7, th, th * 1.4, Mm["blindage"], seed=40, seg=L * 0.06, gap=L * 0.005)
        B.shell("coque", Mm["accent"], F, -0.34 * L, 0.32 * L, 2.86, 2.92, th * 2.4, th * 0.5)
        B.shell("coque", Mm["accent"], F, -0.34 * L, 0.32 * L, _mirror_u(2.92), _mirror_u(2.86), th * 2.4, th * 0.5)
    # Tour de commandement
    ty, thh = c["tower"] * L, c["tower_h"] * L * c["ts"]
    zt = zd * L + 0.02 * L * H + (0.025 * L * H if c.get("tier2") else 0.0)
    thh *= 1.5
    T1 = [Sec(ty - 0.07 * L, 0.03 * L, thh * 0.3, zt + thh * 0.25, t=0.6, b=1.0, ct=0.5, cb=0.05),
          Sec(ty - 0.04 * L, 0.036 * L, thh * 0.36, zt + thh * 0.3, t=0.75, b=1.0, ct=0.4, cb=0.05),
          Sec(ty + 0.03 * L, 0.03 * L, thh * 0.36, zt + thh * 0.3, t=0.75, b=1.0, ct=0.4, cb=0.05),
          Sec(ty + 0.06 * L, 0.016 * L, thh * 0.22, zt + thh * 0.15, t=0.8, b=1.0, ct=0.6, cb=0.05)]
    B.loft("coque", Mm["coque"], T1)
    _plates(S, T1, ty - 0.06 * L, ty + 0.05 * L, 1.3, 2.7, 0.0, L * 0.0015, Mm["blindage"], seg=L * 0.03, seed=16)
    zb2 = zt + thh * 0.66 + thh * 0.16
    T2 = [Sec(ty - 0.05 * L, 0.04 * L, thh * 0.14, zb2, t=0.85, b=0.75, ct=0.3, cb=0.3),
          Sec(ty + 0.02 * L, 0.05 * L, thh * 0.18, zb2, t=0.8, b=0.7, ct=0.35, cb=0.35),
          Sec(ty + 0.045 * L, 0.036 * L, thh * 0.1, zb2 - thh * 0.04, t=0.8, b=0.7, ct=0.35, cb=0.35)]
    B.loft("coque", Mm["blindage"], T2)
    B.shell("lum", Mm["hublots"], T2, ty - 0.03 * L, ty + 0.043 * L, 2.25, 2.75, 0.0, L * 0.0008)
    B.shell("lum", Mm["hublots"], T2, ty - 0.03 * L, ty + 0.043 * L, 6.25, 6.75, 0.0, L * 0.0008)
    B.shell("lum", Mm["hublots"], T2, ty + 0.03 * L, ty + 0.043 * L, 2.25, 6.75, 0.0, L * 0.0008)
    B.shell("coque", Mm["accent"], T2, ty - 0.035 * L, ty + 0.03 * L, 7.4, 9.6, 0.0, L * 0.0015)
    mast = Vector((0, ty - 0.01 * L, zb2 + thh * 0.2))
    S.greeble(frame_mat(mast, Vector((0, 0, 1))), thh * 0.45, random.Random(1), "antenne")
    _dish(S, frame_mat(Vector((0.02 * L, ty - 0.025 * L, zb2 + thh * 0.18)), Vector((0, 0, 1))), thh * 0.22)
    S.greeble(frame_mat(Vector((-0.022 * L, ty - 0.02 * L, zb2 + thh * 0.18)), Vector((0, 0, 1))), thh * 0.35, random.Random(2), "dome")
    S.light(mast + Vector((0, 0, thh * 0.45 * 2.4)), "blanc")
    # Tourelles
    for (where, yf, side, size) in c["tur"]:
        secs = D if where == "D" else F
        u = 0.5 if side == "haut" else 4.5
        S.turret_on(secs, yf * L, u, size=size * (L / 150.0) ** 0.15 * 1.0, side=side, inflate=th)
    # Sponsons latéraux avec tourelles
    if c["sponson"]:
        for sx in (-1, 1):
            for yf in (0.1, -0.12) if S.kind != "amiral" else (0.18, 0.0, -0.18):
                cx = sx * (0.092 * W + 0.012) * L
                SP = [Sec(yf * L - 0.05 * L, 0.012 * L, 0.012 * L, 0.0, x=cx * 0.92, t=0.7, b=0.7, ct=0.4, cb=0.4),
                      Sec(yf * L - 0.03 * L, 0.018 * L, 0.018 * L, 0.0, x=cx, t=0.7, b=0.7, ct=0.4, cb=0.4),
                      Sec(yf * L + 0.03 * L, 0.018 * L, 0.018 * L, 0.0, x=cx, t=0.7, b=0.7, ct=0.4, cb=0.4),
                      Sec(yf * L + 0.05 * L, 0.01 * L, 0.01 * L, 0.0, x=cx * 0.92, t=0.7, b=0.7, ct=0.4, cb=0.4)]
                B.loft("coque", Mm["coque"], SP)
                B.shell("coque", Mm["blindage"], SP, yf * L - 0.04 * L, yf * L + 0.04 * L, 7.2, 9.8, 0.0, th)
                tsz = c["tur"][-1][3] * 0.8
                S.turret_on(SP, yf * L, 0.5, size=tsz, side="haut", inflate=th)
                S.turret_on(SP, yf * L, 4.5, size=tsz, side="bas")
    # Coques latérales (trimaran) reliées par des pylônes
    if c["outrig"]:
        for sx in (-1, 1):
            cx = sx * 0.17 * L
            O = [Sec(-0.36 * L, 0.02 * L, 0.02 * L, -0.01 * L, x=cx, t=0.7, b=0.6, ct=0.35, cb=0.4),
                 Sec(-0.3 * L, 0.028 * L, 0.026 * L, -0.01 * L, x=cx, t=0.7, b=0.6, ct=0.35, cb=0.4),
                 Sec(0.12 * L, 0.028 * L, 0.026 * L, -0.01 * L, x=cx, t=0.7, b=0.6, ct=0.35, cb=0.4),
                 Sec(0.22 * L, 0.012 * L, 0.012 * L, -0.012 * L, x=cx, t=0.7, b=0.6, ct=0.35, cb=0.4)]
            B.loft("coque", Mm["coque"], O)
            _plates(S, O, -0.33 * L, 0.18 * L, 7.2, 9.8, 0.0, th, Mm["blindage"], sym=False, seed=20 + sx)
            _plates(S, O, -0.3 * L, 0.15 * L, (1.4 if sx > 0 else 5.6), (2.6 if sx > 0 else 6.6), 0.0, th, Mm["accent"],
                    sym=False, seed=22 + sx, skip=0.3)
            for yf in (-0.22, 0.04):
                pts = [(0.0, yf * L - 0.05 * L), (0.0, yf * L + 0.05 * L), (abs(cx) - 0.06 * L, yf * L + 0.03 * L),
                       (abs(cx) - 0.06 * L, yf * L - 0.04 * L)]
                M = Matrix.Translation((sx * 0.08 * L, 0, -0.005 * L))
                B.slab("coque", Mm["coque"], pts if sx > 0 else _mirror_pts(pts), 0.012 * L, M)
            S.turret_on(O, 0.08 * L, 0.5, size=5.0, inflate=th)
            S.turret_on(O, -0.12 * L, 0.5, size=5.0, inflate=th)
            S.turret_on(O, -0.02 * L, 4.5, size=4.5, side="bas")
            for zz in (0.0,):
                S.engine(Vector((cx, -0.362 * L, zz - 0.01 * L)), 0.017 * L)
            _detail_pass(S, O, -0.33 * L, 0.18 * L, [(1.2, 2.8, 0.25, False), (5.2, 6.8, 0.25, False), (3.2, 5.8, 0.3, False)],
                         c["dens"] * 120, 300 + sx)
            _windows_rows(S, O, -0.3 * L, 0.15 * L, [2.3 if sx > 0 else 6.7, 2.55 if sx > 0 else 6.45], sym=False)
    # Canon axial (destroyers lourds, amiral) : bouche dans la proue
    if c["spinal"]:
        mz = Vector((0, 0.5 * L - 0.04 * L, -0.014 * L))
        B.cyl("details", Mm["sombre"], mz - Vector((0, 0.05 * L, 0)), mz + Vector((0, 0.045 * L, 0)), 0.016 * L, seg=24)
        B.cyl("details", Mm["meca"], mz + Vector((0, 0.035 * L, 0)), mz + Vector((0, 0.047 * L, 0)), 0.02 * L, seg=24)
        B.disc("lum", Mm["feu_faction"], Matrix.Translation(mz + Vector((0, 0.048 * L, 0))) @ Matrix.Rotation(math.pi, 4, "Z"),
               0.011 * L, seg=24)
        e = _empty("%s_canon_%d" % (S.name, S.n_can), S.root, loc=mz + Vector((0, 0.05 * L, 0)), rot=(-math.pi / 2, 0, 0),
                   size=0.02 * L, kind="SINGLE_ARROW", collection=S.col)
        e["tourelle"] = -1
        e["note"] = "canon axial fixe"
        S.n_can += 1
    # Radiateurs déployés
    if c["rad"]:
        y0, wd = c["rad"]
        for sx in (-1, 1):
            p, _, _ = surf(F, y0 * L, 2.5 if sx > 0 else 6.5)
            _radiator(S, p, sx, 0.1 * L, wd * L * 0.5, n=10)
    # Hangars
    if c["hangar"]:
        _hangar(S, F, c["hangar"][0] * L, c["hangar"][1] * L, 2.85, 0.018 * L * H * 1.6, 0.03 * L)
    # Moteurs
    _engine_grid(S, -0.508 * L, [(x * L * W, z * L * H) for (x, z, r) in c["eng"][:-1] or []], c["eng"][0][2] * L)
    if len(c["eng"]) % 2 == 1:
        x, z, r = c["eng"][-1]
        S.engine(Vector((x * L, -0.508 * L, z * L)), r * L)
    else:
        x, z, r = c["eng"][-1]
        S.engine(Vector((x * L * W, -0.508 * L, z * L * H)), r * L)
    # Hublots
    us = [2.12 + i * 0.075 for i in range(c["win"])]
    _windows_rows(S, F, -0.36 * L, 0.36 * L, us[:max(1, c["win"] // 2 + 1)])
    _windows_rows(S, F, -0.3 * L, 0.25 * L, [2.7, 2.8][: 1 + (c["win"] > 3)])
    _windows_rows(S, D, d0 * L + 0.04 * L, d1 * L - 0.06 * L, [2.4])
    # Détails : dessus, flancs, dessous, pont
    dens = c["dens"] * 220
    _detail_pass(S, F, -0.42 * L, 0.42 * L, [(7.4, 8.0, 0.12, True), (1.0, 1.35, 0.3, True), (2.35, 2.65, 0.35, True),
                                             (3.3, 4.0, 0.3, True), (4.0, 5.0, 0.3, False)], dens, 100, inflate=th)
    _detail_pass(S, D, d0 * L, d1 * L, [(7.5, 8.0, 0.2, True), (1.0, 2.0, 0.3, True)], dens, 200, inflate=th * 0.8)
    _detail_pass(S, F, -0.42 * L, 0.42 * L, [(1.0, 1.35, 0.6, True), (2.35, 2.65, 0.7, True), (3.0, 4.0, 0.5, True),
                                             (4.2, 4.8, 0.5, False)], dens, 400,
                 inflate=th, sizes=(max(0.3, L * 0.0012), L * 0.004))
    _detail_pass(S, K, -0.38 * L, 0.3 * L, [(2.0, 3.0, 0.35, True), (3.5, 5.5, 0.3, False)], dens, 450)
    _running_lights(S, F, -0.4 * L, 0.4 * L, 1.0, 5)
    _nav_lights(S, F, 0.0, 2.5, tail=Vector((0, -0.5 * L, 0.06 * L * H)))


for _k in CAP_J:
    globals()["build_%s_joueur" % _k] = _cap_joueur


# =====================================================================================
# Langage « ennemi » : lame à profil losange, proue fourchue, quille, tuyères rectangulaires
# =====================================================================================

CAP_E = {
    "destroyer": dict(W=1.05, H=1.0, prong=0.5, keel=1.0, blades=False, spire=-0.28, pods=None, bw=1.0,
                      tur=[(0.12, 1.5, 3.2), (-0.04, 1.5, 3.2), (-0.2, 1.5, 3.0), (-0.34, 1.5, 3.0)], vtur=[0.1, -0.15], ptur=True,
                      eng=dict(rows=2, cols=3, w=0.022, h=0.009), dens=1.8),
}
# Destroyer lourd = le même modèle que le destroyer, avec une petite modification : lames latérales armées
# (tourelles et tuyères) et une tourelle ventrale de plus.
CAP_E["destroyer_lourd"] = dict(CAP_E["destroyer"], blades=True, bw=1.2, vtur=CAP_E["destroyer"]["vtur"] + [-0.3])


def _cap_ennemi(S):
    c = CAP_E[S.kind]
    L, Mm, B = S.L, S.M, S.B
    W, H = c["W"], c["H"]

    def sec(yf, wf, hf, zf=0.0, xf=0.0, **kw):
        return Sec(yf * L, wf * L * W, hf * L * H, zf * L * H, x=xf * L, **kw)
    kw = dict(t=0.1, b=0.22, ct=0.82, cb=0.62)
    if c["prong"]:
        F = [sec(-0.5, 0.075, 0.036, **kw), sec(-0.43, 0.1, 0.048, **kw), sec(-0.12, 0.106, 0.052, **kw), sec(0.1, 0.09, 0.046, **kw),
             sec(0.22, 0.05, 0.034, -0.004, **kw), sec(0.26, 0.022, 0.022, -0.006, **kw)]
    else:
        F = [sec(-0.5, 0.075, 0.036, **kw), sec(-0.43, 0.1, 0.048, **kw), sec(-0.12, 0.106, 0.052, **kw), sec(0.15, 0.08, 0.044, **kw),
             sec(0.38, 0.04, 0.03, -0.006, **kw), sec(0.5, 0.004, 0.006, -0.012, **kw)]
    B.loft("coque", Mm["coque"], F)
    th = L * 0.003
    # Blindage en dents de scie, deux couches
    ye = 0.2 if c["prong"] else 0.44
    _plates(S, F, -0.44 * L, ye * L, 6.95, 10.05, 0.0, th, Mm["blindage"], sym=False, seed=50, seg=L * 0.06)
    _plates(S, F, -0.4 * L, (ye - 0.04) * L, 1.15, 2.3, 0.0, th, Mm["blindage"], seed=51, jag=0.35, seg=L * 0.05)
    if not c["prong"]:
        B.shell("coque", Mm["accent"], F, 0.0, 0.4 * L, 7.8, 8.2, th, th * 0.6)
        _plates(S, F, 0.0, 0.4 * L, 3.3, 4.6, 0.0, th, Mm["blindage"], seed=55, jag=0.3)
    _plates(S, F, -0.36 * L, 0.12 * L, 1.35, 2.1, th, th * 0.8, Mm["blindage"], seed=52, jag=0.3, seg=L * 0.04, skip=0.3)
    _plates(S, F, -0.42 * L, 0.18 * L, 3.2, 4.5, 0.0, th, Mm["blindage"], seed=53, jag=0.3, seg=L * 0.05)
    # Arête dorsale
    zr = 0.052 * L * H
    R = [Sec(-0.47 * L, 0.006 * L, 0.012 * L, zr * 0.9, t=0.15, b=1.0, ct=0.85, cb=0.05),
         Sec(-0.4 * L, 0.012 * L, 0.03 * L * H, zr + 0.008 * L, t=0.12, b=1.0, ct=0.85, cb=0.05),
         Sec(0.05 * L, 0.012 * L, 0.024 * L * H, zr + 0.006 * L, t=0.12, b=1.0, ct=0.85, cb=0.05),
         Sec(0.18 * L, 0.004 * L, 0.006 * L, zr * 0.7, t=0.15, b=1.0, ct=0.85, cb=0.05)]
    B.loft("coque", Mm["blindage"], R)
    B.shell("coque", Mm["accent"], R, -0.42 * L, 0.12 * L, 7.6, 8.4, 0.0, L * 0.0012)
    _plates(S, R, -0.44 * L, 0.14 * L, 1.2, 2.6, 0.0, L * 0.0012, Mm["coque"], seg=L * 0.04, seed=54, jag=0.3)
    # Proue fourchue (deux mâchoires)
    pe = c["prong"] or 0.0
    for sx in ((-1, 1) if pe else ()):
        x0 = sx * 0.055 * L * W
        P = [Sec(-0.05 * L, 0.03 * L, 0.03 * L, -0.004 * L, x=x0, **kw),
             Sec(0.1 * L, 0.036 * L, 0.034 * L, -0.004 * L, x=x0 * 1.05, **kw),
             Sec((pe - 0.12) * L, 0.026 * L, 0.026 * L, -0.008 * L, x=x0 * 0.95, **kw),
             Sec((pe - 0.03) * L, 0.012 * L, 0.014 * L, -0.012 * L, x=x0 * 0.78, **kw),
             Sec(pe * L, 0.003 * L, 0.004 * L, -0.014 * L, x=x0 * 0.7, **kw)]
        B.loft("coque", Mm["coque"], P)
        _plates(S, P, 0.0, (pe - 0.06) * L, 6.95, 10.05, 0.0, th, Mm["blindage"], sym=False, seed=60 + sx, seg=L * 0.05)
        B.shell("coque", Mm["accent"], P, 0.08 * L, (pe - 0.08) * L, 7.75, 8.25, th, th * 0.6)
        B.shell("coque", Mm["accent"], P, 0.08 * L, 0.3 * L, 2.2 if sx > 0 else 6.2, 2.8 if sx > 0 else 6.8, 0.0, th * 0.6)
        _plates(S, P, 0.0, (pe - 0.1) * L, 3.3, 4.6, 0.0, th, Mm["blindage"], sym=False, seed=62 + sx, jag=0.3)
        _detail_pass(S, P, 0.0, (pe - 0.1) * L, [(1.2, 2.0, 0.2, False), (6.0, 6.8, 0.2, False), (4.2, 4.8, 0.2, False)], c["dens"] * 120,
                     500 + sx, inflate=th)
        if c["ptur"]:
            S.turret_on(P, (pe - 0.25) * L, 0.5, size=c["tur"][0][2] * 0.8, inflate=th)
    # « Gueule » : canon lourd entre les mâchoires (ou à la pointe de l'étrave)
    mz = Vector((0, 0.26 * L, -0.006 * L)) if pe else Vector((0, 0.44 * L, -0.03 * L * H))
    B.cyl("details", Mm["sombre"], mz - Vector((0, 0.02 * L, 0)), mz + Vector((0, 0.05 * L, 0)), 0.014 * L, seg=8)
    B.cyl("details", Mm["meca"], mz + Vector((0, 0.04 * L, 0)), mz + Vector((0, 0.06 * L, 0)), 0.018 * L, seg=8)
    B.disc("lum", Mm["feu_faction"], Matrix.Translation(mz + Vector((0, 0.061 * L, 0))) @ Matrix.Rotation(math.pi, 4, "Z"),
           0.01 * L, seg=8)
    e = _empty("%s_canon_%d" % (S.name, S.n_can), S.root, loc=mz + Vector((0, 0.062 * L, 0)), rot=(-math.pi / 2, 0, 0),
               size=0.02 * L, kind="SINGLE_ARROW", collection=S.col)
    e["tourelle"] = -1
    e["note"] = "canon axial fixe"
    S.n_can += 1
    # Quille ventrale
    kf = c["keel"]
    kp = [(0.0, -0.42 * L), (0.0, 0.08 * L), (0.045 * L * kf, -0.06 * L), (0.06 * L * kf, -0.36 * L)]
    Mk = Matrix.Translation((0, 0, -0.03 * L * H)) @ Matrix.Rotation(math.radians(90), 4, "Y")
    B.wing("coque", Mm["coque"], kp, 0.012 * L, 0.006 * L, Mk, root_x=0.0)
    B.slab("coque", Mm["accent"], [(0.035 * L * kf, -0.4 * L), (0.035 * L * kf, -0.12 * L), (0.048 * L * kf, -0.1 * L),
                                     (0.058 * L * kf, -0.36 * L)], 0.0135 * L, Mk)
    # Lames latérales (destroyer lourd, amiral)
    if c["blades"]:
        for sx in (-1, 1):
            bw = c["bw"]
            bp = [(0.0, -0.38 * L), (0.0, 0.0), (0.12 * L * bw, -0.2 * L), (0.14 * L * bw, -0.33 * L)]
            Mb = Matrix.Translation((sx * 0.09 * L * W, 0, -0.004 * L)) @ Matrix.Rotation(sx * math.radians(14), 4, "Y")
            B.wing("coque", Mm["coque"], bp if sx > 0 else _mirror_pts(bp), 0.014 * L, 0.006 * L, Mb, root_x=0.0)
            sp = [(0.08 * L * bw, -0.33 * L), (0.08 * L * bw, -0.25 * L), (0.125 * L * bw, -0.215 * L), (0.138 * L * bw, -0.325 * L)]
            B.slab("coque", Mm["accent"], sp if sx > 0 else _mirror_pts(sp), 0.0152 * L, Mb)
            for yy, xx in ((-0.3, 0.1 * bw), (-0.18, 0.06 * bw)):
                p = Mb @ Vector((sx * xx * L, yy * L, 0.007 * L))
                S.turret(Matrix.Translation(p), c["tur"][-1][2] * 0.8, barrels=2)
                p2 = Mb @ Vector((sx * xx * L, yy * L, -0.007 * L))
                S.turret(Matrix.Translation(p2) @ Matrix.Rotation(math.pi, 4, "Y"), c["tur"][-1][2] * 0.8, barrels=2)
            S.engine(Mb @ Vector((sx * 0.12 * L * bw, -0.335 * L, 0)), 0.012 * L, rect=(0.012 * L, 0.005 * L))
            p, _, _ = surf(F, -0.2 * L, 2.5 if sx > 0 else 6.5)
            S.light(Mb @ Vector((sx * 0.14 * L * bw, -0.33 * L, 0.0)), "vert" if sx > 0 else "rouge")
    if c["pods"]:
        px, pz, pr = c["pods"]
        _side_pods(S, px * L * W, pz * L, -0.44 * L, -0.08 * L, pr * L, rect=True, pylon_x=0.09 * L * W, n_eng=2)
    if c.get("crown"):
        for sx in (-1, 1):
            CR = [Sec(-0.4 * L, 0.004 * L, 0.006 * L, zr * 0.7, x=sx * 0.04 * L, t=0.15, b=1.0, ct=0.85, cb=0.05),
                  Sec(-0.34 * L, 0.01 * L, 0.02 * L, zr * 0.75 + 0.004 * L, x=sx * 0.045 * L, t=0.12, b=1.0, ct=0.85, cb=0.05),
                  Sec(-0.05 * L, 0.01 * L, 0.016 * L, zr * 0.7 + 0.003 * L, x=sx * 0.05 * L, t=0.12, b=1.0, ct=0.85, cb=0.05),
                  Sec(0.06 * L, 0.003 * L, 0.004 * L, zr * 0.6, x=sx * 0.05 * L, t=0.15, b=1.0, ct=0.85, cb=0.05)]
            B.loft("coque", Mm["blindage"], CR)
            B.shell("coque", Mm["accent"], CR, -0.33 * L, -0.06 * L, 7.6, 8.4, 0.0, L * 0.001)
    # Flèche de commandement
    ty = c["spire"] * L
    zs = zr + 0.01 * L
    sk = 1.5 if S.kind == "amiral" else 1.0
    T = [Sec(ty - 0.07 * L * sk, 0.02 * L, 0.012 * L * sk, zs, t=0.3, b=1.0, ct=0.8, cb=0.05),
         Sec(ty - 0.03 * L * sk, 0.03 * L, 0.035 * L * H * sk, zs + 0.01 * L * sk, t=0.25, b=1.0, ct=0.75, cb=0.05),
         Sec(ty + 0.01 * L * sk, 0.028 * L, 0.03 * L * H * sk, zs + 0.006 * L * sk, t=0.25, b=1.0, ct=0.75, cb=0.05),
         Sec(ty + 0.05 * L * sk, 0.006 * L, 0.008 * L, zs - 0.004 * L, t=0.3, b=1.0, ct=0.8, cb=0.05)]
    B.loft("coque", Mm["blindage"], T)
    B.shell("lum", Mm["hublots"], T, ty - 0.02 * L, ty + 0.03 * L, 1.55, 1.75, 0.0, L * 0.0008)
    B.shell("lum", Mm["hublots"], T, ty - 0.02 * L, ty + 0.03 * L, _mirror_u(1.75), _mirror_u(1.55), 0.0, L * 0.0008)
    B.shell("coque", Mm["accent"], T, ty - 0.05 * L, ty + 0.04 * L, 7.6, 9.4, 0.0, L * 0.0012)
    tip = Vector((0, ty - 0.02 * L, zs + 0.045 * L * H * sk))
    for k in range(3):
        S.greeble(frame_mat(tip + Vector(((k - 1) * 0.006 * L, -0.01 * L * k, 0)), Vector((0, 0, 1))), 0.012 * L * (1.2 - 0.25 * k),
                  random.Random(k), "antenne")
    S.light(tip + Vector((0, 0, 0.03 * L)), "blanc")
    # Tourelles dorsales (sur les chanfreins) et ventrales
    for (yf, u, size) in c["tur"]:
        for uu in (u, _mirror_u(u)):
            S.turret_on(F, yf * L, uu, size=size, inflate=th)
    for yf in c["vtur"]:
        for uu in (3.6, _mirror_u(3.6)):
            S.turret_on(F, yf * L, uu, size=c["tur"][-1][2] * 0.85, side="bas")
    # Bloc moteurs : grille de tuyères rectangulaires
    eg = c["eng"]
    ew, eh = eg["w"] * L * W, eg["h"] * L * H
    EB = [sec(-0.52, 0.08, 0.04, **kw), sec(-0.47, 0.09, 0.044, **kw), sec(-0.45, 0.086, 0.042, **kw)]
    B.loft("coque", Mm["sombre"], EB)
    _plates(S, EB, -0.515 * L, -0.455 * L, 6.95, 10.05, 0.0, th, Mm["accent"], sym=False, seed=70, seg=L)
    pts = []
    for r_ in range(eg["rows"]):
        for c_ in range(eg["cols"]):
            x = (c_ - (eg["cols"] - 1) / 2) * ew * 2.25
            z = (r_ - (eg["rows"] - 1) / 2) * eh * 2.6
            pts.append((x, z))
    _engine_grid(S, -0.525 * L, pts, max(ew, eh), rect=(ew, eh), plume_len=ew * 6)
    # Hublots, feux, détails
    _windows_rows(S, F, -0.38 * L, 0.15 * L, [2.25, 2.55][: 1 + (c["dens"] > 1.5)])
    _windows_rows(S, F, -0.3 * L, 0.05 * L, [3.45])
    _running_lights(S, F, -0.42 * L, 0.2 * L, 2.0, 8)
    _nav_lights(S, F, -0.12 * L, 2.5, tail=Vector((0, -0.52 * L, 0.0)))
    dens = c["dens"] * 220
    _detail_pass(S, F, -0.44 * L, 0.2 * L, [(7.3, 8.0, 0.4, True), (1.0, 2.0, 0.5, True), (2.0, 3.0, 0.4, True),
                                            (3.0, 4.0, 0.4, True), (4.0, 5.0, 0.4, False)], dens, 600, inflate=th)
    _detail_pass(S, F, -0.44 * L, 0.2 * L, [(1.0, 2.0, 0.8, True), (3.0, 4.0, 0.6, True), (4.2, 4.8, 0.6, False)], dens, 700,
                 inflate=th, sizes=(max(0.35, L * 0.0015), L * 0.005))


for _k in CAP_E:
    globals()["build_%s_ennemi" % _k] = _cap_ennemi


# =====================================================================================
# Corvettes : modèle propre (petit navire d'escorte nerveux, rien à voir avec le destroyer).
# La corvette lourde garde exactement la même coque, avec une petite modification.
# =====================================================================================

def _corvette_joueur(S, lourd=False):
    """« Fer de lance » : coque plate, large à l'arrière et effilée vers le nez, passerelle vitrée à l'avant,
    deux nacelles moteurs sur pylônes, dérive dorsale, deux canons fixes sous le nez.
    Lourde : ceinture de surblindage, sponsons armés de part et d'autre de la passerelle, tourelle ventrale de plus."""
    L, Mm, B = S.L, S.M, S.B
    th = L * 0.003
    ts = (L / 60.0) ** 0.5  # taille des tourelles (m) : un peu plus grosses sur la lourde
    kw = dict(t=0.6, b=0.55, ct=0.45, cb=0.5)

    def sec(yf, wf, hf, zf=0.0):
        return Sec(yf * L, wf * L, hf * L, zf * L, **kw)
    F = [sec(-0.5, 0.11, 0.05), sec(-0.44, 0.13, 0.058), sec(-0.2, 0.12, 0.056), sec(0.05, 0.095, 0.05, -0.002),
         sec(0.28, 0.06, 0.04, -0.006), sec(0.44, 0.026, 0.024, -0.01), sec(0.5, 0.008, 0.008, -0.012)]
    B.loft("coque", Mm["coque"], F)
    # Bloc moteurs arrière
    E = [sec(-0.505, 0.105, 0.048), sec(-0.47, 0.135, 0.06), sec(-0.44, 0.13, 0.058)]
    B.loft("coque", Mm["sombre"], E)
    _plates(S, E, -0.5 * L, -0.445 * L, 7.2, 9.8, 0.0, th, Mm["blindage"], seg=L * 0.05, sym=False, seed=30)
    # Blindage segmenté, bandes de couleur, marquage du nez
    _plates(S, F, -0.43 * L, 0.46 * L, 7.25, 9.75, 0.0, th, Mm["blindage"], sym=False, seed=31, alt=Mm["coque"], alt_p=0.25)
    _plates(S, F, -0.43 * L, 0.42 * L, 1.3, 2.35, 0.0, th, Mm["blindage"], seed=32, jag=0.15, alt=Mm["accent"], alt_p=0.15)
    _plates(S, F, -0.4 * L, 0.3 * L, 4.15, 4.85, 0.0, th, Mm["blindage"], sym=False, seed=33)
    B.shell("coque", Mm["accent"], F, -0.4 * L, 0.4 * L, 2.4, 2.56, 0.0, th * 0.6)
    B.shell("coque", Mm["accent"], F, -0.4 * L, 0.4 * L, _mirror_u(2.56), _mirror_u(2.4), 0.0, th * 0.6)
    B.shell("coque", Mm["marquage"], F, 0.36 * L, 0.37 * L, 7.1, 9.9, th, th * 0.5)
    # Passerelle vitrée, posée sur l'avant de la coque
    kb = dict(t=0.55, b=1.0, ct=0.6, cb=0.05)
    BR = [Sec(-0.02 * L, 0.02 * L, 0.008 * L, 0.053 * L, **kb), Sec(0.04 * L, 0.034 * L, 0.016 * L, 0.054 * L, **kb),
          Sec(0.16 * L, 0.03 * L, 0.014 * L, 0.047 * L, **kb), Sec(0.26 * L, 0.01 * L, 0.005 * L, 0.036 * L, **kb)]
    B.loft("coque", Mm["coque"], BR)
    B.shell("coque", Mm["accent"], BR, 0.0, 0.1 * L, 7.4, 9.6, 0.0, L * 0.0012)
    B.shell("lum", Mm["hublots"], BR, 0.12 * L, 0.22 * L, 7.3, 9.7, 0.0, L * 0.0008)
    S.windows(BR, 0.05 * L, 0.2 * L, 1.3, 1.8, 0.0, th=L * 0.0008)
    S.greeble(frame_mat(Vector((0, 0.03 * L, 0.068 * L)), Vector((0, 0, 1))), 0.02 * L, random.Random(1), "antenne")
    S.light(Vector((0, 0.03 * L, 0.12 * L)), "blanc")
    # Dérive dorsale
    Mf = Matrix.Translation((0, 0, 0.05 * L)) @ Matrix.Rotation(math.radians(-90), 4, "Y")
    _fin(S, [(0.0, -0.48 * L), (0.0, -0.26 * L), (0.06 * L, -0.4 * L), (0.07 * L, -0.48 * L)], Mf, 0.008 * L, Mm["coque"])
    B.slab("coque", Mm["accent"], [(0.045 * L, -0.475 * L), (0.045 * L, -0.38 * L), (0.058 * L, -0.4 * L), (0.066 * L, -0.475 * L)],
           0.0085 * L, Mf)
    S.light(Mf @ Vector((0.07 * L, -0.47 * L, 0.0)), "blanc")
    # Nacelles moteurs latérales (chacune avec sa tuyère)
    _side_pods(S, 0.19 * L, 0.0, -0.5 * L, -0.1 * L, 0.04 * L, pylon_x=0.1 * L)
    # Armement : tourelle dorsale, tourelle ventrale, deux canons fixes sous le nez
    S.turret_on(F, -0.13 * L, 0.5, size=1.7 * ts, inflate=th)
    S.turret_on(F, 0.02 * L, 4.5, size=1.5 * ts, side="bas")
    for sx in (-1, 1):
        B.box("details", Mm["sombre"], Matrix.Translation((sx * 0.05 * L, 0.22 * L, -0.03 * L)), (0.02 * L, 0.08 * L, 0.016 * L))
        _gun(S, (sx * 0.045 * L, 0.2 * L, -0.03 * L), (sx * 0.03 * L, 0.47 * L, -0.026 * L), 0.005 * L)
    # Tuyères principales
    S.engine(Vector((0, -0.508 * L, 0.0)), 0.034 * L)
    for sx in (-1, 1):
        S.engine(Vector((sx * 0.07 * L, -0.508 * L, 0.0)), 0.022 * L)
    # Version lourde : même coque + surblindage, sponsons armés, tourelle ventrale arrière
    if lourd:
        _plates(S, F, -0.38 * L, 0.3 * L, 2.7, 3.6, th, th * 1.4, Mm["blindage"], seed=34, seg=L * 0.07, gap=L * 0.006)
        B.shell("coque", Mm["accent"], F, -0.36 * L, 0.28 * L, 2.7, 2.78, th * 2.4, th * 0.5)
        B.shell("coque", Mm["accent"], F, -0.36 * L, 0.28 * L, _mirror_u(2.78), _mirror_u(2.7), th * 2.4, th * 0.5)
        kp = dict(t=0.7, b=0.7, ct=0.4, cb=0.4)
        for sx in (-1, 1):
            cx = sx * 0.105 * L
            SP = [Sec(0.03 * L, 0.012 * L, 0.012 * L, 0.0, x=cx * 0.92, **kp), Sec(0.05 * L, 0.02 * L, 0.018 * L, 0.0, x=cx, **kp),
                  Sec(0.12 * L, 0.02 * L, 0.018 * L, 0.0, x=cx, **kp), Sec(0.15 * L, 0.01 * L, 0.01 * L, 0.0, x=cx * 0.92, **kp)]
            B.loft("coque", Mm["coque"], SP)
            B.shell("coque", Mm["blindage"], SP, 0.04 * L, 0.13 * L, 7.2, 9.8, 0.0, th)
            S.turret_on(SP, 0.085 * L, 0.5, size=1.2 * ts, inflate=th)
            S.turret_on(SP, 0.085 * L, 4.5, size=1.2 * ts, side="bas")
        S.turret_on(F, -0.28 * L, 4.5, size=1.5 * ts, side="bas")
    # Hublots, feux, détails
    _windows_rows(S, F, -0.34 * L, 0.2 * L, [2.25])
    _running_lights(S, F, -0.4 * L, 0.35 * L, 1.0, 4)
    _nav_lights(S, F, -0.05 * L, 2.5, tail=Vector((0, -0.51 * L, 0.04 * L)))
    dens = 220 * (1.3 if lourd else 1.0)
    _detail_pass(S, F, -0.42 * L, 0.36 * L, [(7.4, 8.0, 0.15, True), (1.0, 1.35, 0.3, True), (2.6, 2.95, 0.3, True),
                                             (3.3, 4.0, 0.3, True), (4.0, 5.0, 0.3, False)], dens, 130, inflate=th)
    _detail_pass(S, F, -0.42 * L, 0.36 * L, [(1.0, 1.35, 0.5, True), (3.0, 4.0, 0.4, True)], dens, 160, inflate=th,
                 sizes=(max(0.25, L * 0.0012), L * 0.004))


def _corvette_ennemi(S, lourd=False):
    """« Dague » : lame centrale à profil losange, ailes en faucille tombantes avec tuyères aux saumons,
    haute dérive dorsale, bulbe de commandement, canon lourd sous l'étrave.
    Lourde : même coque + tourelles sur les ailes (dessus et dessous), surblindage et tourelles dorsales de plus."""
    L, Mm, B = S.L, S.M, S.B
    th = L * 0.003
    ts = (L / 60.0) ** 0.5
    kw = dict(t=0.1, b=0.22, ct=0.82, cb=0.62)

    def sec(yf, wf, hf, zf=0.0):
        return Sec(yf * L, wf * L, hf * L, zf * L, **kw)
    F = [sec(-0.5, 0.07, 0.04), sec(-0.42, 0.09, 0.05), sec(-0.1, 0.085, 0.05), sec(0.2, 0.05, 0.036, -0.004),
         sec(0.42, 0.016, 0.016, -0.01), sec(0.5, 0.003, 0.004, -0.012)]
    B.loft("coque", Mm["coque"], F)
    # Blindage en dents de scie
    _plates(S, F, -0.44 * L, 0.4 * L, 6.95, 10.05, 0.0, th, Mm["blindage"], sym=False, seed=150, seg=L * 0.08)
    _plates(S, F, -0.4 * L, 0.36 * L, 1.15, 2.3, 0.0, th, Mm["blindage"], seed=151, jag=0.35, seg=L * 0.06)
    _plates(S, F, -0.42 * L, 0.2 * L, 3.2, 4.5, 0.0, th, Mm["blindage"], seed=152, jag=0.3, seg=L * 0.06)
    B.shell("coque", Mm["accent"], F, 0.0, 0.4 * L, 7.8, 8.2, th, th * 0.6)
    # Ailes en faucille, légèrement tombantes, liseré de couleur, tuyères et feux aux saumons
    wp = [(0.0, -0.36 * L), (0.0, -0.06 * L), (0.2 * L, -0.34 * L), (0.22 * L, -0.44 * L)]
    Mr, Ml = _wing_pair(S, wp, 0.016 * L, 0.006 * L, -0.008 * L, -8, Mm["coque"], x_off=0.05 * L)
    stripe = [(0.13 * L, -0.4 * L), (0.13 * L, -0.27 * L), (0.16 * L, -0.29 * L), (0.18 * L, -0.42 * L)]
    B.slab("coque", Mm["accent"], stripe, 0.0115 * L, Mr)
    B.slab("coque", Mm["accent"], _mirror_pts(stripe), 0.0115 * L, Ml)
    for M_, sx in ((Mr, 1), (Ml, -1)):
        S.engine(M_ @ Vector((sx * 0.21 * L, -0.445 * L, 0.0)), 0.012 * L, rect=(0.012 * L, 0.005 * L))
        S.light(M_ @ Vector((sx * 0.22 * L, -0.42 * L, 0.0)), "vert" if sx > 0 else "rouge")
    # Haute dérive dorsale
    Mf = Matrix.Translation((0, 0, 0.04 * L)) @ Matrix.Rotation(math.radians(-90), 4, "Y")
    _fin(S, [(0.0, -0.46 * L), (0.0, -0.16 * L), (0.07 * L, -0.38 * L), (0.085 * L, -0.48 * L)], Mf, 0.01 * L, Mm["coque"])
    B.slab("coque", Mm["accent"], [(0.05 * L, -0.46 * L), (0.05 * L, -0.33 * L), (0.065 * L, -0.37 * L), (0.078 * L, -0.47 * L)],
           0.011 * L, Mf)
    S.light(Mf @ Vector((0.085 * L, -0.47 * L, 0.0)), "blanc")
    # Bulbe de commandement
    zs = 0.045 * L
    kt = dict(t=0.25, b=1.0, ct=0.75, cb=0.05)
    T = [Sec(-0.04 * L, 0.012 * L, 0.006 * L, zs, **kt), Sec(0.0, 0.02 * L, 0.016 * L, zs + 0.006 * L, **kt),
         Sec(0.08 * L, 0.016 * L, 0.012 * L, zs + 0.002 * L, **kt), Sec(0.14 * L, 0.004 * L, 0.004 * L, zs - 0.008 * L, **kt)]
    B.loft("coque", Mm["blindage"], T)
    B.shell("lum", Mm["hublots"], T, 0.0, 0.09 * L, 1.55, 1.75, 0.0, L * 0.0008)
    B.shell("lum", Mm["hublots"], T, 0.0, 0.09 * L, _mirror_u(1.75), _mirror_u(1.55), 0.0, L * 0.0008)
    S.greeble(frame_mat(Vector((0, -0.01 * L, zs + 0.02 * L)), Vector((0, 0, 1))), 0.015 * L, random.Random(4), "antenne")
    # Canon lourd sous l'étrave
    mz = Vector((0, 0.36 * L, -0.03 * L))
    B.box("details", Mm["sombre"], Matrix.Translation((0, 0.3 * L, -0.03 * L)), (0.024 * L, 0.1 * L, 0.016 * L))
    B.cyl("details", Mm["sombre"], mz - Vector((0, 0.08 * L, 0)), mz + Vector((0, 0.1 * L, 0)), 0.009 * L, seg=8)
    B.cyl("details", Mm["meca"], mz + Vector((0, 0.08 * L, 0)), mz + Vector((0, 0.11 * L, 0)), 0.012 * L, seg=8)
    B.disc("lum", Mm["feu_faction"], Matrix.Translation(mz + Vector((0, 0.111 * L, 0))) @ Matrix.Rotation(math.pi, 4, "Z"),
           0.007 * L, seg=8)
    e = _empty("%s_canon_%d" % (S.name, S.n_can), S.root, loc=mz + Vector((0, 0.112 * L, 0)), rot=(-math.pi / 2, 0, 0),
               size=0.02 * L, kind="SINGLE_ARROW", collection=S.col)
    e["tourelle"] = -1
    e["note"] = "canon axial fixe"
    S.n_can += 1
    # Tourelles sur les chanfreins (paire) et sous la coque
    for uu in (1.5, _mirror_u(1.5)):
        S.turret_on(F, 0.12 * L, uu, size=1.6 * ts, inflate=th)
    S.turret_on(F, -0.15 * L, 4.5, size=1.4 * ts, side="bas")
    # Bloc moteurs : deux tuyères rectangulaires
    EB = [sec(-0.52, 0.075, 0.038), sec(-0.47, 0.085, 0.045), sec(-0.45, 0.08, 0.042)]
    B.loft("coque", Mm["sombre"], EB)
    _plates(S, EB, -0.515 * L, -0.455 * L, 6.95, 10.05, 0.0, th, Mm["accent"], sym=False, seed=170, seg=L)
    ew, eh = 0.026 * L, 0.012 * L
    _engine_grid(S, -0.525 * L, [(-0.03 * L, 0.0), (0.03 * L, 0.0)], max(ew, eh), rect=(ew, eh), plume_len=ew * 6)
    # Version lourde : même coque + tourelles d'aile, surblindage, deuxième paire de tourelles dorsales
    if lourd:
        for M_, sx in ((Mr, 1), (Ml, -1)):
            S.turret(Matrix.Translation(M_ @ Vector((sx * 0.11 * L, -0.3 * L, 0.006 * L))), 1.3 * ts, barrels=2)
            S.turret(Matrix.Translation(M_ @ Vector((sx * 0.11 * L, -0.3 * L, -0.006 * L))) @ Matrix.Rotation(math.pi, 4, "Y"),
                     1.3 * ts, barrels=2)
        _plates(S, F, -0.36 * L, 0.2 * L, 1.35, 2.1, th, th * 0.8, Mm["blindage"], seed=153, jag=0.3, seg=L * 0.04, skip=0.3)
        for uu in (1.5, _mirror_u(1.5)):
            S.turret_on(F, -0.1 * L, uu, size=1.5 * ts, inflate=th * 1.8)
    # Hublots, feux, détails
    _windows_rows(S, F, -0.3 * L, 0.05 * L, [2.4])
    _running_lights(S, F, -0.42 * L, 0.3 * L, 2.0, 6)
    S.light(Vector((0, -0.53 * L, 0.0)), "blanc")
    dens = 220 * (1.3 if lourd else 1.0)
    _detail_pass(S, F, -0.44 * L, 0.3 * L, [(7.3, 8.0, 0.35, True), (1.0, 2.0, 0.45, True), (2.0, 3.0, 0.4, True),
                                            (4.0, 5.0, 0.3, False)], dens, 800, inflate=th)
    _detail_pass(S, F, -0.44 * L, 0.3 * L, [(1.0, 2.0, 0.6, True), (3.0, 4.0, 0.5, True)], dens, 900, inflate=th,
                 sizes=(max(0.25, L * 0.0015), L * 0.005))


# =====================================================================================
# Vaisseaux amiraux : modèle propre, sans rapport avec la coque des destroyers
# =====================================================================================

def _amiral_joueur(S):
    """« Cuirassé » : coque très haute et très large, quille ventrale, superstructure en gradins sur trois étages,
    tour de commandement en pagode, tourelles triples superposées à l'avant et à l'arrière, deux sponsons de bordée
    couverts de tourelles, deux canons axiaux dans l'étrave, neuf grosses tuyères."""
    L, Mm, B = S.L, S.M, S.B
    th = L * 0.0022
    kw = dict(t=0.75, b=0.65, ct=0.3, cb=0.35)
    kd = dict(t=0.78, b=1.0, ct=0.4, cb=0.05)
    kk = dict(t=1.0, b=0.7, ct=0.05, cb=0.45)
    kb = dict(t=0.85, b=0.75, ct=0.3, cb=0.3)
    kp = dict(t=0.7, b=0.7, ct=0.4, cb=0.4)

    def sec(yf, wf, hf, zf=0.0, k=None):
        return Sec(yf * L, wf * L, hf * L, zf * L, **(k or kw))
    # Coque principale, quille, bloc moteurs
    F = [sec(-0.5, 0.13, 0.07), sec(-0.45, 0.15, 0.08), sec(-0.1, 0.16, 0.085), sec(0.2, 0.14, 0.075),
         sec(0.38, 0.09, 0.055, -0.005), sec(0.47, 0.045, 0.03, -0.012), sec(0.5, 0.02, 0.015, -0.015)]
    B.loft("coque", Mm["coque"], F)
    K = [sec(-0.44, 0.08, 0.02, -0.085, kk), sec(-0.4, 0.11, 0.03, -0.09, kk), sec(0.22, 0.1, 0.03, -0.09, kk),
         sec(0.34, 0.05, 0.015, -0.075, kk)]
    B.loft("coque", Mm["coque"], K)
    E = [sec(-0.505, 0.12, 0.065), sec(-0.47, 0.155, 0.085), sec(-0.44, 0.15, 0.082)]
    B.loft("coque", Mm["sombre"], E)
    # Superstructure en gradins
    D1 = [sec(-0.44, 0.09, 0.012, 0.082, kd), sec(-0.42, 0.12, 0.02, 0.092, kd), sec(0.2, 0.115, 0.02, 0.09, kd),
          sec(0.26, 0.05, 0.01, 0.078, kd)]
    D2 = [sec(-0.38, 0.06, 0.01, 0.118, kd), sec(-0.36, 0.085, 0.018, 0.125, kd), sec(0.06, 0.08, 0.018, 0.125, kd),
          sec(0.11, 0.03, 0.008, 0.115, kd)]
    D3 = [sec(-0.34, 0.04, 0.01, 0.15, kd), sec(-0.32, 0.055, 0.018, 0.157, kd), sec(-0.1, 0.05, 0.018, 0.157, kd),
          sec(-0.06, 0.02, 0.008, 0.148, kd)]
    for D in (D1, D2, D3):
        B.loft("coque", Mm["coque"], D)
    # Tour de commandement en pagode et passerelle
    P = [sec(-0.29, 0.018, 0.01, 0.18, kd), sec(-0.27, 0.026, 0.04, 0.2, kd), sec(-0.19, 0.022, 0.036, 0.198, kd),
         sec(-0.17, 0.01, 0.012, 0.185, kd)]
    B.loft("coque", Mm["coque"], P)
    BB = [sec(-0.28, 0.03, 0.008, 0.248, kb), sec(-0.22, 0.04, 0.012, 0.25, kb), sec(-0.19, 0.028, 0.007, 0.247, kb)]
    B.loft("coque", Mm["blindage"], BB)
    for (a, b) in ((2.25, 2.75), (6.25, 6.75)):
        B.shell("lum", Mm["hublots"], BB, -0.27 * L, -0.195 * L, a, b, 0.0, L * 0.0006)
    B.shell("lum", Mm["hublots"], BB, -0.2 * L, -0.19 * L, 2.25, 6.75, 0.0, L * 0.0006)
    B.shell("coque", Mm["accent"], P, -0.27 * L, -0.19 * L, 7.4, 9.6, 0.0, L * 0.001)
    mast = Vector((0, -0.24 * L, 0.262 * L))
    S.greeble(frame_mat(mast, Vector((0, 0, 1))), 0.03 * L, random.Random(1), "antenne")
    _dish(S, frame_mat(Vector((0.022 * L, -0.26 * L, 0.262 * L)), Vector((0, 0, 1))), 0.012 * L)
    S.greeble(frame_mat(Vector((-0.022 * L, -0.25 * L, 0.262 * L)), Vector((0, 0, 1))), 0.012 * L, random.Random(2), "dome")
    S.light(mast + Vector((0, 0, 0.075 * L)), "blanc")
    # Sponsons de bordée
    for sx in (-1, 1):
        cx = sx * 0.185 * L
        SP = [Sec(-0.37 * L, 0.012 * L, 0.014 * L, 0.0, x=cx * 0.94, **kp), Sec(-0.34 * L, 0.03 * L, 0.028 * L, 0.0, x=cx, **kp),
              Sec(0.18 * L, 0.03 * L, 0.028 * L, 0.0, x=cx, **kp), Sec(0.24 * L, 0.012 * L, 0.012 * L, 0.0, x=cx * 0.9, **kp)]
        B.loft("coque", Mm["coque"], SP)
        _plates(S, SP, -0.34 * L, 0.2 * L, 7.2, 9.8, 0.0, th, Mm["blindage"], sym=False, seed=260 + sx, seg=L * 0.05)
        _plates(S, SP, -0.33 * L, 0.18 * L, 1.2, 2.6, 0.0, th, Mm["accent"], seed=262 + sx, seg=L * 0.05, skip=0.4)
        for yf in (-0.28, -0.16, -0.04, 0.08, 0.18):
            S.turret_on(SP, yf * L, 0.5, size=6.0, inflate=th)
        for yf in (-0.22, -0.04, 0.12):
            S.turret_on(SP, yf * L, 4.5, size=5.5, side="bas")
        S.engine(Vector((cx * 0.97, -0.372 * L, 0.0)), 0.013 * L)
        _windows_rows(S, SP, -0.32 * L, 0.16 * L, [2.5], sym=True)
    # Blindage, bandes, marquage
    _plates(S, F, -0.44 * L, 0.46 * L, 7.2, 9.8, 0.0, th, Mm["blindage"], sym=False, seed=240, seg=L * 0.05, alt=Mm["coque"], alt_p=0.25)
    _plates(S, F, -0.44 * L, 0.42 * L, 1.2, 2.3, 0.0, th, Mm["blindage"], seed=241, alt=Mm["accent"], alt_p=0.12)
    _plates(S, F, -0.42 * L, 0.36 * L, 2.6, 3.6, 0.0, th, Mm["blindage"], seed=242, skip=0.15)
    _plates(S, F, -0.4 * L, 0.3 * L, 4.1, 4.9, 0.0, th, Mm["blindage"], sym=False, seed=243)
    _plates(S, K, -0.4 * L, 0.3 * L, 2.0, 4.0, 0.0, th, Mm["blindage"], seed=244, seg=L * 0.05)
    _plates(S, E, -0.5 * L, -0.445 * L, 7.2, 9.8, 0.0, th * 1.2, Mm["blindage"], sym=False, seed=245, seg=L * 0.06)
    for i, D in enumerate((D1, D2, D3)):
        _plates(S, D, D[1].y, D[-2].y, 7.3, 9.7, 0.0, th * 0.8, Mm["blindage"], sym=False, seed=250 + i, seg=L * 0.04)
        _plates(S, D, D[1].y, D[-2].y, 1.2, 2.6, 0.0, th * 0.8, Mm["accent"], seed=255 + i, seg=L * 0.04, skip=0.45)
        _windows_rows(S, D, D[1].y + 0.01 * L, D[-2].y - 0.01 * L, [2.45])
    B.shell("coque", Mm["accent"], F, -0.42 * L, 0.44 * L, 2.4, 2.5, 0.0, th * 0.6)
    B.shell("coque", Mm["accent"], F, -0.42 * L, 0.44 * L, _mirror_u(2.5), _mirror_u(2.4), 0.0, th * 0.6)
    B.shell("coque", Mm["marquage"], F, 0.42 * L, 0.43 * L, 7.1, 9.9, th, th * 0.5)
    # Artillerie principale : tourelles triples superposées, avant et arrière
    S.turret_on(F, 0.33 * L, 0.5, size=10.0, barrels=3, inflate=th)
    S.turret_on(D1, 0.16 * L, 0.5, size=11.0, barrels=3, inflate=th)
    S.turret_on(D2, 0.03 * L, 0.5, size=11.0, barrels=3, inflate=th)
    S.turret_on(D1, -0.415 * L, 0.5, size=10.0, barrels=3, inflate=th)
    S.turret_on(D3, -0.08 * L, 0.5, size=6.0, inflate=th)
    # Artillerie secondaire sur les bords du premier étage, tourelles triples sous la quille
    for yf in (-0.3, -0.15, 0.0):
        for sx in (-1, 1):
            S.turret_on(D1, yf * L, 0.95 if sx > 0 else _mirror_u(0.95), size=5.5, inflate=th, x=sx * 0.106 * L)
    for yf in (0.15, -0.05, -0.25):
        S.turret_on(K, yf * L, 4.5, size=9.0, barrels=3, side="bas")
    # Deux canons axiaux dans l'étrave
    for sx in (-1, 1):
        mz = Vector((sx * 0.022 * L, 0.48 * L, -0.012 * L))
        B.cyl("details", Mm["sombre"], mz - Vector((0, 0.08 * L, 0)), mz + Vector((0, 0.01 * L, 0)), 0.009 * L, seg=24)
        B.cyl("details", Mm["meca"], mz, mz + Vector((0, 0.012 * L, 0)), 0.012 * L, seg=24)
        B.disc("lum", Mm["feu_faction"], Matrix.Translation(mz + Vector((0, 0.013 * L, 0))) @ Matrix.Rotation(math.pi, 4, "Z"),
               0.0065 * L, seg=24)
        e = _empty("%s_canon_%d" % (S.name, S.n_can), S.root, loc=mz + Vector((0, 0.014 * L, 0)), rot=(-math.pi / 2, 0, 0),
                   size=0.02 * L, kind="SINGLE_ARROW", collection=S.col)
        e["tourelle"] = -1
        e["note"] = "canon axial fixe"
        S.n_can += 1
    # Neuf grosses tuyères
    for x in (-0.065, 0.0, 0.065):
        for z in (-0.042, 0.0, 0.042):
            S.engine(Vector((x * L, -0.508 * L, z * L)), 0.02 * L)
    # Radiateurs, hangars de la quille, hublots, feux, détails
    for sx in (-1, 1):
        p, _, _ = surf(F, -0.42 * L, 2.3 if sx > 0 else 6.7)
        _radiator(S, p + Vector((0, 0, 0.03 * L)), sx, 0.05 * L, 0.05 * L, n=10)
    _hangar(S, K, -0.3 * L, -0.05 * L, 2.5, 0.02 * L, 0.025 * L)
    _windows_rows(S, F, -0.42 * L, 0.38 * L, [2.15, 2.25])
    _running_lights(S, F, -0.44 * L, 0.42 * L, 1.0, 9)
    _nav_lights(S, F, 0.0, 2.5, tail=Vector((0, -0.51 * L, 0.07 * L)))
    dens = 320
    _detail_pass(S, F, -0.44 * L, 0.42 * L, [(7.2, 7.8, 0.2, True), (1.0, 1.4, 0.3, True), (2.6, 3.0, 0.3, True),
                                             (3.3, 4.0, 0.3, True), (4.0, 5.0, 0.25, False)], dens, 270, inflate=th)
    for i, D in enumerate((D1, D2, D3)):
        _detail_pass(S, D, D[1].y, D[-2].y, [(7.4, 8.0, 0.2, True), (1.0, 2.0, 0.25, True)], dens, 280 + 10 * i, inflate=th)
    _detail_pass(S, K, -0.4 * L, 0.3 * L, [(2.0, 3.0, 0.3, True), (3.5, 5.5, 0.3, False)], dens, 310)
    _detail_pass(S, F, -0.44 * L, 0.42 * L, [(1.0, 2.3, 0.6, True), (2.6, 4.0, 0.6, True)], dens, 320, inflate=th,
                 sizes=(max(0.3, L * 0.001), L * 0.0035))


def _amiral_ennemi(S):
    """« Cathédrale » : très grosse lame haute à profil losange, arête dorsale portant trois flèches de hauteur croissante,
    immense quille ventrale, deux grandes lames latérales tombantes couvertes de tourelles, rangées de tourelles sur les
    chanfreins, éperon armé d'un canon lourd, grille de douze tuyères."""
    L, Mm, B = S.L, S.M, S.B
    th = L * 0.0025
    kw = dict(t=0.1, b=0.22, ct=0.82, cb=0.62)
    kr = dict(t=0.15, b=1.0, ct=0.85, cb=0.05)

    def sec(yf, wf, hf, zf=0.0):
        return Sec(yf * L, wf * L, hf * L, zf * L, **kw)
    F = [sec(-0.5, 0.09, 0.06), sec(-0.42, 0.12, 0.08), sec(-0.05, 0.125, 0.085), sec(0.25, 0.08, 0.06, -0.005),
         sec(0.42, 0.03, 0.025, -0.012), sec(0.5, 0.004, 0.006, -0.016)]
    B.loft("coque", Mm["coque"], F)
    _plates(S, F, -0.44 * L, 0.42 * L, 6.95, 10.05, 0.0, th, Mm["blindage"], sym=False, seed=350, seg=L * 0.05)
    _plates(S, F, -0.42 * L, 0.38 * L, 1.15, 2.3, 0.0, th, Mm["blindage"], seed=351, jag=0.35, seg=L * 0.045)
    _plates(S, F, -0.36 * L, 0.2 * L, 1.35, 2.1, th, th * 0.8, Mm["blindage"], seed=352, jag=0.3, seg=L * 0.035, skip=0.3)
    _plates(S, F, -0.42 * L, 0.3 * L, 3.2, 4.5, 0.0, th, Mm["blindage"], seed=353, jag=0.3, seg=L * 0.045)
    B.shell("coque", Mm["accent"], F, 0.1 * L, 0.44 * L, 7.8, 8.2, th, th * 0.6)
    # Arête dorsale et trois flèches de hauteur croissante vers l'arrière
    R = [Sec(-0.47 * L, 0.008 * L, 0.014 * L, 0.075 * L, **kr), Sec(-0.4 * L, 0.016 * L, 0.035 * L, 0.09 * L, **kr),
         Sec(0.1 * L, 0.016 * L, 0.03 * L, 0.085 * L, **kr), Sec(0.3 * L, 0.005 * L, 0.008 * L, 0.06 * L, **kr)]
    B.loft("coque", Mm["blindage"], R)
    B.shell("coque", Mm["accent"], R, -0.42 * L, 0.2 * L, 7.6, 8.4, 0.0, L * 0.0012)
    kt = dict(t=0.25, b=1.0, ct=0.75, cb=0.05)
    for k, (ty, sk) in enumerate(((-0.32, 2.4), (-0.15, 1.6), (0.02, 1.0))):
        ty *= L
        z0 = 0.08 * L
        r = sk ** 0.5
        T = [Sec(ty - 0.05 * L * r, 0.016 * L, 0.01 * L, z0, **kt), Sec(ty - 0.025 * L * r, 0.026 * L, 0.03 * L * sk, z0 + 0.012 * L * sk, **kt),
             Sec(ty + 0.01 * L * r, 0.024 * L, 0.026 * L * sk, z0 + 0.008 * L * sk, **kt), Sec(ty + 0.04 * L * r, 0.005 * L, 0.006 * L, z0 - 0.004 * L, **kt)]
        B.loft("coque", Mm["blindage"], T)
        B.shell("lum", Mm["hublots"], T, ty - 0.02 * L * r, ty + 0.03 * L * r, 1.55, 1.75, 0.0, L * 0.0008)
        B.shell("lum", Mm["hublots"], T, ty - 0.02 * L * r, ty + 0.03 * L * r, _mirror_u(1.75), _mirror_u(1.55), 0.0, L * 0.0008)
        B.shell("coque", Mm["accent"], T, ty - 0.04 * L * r, ty + 0.035 * L * r, 7.6, 9.4, 0.0, L * 0.0012)
        tip = Vector((0, ty - 0.01 * L, z0 + 0.04 * L * sk))
        for j in range(3 if k == 0 else 1):
            S.greeble(frame_mat(tip + Vector(((j - 1) * 0.006 * L, -0.01 * L * j, 0)), Vector((0, 0, 1))), 0.012 * L * sk ** 0.5,
                      random.Random(10 * k + j), "antenne")
        S.light(tip + Vector((0, 0, 0.02 * L * sk)), "blanc")
    # Immense quille ventrale
    kp = [(0.0, -0.44 * L), (0.0, 0.15 * L), (0.08 * L, -0.05 * L), (0.11 * L, -0.38 * L)]
    Mk = Matrix.Translation((0, 0, -0.07 * L)) @ Matrix.Rotation(math.radians(90), 4, "Y")
    B.wing("coque", Mm["coque"], kp, 0.02 * L, 0.008 * L, Mk, root_x=0.0)
    B.slab("coque", Mm["accent"], [(0.07 * L, -0.42 * L), (0.07 * L, -0.1 * L), (0.085 * L, -0.08 * L), (0.105 * L, -0.38 * L)],
           0.0205 * L, Mk)
    # Grandes lames latérales tombantes, couvertes de tourelles, tuyère et feu au bout
    for sx in (-1, 1):
        bp = [(0.0, -0.4 * L), (0.0, 0.05 * L), (0.17 * L, -0.22 * L), (0.2 * L, -0.38 * L)]
        Mb = Matrix.Translation((sx * 0.11 * L, 0, -0.02 * L)) @ Matrix.Rotation(sx * math.radians(18), 4, "Y")
        B.wing("coque", Mm["coque"], bp if sx > 0 else _mirror_pts(bp), 0.02 * L, 0.008 * L, Mb, root_x=0.0)
        sp = [(0.11 * L, -0.38 * L), (0.11 * L, -0.28 * L), (0.17 * L, -0.235 * L), (0.19 * L, -0.37 * L)]
        B.slab("coque", Mm["accent"], sp if sx > 0 else _mirror_pts(sp), 0.0205 * L, Mb)
        for yy, xx in ((-0.3, 0.14), (-0.18, 0.09), (-0.06, 0.05), (-0.3, 0.06)):
            p = Mb @ Vector((sx * xx * L, yy * L, 0.008 * L))
            S.turret(Matrix.Translation(p), 6.0, barrels=2)
            p2 = Mb @ Vector((sx * xx * L, yy * L, -0.008 * L))
            S.turret(Matrix.Translation(p2) @ Matrix.Rotation(math.pi, 4, "Y"), 6.0, barrels=2)
        S.engine(Mb @ Vector((sx * 0.185 * L, -0.385 * L, 0)), 0.014 * L, rect=(0.014 * L, 0.005 * L))
        S.light(Mb @ Vector((sx * 0.2 * L, -0.37 * L, 0.0)), "vert" if sx > 0 else "rouge")
    # Rangées de tourelles sur les chanfreins, tourelles ventrales
    for yf in (0.3, 0.2, 0.1, 0.0, -0.1, -0.22, -0.4):
        for uu in (1.5, _mirror_u(1.5)):
            S.turret_on(F, yf * L, uu, size=6.5, inflate=th)
    for yf in (0.22, 0.05, -0.2):
        for uu in (3.6, _mirror_u(3.6)):
            S.turret_on(F, yf * L, uu, size=6.0, side="bas")
    # Éperon : canon lourd sous l'étrave et deux canons de flanc
    for (mz, r) in ((Vector((0, 0.42 * L, -0.04 * L)), 0.016 * L), (Vector((0.045 * L, 0.3 * L, -0.03 * L)), 0.01 * L),
                    (Vector((-0.045 * L, 0.3 * L, -0.03 * L)), 0.01 * L)):
        B.cyl("details", Mm["sombre"], mz - Vector((0, 0.06 * L, 0)), mz + Vector((0, 0.05 * L, 0)), r, seg=8)
        B.cyl("details", Mm["meca"], mz + Vector((0, 0.04 * L, 0)), mz + Vector((0, 0.06 * L, 0)), r * 1.3, seg=8)
        B.disc("lum", Mm["feu_faction"], Matrix.Translation(mz + Vector((0, 0.061 * L, 0))) @ Matrix.Rotation(math.pi, 4, "Z"),
               r * 0.7, seg=8)
        e = _empty("%s_canon_%d" % (S.name, S.n_can), S.root, loc=mz + Vector((0, 0.062 * L, 0)), rot=(-math.pi / 2, 0, 0),
                   size=0.02 * L, kind="SINGLE_ARROW", collection=S.col)
        e["tourelle"] = -1
        e["note"] = "canon axial fixe"
        S.n_can += 1
    # Bloc moteurs : grille de douze tuyères rectangulaires
    EB = [sec(-0.52, 0.085, 0.055), sec(-0.47, 0.12, 0.078), sec(-0.45, 0.115, 0.075)]
    B.loft("coque", Mm["sombre"], EB)
    _plates(S, EB, -0.515 * L, -0.455 * L, 6.95, 10.05, 0.0, th, Mm["accent"], sym=False, seed=370, seg=L)
    ew, eh = 0.018 * L, 0.01 * L
    _engine_grid(S, -0.525 * L, [((c_ - 1.5) * ew * 2.25, (r_ - 1) * eh * 2.6) for r_ in range(3) for c_ in range(4)],
                 ew, rect=(ew, eh), plume_len=ew * 6)
    # Hublots, feux, détails
    _windows_rows(S, F, -0.4 * L, 0.3 * L, [2.2, 2.5])
    _windows_rows(S, F, -0.35 * L, 0.2 * L, [3.4])
    _running_lights(S, F, -0.44 * L, 0.36 * L, 2.0, 10)
    S.light(Vector((0, -0.53 * L, 0.0)), "blanc")
    dens = 340
    _detail_pass(S, F, -0.44 * L, 0.36 * L, [(7.3, 8.0, 0.35, True), (1.0, 2.0, 0.45, True), (2.0, 3.0, 0.4, True),
                                             (3.0, 4.0, 0.4, True), (4.0, 5.0, 0.3, False)], dens, 900, inflate=th)
    _detail_pass(S, F, -0.44 * L, 0.36 * L, [(1.0, 2.0, 0.8, True), (3.0, 4.0, 0.6, True)], dens, 950, inflate=th,
                 sizes=(max(0.35, L * 0.0012), L * 0.004))


def build_amiral_joueur(S):
    _amiral_joueur(S)


def build_amiral_ennemi(S):
    _amiral_ennemi(S)


def build_corvette_joueur(S):
    _corvette_joueur(S, lourd=False)


def build_corvette_lourde_joueur(S):
    _corvette_joueur(S, lourd=True)


def build_corvette_ennemi(S):
    _corvette_ennemi(S, lourd=False)


def build_corvette_lourde_ennemi(S):
    _corvette_ennemi(S, lourd=True)



# =====================================================================================
# Vaisseau colon (civil) : module de commandement, poutre treillis, conteneurs, anneau d'habitat
# =====================================================================================

def _colon(S):
    L, Mm, B = S.L, S.M, S.B
    J = S.f == "joueur"
    rng = random.Random(7 if J else 8)
    th = L * 0.0025
    if J:
        kw = dict(t=0.7, b=0.7, ct=0.4, cb=0.4)
    else:
        kw = dict(t=0.15, b=0.3, ct=0.8, cb=0.6)
    # Module de commandement (avant)
    C = [Sec(0.28 * L, 0.05 * L, 0.05 * L, 0, **kw), Sec(0.31 * L, 0.075 * L, 0.065 * L, 0, **kw),
         Sec(0.42 * L, 0.07 * L, 0.06 * L, 0.002 * L, **kw), Sec(0.48 * L, 0.04 * L, 0.035 * L, -0.004 * L, **kw),
         Sec(0.5 * L, 0.015 * L, 0.014 * L, -0.006 * L, **kw)]
    B.loft("coque", Mm["coque"], C)
    _plates(S, C, 0.3 * L, 0.47 * L, 7.2, 9.8, 0.0, th, Mm["blindage"], sym=False, seed=1, seg=L * 0.05)
    _plates(S, C, 0.3 * L, 0.45 * L, 1.2, 2.2, 0.0, th, Mm["blindage"], seed=2, seg=L * 0.05, jag=0.0 if J else 0.3)
    B.shell("coque", Mm["accent"], C, 0.43 * L, 0.45 * L, 0, 8, th * 0.5, th * 0.5)
    _windows_rows(S, C, 0.31 * L, 0.46 * L, [2.3, 2.45, 2.6, 2.75], th=L * 0.001)
    B.shell("lum", Mm["hublots"], C, 0.46 * L, 0.475 * L, 7.3, 9.7, th, L * 0.001)
    _detail_pass(S, C, 0.3 * L, 0.46 * L, [(1.0, 2.0, 0.4, True), (3.0, 4.0, 0.3, True), (7.6, 8.0, 0.2, True)], 220, 10)
    _dish(S, frame_mat(surf(C, 0.36 * L, 0.5)[0], Vector((0, 0, 1))), 0.03 * L)
    S.greeble(frame_mat(surf(C, 0.33 * L, 7.7)[0], Vector((0, 0, 1))), 0.03 * L, random.Random(3), "antenne")
    # Poutre centrale en treillis
    y0, y1 = -0.36 * L, 0.29 * L
    a = 0.028 * L
    B.box("coque", Mm["meca"], Matrix.Translation((0, (y0 + y1) / 2, 0)), (a * 0.9, y1 - y0, a * 0.9))
    n = 14
    for sx in (-1, 1):
        for sz in (-1, 1):
            B.cyl("details", Mm["coque"], (sx * a, y0, sz * a), (sx * a, y1, sz * a), a * 0.12, seg=8)
    for i in range(n + 1):
        y = y0 + (y1 - y0) * i / n
        for (p0, p1) in (((-a, y, a), (a, y, a)), ((-a, y, -a), (a, y, -a)), ((a, y, -a), (a, y, a)), ((-a, y, -a), (-a, y, a))):
            B.cyl("details", Mm["coque"], p0, p1, a * 0.07, seg=6)
        if i < n:
            y2 = y0 + (y1 - y0) * (i + 1) / n
            B.cyl("details", Mm["meca"], (a, y, a), (a, y2, -a), a * 0.05, seg=6)
            B.cyl("details", Mm["meca"], (-a, y, -a), (-a, y2, a), a * 0.05, seg=6)
    # Conteneurs autour de la poutre (par sections)
    conts = [Mm["conteneur%d" % i] for i in range(5)]
    secs_y = [(-0.3, -0.2), (-0.18, -0.08), (0.18, 0.28)]
    nring = 6 if J else 8
    for (ya, yb) in secs_y:
        for k in range(nring):
            ang = 2 * math.pi * (k + 0.5) / nring
            rad = a * 2.4
            for j in range(2):
                yy0 = ya * L + (yb - ya) * L * j / 2
                yy1 = ya * L + (yb - ya) * L * (j + 1) / 2 - L * 0.004
                c = Vector((math.cos(ang) * rad, (yy0 + yy1) / 2, math.sin(ang) * rad))
                M = Matrix.Translation(c) @ Matrix.Rotation(ang - math.pi / 2, 4, "Y")
                m = rng.choice(conts)
                if J:
                    B.box("coque", m, M, (a * 1.9, yy1 - yy0, a * 1.5))
                    for r in range(3):
                        B.box("details", Mm["meca"], M @ Matrix.Translation((0, -(yy1 - yy0) / 2 + (yy1 - yy0) * (r + 0.5) / 3, 0)),
                              (a * 1.95, L * 0.002, a * 1.55))
                else:
                    B.cyl("coque", m, c - Vector((0, (yy1 - yy0) / 2, 0)), c + Vector((0, (yy1 - yy0) / 2, 0)), a * 1.0, seg=6)
                    B.cyl("details", Mm["meca"], c - Vector((0, (yy1 - yy0) * 0.52, 0)), c - Vector((0, (yy1 - yy0) * 0.42, 0)), a * 1.05, seg=6)
                    B.cyl("details", Mm["meca"], c + Vector((0, (yy1 - yy0) * 0.42, 0)), c + Vector((0, (yy1 - yy0) * 0.52, 0)), a * 1.05, seg=6)
        # Cadres de maintien
        for yy in (ya * L, yb * L):
            B.lathe("details", Mm["sombre"], [(a * 3.35, yy - L * 0.003), (a * 3.75, yy - L * 0.003), (a * 3.75, yy + L * 0.003),
                                              (a * 3.35, yy + L * 0.003)], seg=nring * 2)
            for k in range(nring):
                ang = 2 * math.pi * k / nring
                d = Vector((math.cos(ang), 0, math.sin(ang)))
                B.cyl("details", Mm["sombre"], Vector((0, yy, 0)) + d * a * 1.2, Vector((0, yy, 0)) + d * a * 3.4, a * 0.12, seg=6)
    # Anneau d'habitat (rotation) avec rayons
    yr = 0.06 * L
    R = 0.2 * L
    seg = 72 if J else 8
    w2, h2 = 0.03 * L, 0.018 * L
    Mring = Matrix()
    B.lathe("coque", Mm["coque"], [(R - h2, yr - w2), (R + h2 * 0.8, yr - w2), (R + h2, yr - w2 * 0.7), (R + h2, yr + w2 * 0.7),
                                   (R + h2 * 0.8, yr + w2), (R - h2, yr + w2)], seg=seg, M=Mring)
    B.lathe("coque", Mm["blindage"], [(R + h2 * 1.02, yr - w2 * 0.6), (R + h2 * 1.08, yr - w2 * 0.6), (R + h2 * 1.08, yr + w2 * 0.6),
                                      (R + h2 * 1.02, yr + w2 * 0.6)], seg=seg)
    B.lathe("lum", Mm["hublots"], [(R + h2 * 1.085, yr - w2 * 0.15), (R + h2 * 1.1, yr - w2 * 0.15), (R + h2 * 1.1, yr + w2 * 0.15),
                                   (R + h2 * 1.085, yr + w2 * 0.15)], seg=seg)
    nsp = 4 if J else 3
    for k in range(nsp):
        ang = 2 * math.pi * k / nsp + (math.pi / 4 if J else math.pi / 2)
        d = Vector((math.cos(ang), 0, math.sin(ang)))
        B.cyl("coque", Mm["coque"], Vector((0, yr, 0)) + d * a * 1.5, Vector((0, yr, 0)) + d * (R - h2), a * 0.45, seg=12 if J else 6)
        B.cyl("details", Mm["meca"], Vector((0, yr, 0)) + d * a * 3, Vector((0, yr, 0)) + d * (R * 0.6), a * 0.55, seg=12 if J else 6)
    B.lathe("coque", Mm["blindage"], [(a * 1.3, yr - 0.03 * L), (a * 2.6, yr - 0.02 * L), (a * 2.6, yr + 0.02 * L),
                                      (a * 1.3, yr + 0.03 * L)], seg=24 if J else 8)
    for k in range(16 if J else 8):
        ang = 2 * math.pi * k / (16 if J else 8)
        p = Vector((math.cos(ang) * (R + h2), yr + w2 * 0.8, math.sin(ang) * (R + h2)))
        S.light(p, "blanc" if k % 4 else ("vert" if math.cos(ang) > 0.5 else ("rouge" if math.cos(ang) < -0.5 else "blanc")))
    # Réservoirs sphériques / cylindriques
    for k in range(4):
        ang = math.pi / 4 + k * math.pi / 2
        c = Vector((math.cos(ang) * a * 2.6, -0.04 * L, math.sin(ang) * a * 2.6))
        if J:
            B.cyl("coque", Mm["blindage"], c - Vector((0, 0.05 * L, 0)), c + Vector((0, 0.05 * L, 0)), a * 1.2, seg=24)
            for sy in (-1, 1):
                B.sphere("coque", Mm["blindage"], c + Vector((0, sy * 0.05 * L, 0)), a * 1.2, seg=24)
            B.cyl("details", Mm["accent"], c - Vector((0, 0.01 * L, 0)), c + Vector((0, 0.01 * L, 0)), a * 1.22, seg=24)
        else:
            B.cyl("coque", Mm["blindage"], c - Vector((0, 0.06 * L, 0)), c + Vector((0, 0.06 * L, 0)), a * 1.2, seg=6)
            for sy in (-1, 1):
                B.cyl("coque", Mm["blindage"], c + Vector((0, sy * 0.06 * L, 0)), c + Vector((0, sy * 0.075 * L, 0)), a * 1.2, a * 0.5, seg=6)
            B.cyl("details", Mm["accent"], c - Vector((0, 0.01 * L, 0)), c + Vector((0, 0.01 * L, 0)), a * 1.22, seg=6)
    # Section propulsion
    P = [Sec(-0.5 * L, 0.06 * L, 0.06 * L, 0, **kw), Sec(-0.46 * L, 0.075 * L, 0.07 * L, 0, **kw),
         Sec(-0.39 * L, 0.07 * L, 0.065 * L, 0, **kw), Sec(-0.35 * L, 0.04 * L, 0.04 * L, 0, **kw)]
    B.loft("coque", Mm["coque"], P)
    _plates(S, P, -0.49 * L, -0.36 * L, 0.0, 8.0, 0.0, th, Mm["blindage"], sym=False, seed=5, seg=L * 0.04, alt=Mm["accent"], alt_p=0.3)
    _detail_pass(S, P, -0.49 * L, -0.36 * L, [(1.0, 3.0, 0.4, True), (7.5, 8.0, 0.2, True), (4.0, 5.0, 0.3, False)], 200, 20)
    for sx in (-1, 1):
        p, _, _ = surf(P, -0.43 * L, 2.5 if sx > 0 else 6.5)
        _radiator(S, p, sx, 0.12 * L, 0.16 * L, n=12)
    if J:
        _engine_grid(S, -0.505 * L, [(-0.03 * L, 0.03 * L), (0.03 * L, 0.03 * L), (-0.03 * L, -0.03 * L), (0.03 * L, -0.03 * L)],
                     0.024 * L)
    else:
        _engine_grid(S, -0.505 * L, [(-0.03 * L, 0.025 * L), (0.03 * L, 0.025 * L), (-0.03 * L, -0.025 * L), (0.03 * L, -0.025 * L)],
                     0.03 * L, rect=(0.026 * L, 0.02 * L), plume_len=0.15 * L)
    _nav_lights(S, C, 0.38 * L, 2.5, tail=Vector((0, -0.5 * L, 0.065 * L)))


build_colon_joueur = _colon
build_colon_ennemi = _colon


# =====================================================================================
# API publique
# =====================================================================================

_BUILDERS = {}


def _register():
    g = globals()
    for kind in KINDS:
        for fac in FACTIONS:
            fn = g.get("build_%s_%s" % (kind, fac))
            if fn:
                _BUILDERS[(kind, fac)] = fn


def _unique_name(base):
    if base not in bpy.data.objects:
        return base
    i = 1
    while "%s.%03d" % (base, i) in bpy.data.objects:
        i += 1
    return "%s.%03d" % (base, i)


_TEMPLATES = {}


def _template(kind, faction):
    nm = _TEMPLATES.get((kind, faction))
    if not nm:
        return None
    ob = bpy.data.objects.get(nm)
    try:
        if ob is None or ob.get("kind") != kind or ob.get("faction") != faction or not ob.users_collection:
            return None
    except ReferenceError:
        return None
    return ob


def _copy_ship(tpl, name, collection=None):
    """Copie une hiérarchie de vaisseau en partageant les maillages (données liées) ; pilotes reciblés."""
    col = collection or bpy.context.collection
    objs = [tpl] + list(tpl.children_recursive)
    mp = {}
    for ob in objs:
        n = ob.copy()
        col.objects.link(n)
        mp[ob] = n
    for ob, n in mp.items():
        if ob.parent in mp:
            n.parent = mp[ob.parent]
            n.matrix_parent_inverse = ob.matrix_parent_inverse.copy()
        n.name = name + ob.name[len(tpl.name):] if ob.name.startswith(tpl.name) else name + "_" + ob.name
    root = mp[tpl]
    root.parent = None
    root.matrix_world = Matrix()
    for ob, n in mp.items():
        if n is root:
            continue
        ad = n.animation_data
        if ad and ad.drivers:
            for fc in ad.drivers:
                for v in fc.driver.variables:
                    for t in v.targets:
                        if t.id in mp:
                            t.id = mp[t.id]
        elif "_moteur_" in n.name or "_flamme_" in n.name:
            _drive_thrust(n, root)
            if "_flamme_" in n.name:
                _drive_plume_scale(n, root)
    return root


def build_ship(kind, faction, name=None, collection=None, reuse=True):
    """Construit un vaisseau et renvoie son EMPTY racine (voir l'en-tête du module pour les conventions).
    reuse=True : si ce type a déjà été construit dans ce fichier, copie rapide qui partage les maillages
    (données liées, comme Alt+D) au lieu de tout reconstruire. reuse=False : géométrie indépendante."""
    if not _BUILDERS:
        _register()
    if kind not in KINDS:
        raise ValueError("kind inconnu : %r (attendu : %s)" % (kind, ", ".join(KINDS)))
    if faction not in FACTIONS:
        raise ValueError("faction inconnue : %r (attendu : joueur, ennemi)" % (faction,))
    name = name or "%s_%s" % (kind, faction)
    name = _unique_name(name)
    if reuse:
        tpl = _template(kind, faction)
        if tpl is not None:
            return _copy_ship(tpl, name, collection)
    S = Ship(kind, faction, name, collection)
    _BUILDERS[(kind, faction)](S)
    if kind in FIGHTERS:
        _chase_cam(S)
    root = S.finish()
    _TEMPLATES[(kind, faction)] = root.name
    return root


# =====================================================================================
# Studio de rendu (aperçus, icônes) — facultatif pour la cinématique
# =====================================================================================

def use_gpu(scene=None):
    """Active le rendu Cycles sur GPU (OptiX, sinon CUDA/HIP) si disponible."""
    sc = scene or bpy.context.scene
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        for t in ("OPTIX", "CUDA", "HIP", "ONEAPI"):
            try:
                prefs.compute_device_type = t
                prefs.get_devices()
                devs = [d for d in prefs.devices if d.type == t]
                if devs:
                    for d in prefs.devices:
                        d.use = d.type == t
                    sc.cycles.device = "GPU"
                    return t
            except Exception:
                continue
    except Exception:
        pass
    sc.cycles.device = "CPU"
    return "CPU"


def setup_studio(scene=None, samples=64, transparent=True, engine="CYCLES", world_strength=1.0):
    """Éclairage studio « espace » : clé chaude, contre-jour froid (liseré), débouchage faible, ciel en dégradé sombre."""
    sc = scene or bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE" if engine.startswith("BLENDER_EEVEE") or engine == "EEVEE" else "CYCLES"
    if sc.render.engine == "CYCLES":
        sc.cycles.samples = samples
        sc.cycles.use_denoising = True
        sc.cycles.use_adaptive_sampling = True
        sc.cycles.max_bounces = 6
        sc.cycles.caustics_reflective = False
        sc.cycles.caustics_refractive = False
        use_gpu(sc)
    else:
        try:
            sc.eevee.taa_render_samples = samples
        except Exception:
            pass
    sc.render.film_transparent = transparent
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.view_settings.view_transform = "AgX"
    for look in ("AgX - Medium High Contrast", "AgX - Punchy", "None"):
        try:
            sc.view_settings.look = look
            break
        except Exception:
            continue
    w = bpy.data.worlds.get("GT_studio") or bpy.data.worlds.new("GT_studio")
    sc.world = w
    if w.node_tree is None:
        w.use_nodes = True
    nt = w.node_tree
    for nd in list(nt.nodes):
        nt.nodes.remove(nd)
    b = _NB(nt)
    out = b.n("ShaderNodeOutputWorld")
    tc = b.n("ShaderNodeTexCoord")
    x, y, z = b.sep(tc.outputs["Generated"])
    ramp = b.n("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[0].color = 0.0, (0.004, 0.005, 0.008, 1)
    els[1].position, els[1].color = 1.0, (0.10, 0.12, 0.16, 1)
    els.new(0.55).color = (0.035, 0.04, 0.055, 1)
    b.link(b.math("MULTIPLY_ADD", z, 0.5, 0.5), ramp.inputs[0])
    bg = b.n("ShaderNodeBackground")
    b.link(ramp.outputs[0], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = world_strength
    b.link(bg.outputs[0], out.inputs["Surface"])
    for nm in ("GT_cle", "GT_contre", "GT_debouche"):
        ob = bpy.data.objects.get(nm)
        if ob:
            bpy.data.objects.remove(ob)
    for nm, energy, col, d, ang in (("GT_cle", 4.5, (1.0, 0.95, 0.88), (0.55, 0.5, 0.75), 3.0),
                                    ("GT_contre", 7.0, (0.55, 0.75, 1.0), (-0.5, -0.8, 0.35), 2.0),
                                    ("GT_debouche", 0.5, (0.7, 0.75, 0.9), (-0.8, 0.5, -0.3), 20.0)):
        ld = bpy.data.lights.new(nm, "SUN")
        ld.energy = energy
        ld.color = col
        ld.angle = math.radians(ang)
        ob = bpy.data.objects.new(nm, ld)
        sc.collection.objects.link(ob)
        ob.rotation_euler = Vector(d).normalized().to_track_quat("Z", "Y").to_euler()
    return sc


def ship_points(root, skip=("_flamme_",)):
    """Points (monde) des maillages d'un vaisseau (sous-échantillonnés), pour le cadrage."""
    bpy.context.view_layer.update()
    pts = []
    for ob in [root] + list(root.children_recursive):
        if ob.type != "MESH" or any(s in ob.name for s in skip):
            continue
        vs = ob.data.vertices
        step = max(1, len(vs) // 4000)
        mw = ob.matrix_world
        pts += [mw @ vs[i].co for i in range(0, len(vs), step)]
    return pts


def frame_camera(cam, pts, direction=(-1.0, 1.25, 0.8), fill=0.9, lens=60.0, aspect=1.0):
    """Place une caméra perspective regardant les points pts depuis `direction` (vecteur vers la caméra)."""
    d = Vector(direction).normalized()
    c = sum(pts, Vector()) / len(pts)
    rad = max((p - c).length for p in pts)
    cam.data.type = "PERSP"
    cam.data.lens = lens
    cam.data.sensor_fit = "HORIZONTAL" if aspect >= 1 else "VERTICAL"
    cam.location = c + d * rad * 4.0
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    bpy.context.view_layer.update()
    Mi = cam.matrix_world.inverted()
    xs, ys = [], []
    for p in pts:
        q = Mi @ p
        xs.append(q.x / -q.z)
        ys.append(q.y / -q.z)
    sx = 1.0 if aspect >= 1 else aspect
    sy = 1.0 / aspect if aspect >= 1 else 1.0
    span = max((max(xs) - min(xs)) / sx, (max(ys) - min(ys)) / sy) / fill
    sensor = 36.0
    cam.data.sensor_width = sensor
    cam.data.sensor_height = sensor
    cam.data.lens = sensor / span
    cam.data.shift_x = (max(xs) + min(xs)) / 2 / span
    cam.data.shift_y = (max(ys) + min(ys)) / 2 / span
    cam.data.clip_start = max(0.01, rad * 0.01)
    cam.data.clip_end = rad * 100
    return cam
