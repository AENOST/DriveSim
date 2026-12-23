# Draws street.png, the cut-out pictures for the things on the pavement (SwedishStreet.cs): bikes, signboards, manhole
# covers, sealed cracks. Everything is drawn here, no sources, no real businesses.
#   python3 scripts/unity/street_textures.py <output folder>       needs numpy, Pillow and the DejaVu fonts
import sys, math, numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
out = sys.argv[1]; K = 3; F = '/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf'
A = Image.new('RGBA', (1024, 1024))
def put(im, x, y, w, h): A.paste(im.resize((w, h), Image.LANCZOS), (x, y))
def cell(w, h): im = Image.new('RGBA', (w * K, h * K)); return im, ImageDraw.Draw(im)
def bike(lady):                                    # 1.80 x 1.05 m on 512 x 300; the frame is white, so the colour in the vertices paints it
    im, d = cell(512, 300); m = 512 * K / 1.8; P = lambda x, y: (x * m, 300 * K - y * m)
    def line(pts, w, c): d.line([P(*p) for p in pts], fill=c, width=int(w * m), joint='curve')
    def ring(x, y, r, w, c): a, b = P(x, y); d.ellipse([a - r * m, b - r * m, a + r * m, b + r * m], outline=c, width=int(w * m))
    tyre, rim, dark, paint, steel = (26, 26, 28, 255), (150, 152, 156, 255), (44, 44, 46, 255), (246, 246, 246, 255), (176, 178, 182, 255)
    bw, fw, bb, seat, head = (.35, .345), (1.45, .345), (.80, .30), (.66, .80), (1.24, .82)
    for w in (bw, fw):
        for k in range(14): a = k * math.pi / 7; line([w, (w[0] + math.cos(a) * .3, w[1] + math.sin(a) * .3)], .005, (120, 122, 126, 255))
        ring(*w, .315, .014, rim); ring(*w, .342, .032, tyre); ring(*w, .03, .03, dark)
    for w in (bw, fw):                                                        # mudguards
        a, b = P(*w); r = .368 * m; d.arc([a - r, b - r, a + r, b + r], 185 if w is bw else 200, 350 if w is bw else 330, fill=paint, width=int(.018 * m))
    line([bw, bb], .02, paint); line([bw, (.69, .70)], .018, paint); line([bb, seat], .034, paint)
    if lady: line([bb, (1.05, .42), (1.27, .72)], .036, paint)
    else: line([bb, (1.27, .72)], .036, paint); line([(.685, .70), head], .034, paint)
    line([fw, (1.32, .60), head, (1.22, .93)], .028, paint); line([(1.22, .93), (1.10, .97), (1.04, .95)], .024, steel); line([(1.10, .97), (1.02, .95)], .034, dark)
    line([seat, (.655, .86)], .024, steel); d.polygon([P(.50, .90), P(.55, .93), P(.80, .895), (P(.80, .88)), P(.62, .86), P(.53, .86)], fill=dark)
    ring(*bb, .09, .02, dark); line([(bb[0], bb[1]), (bb[0] + .05, bb[1] - .16)], .02, steel); line([(bb[0], bb[1] - .16), (bb[0] + .11, bb[1] - .16)], .025, dark)
    line([(.35, .43), (.80, .39)], .02, dark); line([(.10, .73), (.55, .73)], .02, dark); line([bw, (.16, .73)], .012, dark); line([bw, (.45, .73)], .012, dark)
    line([(.70, .28), (.60, .02)], .018, dark)
    if lady:                                                                  # wicker basket
        d.polygon([P(1.30, .92), P(1.62, .92), P(1.57, .68), P(1.34, .68)], fill=(150, 112, 70, 255))
        for k in range(5): line([(1.31 + .005 * k, .90 - .05 * k), (1.61 - .008 * k, .90 - .05 * k)], .008, (108, 78, 46, 255))
        for k in range(8): line([(1.32 + .04 * k, .92), (1.35 + .031 * k, .68)], .006, (112, 82, 50, 255))
    else: d.ellipse([*P(1.29, .80), *P(1.37, .72)], fill=(236, 236, 226, 255))
    return im
put(bike(False), 0, 0, 512, 300); put(bike(True), 512, 0, 512, 300)
def text(d, cx, y, s, size, c):
    f = ImageFont.truetype(F, size * K); w = d.textlength(s, font=f); d.text((cx * K - w / 2, y * K), s, font=f, fill=c)
r = np.random.default_rng(3)
def board(lines, accent):
    im, d = cell(180, 256); d.rectangle([0, 0, 180 * K, 256 * K], fill=(92, 62, 40, 255)); d.rectangle([9 * K, 9 * K, 171 * K, 247 * K], fill=(38, 42, 41, 255))
    for _ in range(60): x, y = r.integers(10, 170) * K, r.integers(10, 245) * K; d.line([(x, y), (x + 40 * K, y + r.integers(-6, 6) * K)], fill=(48, 53, 52, 255), width=5)
    y = 24
    for i, (s, z) in enumerate(lines): text(d, 90, y, s, z, accent if i == 0 else (232, 230, 222, 255)); y += z * 1.45
    d.line([(35 * K, (y + 6) * K), (145 * K, (y + 3) * K)], fill=accent, width=3 * K); return im
