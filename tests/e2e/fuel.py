"""Browser test for the fuel tank of the map (fuel.js), on Home and on the map.
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/fuel.py [url]"""
import sys
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

def seed(pg, done, used, day='DSCore.learner.dayKey(Date.now())'):
    pg.evaluate("""([done, used]) => { const L = DSCore.learner.emptyLearner();
        DSCore.roadmap.build(DSBank.items).chapters.flatMap(c => c.levels).slice(0, done).forEach(l => { L.levels[l.id] = {best: 90, passed: true, attempts: 1}; });
        localStorage.setItem('drivesim.learner.v1', JSON.stringify(L));
        localStorage.setItem('drivesim.fuel.v1', JSON.stringify({day: %s, used})); }""" % day, [done, used])
    pg.reload()

def answer(pg, right):
    opt = pg.evaluate("""right => { const s = document.querySelector('.exstem').textContent.trim();
        const it = DSBank.items.find(i => i.stem.sv.trim() === s);
        return right ? it.correct : it.options.find(o => o.id !== it.correct).id; }""", right)
    pg.click('[data-opt="%s"]' % opt)

def fuel(pg): return pg.get_attribute('#fuel', 'data-fuel')

with sync_playwright() as p:
    b = p.chromium.launch()
    pg = b.new_page(viewport={'width': 390, 'height': 844}, locale='sv-SE')
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url)
    check('a new learner starts with a full tank, shown on Home', fuel(pg) == '8' and '8 l' in pg.inner_text('[data-cockpit]') and pg.locator('[data-cockpit]').is_visible())
    check('an unpractised day shows an empty goal dial, not a made-up one', '0/10' in pg.inner_text('[data-cockpit]') and pg.locator('.ck-dial[data-level=goal] circle').count() == 1)
    check('Home shows the first bend of the map with level 1 as the current one',
          pg.locator('[data-rmhome] [data-rmstep]').count() >= 5 and pg.locator('[data-rmhome] .rm-step[data-rmcurrent] .rm-label').inner_text() == '1')
    for done in range(50):   # every place on the road: the start button is the next level, and that level is on Home's piece of the map (at most one bend)
        seed(pg, done, 0)
        want = pg.evaluate("n => DSCore.roadmap.flatten(DSCore.roadmap.build(DSBank.items))[n].id", done)
        if pg.get_attribute('.ck-start', 'data-rmgo') != want or pg.locator('[data-rmhome] [data-rmcurrent] [data-rmlevel="%s"]' % want).count() != 1 or not 1 <= pg.locator('[data-rmhome] .rm-step').count() <= 8:
            check('Home leads to the next level after %d levels' % done, False)
    seed(pg, 50, 0)
    check('with every level done Home says so and opens the map', 'Alla nivåer klara' in pg.text_content('.ck-start') and pg.get_attribute('.ck-start', 'data-mode') == 'roadmap' and pg.locator('[data-rmhome] [data-rmcurrent]').count() == 0)

    seed(pg, 11, 6)
    pg.click('[data-rmhome] [data-rmcurrent] .rm-node')
    check('a stop on Home opens that level', 'Miljö' in pg.inner_text('.rmintro h2')); pg.click('[data-rm=map]'); pg.wait_for_selector('[data-rmgo]'); pg.goto(url)
    pg.click('.ck-start')
    check('the start button on Home opens that level, and its page states the rule', 'Miljö' in pg.inner_text('.rmintro h2') and '2 av 8' in pg.inner_text('.rmintro'))
    pg.click('[data-rm=start]')
    answer(pg, True)
    check('a right answer uses no fuel', fuel(pg) == '2')
    pg.click('[data-rm=next]'); answer(pg, False)
    check('a wrong answer uses one litre and says so', fuel(pg) == '1' and '1 kvar' in pg.inner_text('.fuel-spent'))
    check('the header still fits on a phone', pg.evaluate('document.documentElement.scrollWidth <= innerWidth') and pg.locator('#fuel').bounding_box()['height'] < 50)
    pg.click('[data-rm=next]'); answer(pg, False)
    check('the explanation is still shown when the last litre goes', fuel(pg) == '0' and pg.locator('.fb').count() == 1)
    pg.click('[data-rm=next]')
    check('an empty tank ends the level', pg.locator('[data-rmfuelempty]').count() == 1)
    pg.reload()
    check('a reload does not fill it', fuel(pg) == '0')
    check('the tank on Home is empty too', '0 l' in pg.text_content('[data-cockpit] [data-level=low]'))
    pg.click('[data-sheet=fuel]')
    check('and its sheet says so', '0 av 8' in pg.inner_text('dialog[open]')); pg.click('[data-sheetclose]'); pg.wait_for_timeout(50)
    check('the sheet closes', pg.locator('dialog').count() == 0)
    pg.click('.ck-start')
    check('the start button leads to the empty tank', pg.locator('[data-rmfuelempty]').count() == 1)
    pg.goto(url + '?view=theory'); pg.click('.modes [data-rmgo]')
    check('the one on Theory leads to the empty tank', pg.locator('[data-rmfuelempty]').count() == 1)
    pg.click('[data-rmfuelempty] [data-rm=map]'); pg.click('[data-rmstatus=completed] [data-rmlevel]')
    check('finished levels are closed too', pg.locator('[data-rmfuelempty]').count() == 1)
    pg.click('[data-rmfuelempty] [data-mode=weak]'); pg.click('[data-pr=start]'); answer(pg, False)
    pg.wait_for_selector('.fb')
    check('free practice works on an empty tank and uses none', pg.locator('.fb').count() == 1 and pg.evaluate("JSON.parse(localStorage.getItem('drivesim.fuel.v1')).used") == 8)
    check('the tank is not shown in free practice', not pg.locator('#fuel').is_visible())

    seed(pg, 11, 8, day="'2026-01-01'")
    check('the next day the tank is full again', fuel(pg) == '8')
    pg.evaluate("localStorage.setItem('drivesim.fuel.v1', '{broken')"); pg.reload()
    check('unreadable storage counts as a full tank', fuel(pg) == '8')
    check('no console errors', not errs)
    if errs: print(errs[:5])
    b.close()
sys.exit(1 if fails else 0)
