"""Browser test for Svagpunktsträning + Blixtprov.  Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/practice.py [url]"""
import sys, json
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
# The full study dashboard moved from Home to Theory. Test the same existing flows there.
url += ('&' if '?' in url else '?') + 'view=theory'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

# Settings is a menu of sub-pages (app.js setMenuHtml). These two helpers walk it, so the tests say where
# they are going rather than repeating the click sequence.
def setpage(pg, page=None):
    pg.click('#settingsBtn'); pg.wait_for_timeout(140)
    if page:
        pg.click('[data-setpage=%s]' % page); pg.wait_for_timeout(140)

def leaveset(pg):
    if pg.locator('[data-act=back-menu]').count():
        pg.click('[data-act=back-menu]'); pg.wait_for_timeout(100)
    pg.click('[data-act=back-settings]'); pg.wait_for_timeout(180)


with sync_playwright() as p:
    b = p.chromium.launch()
    ctx = b.new_context(viewport={'width': 420, 'height': 860}, locale='sv-SE')
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)
    modes = pg.locator('.mode').all_inner_texts()
    check('home lists Svagpunktsträning and Blixtprov', any('Svagpunktsträning' in m for m in modes) and any('Blixtprov' in m for m in modes))

    # ---------- Svagpunktsträning
    pg.locator('.modes [data-mode=weak]').click(); pg.wait_for_timeout(100)
    t = pg.inner_text('#app')
    check('weak intro explains the mode and is honest that it is practice only', 'Tio frågor' in t and 'ingen garanti' in t)
    check('no readiness estimate before enough answers', 'tillräckligt många' in t and '0/20' in t)
    pg.click('[data-pr=start]'); pg.wait_for_timeout(100)
    check('question 1 of 10 with 2-4 options', 'av 10' in pg.inner_text('.exqn') and 2 <= pg.locator('.choice').count() <= 4)
    check('no feedback before answering', pg.locator('.fb').count() == 0)
    pg.keyboard.press('1'); pg.wait_for_timeout(100)
    check('feedback with explanation and source appears at once', pg.locator('.fb').count() == 1 and 'Källa' in pg.inner_text('.fb'))
    check('exactly one option marked correct, options locked', pg.locator('.choice.ok').count() == 1 and pg.locator('.choice:not([disabled])').count() == 0)
    pg.keyboard.press('2'); pg.wait_for_timeout(50)
    check('a second answer to the same question is ignored', pg.locator('.choice.ok').count() == 1 and pg.locator('.fb').count() == 1)
    saved = json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))
    check('learner model saved after one answer', saved['answered'] == 1 and len(saved['srs']) >= 1 and len(saved['seen']) == 1)
    seen_first = pg.inner_text('.exstem')
    pg.keyboard.press('Enter'); pg.wait_for_timeout(100)
    check('Enter moves to question 2', '2' in pg.inner_text('.exqn') and pg.inner_text('.exstem') != seen_first)
    # reload mid-session: the same question again (tests/e2e/resume.py has the details), answers stay in the learner model
    second = pg.inner_text('.exstem')
    pg.reload(); pg.wait_for_timeout(300)
    check('a reload goes back to the same question', pg.inner_text('.exstem') == second)
    pg.click('[data-pr=menu]')
    saved = json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))
    check('answers survive a reload', saved['answered'] == 1)
    pg.locator('.modes [data-mode=weak]').click(); pg.wait_for_timeout(100)
    pg.click('[data-pr=start]'); pg.wait_for_timeout(100)
    wrong_first = False
    for i in range(10):
        # answer wrong on purpose where possible: pick the option that is NOT marked correct after a peek is impossible,
        # so alternate 1/2/3 and just make sure the flow completes
        pg.keyboard.press(str(1 + (i % 3)) if pg.locator('.choice').count() > 2 else '1'); pg.wait_for_timeout(60)
        pg.click('[data-pr=next]'); pg.wait_for_timeout(60)
    check('result screen after 10 questions', pg.locator('.prresult').count() == 1 and 'rätt av 10' in pg.inner_text('#app'))
    saved = json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))
    check('11 answers recorded in total', saved['answered'] == 11)
    t = pg.inner_text('#app')
    check('with only 11 answers the estimate is still withheld (11/20)', 'Uppskattad chans' in t and '11/20' in t and 'inte en prognos' not in t)
    check('review section lists mistakes or says none', 'Frågor att repetera' in t)
    pg.screenshot(path='/tmp/pr_weak_result.png', full_page=True)
    # language switch keeps the screen
    setpage(pg, 'app'); pg.click('[data-lang=en]'); pg.wait_for_timeout(100); leaveset(pg)
    check('language switch re-renders the result in English', 'correct out of' in pg.inner_text('#app'))
    pg.click('[data-pr=menu]'); pg.wait_for_timeout(100)
    check('menu returns to home', pg.locator('.modes').count() == 1)

    # ---------- Blixtprov
    pg.locator('.modes [data-mode=blitz]').click(); pg.wait_for_timeout(100)
    t = pg.inner_text('#app')
    check('blitz intro states 10 questions and 8 minutes', '10 questions' in t and '8 minutes' in t)
    pg.click('[data-pr=start]'); pg.wait_for_timeout(100)
    check('timer starts at ~8:00', pg.inner_text('#extimer').replace('⏱ ', '') in ('8:00', '7:59', '7:58'))
    pg.keyboard.press('1'); pg.wait_for_timeout(100)
    check('blitz shows brief feedback only (no explanation yet)', pg.locator('.fb.brief').count() == 1 and pg.locator('.fb p').count() == 0)
    pg.wait_for_timeout(1100)
    check('blitz advances by itself to question 2', '2' in pg.inner_text('.exqn').split('·')[0])
    for i in range(9):
        pg.keyboard.press('1'); pg.wait_for_timeout(1000)
    check('blitz result after 10 answers', pg.locator('.prresult').count() == 1)
    t = pg.inner_text('#app')
    check('blitz result shows pass level 8/10 and time used', 'Pass level 8/10' in t and 'Time' in t)
    saved = json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))
    check('blitz answers feed the same learner model', saved['answered'] == 21)
    check('estimate shown from 20+ answers', 'Estimated chance' in t and '%' in t)

    # time running out: controlled clock, jump 9 minutes ahead
    pg.goto(url); pg.clock.install(); pg.wait_for_timeout(200)
    pg.locator('.modes [data-mode=blitz]').click(); pg.click('[data-pr=start]'); pg.wait_for_timeout(100)
    pg.keyboard.press('1'); pg.clock.run_for(1000); pg.clock.run_for(9 * 60 * 1000); pg.wait_for_timeout(200)
    t = pg.inner_text('#app')
    check('time running out ends the blitz', pg.locator('.prresult').count() == 1 and ('Time is up' in t or 'Tiden är slut' in t))
    check('only the answered question counts', 'correct out of 10' in t or 'rätt av 10' in t)
    # leaving mid-blitz stops the clock without errors
    pg.goto(url); pg.wait_for_timeout(200)
    pg.locator('.modes [data-mode=blitz]').click(); pg.click('[data-pr=start]'); pg.wait_for_timeout(100)
    pg.click('[data-pr=menu]'); pg.wait_for_timeout(1500)
    check('leaving mid-blitz returns to home and nothing crashes', pg.locator('.modes').count() == 1)

    # corrupt storage never breaks the app
    pg.evaluate("localStorage.setItem('drivesim.learner.v1', '{not json')")
    pg.goto(url); pg.wait_for_timeout(200)
    pg.locator('.modes [data-mode=weak]').click(); pg.wait_for_timeout(100)
    check('corrupt learner storage falls back to an empty model', '0/20' in pg.inner_text('#app'))
    # the old games still work
    pg.click('[data-pr=menu]'); pg.locator('.modes [data-mode=quiz]').click(); pg.wait_for_timeout(100)
    check('Regelquiz still starts', pg.locator('.run').count() == 1)
    check('no console errors', not errs)
    if errs: print(errs[:5])
    b.close()
sys.exit(1 if fails else 0)
