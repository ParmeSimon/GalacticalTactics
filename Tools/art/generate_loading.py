"""
Barre de l'écran de chargement (Assets/Resources/UI/chargement_barre.png et chargement_barre_plein.png),
dans le style des boutons : métal biseauté, angles coupés, filet doré. Découpe en 9 : bordures 28 x 24 px.
Le fond spatial est rendu par loading_background.py.

Lancement : python Tools/art/generate_loading.py
"""
import os

import numpy as np
from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Resources", "UI")
W, H, SS = 128, 64, 4


def chamfer(inset, cut):
    """Distance signée (px, positive dedans) à un rectangle aux angles coupés."""
    y, x = np.mgrid[0:H * SS, 0:W * SS]
    x, y = (x + 0.5) / SS, (y + 0.5) / SS
    dx, dy = np.minimum(x, W - x) - inset, np.minimum(y, H - y) - inset
    return np.minimum(np.minimum(dx, dy), (dx + dy - cut) / np.sqrt(2)), y


def layer(img, mask, rgb, alpha=1.0):
    a = np.clip(mask, 0, 1)[..., None] * alpha
    rgb = np.broadcast_to(np.asarray(rgb, dtype=float), img.shape[:2] + (3,))
    out_a = a + img[..., 3:] * (1 - a)
    img[..., :3] = np.where(out_a > 1e-6, (rgb * a + img[..., :3] * img[..., 3:] * (1 - a)) / np.maximum(out_a, 1e-6), 0)
    img[..., 3:] = out_a


def save(img, name):
    pm = img.copy()
    pm[..., :3] *= pm[..., 3:]
    pm = pm.reshape(H, SS, W, SS, 4).mean(axis=(1, 3))
    pm[..., :3] = np.where(pm[..., 3:] > 1e-4, pm[..., :3] / np.maximum(pm[..., 3:], 1e-4), 0)
    Image.fromarray((np.clip(pm, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(OUT, name + ".png"))


def edge(d):
    return np.clip(d * SS + 0.5, 0, 1)


def band(d, a, b):
    return edge(d - a) * edge(b - d)


def frame():
    img = np.zeros((H * SS, W * SS, 4))
    d, y = chamfer(4, 14)
    layer(img, np.clip(1 + d / 4, 0, 1) ** 2, (0, 0, 0), 0.55)                       # ombre portée
    t = (y / H)[..., None]
    layer(img, edge(d), np.array([0.50, 0.55, 0.64]) * (1 - t) + np.array([0.20, 0.23, 0.30]) * t)  # métal
    layer(img, band(d, 0, 1), (0.74, 0.79, 0.87), 0.6)
    layer(img, edge(d - 4), np.array([0.015, 0.025, 0.05]) * (1 - t) + np.array([0.05, 0.075, 0.13]) * t)  # creux
    layer(img, band(d, 5, 6.2), (0.86, 0.62, 0.30), 0.85)                            # filet doré
    save(img, "chargement_barre")


def fill():
    img = np.zeros((H * SS, W * SS, 4))
    d, y = chamfer(14, 8)
    t = (np.clip((y - 14) / (H - 28), 0, 1))[..., None]
    top, mid, low = np.array([1.0, 0.93, 0.72]), np.array([1.0, 0.74, 0.32]), np.array([0.66, 0.38, 0.12])
    col = np.where(t < 0.4, top + (mid - top) * (t / 0.4), mid + (low - mid) * ((t - 0.4) / 0.6))
    layer(img, np.clip(1 + d / 8, 0, 1) ** 2.2, (1.0, 0.62, 0.22), 0.40)             # lueur
    layer(img, edge(d), col)
    layer(img, band(d, 0, 1), (1, 0.97, 0.85), 0.7)
    save(img, "chargement_barre_plein")


frame()
fill()
