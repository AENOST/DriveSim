"""Browser test for the figure contract between board.js (Core: where figures stand and move) and figures.js
(Visual: what they look like). See docs/agents/figures.md.
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/figures.py [url]

These checks are about meaning, not looks: a restyled car can be any shape or shade, but it must still fit its
lane, face its direction of travel, match its answer button, and "you" must still be the blue car."""
import sys, colorsys
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
# The full study dashboard moved from Home to Theory. Test the same existing flows there.
url += ('&' if '?' in url else '?') + 'view=theory'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

def rgb(c):
    c = c.strip()
    if c.startswith('#'):
        h = c[1:]
        if len(h) == 3: h = ''.join(x * 2 for x in h)
        return tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))
    nums = [float(x) for x in c[c.index('(') + 1:c.index(')')].split(',')[:3]]
    return tuple(x / 255 for x in nums)

def hue(c):
    h, l, s = colorsys.rgb_to_hls(*rgb(c)); return h * 360, s, l

def dist(a, b):
    return sum((x - y) ** 2 for x, y in zip(rgb(a), rgb(b))) ** 0.5

# Size boxes from figures.js (with a little slack for strokes). A figure that outgrows them overlaps the lane
# next to it, which on a junction diagram reads as a different situation.
BOX = {'car': (13, 22), 'ped': (9, 16), 'bike': (7, 15), 'bus': (14, 37), 'emergency': (13, 27), 'police': (13, 13), 'sign': (19, 19), 'light': (9, 18), 'bigsign': (58, 61)}

