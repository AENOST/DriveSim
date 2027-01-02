"""Browser test for the learning roadmap (Din väg genom provet): the map, the level flow, the start-page strip.
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/roadmap.py [url]

Drives the app only through data- attributes (docs/agents/roadmap-hooks.md), so the Visual lane can restyle
the map freely without breaking this suite."""
import sys, json
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
# The full study dashboard moved from Home to Theory. Test the same existing flows there.
url += ('&' if '?' in url else '?') + 'view=theory'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

def statuses(pg):
    return pg.eval_on_selector_all('[data-rmmap] [data-rmstep]',
        'els => els.map(e => [e.querySelector("[data-rmlevel]").dataset.rmlevel, e.dataset.rmstatus, e.dataset.rmkind, e.hasAttribute("data-rmcurrent")])')

def play_level(pg, right):
    """Answer every question of the open level, all right or all wrong. Works out the answer key from the
    bank in the page, restricted to the level's own items, so it never guesses from on-screen text."""
    pg.click('[data-rm=start]'); pg.wait_for_timeout(80)
    for _ in range(40):
        if pg.locator('.rmresult').count(): return
        opt = pg.evaluate("""(right) => {
            const stem = document.querySelector('.exstem').textContent.trim();
            const lang = document.documentElement.lang;
            const pick = o => (o && (o[lang] || o.en || o.sv) || '').trim();
            const item = window.DSBank.items.find(it => pick(it.stem) === stem);
            const ids = [...document.querySelectorAll('[data-opt]')].map(b => b.dataset.opt);
            if (!item) return null;
            return right ? item.correct : ids.find(id => id !== item.correct);
        }""", right)
        if opt is None: raise SystemExit('could not identify the question on screen')
        pg.click('[data-opt="%s"]' % opt); pg.wait_for_timeout(50)
        pg.click('[data-rm=next]'); pg.wait_for_timeout(60)
    raise SystemExit('level never finished')

