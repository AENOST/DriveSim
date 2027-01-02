"""Browser test for the large and small buttons on Theory, Simulator and Profile: which one is large, and why.
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/buttons.py [url]"""
import sys
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

def seed(pg, done, answers=True):
    """`done` levels of the map passed; if `answers`, Trafiksäkerhet is the weakest area and Trafikregler the next."""
    pg.evaluate("""([done, answers]) => { localStorage.clear(); const R = DSCore.learner; let l = R.emptyLearner();
        const right = { fordon: 10, miljo: 9, trafiksakerhet: 2, trafikregler: 6, personliga: 9 };
        if (answers) DSBank.items.forEach((it, i) => { l = R.record(l, it, (i * 7) % 10 < right[it.area], Date.now() - 864e5); });
        DSCore.roadmap.flatten(DSCore.roadmap.build(DSBank.items)).slice(0, done).forEach(v => { l.levels[v.id] = { best: 90, passed: true, attempts: 1 }; });
        localStorage.setItem('drivesim.learner.v1', JSON.stringify(l)); }""", [done, answers])
    pg.reload()
def go(pg, view): pg.click(f'#mobileNav [data-dashboard={view}]')
def large(pg): return pg.eval_on_selector_all('.rb-big', 'els => els.map(e => e.dataset.mode || e.dataset.setpage)')
def modes(pg): return pg.eval_on_selector_all('.rb', 'els => els.map(e => e.dataset.mode)')
def top(pg): return pg.get_attribute('.sim-pic:first-child', 'data-sheet'), pg.inner_text('.sim-pic:first-child')

with sync_playwright() as p:
    b = p.chromium.launch()
    pg = b.new_page(viewport={'width': 393, 'height': 852}, locale='sv-SE')
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url)
    last = lambda sc: pg.evaluate("""id => { const s = DSBank.driveScenarios.find(d => d.id === id);
        return DSCore.roadmap.flatten(DSCore.roadmap.build(DSBank.items)).findIndex(l => l.id === DSCore.scenarios.opensAfter(s)) + 1; }""", sc)
    fog, every = last('sc.trafikregler.dimma'), pg.evaluate('DSCore.roadmap.flatten(DSCore.roadmap.build(DSBank.items)).length')

    # a new learner: nothing is claimed
    seed(pg, 0, False); go(pg, 'theory')
    check('new: the mock test and weak spots are large, without a figure', large(pg) == ['exam', 'weak'] and '%' not in pg.inner_text('.modes'))
    go(pg, 'simulator')
    check('new: a lesson is large but not called opened', 'öppnad' not in pg.inner_text('#app') and '%' not in pg.inner_text('#app'))

    # Theory: opened last, and furthest behind
    seed(pg, 3); go(pg, 'theory')
    check('the next level is on top', pg.locator('.ck-go [data-rmgo]').count() == 1)
    check('the weak spot names the weakest area', 'Trafiksäkerhet' in pg.inner_text('.rb-big[data-mode=weak]') and '%' in pg.inner_text('.rb-big[data-mode=weak]'))
    pg.click('.rb[data-mode=signs]'); pg.click('[data-act=home]'); pg.reload(); go(pg, 'theory')
    check('what was opened last is large, also after a reload', large(pg) == ['signs', 'weak'] and sorted(modes(pg)) == sorted(['exam', 'weak', 'blitz', 'cross', 'quiz', 'signs']))

    # Simulator: the lesson the map opened last
    go(pg, 'simulator')
    check('no lesson opened yet: nothing says so', 'öppnad' not in pg.inner_text('#app'))
    seed(pg, fog - 1); go(pg, 'simulator')
    check('before the fog lesson opens, the one before it is on top', top(pg)[0] == 'sim-dark')
    seed(pg, fog); go(pg, 'simulator')
    check('the lesson that opened last is on top', top(pg)[0] == 'sim-fog' and 'Senast öppnad' in top(pg)[1])
    check('every lesson is still there once', sorted(pg.eval_on_selector_all('.sim-pic', 'els => els.map(e => e.dataset.sheet)')) == ['sim-dark', 'sim-fog', 'sim-rain', 'sim-round'])

    # the whole map passed: what is furthest behind
    seed(pg, every); go(pg, 'theory')
    check('all passed: the weakest area is on top instead of a level', pg.locator('.ck-go [data-rmgo]').count() == 0 and 'Trafiksäkerhet' in pg.inner_text('.ck-go [data-mode=weak]') and pg.locator('.rb[data-mode=weak]').count() == 0)
    go(pg, 'simulator')
    check('all passed: a lesson from the weakest area is large', top(pg)[0] in ('sim-rain', 'sim-dark') and 'Trafiksäkerhet' in top(pg)[1])

    # Profile
    go(pg, 'profile')
    check('signed out: the account is large', large(pg) == ['account'])
    for w in (320, 393, 1280):
        pg.set_viewport_size({'width': w, 'height': 852})
        check(f'nothing sticks out at {w} px', pg.evaluate('document.documentElement.scrollWidth <= innerWidth'))
    check('no console errors', not errs)
    b.close()
print('\n%d failures' % len(fails)); print('\n'.join(fails + errs)); sys.exit(1 if fails else 0)