put(board([('DAGENS', 30), ('LUNCH', 34), ('köttbullar', 21), ('raggmunk', 21), ('sallad', 21)], (242, 206, 96, 255)), 512, 300, 180, 256)
put(board([('FIKA', 46), ('kaffe &', 27), ('kanelbulle', 25)], (240, 170, 150, 255)), 692, 300, 180, 256)
im, d = cell(152, 256); d.rectangle([0, 0, 152 * K, 256 * K], fill=(236, 238, 238, 255)); d.rectangle([6 * K, 6 * K, 146 * K, 250 * K], fill=(74, 158, 190, 255)); text(d, 76, 18, 'GLASS', 34, (255, 255, 255, 255))
for k, c in enumerate([(250, 232, 200, 255), (240, 150, 170, 255), (120, 74, 50, 255)]): x = (40 + 36 * k) * K; d.polygon([(x - 13 * K, 160 * K), (x + 13 * K, 160 * K), (x, 226 * K)], fill=(214, 160, 92, 255)); d.ellipse([x - 17 * K, 118 * K, x + 17 * K, 164 * K], fill=c)
put(im, 872, 300, 152, 256)
im, d = cell(256, 256); c = 128 * K                                          # manhole cover: cast iron, a pattern of studs
d.ellipse([4 * K, 4 * K, 252 * K, 252 * K], fill=(62, 62, 62, 255)); d.ellipse([20 * K, 20 * K, 236 * K, 236 * K], fill=(40, 40, 41, 255)); d.ellipse([25 * K, 25 * K, 231 * K, 231 * K], fill=(74, 73, 71, 255))
for i in range(-5, 6):
    for j in range(-5, 6):
        x, y = i * 18 + (9 if j % 2 else 0), j * 17
        if math.hypot(x, y) < 88: d.rectangle([c + (x - 6) * K, c + (y - 5) * K, c + (x + 6) * K, c + (y + 5) * K], fill=(96, 94, 90, 255) if (i + j) % 2 else (88, 86, 84, 255))
put(im, 0, 300, 256, 256)
im, d = cell(256, 256); d.rectangle([4 * K, 4 * K, 252 * K, 252 * K], fill=(66, 66, 66, 255))   # gully grate
for k in range(7): d.rounded_rectangle([(22 + 31 * k) * K, 24 * K, (40 + 31 * k) * K, 232 * K], 8 * K, fill=(14, 14, 15, 255))
d.rectangle([4 * K, 120 * K, 252 * K, 134 * K], fill=(78, 77, 75, 255)); put(im, 256, 300, 256, 256)
def seal(w, h, n):                                                            # cracks sealed with bitumen, as after every winter
    im, d = cell(w, h)
    for _ in range(n):
        x, y = r.uniform(.05, .2) * w, r.uniform(.2, .8) * h; a = r.uniform(-.2, .2); pts = [(x * K, y * K)]
        while x < w * .93: a = np.clip(a * .9 + (h * .5 - y) / h * .25 + r.uniform(-.5, .5), -.9, .9); x += 11 * math.cos(a); y = np.clip(y + 11 * math.sin(a), 8, h - 8); pts.append((x * K, y * K))
        d.line(pts, fill=(38, 40, 43, 255), width=int(5.5 * K), joint='curve')
        q = int(len(pts) * r.uniform(.3, .6)); x, y = pts[q]; b = [(x, y)]; s = r.choice([-1, 1])
        for _ in range(9): x += 7 * K; y = np.clip(y + s * r.uniform(2, 12) * K, 8 * K, (h - 8) * K); b.append((x, y))
        d.line(b, fill=(38, 40, 43, 255), width=int(4.5 * K), joint='curve')
    return im
put(seal(512, 212, 2), 0, 556, 512, 212); put(seal(512, 212, 1), 512, 556, 512, 212)
im, d = cell(1024, 128)                                                       # a repaired trench: darker asphalt, sealed edge
d.rectangle([6 * K, 6 * K, 1018 * K, 122 * K], fill=(38, 40, 43, 255)); d.rectangle([12 * K, 12 * K, 1012 * K, 116 * K], fill=(50, 54, 60, 255)); put(im, 0, 768, 1024, 128)
A.paste((255, 255, 255, 255), (0, 896, 128, 1024))                             # plain cloth, coloured by the vertices
a = np.asarray(A, np.float32); rgb, al = a[..., :3].copy(), a[..., 3:]        # colour runs on under the see-through part
w = np.where(al > 200, 1., 0.); acc = rgb * w
for rad in (2, 8, 30):
    def blur(ch):
        for ax in (0, 1): c = np.cumsum(np.pad(ch, [(rad + 1, rad) if i == ax else (0, 0) for i in (0, 1)]), axis=ax); n = ch.shape[ax]; ch = (np.take(c, range(2 * rad + 1, n + 2 * rad + 1), ax) - np.take(c, range(n), ax)) / (2 * rad + 1)
        return ch
    b = [blur(acc[..., k]) for k in range(3)]; q = blur(w[..., 0]); m = (w[..., 0] == 0) & (q > .002); acc[m] = (np.dstack(b) / np.maximum(q, 1e-6)[..., None])[m]; w[m] = 1
rgb = np.where(al > 200, rgb, np.where(w > 0, acc, 90)); Image.fromarray(np.dstack([rgb, al]).astype('uint8')).save(out + '/street.png')
