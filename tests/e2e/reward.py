"""Browser test for the end of a chapter on the map: the reward, the revision round and the driving lesson.
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/reward.py [url]"""
import sys
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

def seed(pg, done):
    pg.evaluate("""done => { localStorage.clear(); const L = DSCore.learner.emptyLearner();
        DSCore.roadmap.build(DSBank.items).chapters.flatMap(c => c.levels).slice(0, done).forEach(l => { L.levels[l.id] = {best: 90, passed: true, attempts: 1}; });
        localStorage.setItem('drivesim.learner.v1', JSON.stringify(L)); }""", done)
    pg.reload()

def answer(pg, right):
    pg.click('[data-opt="%s"]' % pg.evaluate("""right => { const s = document.querySelector('.exstem').textContent.trim();
        const it = DSBank.items.find(i => i.stem.sv.trim() === s);
        return right ? it.correct : it.options.find(o => o.id !== it.correct).id; }""", right))

with sync_playwright() as p:
    b = p.chromium.launch()
    pg = b.new_page(viewport={'width': 390, 'height': 844}, locale='sv-SE')
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url)
    seed(pg, 8)   # everything in the first chapter but its test
    pg.click('[data-cockpit] [data-mode=roadmap]')
    check('every chapter ends with a reward, all locked before a chapter test is passed',
          pg.eval_on_selector_all('[data-rmchapter]', 'els => els.length === 5 && els.every(e => e.querySelector(".rm-steps").lastElementChild.dataset.rmreward === "locked" && e.querySelector("[data-rmrewardopen]").disabled)'))
    pg.click('[data-rmcurrent] .rm-node'); pg.click('[data-rm=start]')
    while not pg.locator('.rmresult').count(): answer(pg, True); pg.click('[data-rm=next]')
    pg.click('.rmresult [data-rmrewardopen]')
    check('passing the chapter test leads to the reward, with one of five things collected',
          pg.locator('[data-rmrewardpage=fordon]').count() == 1 and pg.locator('.rm-glove li:not(.missing)').count() == 1 and '1 av 5' in pg.inner_text('.rm-reward'))
    check('a chapter without a driving lesson says so', 'ingen körlektion' in pg.inner_text('.rm-reward') and pg.locator('.rm-reward [data-rmdriveopen]').count() == 0)

    items = pg.evaluate("DSBank.items.filter(i => i.area === 'fordon').map(i => i.stem.sv.trim())")
    levels = pg.evaluate("JSON.stringify(JSON.parse(localStorage.getItem('drivesim.learner.v1')).levels)")
    fuel = pg.get_attribute('#fuel', 'data-fuel')
    pg.click('[data-rm=review]'); ok = pg.inner_text('.exstem').strip() in items
    answer(pg, False); pg.reload()
    check('a revision round survives a reload', 'Repetition' in pg.inner_text('.rmrun') and pg.locator('.fb').count() == 1)
    n = 1; pg.click('[data-rm=next]')
    while not pg.locator('.rmresult').count(): ok = ok and pg.inner_text('.exstem').strip() in items; answer(pg, False); n += 1; pg.click('[data-rm=next]')
    check('it is five questions from that chapter', ok and n == 5)
    check('mistakes in it use no fuel and change no level', pg.get_attribute('#fuel', 'data-fuel') == fuel and
          pg.evaluate("JSON.stringify(JSON.parse(localStorage.getItem('drivesim.learner.v1')).levels)") == levels)
    check('its answers still count as practice', pg.evaluate("JSON.parse(localStorage.getItem('drivesim.learner.v1')).answered") == 20)

    seed(pg, 14)
    pg.click('[data-cockpit] [data-mode=roadmap]'); pg.click('[data-rmrewardopen=miljo]')
    check('the chapter\'s driving lesson is there to read about', pg.locator('.rm-reward [data-rmdriveopen]').count() == 1 and '3D-appen' in pg.inner_text('.rm-reward'))
    check('the page fits a phone', pg.evaluate('document.documentElement.scrollWidth <= innerWidth'))
    check('no console errors', not errs)
    if errs: print(errs[:5])
    b.close()
sys.exit(1 if fails else 0)
