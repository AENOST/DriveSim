#!/usr/bin/env python3
"""The pictures of the ground: asphalt, paving slabs, granite setts and grass, from Poly Haven's CC0 photographs.

Each becomes two files in Assets/ThirdParty/PolyHaven/Resources/DriveSim/CC0/Ground:
  <name>.jpg         the colour. Evened out, so the repeats do not show, and (all but grass) grey round 0.88, so the game can tint it
  <name>_relief.png  how the surface slopes (rg, 0.5 = flat), how deep in a crease (b), how rough (a): what Surface.shader reads

Needs Pillow, numpy and scipy. Run: python3 scripts/unity/ground_textures.py <folder with the 1k jpg downloads>
Downloads: https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/<asset>/<asset>_<diff|nor_gl|rough|ao>_1k.jpg, saved as <asset>_<map>.jpg
"""
import os, sys
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

OUT = os.path.join(os.path.dirname(__file__), '../../apps/unity/Assets/ThirdParty/PolyHaven/Resources/DriveSim/CC0/Ground')
# name, asset, contrast, slope strength, pixels of the relief
JOBS = [('asphalt', 'asphalt_04', 1.7, 1.5, 1024), ('paving', 'concrete_pavement_02', 1.5, 1.8, 1024),
        ('setts', 'square_cobblestone', 1.0, 1.0, 512), ('grass', 'grass_ground', 1.0, 1.0, 512)]
GRASS = np.array([0.255, 0.350, 0.140])   # the game's own green: between the two SceneLook draws without the picture


def read(src, asset, kind, mode='RGB'):
    return np.asarray(Image.open(os.path.join(src, f'{asset}_{kind}.jpg')).convert(mode), np.float32) / 255


def even(a, sigma=90):
    """Takes away what is lighter or darker over large distances; the picture wraps round."""
    low = gaussian_filter(a, [sigma, sigma] + [0] * (a.ndim - 2), mode='wrap')
    return a / np.maximum(low, 1e-3)


def main(src):
    os.makedirs(OUT, exist_ok=True)
    for name, asset, contrast, slope, size in JOBS:
        d = even(read(src, asset, 'diff'))
        if name == 'grass':
            lum = d.mean(2, keepdims=True)
            c = GRASS * (1 + (lum - 1) * contrast) * (1 + (d / np.maximum(lum, 1e-3) - 1) * 0.5)
        else:
            lum = 1 + (d.mean(2) - 1) * contrast
            lum = np.where(lum > 1, 1 + (1 - np.exp(-(lum - 1) * 7)) / 7, lum)   # the lightest stones bend off instead of clipping
            c = np.repeat((lum * 0.88)[..., None], 3, 2)
        Image.fromarray((np.clip(c, 0, 1) * 255 + 0.5).astype(np.uint8)).save(os.path.join(OUT, name + '.jpg'), quality=90)

        n = read(src, asset, 'nor_gl') * 2 - 1
        s = np.clip(-n[..., :2] / np.maximum(n[..., 2:], 0.2) * slope, -1, 1)
        s -= s.mean((0, 1))
        ao, rough = read(src, asset, 'ao', 'L'), read(src, asset, 'rough', 'L')
        rough = np.clip(0.5 + (rough - rough.mean()) * 1.4, 0, 1)   # round half: the material's smoothness sets the level
        # Slopes here are of the height (uphill positive), as LookMat.AddRelief works them out; rows run the other way in the file.
        r = np.dstack([s[..., 0] * 0.5 + 0.5, s[..., 1] * 0.5 + 0.5, ao, rough])
        im = Image.fromarray((np.clip(r, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGBA')
        if size != im.width:
            bands = [b.resize((size, size), Image.BOX) for b in im.split()]   # each on its own: resizing RGBA weighs colour by alpha
            im = Image.merge('RGBA', bands)
        im.save(os.path.join(OUT, name + '_relief.png'), optimize=True)


if __name__ == '__main__':
    main(sys.argv[1])
