# Draws the pictures the Unity trees and bushes are made of (SwedishTree.cs): leaf.png, nine twigs with see-through
# background, and bark.jpg, birch on the left half and brown bark on the right. Everything is drawn here, no sources.
#   python3 scripts/unity/tree_textures.py <output folder>       needs numpy and Pillow
import sys, math, numpy as np
from PIL import Image, ImageDraw, ImageFilter
out = sys.argv[1]; C = 340; K = 4; S = C * K
def leaf(d, x, y, a, L, w, col, vein=True):
    ca, sa = math.cos(a), math.sin(a); pt = lambda u, v: (x + ca * u * L - sa * v * w, y + sa * u * L + ca * v * w)
    prof = [(0, 0), (.12, .55), (.3, .95), (.5, .9), (.72, .55), (.9, .18), (1, 0)]
    d.polygon([pt(u, v) for u, v in prof] + [pt(u, -v) for u, v in prof[::-1]], fill=col)
    half = tuple(int(c * .82) for c in col[:3]) + (255,)
    d.polygon([pt(u, v) for u, v in prof], fill=half)                       # one half of the leaf catches less light
    if vein: d.line([pt(0, 0), pt(.95, 0)], fill=tuple(min(255, int(c * 1.18)) for c in col[:3]) + (255,), width=3)
def green(r, base, spread=.22):
    k = 1 + r.uniform(-spread, spread); y = r.uniform(-.06, .10)
    return (int(np.clip(base[0] * (k + y), 0, 255)), int(np.clip(base[1] * k, 0, 255)), int(np.clip(base[2] * (k - y), 0, 255)), 255)
def cell(): im = Image.new('RGBA', (S, S)); return im, ImageDraw.Draw(im)
def leafy(seed, base, n, L, w, reach, hang=False, flowers=None):
    r = np.random.default_rng(seed); im, d = cell(); twig = (92, 72, 54, 255); tips = []
    for k in range(9 if hang else 11):
        if hang:                                                          # birch: thin twigs hanging down
            x, y = S * (.14 + .09 * k) + r.uniform(-30, 30), S * r.uniform(.04, .2); a = math.pi / 2 + r.uniform(-.25, .25); m = 22
        else: x, y = S * .5, S * .5; a = k / 11 * 2 * math.pi + r.uniform(-.25, .25); m = 16
        step = S * reach / m * (1 if hang else r.uniform(.6, 1.08))
        for i in range(m):
            nx, ny = x + math.cos(a) * step, y + math.sin(a) * step; d.line([(x, y), (nx, ny)], fill=twig, width=7 if i < 6 else 4); x, y = nx, ny; a += r.uniform(-.2, .2); tips.append((x, y, a))
            if not hang and i > 3 and i % 3 == 1:                         # side shoots fill the space between the main ones
                for q in (-1, 1):
                    u, v, e = x, y, a + q * r.uniform(.5, 1.0)
                    for _ in range(int(r.integers(3, 7))):
                        nu, nv = u + math.cos(e) * step, v + math.sin(e) * step
                        if math.hypot(nu - S / 2, nv - S / 2) > S * .42: break
                        d.line([(u, v), (nu, nv)], fill=twig, width=3); u, v = nu, nv; tips.append((u, v, e))
    r.shuffle(tips)
    for layer in range(n):
        x, y, a = tips[layer % len(tips)]; k = .62 + .5 * layer / n                         # leaves on top are lighter
        c = green(r, [v * k for v in base]); leaf(d, x + r.uniform(-14, 14), y + r.uniform(-14, 14), a + r.choice([-1, 1]) * r.uniform(.3, 1.5), L * r.uniform(.75, 1.15), w * r.uniform(.8, 1.1), c)
    if flowers:
        col, num, size, shape = flowers
        for _ in range(num):
            x, y, a = tips[r.integers(len(tips))]
            if shape == 'cone':                                            # lilac: upright clusters
                for q in range(70): t = r.random(); e = size * (1 - t) * .5; px, py = x + r.uniform(-e, e), y - t * size * 1.7; c = green(r, col, .16); d.ellipse([px - 11, py - 11, px + 11, py + 11], fill=c)
            else:
                for q in range(9): an = q * .7; c = green(r, col, .12); px, py = x + math.cos(an) * size * .5, y + math.sin(an) * size * .5; d.ellipse([px - size * .42, py - size * .42, px + size * .42, py + size * .42], fill=c)
                d.ellipse([x - size * .3, y - size * .3, x + size * .3, y + size * .3], fill=tuple(int(v * .82) for v in col) + (255,))
    return im
def needles(seed, base, kind):
    r = np.random.default_rng(seed); im, d = cell(); brown = (104, 74, 52, 255)
    if kind == 'pine':
        for k in range(26):                                               # tufts on short shoots
            a = r.uniform(0, 2 * math.pi); q = S * .34 * math.sqrt(r.random()); x, y = S * .5 + math.cos(a) * q, S * .5 + math.sin(a) * q; d.line([(S * .5, S * .5), (x, y)], fill=brown, width=9)
        for k in range(46):
            a = r.uniform(0, 2 * math.pi); q = S * .36 * math.sqrt(r.random()); x, y = S * .5 + math.cos(a) * q, S * .5 + math.sin(a) * q; b = .6 + .55 * k / 46
            for i in range(64): an = r.uniform(0, 2 * math.pi); L = S * r.uniform(.07, .125); d.line([(x, y), (x + math.cos(an) * L, y + math.sin(an) * L)], fill=green(r, [v * b for v in base]), width=7)
    else:                                                                  # spruce: a flat branch, base at the left, side shoots with needles
        d.line([(0, S * .5), (S * .95, S * .5)], fill=brown, width=16)
        for k in range(17):
            t = k / 17; x = S * (.03 + .9 * t)
            for s in (-1, 1):
                L = S * .43 * (1 - t * .82) * r.uniform(.8, 1.05); a = s * (1.0 - .35 * t) + r.uniform(-.1, .1); ex, ey = x + math.cos(a) * L, S * .5 + math.sin(a) * L; d.line([(x, S * .5), (ex, ey)], fill=brown, width=6)
                for i in range(int(L / 9)):
                    u = i * 9 / L; px, py = x + (ex - x) * u, S * .5 + (ey - S * .5) * u
                    for g in (-1, 1): an = a + g * .85; d.line([(px, py), (px + math.cos(an) * 40, py + math.sin(an) * 40)], fill=green(r, base), width=7)
    return im
