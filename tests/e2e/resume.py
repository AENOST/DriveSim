"""Browser test: a round in progress survives a reload, and no answer is lost or counted twice (Kirill's phone, 2026-12-26).
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/resume.py [url]"""
import sys
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
url += ('&' if '?' in url else '?') + 'view=theory'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

SCREEN = """() => { const x = s => { const e = document.querySelector(s); return e ? e.textContent.trim() : null; };
    return { no: x('.qnum') || x('.exqn'), head: x('.panel h2') || x('.exstem'), points: x('.stats b'),
             choices: [...document.querySelectorAll('.choice')].map(c => [c.querySelector('.ctext').textContent, c.className, c.disabled]) }; }"""
SAVED = """() => { const l = JSON.parse(localStorage['drivesim.learner.v1'] || '{}'), p = JSON.parse(localStorage['drivesim.v1'] || '{}');
    return [l.answered || 0, Object.values(p.topics || {}).reduce((n, t) => n + t.t, 0)]; }"""

with sync_playwright() as p:
    b = p.chromium.launch()
    def fresh():
        pg = b.new_context(viewport={'width': 390, 'height': 844}, has_touch=True, locale='sv-SE', reduced_motion='reduce').new_page()
        pg.on('pageerror', lambda e: errs.append(str(e)))
        pg.goto(url); pg.wait_for_selector('.modes [data-mode=cross]')
        return pg
    def reload(pg): pg.reload(); pg.wait_for_selector('.choice, .dash-study-summary')

    for mode, k, total in (('cross', 'act', 10), ('quiz', 'act', 10), ('signs', 'act', 8), ('weak', 'pr', 10), ('roadmap', 'rm', 0)):
        pg = fresh(); pg.click(f'.modes [data-mode={mode}]')
        if mode == 'roadmap': pg.click('[data-rmlevel]:not([disabled])')
        if k != 'act': pg.click(f'[data-{k}=start]')
        nxt = '[data-act=next]' if k == 'act' else f'[data-{k}=next]'
        def answer(): pg.locator('.choice').first.click(); pg.wait_for_selector(nxt)
        answer(); pg.click(nxt); answer(); pg.click(nxt); pg.wait_for_timeout(50)
        before = pg.evaluate(SCREEN); reload(pg)
        check(f'{mode}: an unanswered question comes back as it was', before['head'] and pg.evaluate(SCREEN) == before)
        answer(); before = pg.evaluate(SCREEN); reload(pg)      # at once: the save may still be waiting its turn
        check(f'{mode}: so does an answered one, with its explanation', pg.evaluate(SCREEN) == before and pg.locator(nxt).count() == 1)
        check(f'{mode}: and all three answers are counted, once each', sum(pg.evaluate(SAVED)) == 3)
        pg.click(nxt); n = 3
        while pg.locator('.choice').count(): answer(); n += 1; pg.click(nxt); pg.wait_for_timeout(60)
        check(f'{mode}: the round can be finished, with every answer counted once ({n})', sum(pg.evaluate(SAVED)) == n and (n == total or not total))
        reload(pg)
        check(f'{mode}: a finished round does not come back', pg.locator('.choice').count() == 0)
        pg.context.close()

    pg = fresh(); pg.click('.modes [data-mode=blitz]'); pg.click('[data-pr=start]')
    pg.locator('.choice').first.click(); pg.wait_for_selector('.fb'); no = pg.inner_text('.exqn'); reload(pg)
    pg.wait_for_function('no => document.querySelector(".exqn").innerText !== no', arg=no)
    check('the short timed test goes on by itself after a reload', pg.locator('.choice:not([disabled])').count() > 0)
    pg.evaluate("() => { const now = Date.now; Date.now = () => now() - 3600e3; }")     # as if it had started an hour ago
    pg.evaluate("() => { dispatchEvent(new Event('pagehide')); const k = 'drivesim.round.v1', r = JSON.parse(sessionStorage[k]); r.round.startedAt -= 3600e3; window.kept = JSON.stringify(r); }")
    kept = pg.evaluate('kept'); pg.add_init_script('if (!sessionStorage.once) { sessionStorage.once = 1; sessionStorage["drivesim.round.v1"] = %r; }' % kept)
    pg.reload(); pg.wait_for_timeout(300)
    check('and its clock did not stop while the page was gone', pg.locator('.choice').count() == 0 and pg.locator('[data-pr=start]').count() == 1)
    pg.context.close()

    # Two tabs that close while a third is saving must not write over each other's answers.
    pg = fresh(); tabs = [pg, pg.context.new_page()]; holder = pg.context.new_page()
    tabs[1].goto(url); holder.goto(url)
    LEFT = "() => Object.keys(localStorage).filter(k => k.startsWith('drivesim.learner.v1.pending.')).length"
    for t in tabs: t.click('.modes [data-mode=weak]'); t.click('[data-pr=start]')
    holder.evaluate("() => new Promise(on => { navigator.locks.request('drivesim.learner.v1', () => new Promise(r => { window.release = r; on(); })); })")
    for t in tabs: t.locator('.choice').first.click(); t.wait_for_timeout(50)
    for t in tabs: t.reload()      # the app itself starts once it gets its turn to save
    check('two tabs closing at once leave both answers waiting', holder.evaluate(LEFT) == 2 and holder.evaluate(SAVED)[0] == 0)
    holder.evaluate('() => release()')
    for t in tabs: t.wait_for_selector('.fb')
    check('and both are counted, once each', holder.evaluate(LEFT) == 0 and holder.evaluate(SAVED)[0] == 2)
    pg.context.close()

    pg = fresh(); pg.click('.modes [data-mode=quiz]'); pg.locator('.choice').first.click(); pg.click('#settingsBtn'); pg.reload(); pg.wait_for_timeout(300)
    check('a reload in Settings goes back to the round', pg.locator('.choice').count() == 4)
    pg.click('[data-act=home]'); pg.reload(); pg.wait_for_timeout(300)
    check('a round left for the menu does not come back', pg.locator('.choice').count() == 0)
    pg.add_init_script('if (!sessionStorage.once) { sessionStorage.once = 1; sessionStorage["drivesim.round.v1"] = JSON.stringify({ area: null, round: { mode: "quiz", i: 0, items: [{ id: "gone" }] } }); }')
    pg.reload(); pg.wait_for_timeout(300)
    check('a round whose questions no longer exist is dropped quietly', pg.locator('.modes').count() == 1)
    pg.context.close()

    # A damaged copy is dropped, and never gives a pass or a point.
    HURT = 'if (sessionStorage.hurt) { delete sessionStorage.hurt; const k = "drivesim.round.v1", o = JSON.parse(sessionStorage[k]), r = o.round; %s; sessionStorage[k] = JSON.stringify(o); }'
    for name, mode, start, hurt in (('a level cut down to one question', 'roadmap', '[data-rmlevel]:not([disabled])', 'r.itemIds.length = 1'),
                                    ('a short timed test without its start time', 'blitz', '[data-pr=start]', 'delete r.startedAt'),
                                    ('a sign question with an option that is gone', 'signs', None, 'r.items[0].opts[r.items[0].opts[0] === r.items[0].id ? 1 : 0] = "gone"')):
        pg = fresh(); pg.click(f'.modes [data-mode={mode}]')
        if start: pg.click(start)
        if mode == 'roadmap': pg.click('[data-rm=start]')
        pg.wait_for_selector('.choice'); pg.evaluate('() => { sessionStorage.hurt = 1; }')
        pg.add_init_script(HURT % hurt); pg.reload(); pg.wait_for_selector('.modes')
        check(f'{name} is dropped, and nothing is counted', pg.locator('.choice').count() == 0 and sum(pg.evaluate(SAVED)) == 0)
        pg.context.close()

    # The same finished quiz in two tabs gives its points once.
    pg = fresh(); pg.click('.modes [data-mode=quiz]')
    RIGHT = """() => { const c = [...document.querySelectorAll('.choice .ctext')].map(e => e.textContent.trim());
        return c.findIndex(x => DS.QUESTIONS.some(q => q.q.sv === document.querySelector('.panel h2').textContent.trim() && q.opts[q.correct].sv === x)); }"""
    for i in range(10):
        pg.locator('.choice').nth(max(0, pg.evaluate(RIGHT))).click(); pg.wait_for_selector('[data-act=next]')
        if i < 9: pg.click('[data-act=next]')
    pg.evaluate("() => { dispatchEvent(new Event('pagehide')); }"); XP = "() => JSON.parse(localStorage['drivesim.v1']).xp"
    with pg.expect_popup() as copy: pg.evaluate('() => { window.open(location.href); }')
    copy = copy.value; copy.click('[data-act=next]'); copy.wait_for_timeout(500); once = copy.evaluate(XP)
    pg.click('[data-act=next]'); pg.wait_for_timeout(500)
    check(f'a copied tab gives the points of a quiz once ({once})', once == 170 and pg.evaluate(XP) == once)
    check('no page errors', not errs)
    b.close()
if errs: print(errs)
sys.exit(1 if fails else 0)
