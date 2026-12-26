"""Browser test: after an answer "Nästa" is on screen and has the keyboard, and a new question or an opened junction
takes the keyboard too (Board.focusOn).
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/focus.py [url]

Plays junctions, the rule quiz, weak spots and a roadmap level in short windows, where the page has to scroll."""
import sys
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
url += ('&' if '?' in url else '?') + 'view=theory'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

SEEN = """sel => { const e = document.querySelector(sel); if (!e || document.activeElement !== e) return false;
    const r = e.getBoundingClientRect(); return r.top >= 0 && r.bottom <= innerHeight; }"""

def choose(pg, option):
    """Click an answer with the mouse coming from the corner. Left where the last click was, it can rest on the edge
    of the next answer, which lifts 1 px on hover: off the mouse, back under it, and never still enough to click."""
    pg.mouse.move(0, 0)
    try: option.click(timeout=10000)
    except Exception:
        print('the answer never stood still:', option.evaluate("""e => new Promise(done => { const seen = [];
            (function look() { const r = e.getBoundingClientRect(); seen.push([r.top, r.height, scrollY, e.matches(':hover')]);
                seen.length < 10 ? requestAnimationFrame(look) : done(seen); })(); })"""))
        raise

with sync_playwright() as p:
    b = p.chromium.launch()
    for w, h in ((960, 540), (390, 600)):
        size = f'{w}x{h}'
        def fresh():
            pg = b.new_context(viewport={'width': w, 'height': h}, locale='sv-SE', reduced_motion='reduce').new_page()
            pg.on('pageerror', lambda e: errs.append(str(e)))
            pg.goto(url); pg.wait_for_selector('.modes [data-mode=cross]')
            return pg

        for mode in ('cross', 'quiz'):
            pg = fresh(); pg.click(f'.modes [data-mode={mode}]')
            heads, nexts = [], []
            for _ in range(5):
                heads.append(pg.evaluate(SEEN, '.panel h2'))
                if mode == 'cross' and len(heads) == 1:
                    names = pg.eval_on_selector_all('.actor', 'a => a.map(x => x.getAttribute("aria-label"))')
                    check(f'{size} the road users in the picture have the same names as the answers',
                          sorted(names) == sorted(pg.locator('.choice .ctext').all_inner_texts()))
                    pg.locator('.actor').first.focus(); pg.keyboard.press('Enter')
                else:
                    choose(pg, pg.locator('.choice').first)
                pg.wait_for_timeout(900)          # phones: the picture shrinks first
                nexts.append(pg.evaluate(SEEN, '[data-act=next]'))
                if mode == 'cross' and len(nexts) == 1:
                    check(f'{size} an answered junction has no tab stops left in the picture', pg.locator('.actor[tabindex]').count() == 0)
                pg.keyboard.press('Enter')
            check(f'{size} {mode}: every question takes the keyboard and is on screen', all(heads))
            check(f'{size} {mode}: "Nästa" has the keyboard and is on screen after every answer', all(nexts))
            pg.context.close()

        for mode, k in (('weak', 'pr'), ('roadmap', 'rm')):
            pg = fresh(); pg.click(f'.modes [data-mode={mode}]')
            if mode == 'roadmap': pg.click('[data-rmlevel]:not([disabled])')
            pg.click(f'[data-{k}=start]')
            heads, nexts = [], []
            for _ in range(6):
                heads.append(pg.evaluate(SEEN, '#questionStem'))
                choose(pg, pg.locator('[data-opt]').last)
                pg.wait_for_selector(f'[data-{k}=next]')
                nexts.append(pg.evaluate(SEEN, f'[data-{k}=next]'))
                pg.keyboard.press('Enter'); pg.wait_for_timeout(50)
            check(f'{size} {mode}: every question takes the keyboard and is on screen', all(heads))
            check(f'{size} {mode}: "Nästa" has the keyboard and is on screen after every answer', all(nexts))
            pg.context.close()

        # A round opened from far down the page: at the top, with the picture sized for this window (phones).
        pg = fresh()
        fit = pg.evaluate("""() => { scrollTo(0, 99999); const from = scrollY;
            document.querySelector('.modes [data-mode=signs]').click(); const sign = scrollY === 0;
            document.querySelector('[data-act=home]').click(); scrollTo(0, 99999);
            document.querySelector('.modes [data-mode=cross]').click();
            const end = document.getElementById('choices').getBoundingClientRect().bottom;
            const pic = document.querySelector('#board svg').getBoundingClientRect().width;
            return { from, top: sign && scrollY === 0, fits: innerWidth >= 820 || end <= innerHeight || pic <= 150 }; }""")
        check(f'{size} a round opened from a scrolled page starts at the top', fit['from'] > 0 and fit['top'])
        check(f'{size} and its picture leaves room for the answers', fit['fits'])
        pg.context.close()

        # The same junction offered under a wrong theory answer.
        pg = fresh()
        pg.evaluate("""() => { const d = document.createElement('div');
            d.innerHTML = DSSituation.offer(DSBank.items.find(q => q.id === 'q.trafikregler.001'));
            document.getElementById('app').append(d); }""")
        pg.locator('[data-situation-open]').focus(); pg.keyboard.press('Enter')
        check(f'{size} an opened junction takes the keyboard and is on screen', pg.evaluate(SEEN, '.situation-open h3'))
        pg.locator('[data-situation-choices] .choice').first.focus(); pg.keyboard.press('Enter')
        check(f'{size} and so does the button after its answer', pg.evaluate(SEEN, '[data-situation-fb] button'))
        pg.locator('[data-situation-close]').focus(); pg.keyboard.press('Enter')
        check(f'{size} closing it gives the keyboard back to the offer', pg.evaluate(SEEN, '[data-situation-open]'))
        pg.context.close()
    check('no page errors', not errs)
    b.close()
print('errors:', errs) if errs else None
sys.exit(1 if fails else 0)