def grass(seed):
    r = np.random.default_rng(seed); im, d = cell()
    for k in range(230):
        x = S * r.uniform(.12, .88); L = S * r.uniform(.35, .85); lean = r.uniform(-.28, .28) * L; c = green(r, (112, 142, 66)); d.polygon([(x - 9, S), (x + 9, S), (x + lean * .4 + 5, S - L * .6), (x + lean, S - L)], fill=c)
    for k in range(26):
        x, y = S * r.uniform(.15, .85), S * r.uniform(.2, .6); c = [(238, 236, 226, 255), (236, 196, 70, 255), (120, 104, 190, 255)][k % 3]
        for q in range(6): d.ellipse([x + math.cos(q) * 20 - 15, y + math.sin(q) * 20 - 15, x + math.cos(q) * 20 + 15, y + math.sin(q) * 20 + 15], fill=c)
    return im
cells = [leafy(1, (120, 152, 66), 520, 74, 27, .036 * 22, True), leafy(2, (92, 128, 58), 520, 92, 40, .43), needles(3, (86, 112, 74), 'pine'),
         needles(4, (62, 92, 58), 'spruce'), leafy(5, (84, 122, 60), 520, 84, 36, .42, flowers=((176, 138, 200), 13, 120, 'cone')), leafy(6, (96, 130, 62), 560, 66, 28, .42, flowers=((236, 234, 226), 30, 46, 'ball')),
         leafy(7, (88, 122, 60), 540, 74, 32, .42, flowers=((206, 92, 118), 15, 60, 'ball')), grass(8), leafy(9, (110, 134, 62), 560, 80, 42, .43)]
at = np.zeros((1024, 1024, 4), np.float32)
for i, im in enumerate(cells):
    small = np.asarray(im.resize((C, C), Image.LANCZOS).convert('RGBa').convert('RGBA'), np.float32)
    x, y = i % 3 * 341 + 1, 1024 - (i // 3 + 1) * 341 - 1; at[y:y + C, x:x + C] = small   # cell 0 at the bottom left, as in UV
rgb, al = at[..., :3], at[..., 3:]                                         # colour under the see-through part: no dark rims in the distance
w = np.where(al > 200, al, 0); acc = rgb * w
def blur(ch, rad):
    for ax in (0, 1):
        c = np.cumsum(np.pad(ch.astype(np.float64), [(rad + 1, rad) if i == ax else (0, 0) for i in (0, 1)]), axis=ax); n = ch.shape[ax]
        ch = (np.take(c, range(2 * rad + 1, n + 2 * rad + 1), ax) - np.take(c, range(n), ax)) / (2 * rad + 1)
    return ch
for rad in (2, 6, 18, 60):
    b = [blur(ch, rad) for ch in (acc[..., 0], acc[..., 1], acc[..., 2], w[..., 0])]
    fill = np.dstack(b[:3]) / np.maximum(b[3][..., None], 1e-3); m = (w[..., 0] < 1) & (b[3] > .5); acc[m] = fill[m] * 2; w[m] = 2
acc[w[..., 0] < 1] = (90, 112, 60); w[w < 1] = 1
rgb = np.where(al > 200, rgb, acc / np.maximum(w, 1e-3))
Image.fromarray(np.dstack([np.clip(rgb, 0, 255), al]).astype('uint8')).save(out + '/leaf.png')
# bark, repeating upwards: birch white with dark lines across, and furrowed brown
r = np.random.default_rng(11); H = 512; b = Image.new('RGB', (H, H), (214, 212, 204)); d = ImageDraw.Draw(b)
def wrapdraw(x, y, w, h, c):
    for oy in (-H, 0, H): d.ellipse([x - w, y - h + oy, x + w, y + h + oy], fill=c)
for _ in range(150): g = int(r.uniform(186, 228)); wrapdraw(r.uniform(0, 256), r.uniform(0, H), r.uniform(10, 50), r.uniform(4, 16), (g, g - 2, g - 9))
for _ in range(64): g = int(r.uniform(50, 110)); wrapdraw(r.uniform(0, 256), r.uniform(0, H), r.uniform(5, 26), r.uniform(1, 3), (g, g - 4, g - 8))
for _ in range(7): wrapdraw(r.uniform(20, 236), r.uniform(0, H), r.uniform(12, 26), r.uniform(5, 13), (48, 44, 40))
d.rectangle([256, 0, H, H], fill=(112, 92, 74))
for _ in range(420):
    x, y, L = r.uniform(256, H), r.uniform(0, H), r.uniform(20, 80); k = r.uniform(.6, 1.25); c = tuple(int(v * k) for v in (112, 92, 74))
    for oy in (-H, 0, H): d.line([(x, y + oy), (x + r.uniform(-5, 5), y + L + oy)], fill=c, width=int(r.uniform(2, 6)))
b.filter(ImageFilter.GaussianBlur(.8)).save(out + '/bark.jpg', quality=88)