with sync_playwright() as p:
    b = p.chromium.launch()
    pg = b.new_page(viewport={'width': 420, 'height': 900}, locale='sv-SE')
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)

    api = pg.evaluate("() => window.DSFigures && Object.keys(window.DSFigures).sort()")
    check('figures.js loads before board.js and exposes the agreed functions',
          api is not None and all(k in api for k in ['PALETTE', 'car', 'ped', 'sign', 'light', 'badge', 'bigSign']))
    pal = pg.evaluate("() => window.DSFigures.PALETTE")
    check('the palette has a colour for every actor (YOU, A, B, C, P)', sorted(pal['actor']) == ['A', 'B', 'C', 'P', 'YOU'])

    h, s_, l = hue(pal['actor']['YOU'])
    check('"you" is still a blue car (the alt text says so in both languages)', 190 <= h <= 250 and s_ > 0.35)
    cars = ['YOU', 'A', 'B', 'C']   # all four are cars and any two may share a junction in a future scenario
    close_cars = [(x, y) for i, x in enumerate(cars) for y in cars[i + 1:] if dist(pal['actor'][x], pal['actor'][y]) < 0.25]
    check('the four car colours (YOU, A, B, C) are clearly different from each other', not close_cars)
    if close_cars: print('   too close:', close_cars)
    check('right and wrong rings are different colours', dist(pal['right'], pal['wrong']) > 0.3)

    # Render every junction and every road sign through the real Board, then measure each figure.
    res = pg.evaluate("""() => {
      const D = window.DS, B = window.Board, box = document.createElement('div'); document.body.appendChild(box);
      const out = { figures: [], signsUsed: new Set(), lightsUsed: new Set(), bigsigns: [], cars: 0 };
      const measure = (g, kind, extra) => { const r = g.getBBox();
        out.figures.push(Object.assign({ kind, x0: r.x, y0: r.y, x1: r.x + r.width, y1: r.y + r.height, n: g.childElementCount }, extra || {})); };
      D.SCENARIOS.forEach((s, i) => {
        B.render(box, s, { youLabel: 'DU', alt: 'x' });
        box.querySelectorAll('[data-figure]').forEach(g => {
          const kind = g.dataset.figure, extra = { scen: i };
          if (kind === 'car' || kind === 'ped') {
            extra.id = g.closest('.actor').dataset.id;
            extra.body = getComputedStyle(g.querySelector('.fig-car-body, .fig-ped-body')).fill;
            if (kind === 'car') { out.cars++;
              // which end is the nose: the lamps sit at the front, so their centre must be above (−y) the body's
              const lamps = [...g.querySelectorAll('.fig-car-lamp')].map(l => { const r = l.getBBox(); return r.y + r.height / 2; });
              const body = g.querySelector('.fig-car-body').getBBox();
              extra.noseUp = lamps.length > 0 && lamps.every(y => y < body.y + body.height / 2);
            }
          }
          if (kind === 'sign') out.signsUsed.add(g.dataset.figureKind);
          if (kind === 'light') out.lightsUsed.add(g.dataset.figureKind);
          measure(g, kind, extra);
        });
      });
      D.SIGNS.forEach(sg => { B.drawSign(box, sg.id); const g = box.querySelector('[data-figure=bigsign]');
        if (g) { measure(g, 'bigsign', { id: sg.id }); out.bigsigns.push(sg.id); } });
      out.signsUsed = [...out.signsUsed]; out.lightsUsed = [...out.lightsUsed];
      out.allSigns = D.SIGNS.map(s => s.id);
      return out; }""")

    def fits(f):
        w, hh = BOX[f['kind']]
        return f['x0'] >= -w and f['x1'] <= w and f['y0'] >= -hh and f['y1'] <= hh and f['n'] > 0
    bad = [f for f in res['figures'] if not fits(f)]
    check('every figure is drawn, around (0,0), inside its size box (%d figures across all junctions and signs)' % len(res['figures']), not bad)
    if bad: print('   outside:', bad[:3])
    # Colours only have to differ where the learner must tell figures apart: within one junction. (B, an amber
    # car, and P, an orange pedestrian, are close in colour but never share a junction and differ in shape.)
    by_scen = {}
    for f in res['figures']:
        if f['kind'] in ('car', 'ped'): by_scen.setdefault(f['scen'], {})[f['id']] = f['body']
    close = [(i, x, y) for i, a in by_scen.items() for x in a for y in a if x < y and dist(a[x], a[y]) < 0.25]
    check('within every junction, each road user\'s colour is clearly different from the others', not close)
    if close: print('   too close:', close[:3])
    check('every car points up at rotation 0 (board.js turns it to face its road)',
          res['cars'] > 0 and all(f.get('noseUp') for f in res['figures'] if f['kind'] == 'car'))
    wrong_col = [f for f in res['figures'] if f['kind'] in ('car', 'ped') and dist(f['body'], pal['actor'].get(f['id'], pal['actorFallback'])) > 0.02]
    check('every car and pedestrian is painted its actor colour', not wrong_col)
    check('every small junction sign kind is drawn and tagged (yield, stop, main)', set(res['signsUsed']) >= {'yield', 'stop', 'main'})
    check('both traffic-light states are drawn and tagged', set(res['lightsUsed']) == {'red', 'green'})
    check('every road sign in the sign game has a drawing, not just its post',
          sorted(res['bigsigns']) == sorted(res['allSigns']) and all(f['n'] >= 2 for f in res['figures'] if f['kind'] == 'bigsign'))

    # The real game: the answer buttons must show the same colour as the figure they name.
    pg.click('.modes [data-mode=cross]'); pg.wait_for_selector('#board svg [data-figure]')
    pairs = pg.evaluate("""() => [...document.querySelectorAll('#choices [data-choice]')].map(b => {
        const g = document.querySelector('#board .actor[data-id="' + b.dataset.choice + '"]').querySelector('.fig-car-body, .fig-ped-body, .fig-actor');
        return [b.dataset.choice, getComputedStyle(b.querySelector('.dot')).backgroundColor, g && getComputedStyle(g).fill]; })""")
    check('in the junction game every answer button\'s dot matches its figure\'s colour',
          len(pairs) >= 2 and all(f and dist(d, f) < 0.02 for _, d, f in pairs))
    pg.click('#board .actor[data-id="YOU"]'); pg.wait_for_timeout(150)
    check('figures are still clickable answers', pg.locator('#fb .fb, #fb > *').count() >= 1 or pg.locator('[data-ring]').count() >= 1)

    # ---- New road users (brief: docs/agents/briefs/web-new-road-users.md). Until figures.js draws one, it is
    # reported as WAIT and only one thing is enforced: no scenario may use it yet. Once it exists, its contract
    # is checked like the car's. Then Core adds the scenarios that need it.
    NEW = {   # kind: (function, half-width, half-height) - the size box from docs/agents/figures.md, plus slack
        'bike': ('bike', 7, 15), 'bus': ('bus', 14, 37), 'emergency': ('emergency', 13, 27), 'police': ('police', 13, 13)}
    missing_used = pg.evaluate("""() => { const box = document.createElement('div'); document.body.appendChild(box); const out = [];
        DS.SCENARIOS.forEach(s => { Board.render(box, s, { youLabel: 'DU', alt: 'x' });
          box.querySelectorAll('[data-figure-missing]').forEach(g => out.push(s.id + ':' + g.dataset.figureMissing));
          if (s.police && typeof DSFigures.police !== 'function') out.push(s.id + ':police'); });
        box.remove(); return out; }""")
    check('no junction uses a road user whose figure is not drawn yet', not missing_used)
    if missing_used: print('   uses a missing figure:', missing_used)
    for kind, (fn, w, hh) in NEW.items():
        have = pg.evaluate("fn => typeof DSFigures[fn] === 'function'", fn)
        if not have:
            print('WAIT %s() is not drawn yet (Visual lane) - its checks run once it exists' % fn); continue
        info = pg.evaluate("""([kind, fn]) => {
          const NS = 'http://www.w3.org/2000/svg', svg = document.createElementNS(NS, 'svg'); document.body.appendChild(svg);
          const draw = opts => { const g = document.createElementNS(NS, 'g'); svg.appendChild(g);
            if (kind === 'police') DSFigures.police(g, 'beckon'); else DSFigures[fn](g, DSFigures.PALETTE.actor.A, opts || {}); return g; };
          const centre = els => els.map(e => { const r = e.getBBox(); return [r.x + r.width / 2, r.y + r.height / 2]; });
          const g = draw(), r = g.getBBox(), front = centre([...g.querySelectorAll('.fig-front')]);
          const actor = [...g.querySelectorAll('.fig-actor')].map(e => getComputedStyle(e).fill);
          const out = { tag: g.dataset.figure, kindAttr: g.dataset.figureKind || null, x0: r.x, y0: r.y, x1: r.x + r.width, y1: r.y + r.height,
                        front, actor, smil: g.querySelectorAll('animate, animateTransform, animateMotion, set').length,
                        images: g.querySelectorAll('image').length, arms: g.querySelectorAll('.fig-police-arm').length,
                        blue: [...g.querySelectorAll('.fig-bluelight')].map(e => getComputedStyle(e).fill) };
          if (kind === 'bus') {
            const none = draw({}), left = draw({ blink: 'left' }), right = draw({ blink: 'right' });
            out.blinkNone = none.querySelectorAll('.fig-blink-on').length;
            out.blinkLeft = centre([...left.querySelectorAll('.fig-blink-on')]);
            out.blinkRight = centre([...right.querySelectorAll('.fig-blink-on')]);
          }
          svg.remove(); return out; }""", [kind, fn])
        check('%s(): tagged data-figure="%s"' % (fn, kind), info['tag'] == kind)
        check('%s(): drawn around (0,0) inside its box (±%d × ±%d)' % (fn, w, hh),
              info['x0'] >= -w and info['x1'] <= w and info['y0'] >= -hh and info['y1'] <= hh and info['x1'] > info['x0'])
        if kind == 'police':
            check('police(): faces the driver below it at rotation 0 (its .fig-front is below the centre)', len(info['front']) > 0 and all(y > 0 for _, y in info['front']))
            check('police(): the beckoning pose is tagged and has an arm (.fig-police-arm)', info['kindAttr'] == 'beckon' and info['arms'] >= 1)
        else:
            check('%s(): points up at rotation 0 (its .fig-front parts are above the centre)' % fn, len(info['front']) > 0 and all(y < 0 for _, y in info['front']))
            check('%s(): carries the actor colour it is given (.fig-actor), so its answer button matches' % fn,
                  len(info['actor']) > 0 and all(dist(c, pal['actor']['A']) < 0.02 for c in info['actor']))
        if kind == 'emergency':
            check('emergency(): at least two blue lights (.fig-bluelight), clearly blue',
                  len(info['blue']) >= 2 and all(190 <= hue(c)[0] <= 250 and hue(c)[1] > 0.4 for c in info['blue']))
        if kind == 'bus':
            check('bus(): no indicator lit unless asked', info['blinkNone'] == 0)
            check('bus(): blink "left" lights the left side only, "right" the right side only (bus pointing up)',
                  len(info['blinkLeft']) >= 1 and all(x < 0 for x, _ in info['blinkLeft']) and len(info['blinkRight']) >= 1 and all(x > 0 for x, _ in info['blinkRight']))
        check('%s(): no SMIL animation and no <image> (movement only from style.css, off for reduced motion)' % fn, info['smil'] == 0 and info['images'] == 0)
    if pg.evaluate("typeof DSFigures.emergency === 'function'"):
        moving = pg.evaluate("""() => { const NS = 'http://www.w3.org/2000/svg', svg = document.createElementNS(NS, 'svg'), g = document.createElementNS(NS, 'g');
            document.body.appendChild(svg); svg.appendChild(g); DSFigures.emergency(g, DSFigures.PALETTE.actor.A, {});
            const n = [...g.querySelectorAll('*')].reduce((k, e) => k + e.getAnimations().length, 0); svg.remove(); return n; }""")
        rm = b.new_page(viewport={'width': 420, 'height': 900}); rm.emulate_media(reduced_motion='reduce'); rm.goto(url); rm.wait_for_timeout(300)
        still = rm.evaluate("""() => { const NS = 'http://www.w3.org/2000/svg', svg = document.createElementNS(NS, 'svg'), g = document.createElementNS(NS, 'g');
            document.body.appendChild(svg); svg.appendChild(g); DSFigures.emergency(g, DSFigures.PALETTE.actor.A, {});
            return [...g.querySelectorAll('*')].reduce((k, e) => k + e.getAnimations().length, 0); }""")
        rm.close()
        check('emergency(): any flashing stops when the learner asks for reduced motion (%d animations, %d with reduced motion)' % (moving, still), still == 0)

    check('no console errors', not errs)
    if errs: print(errs[:5])
    b.close()
sys.exit(1 if fails else 0)
