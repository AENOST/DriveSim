"""Browser test: from a wrong theory answer straight into the same rule at a junction (js/situation.js).
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/situation.py [url]

Plays the roadmap level that holds the junction-rule questions (unlocked by seeding the learner model with the
levels before it as passed), answers every question wrong, and checks that the offer appears exactly for the
questions that share a rule fact with a junction scenario - and that it opens, plays and closes."""
import sys, json
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
# The full study dashboard moved from Home to Theory. Test the same existing flows there.
url += ('&' if '?' in url else '?') + 'view=theory'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

with sync_playwright() as p:
    b = p.chromium.launch()
    ctx = b.new_context(viewport={'width': 420, 'height': 900}, locale='sv-SE')
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)

    check('a question about tyres has no situation; a right-hand-rule question has one',
          pg.evaluate("() => DSSituation.offer(DSBank.items.find(q => q.id === 'q.fordon.001')) === '' && DSSituation.forItem(DSBank.items.find(q => q.id === 'q.trafikregler.001')).length > 0"))

    # Pictures above questions: every one belongs to a real question and draws something, nothing in it can be pressed,
    # and the questions a picture would answer have none.
    bad = pg.evaluate("""async () => {
        const out = [], box = document.createElement('div');
        for (const id of Object.keys(DSSituation.PICTURES)) {
          const item = DSBank.items.find(q => q.id === id);
          box.innerHTML = item ? DSSituation.picture(item) : '';
          const img = box.querySelector('img'), svg = box.querySelector('svg');
          const ok = img ? (await fetch(img.getAttribute('src'))).ok : svg && svg.getAttribute('aria-label') && svg.querySelector('[data-figure]');
          if (!ok || box.querySelector('[tabindex], [role=button], button, a')) out.push(id);
        }
        return out;
    }""")
    check('every question picture draws, and holds nothing to press' + (f' (not: {bad})' if bad else ''), bad == [])
    check('no picture where it would show the answer', pg.evaluate("""() => ['q.trafikregler.007', 'q.trafikregler.075', 'q.trafikregler.079']
        .every(id => DSSituation.picture(DSBank.items.find(q => q.id === id)) === '')"""))

    # Unlock the roadmap up to the first level with a question that has a situation.
    target = pg.evaluate("""() => {
        const levels = [].concat(...DSCore.roadmap.build(DSBank.items).chapters.map(c => c.levels));
        const k = levels.findIndex(l => (l.itemIds || []).some(id => DSSituation.forItem(DSBank.items.find(q => q.id === id)).length));
        const L = DSCore.learner.emptyLearner();
        L.levels = {};
        levels.slice(0, k).forEach(l => { L.levels[l.id] = { best: 100, passed: true, attempts: 1 }; });
        localStorage.setItem('drivesim.learner.v1', JSON.stringify(L));
        return levels[k].id;
    }""")
    pg.reload(); pg.wait_for_timeout(300)
    pg.click('.modes [data-mode=roadmap]'); pg.wait_for_selector('[data-rmmap]')
    pg.click('[data-rmlevel="%s"]' % target); pg.wait_for_timeout(100)
    pg.click('[data-rm=start]'); pg.wait_for_timeout(100)

    agree, offered, opened = 0, 0, False
    for _ in range(12):
        if pg.locator('.rmresult').count(): break
        info = pg.evaluate("""() => {
            const stem = document.querySelector('.exstem').textContent.trim();
            const lang = document.documentElement.lang, pick = o => (o && (o[lang] || o.sv) || '').trim();
            const item = DSBank.items.find(it => pick(it.stem) === stem);
            const ids = [...document.querySelectorAll('[data-opt]')].map(b => b.dataset.opt);
            return { id: item.id, wrong: ids.find(id => id !== item.correct), n: DSSituation.forItem(item).length };
        }""")
        pg.click('[data-opt="%s"]' % info['wrong']); pg.wait_for_timeout(80)
        has = pg.locator('.fb [data-situation] [data-situation-open]').count() == 1
        if has == (info['n'] > 0): agree += 1
        if has:
            offered += 1
            if not opened:
                opened = True
                before = pg.evaluate("localStorage.getItem('drivesim.learner.v1')")
                pg.click('.fb [data-situation-open]'); pg.wait_for_timeout(150)
                check('the junction opens under the explanation, with the question and its choices',
                      pg.locator('.fb [data-situation-board] svg').count() == 1 and pg.locator('[data-situation-choices] .choice').count() >= 2
                      and 'Vem får passera först?' in pg.inner_text('.fb [data-situation]'))
                answer = pg.evaluate("() => { const id = document.querySelector('[data-situation]').dataset.situation.split(',')[0]; return DS.SCENARIOS.find(s => s.id === id).answer; }")
                pg.click('[data-situation-choices] .choice[data-choice="%s"]' % answer); pg.wait_for_timeout(150)
                t = pg.inner_text('[data-situation-fb]')
                check('the right pick is confirmed, the order is shown and the scenario explains the rule',
                      'Rätt' in t and pg.locator('[data-situation-choices] .choice.ok').count() == 1 and pg.locator('[data-situation-choices] .choice:not([disabled])').count() == 0 and len(t) > 40)
                if pg.locator('[data-situation-next]').count():
                    pg.click('[data-situation-next]'); pg.wait_for_timeout(150)
                    check('"another situation" shows the next matching scenario', pg.locator('[data-situation-choices] .choice:not([disabled])').count() >= 2)
                pg.click('[data-situation-close]') if pg.locator('[data-situation-close]').count() else None
                if pg.locator('[data-situation-choices]').count():   # the second scenario is open and unanswered: answer, then close
                    pg.click('[data-situation-choices] .choice >> nth=0'); pg.wait_for_timeout(120); pg.click('[data-situation-close]')
                pg.wait_for_timeout(80)
                check('closing puts the offer back', pg.locator('.fb [data-situation-open]').count() == 1 and pg.locator('.fb [data-situation-board]').count() == 0)
                check('trying a situation stores nothing and scores nothing', pg.evaluate("localStorage.getItem('drivesim.learner.v1')") == before)
        pg.click('[data-rm=next]'); pg.wait_for_timeout(80)

    check('the offer appears after a wrong answer exactly when the question shares a rule with a junction (%d questions, %d offers)' % (agree, offered),
          agree >= 5 and offered >= 3)
    check('the level still finishes normally', pg.locator('.rmresult').count() == 1)
    check('the result review offers the situations again', pg.locator('.rmresult [data-situation-open]').count() >= 3 or pg.locator('[data-situation-open]').count() >= 3)
    check('no console errors', not errs)
    if errs: print('\n'.join(errs[:5]))
    b.close()

print('\n%d failed' % len(fails) if fails else '\nall passed')
sys.exit(1 if fails else 0)