with sync_playwright() as p:
    b = p.chromium.launch()
    ctx = b.new_context(viewport={'width': 420, 'height': 900}, locale='sv-SE')
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)
    total = pg.evaluate('window.DSCore.roadmap.flatten(window.DSCore.roadmap.build(window.DSBank.items)).length')
    areas = pg.evaluate('window.DSCore.roadmap.build(window.DSBank.items).chapters.map(c => c.area)')

    # ---------- 1) a new learner: the mode card, no strip, nothing invented
    check('the roadmap mode card is on the start page', pg.locator('.modes [data-mode=roadmap]').count() == 1)
    check('no roadmap strip on the start page before any level is played', pg.locator('[data-rmhome]').count() == 0)

    pg.click('.modes [data-mode=roadmap]'); pg.wait_for_selector('[data-rmmap]')
    st = statuses(pg)
    check('the map has one step per level, in path order', len(st) == total)
    check('one chapter per area, in blueprint order',
          pg.eval_on_selector_all('[data-rmmap] [data-rmchapter]', 'els => els.map(e => e.dataset.rmchapter)') == areas)
    check('only the first level is open; every other level is locked',
          st[0][1] == 'available' and all(s[1] == 'locked' for s in st[1:]))
    check('the first level is marked as the current one, and only it',
          st[0][3] and sum(1 for s in st if s[3]) == 1 and
          pg.get_attribute('[data-rmcurrent] [data-rmlevel]', 'aria-current') == 'step')
    check('locked levels are disabled buttons', pg.locator('[data-rmstatus=locked] [data-rmlevel]:not([disabled])').count() == 0)
    check('every chapter ends with its chapter test', pg.evaluate("""() => [...document.querySelectorAll('[data-rmchapter]')]
          .every(c => { const s = c.querySelectorAll('[data-rmstep]'); return s[s.length - 1].dataset.rmkind === 'exam'
          && [...s].slice(0, -1).every(x => x.dataset.rmkind === 'level'); })"""))
    check('chapter states: the first is active, the rest locked',
          pg.eval_on_selector_all('[data-rmchapter]', 'els => els.map(e => e.dataset.rmchapterState)') == ['active'] + ['locked'] * (len(areas) - 1))
    check('no best score anywhere before a level is played (never a made-up 0%)', pg.locator('[data-rmbest]').count() == 0)
    check('the summary counts real progress: 0 of all levels', pg.inner_text('[data-rmsummary]').startswith('0 av %d' % total))

    # ---------- 2) failing a level keeps it open, records the real score, opens nothing
    first = st[0][0]
    pg.click('[data-rmlevel="%s"]' % first); pg.wait_for_timeout(80)
    play_level(pg, right=False)
    check('a failed level says so', 'Inte klarad' in pg.inner_text('.rmresult'))
    check('after a fail there is no "next level" button', pg.locator('.rmresult [data-rm=continue]').count() == 0)
    pg.click('.rmresult [data-rm=map]'); pg.wait_for_selector('[data-rmmap]')
    st = statuses(pg)
    check('the failed level stays available and current; the next stays locked',
          st[0][1] == 'available' and st[0][3] and st[1][1] == 'locked')
    check('the failed attempt shows its real best score, 0%',
          pg.inner_text('[data-rmstep]:first-child [data-rmbest]') == '0%')

    # ---------- 3) passing opens exactly the next level
    pg.evaluate("localStorage.removeItem('drivesim.fuel.v1')")  # the failed level used most of the day's fuel (tests/e2e/fuel.py)
    pg.click('[data-rmlevel="%s"]' % first); pg.wait_for_timeout(80)
    play_level(pg, right=True)
    check('a passed level says so with the real score', 'Nivån klarad' in pg.inner_text('.rmresult') and '100%' in pg.inner_text('.rmresult'))
    check('the result screen offers the next level AND a way back to the map',
          pg.locator('.rmresult [data-rm=continue]').count() == 1 and pg.locator('.rmresult [data-rm=map]').count() == 1)
    pg.click('.rmresult [data-rm=map]'); pg.wait_for_selector('[data-rmmap]')
    st = statuses(pg)
    check('level 1 completed with best 100%, level 2 open and current, the rest still locked',
          st[0][1] == 'completed' and st[1][1] == 'available' and st[1][3] and all(s[1] == 'locked' for s in st[2:]) and
          pg.inner_text('[data-rmstep]:first-child [data-rmbest]') == '100%')
    check('a better retry raised the best score rather than averaging it', '100%' in pg.inner_text('[data-rmstep]:first-child'))
    check('the map\'s continue button points at the current level', pg.get_attribute('[data-rmmap] [data-rmgo]', 'data-rmgo') == st[1][0])

    # ---------- 4) the start-page strip
    pg.click('[data-rm=menu]'); pg.wait_for_timeout(150)
    check('after playing, the start page shows the roadmap strip', pg.locator('[data-rmhome]').count() == 1)
    check('the strip has one stop per chapter, the first one current',
          pg.eval_on_selector_all('[data-rmhome] [data-rmchapter]', 'els => els.map(e => [e.dataset.rmchapter, e.hasAttribute("data-rmcurrent")])')
          == [[a, i == 0] for i, a in enumerate(areas)])
    check('the strip counts the same real progress as the map', pg.inner_text('[data-rmhome] [data-rmsummary]').startswith('1 av %d' % total))
    check('"Fortsätt" on the start page points at level 2', pg.get_attribute('[data-rmhome] [data-rmgo]', 'data-rmgo') == st[1][0])
    pg.click('[data-rmhome] [data-rmgo]'); pg.wait_for_timeout(120)
    check('and opens level 2\'s intro directly', pg.locator('.rmintro [data-rm=start]').count() == 1 and 'Nivå 2' in pg.inner_text('.rmintro'))
    check('playing the roadmap counted toward the shared model (answers recorded)',
          pg.evaluate("JSON.parse(localStorage.getItem('drivesim.learner.v1')).answered") >= 2 * len(pg.evaluate(
              "window.DSCore.roadmap.build(window.DSBank.items).chapters[0].levels[0].itemIds")))

    # ---------- 5) a stale or locked "continue" lands on the map, never inside a locked level
    pg.click('[data-rm=map]'); pg.wait_for_selector('[data-rmmap]')
    locked = st[-1][0]
    pg.evaluate("id => { const b = document.createElement('button'); b.dataset.rmgo = id; b.id = 'stale'; document.getElementById('app').appendChild(b); }", locked)
    pg.click('#stale'); pg.wait_for_timeout(120)
    check('a continue button aimed at a locked level opens the map instead', pg.locator('[data-rmmap]').count() == 1 and pg.locator('.rmintro').count() == 0)

    # ---------- 6) progress survives a reload
    pg.goto(url); pg.wait_for_timeout(300)
    check('after a reload the strip still shows 1 level done', pg.inner_text('[data-rmhome] [data-rmsummary]').startswith('1 av %d' % total))
    pg.click('.modes [data-mode=roadmap]'); pg.wait_for_selector('[data-rmmap]')
    check('and the map still has level 1 completed and level 2 open', [s[1] for s in statuses(pg)[:3]] == ['completed', 'available', 'locked'])

    # ---------- 7) English
    state = pg.evaluate("localStorage.getItem('drivesim.learner.v1')")
    ctx2 = b.new_context(viewport={'width': 420, 'height': 900}, locale='en-US')
    pg2 = ctx2.new_page()
    pg2.on('pageerror', lambda e: errs.append(str(e)))
    pg2.goto(url); pg2.evaluate("s => localStorage.setItem('drivesim.learner.v1', s)", state); pg2.goto(url); pg2.wait_for_timeout(300)
    check('English: the strip reads "1 of N levels done" and offers Continue',
          pg2.inner_text('[data-rmhome] [data-rmsummary]').startswith('1 of %d levels done' % total) and
          pg2.inner_text('[data-rmhome] [data-rmgo]').strip() == 'Continue')
    pg2.click('.modes [data-mode=roadmap]'); pg2.wait_for_selector('[data-rmmap]')
    check('English: the map is titled and its current level is labelled for screen readers',
          'Your path through the test' in pg2.inner_text('[data-rmmap]') and
          'you are here' in pg2.get_attribute('[data-rmcurrent] [data-rmlevel]', 'aria-label'))

    # Opening the map brings the learner to their own level, wherever on the road it is.
    pg2.evaluate('''() => { const L = DSCore.learner.emptyLearner();
        DSCore.roadmap.build(DSBank.items).chapters.flatMap(c => c.levels).slice(0, 20).forEach(l => { L.levels[l.id] = {best: 90, passed: true, attempts: 1}; });
        L.answered = 120; localStorage.setItem('drivesim.learner.v1', JSON.stringify(L)); }''')
    pg2.reload(); pg2.click('.modes [data-mode=roadmap]'); pg2.wait_for_selector('[data-rmmap]')
    check('the map opens at the current level, not at the top', pg2.evaluate('''() => {
        const r = document.querySelector('[data-rmcurrent]').getBoundingClientRect();
        return scrollY > 500 && r.top > 80 && r.bottom < innerHeight - 80; }'''))

    check('no console errors', not errs)
    if errs: print(errs[:5])
    b.close()
sys.exit(1 if fails else 0)
