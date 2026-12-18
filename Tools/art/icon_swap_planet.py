"""Remplace la planète bleue de l'illustration d'icône par la planète du jeu (hub_planete_*).

La planète est re-rendue en numpy avec le même calcul que le shader Planet3D (surface, nuages,
reflet de l'océan, atmosphère), puis collée sous le vaisseau, qui est gardé tel quel.

Usage : python Tools/art/icon_swap_planet.py <illustration.png> [sortie.png] [rotation] [inclinaison]
Sortie par défaut : Assets/Icons/app_icon_ios.png (1024 x 1024, RVB opaque).
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter
from scipy import ndimage

ROOT = Path(__file__).resolve().parents[2]
TEX = ROOT / "Assets" / "Resources" / "Textures"

# Limbe de la planète de l'illustration, ajusté sur son bord (pixels).
CX, CY, R = 526.9, 1461.7, 669.5
LIGHT = np.array([-0.45, 0.5, 0.74])  # vers le soleil, comme le vaisseau (haut gauche)
ATMO = np.array([0.35, 0.62, 1.0])
SPIN, TILT = 90.0, -50.0  # face de la planète tournée vers nous ; tilt < 0 : pôle nord loin de nous


def rot(ax, ay, az):
    ax, ay, az = np.radians([ax, ay, az])
    rx = np.array([[1, 0, 0], [0, np.cos(ax), -np.sin(ax)], [0, np.sin(ax), np.cos(ax)]])
    ry = np.array([[np.cos(ay), 0, np.sin(ay)], [0, 1, 0], [-np.sin(ay), 0, np.cos(ay)]])
    rz = np.array([[np.cos(az), -np.sin(az), 0], [np.sin(az), np.cos(az), 0], [0, 0, 1]])
    return rz @ ry @ rx


def sample(tex, u, v):
    """Échantillonnage bilinéaire, u enroulé, v = 0 en bas (convention Unity)."""
    h, w = tex.shape[:2]
    x = (u % 1.0) * w - 0.5
    y = (1.0 - np.clip(v, 0, 1)) * h - 0.5
    x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = (x - x0)[..., None], (y - y0)[..., None]
    x1, y0c, y1 = (x0 + 1) % w, np.clip(y0, 0, h - 1), np.clip(y0 + 1, 0, h - 1)
    x0 %= w
    return ((tex[y0c, x0] * (1 - fx) + tex[y0c, x1] * fx) * (1 - fy)
            + (tex[y1, x0] * (1 - fx) + tex[y1, x1] * fx) * fy)


def render_planet(size, spin, tilt):
    hgt, wid = size
    ys, xs = np.mgrid[0:hgt, 0:wid].astype(float)
    nx, ny = (xs + 0.5 - CX) / R, -(ys + 0.5 - CY) / R
    d2 = nx * nx + ny * ny
    inside = d2 < 1.0
    nz = np.sqrt(np.clip(1 - d2, 0, 1))
    n = np.stack([nx, ny, nz], -1)

    # Repère objet de la sphère du jeu : axe incliné comme dans HubDecor, puis rotation propre.
    m = rot(tilt, 0, -22) @ rot(0, spin, 0)
    o = n @ m  # vue -> objet (m orthogonale)
    theta = np.arccos(np.clip(-o[..., 1], -1, 1))
    phi = np.arctan2(o[..., 2], o[..., 0])
    u, v = phi / (2 * np.pi), theta / np.pi

    surf = np.asarray(Image.open(TEX / "hub_planete_surface.png"), dtype=np.float32) / 255
    cl = np.asarray(Image.open(TEX / "hub_planete_nuages.png"), dtype=np.float32) / 255
    s = sample(surf, u, v)
    c = sample(cl, u, v)
    shadow = sample(cl[..., :1], u + 0.004, v - 0.003)[..., 0]

    l = LIGHT / np.linalg.norm(LIGHT)
    ndl = n @ l
    day = np.clip((ndl + 0.12) / 0.67, 0, 1)
    day = day * day * (3 - 2 * day)
    ground = s[..., :3] * (1 - shadow * 0.45)[..., None]
    h = l + np.array([0, 0, 1.0])
    h /= np.linalg.norm(h)
    spec = np.clip(n @ h, 0, 1) ** 70 * s[..., 3] * (1 - c[..., 0]) * 0.9
    col = (ground * (1 - c[..., :1]) + np.array([0.95, 0.96, 1.0]) * c[..., :1]) * day[..., None]
    col += (spec * day)[..., None] * np.array([1, 0.93, 0.8])
    night = 1 - np.clip((ndl + 0.3) / 0.35, 0, 1)
    col += (c[..., 1] * night * (1 - c[..., 0] * 0.8))[..., None] * np.array([1.0, 0.68, 0.32]) * 1.1
    fres = (1 - np.clip(nz, 0, 1)) ** 2.6
    col += ATMO * (fres * np.clip(ndl * 0.9 + 0.35, 0, 1) * 1.5)[..., None]
    col = col * (1 - fres[..., None] * 0.5) + col * np.array([0.85, 0.92, 1.05]) * fres[..., None] * 0.5
    col += 0.012
    return np.clip(col, 0, 1), inside, np.sqrt(d2)


def ship_mask(img, inside):
    """Ce qui est devant la planète : tout ce qui n'est pas bleu planète et touche l'extérieur du disque."""
    r, g, b = img[..., 0] * 255, img[..., 1] * 255, img[..., 2] * 255
    planet_col = (b > r + 18) & (b > 60) & ~((g > 125) & (b > 150))  # pas les flammes cyan
    not_planet = ~planet_col & inside
    # Le vaisseau passe devant le limbe : on garde ce qui part d'une bande juste sous le bord
    # (les nuages clairs, isolés dans le disque, ne sont pas pris).
    band = inside & ndimage.binary_dilation(~inside, iterations=4)
    lab, _ = ndimage.label(not_planet)
    keep = np.unique(lab[band & not_planet & (lab > 0)])
    keep = [k for k in keep if (lab == k).sum() > 500]
    mask = np.isin(lab, keep)
    # Bouche les trous (ombres bleu nuit de la coque) en comptant l'espace comme du vaisseau.
    mask = ndimage.binary_fill_holes(mask | ~inside) & inside
    return mask


def main():
    src = Path(sys.argv[1])
    out = Path(sys.argv[2]) if len(sys.argv) > 2 else ROOT / "Assets" / "Icons" / "app_icon_ios.png"
    spin = float(sys.argv[3]) if len(sys.argv) > 3 else SPIN
    tilt = float(sys.argv[4]) if len(sys.argv) > 4 else TILT
    img = np.asarray(Image.open(src).convert("RGB"), dtype=np.float32) / 255
    planet, inside, dist = render_planet(img.shape[:2], spin, tilt)

    ship = ship_mask(img, inside)
    # La coque continue de l'autre côté du limbe (sinon le bord antialiasé de la planète la raye).
    ship |= ndimage.binary_dilation(ship, iterations=3) & ~inside
    # Liseré doux de la coque, et limbe antialiasé (1,5 px).
    ship_a = np.asarray(Image.fromarray((ship * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8)),
                        dtype=np.float32) / 255
    ship_a = np.maximum(ship_a, ship.astype(np.float32))
    edge = np.clip((1.0 - dist) * R / 1.5 + 0.5, 0, 1)
    # Le halo bleu d'origine au bord de la planète, côté espace, est remplacé par celui du jeu.
    halo = np.clip(1 - (dist - 1) * R / 14, 0, 1) * (dist >= 1) * (1 - ship_a)
    # Hors du disque, on ne touche qu'au fond : espace sombre ou halo bleuté, pas la coque beige
    # ni les flammes cyan des réacteurs.
    r, g, b = img[..., 0], img[..., 1], img[..., 2]
    dark = np.clip((0.35 - img.max(-1)) / 0.15, 0, 1)
    bluish = (b > r + 0.07) & ~((g > 0.49) & (b > 0.59))
    dark = np.maximum(dark, bluish * 1.0)
    halo *= dark
    space = np.array([10, 16, 38]) / 255
    base = img * (1 - halo[..., None]) + space * halo[..., None]
    glow = (np.clip(1 - (dist - 1) * R / 10, 0, 1) ** 2 * (dist >= 1) * 0.55 * (1 - ship_a) * dark)[..., None]
    base = base + ATMO * glow * 0.6
    a = (edge * (1 - ship_a))[..., None]
    res = base * (1 - a) + planet * a
    Image.fromarray((np.clip(res, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(out)
    print("écrit", out)


if __name__ == "__main__":
    main()
