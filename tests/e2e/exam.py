"""Browser test for Provläge.  Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/exam.py [url]"""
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
    check('Provläge card is first on the home screen', 'Provläge' in pg.locator('.mode').first.inner_text())
    pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_timeout(100)
    t = pg.inner_text('#app')
    check('intro states 65 questions, 52 to pass, 50 minutes', '65 frågor' in t and '52' in t and '50 minuter' in t)
    check('intro is honest that it is not the official test', 'inte identiskt' in t)
    pg.screenshot(path='/tmp/ex_intro.png')
    pg.click('[data-ex=new]'); pg.wait_for_timeout(150)
    check('question 1 of 65 shown with a timer starting at ~50:00', 'av 65' in pg.inner_text('.exqn') and pg.inner_text('#extimer').replace('⏱ ', '') in ('50:00', '49:59', '49:58'))
    n = pg.locator('.choice').count(); check('2-4 answer options', 2 <= n <= 4)
    stem1 = pg.inner_text('.exstem')
    pg.locator('.choice').nth(0).click()
    check('selected option is marked, no right/wrong feedback shown', pg.locator('.choice.picked').count() == 1 and 'Rätt' not in pg.inner_text('#app'))
    pg.keyboard.press('2'); check('keyboard 2 changes the answer', pg.locator('.choice').nth(1).get_attribute('aria-checked') == 'true')
    pg.click('[data-ex=next]'); pg.wait_for_timeout(80)
    check('next moves to question 2', '2' in pg.inner_text('.exqn') and pg.inner_text('.exstem') != stem1)
    pg.keyboard.press('ArrowLeft'); pg.wait_for_timeout(80)
    check('arrow-left returns and the answer was kept', pg.inner_text('.exstem') == stem1 and pg.locator('.choice.picked').count() == 1)
    pg.click('[data-ex=flag]'); check('flag toggles on', pg.locator('.flagbtn.on').count() == 1)

    # reload mid-exam: it must be resumable, with time still running
    pg.reload(); pg.wait_for_timeout(300)
    pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_timeout(100)
    check('a running exam is offered for resume after reload', pg.locator('[data-ex=resume]').count() == 1)
    pg.click('[data-ex=resume]'); pg.wait_for_timeout(100)
    check('resume keeps answer and flag', pg.locator('.choice.picked').count() == 1 and pg.locator('.flagbtn.on').count() == 1)

    # settings during the exam, switch language, come back to the same question
    setpage(pg, 'app'); pg.click('.langopt[data-lang=en]'); pg.wait_for_timeout(100); leaveset(pg)
    check('language switch mid-exam keeps position and answer, UI is English', 'Question 1 of 65' in pg.inner_text('.exqn') and pg.locator('.choice.picked').count() == 1 and 'Finish the test' in pg.inner_text('#app'))

    # overview
    pg.click('[data-ex=overview]'); pg.wait_for_timeout(80)
    check('overview has 65 cells', pg.locator('.cell').count() == 65)
    check('overview counts 1 answered, 1 flagged', pg.locator('.cell.done').count() == 1 and pg.locator('.cell.flag').count() == 1)
    pg.screenshot(path='/tmp/ex_overview.png')
    pg.click('[data-ex=finish]'); check('finish asks for confirmation', pg.locator('.confirm').count() == 1)
    pg.click('.confirm [data-ex=overview]'); pg.wait_for_timeout(50)
    check('"keep going" cancels', pg.locator('.confirm').count() == 0)
    pg.click('[data-goto="0"]'); pg.wait_for_timeout(50)

    # answer everything correctly except 13 → 52/65 = pass boundary. Read keys from the bundle.
    plan = pg.evaluate("""() => {
      const items = window.DSBank.items, byId = new Map(items.map(q => [q.id, q]));
      const s = JSON.parse(localStorage.getItem('drivesim.exam.v1'));
      return s.itemIds.map(id => ({ id, correct: byId.get(id).correct }));
    }""")
    check('65 questions in the saved exam, unique', len(plan) == 65 and len({x['id'] for x in plan}) == 65)
    def answer_all(wrong_from):
        pg.evaluate("""([plan, wrongFrom]) => {
          const s = JSON.parse(localStorage.getItem('drivesim.exam.v1'));
          plan.forEach((x, i) => { const q = window.DSBank.items.find(y => y.id === x.id);
            s.answers[x.id] = i < wrongFrom ? x.correct : q.options.map(o => o.id).find(id => id !== x.correct); });
          localStorage.setItem('drivesim.exam.v1', JSON.stringify(s)); }""", [plan, wrong_from])
    answer_all(51)                       # 51 right → must FAIL
    pg.reload(); pg.wait_for_timeout(300); pg.locator('.modes [data-mode=exam]').click(); pg.click('[data-ex=resume]'); pg.wait_for_timeout(100)
    pg.click('[data-ex=finish]'); pg.click('[data-ex=finish-yes]'); pg.wait_for_timeout(150)
    r = pg.inner_text('#app')
    check('51/65 is NOT passed', '51 rätt av 65'.lower() in r.lower() or '51 correct out of 65' in r)
    check('failed result shows the fail heading', 'Not passed' in r or 'Inte godkänd' in r)
    check('review lists exactly the 14 mistakes with sources', pg.locator('.rv').count() == 14 and pg.locator('.rv a').count() >= 14)
    check('area breakdown shown (5 rows)', pg.locator('.arow').count() == 5)
    pg.screenshot(path='/tmp/ex_fail.png', full_page=False)
    check('in-progress exam cleared after finishing', pg.evaluate("localStorage.getItem('drivesim.exam.v1')") is None)

    # second exam: exactly 52 → PASS
    pg.click('[data-ex=new]'); pg.wait_for_timeout(100)
    plan = pg.evaluate("""() => { const s = JSON.parse(localStorage.getItem('drivesim.exam.v1')); return s.itemIds.map(id => ({ id, correct: window.DSBank.items.find(q => q.id === id).correct })); }""")
    answer_all(52)
    pg.reload(); pg.wait_for_timeout(300); pg.locator('.modes [data-mode=exam]').click(); pg.click('[data-ex=resume]'); pg.wait_for_timeout(100)
    pg.click('[data-ex=finish]'); pg.click('[data-ex=finish-yes]'); pg.wait_for_timeout(150)
    check('52/65 PASSES', 'Passed!' in pg.inner_text('#app') and '52 correct out of 65' in pg.inner_text('#app'))
    pg.screenshot(path='/tmp/ex_pass.png')
    pg.click('[data-ex=menu]'); pg.wait_for_timeout(100)
    check('best exam score shown on the home card', 'Bäst 52' in pg.inner_text('.modes [data-mode=exam]') or 'Best 52' in pg.inner_text('.modes [data-mode=exam]'))
    pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_timeout(100)
    check('history lists both results', pg.locator('.exhist li').count() == 2)

    # time-up: start an exam whose clock began 51 minutes ago → must auto-submit on resume
    pg.click('[data-ex=new]'); pg.wait_for_timeout(100)
    pg.evaluate("() => { const s = JSON.parse(localStorage.getItem('drivesim.exam.v1')); s.startedAt = Date.now() - 51*60000; localStorage.setItem('drivesim.exam.v1', JSON.stringify(s)); }")
    pg.reload(); pg.wait_for_timeout(300); pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_timeout(100)
    check('an expired exam is not offered for resume', pg.locator('[data-ex=resume]').count() == 0)
    # live expiry: 2 s left
    pg.click('[data-ex=new]'); pg.wait_for_timeout(100)
    pg.evaluate("() => { const s = JSON.parse(localStorage.getItem('drivesim.exam.v1')); s.startedAt = Date.now() - (50*60 - 2)*1000; localStorage.setItem('drivesim.exam.v1', JSON.stringify(s)); }")
    pg.reload(); pg.wait_for_timeout(300); pg.locator('.modes [data-mode=exam]').click(); pg.click('[data-ex=resume]'); pg.wait_for_timeout(3500)
    check('time running out auto-submits and marks (unanswered = wrong)', 'Time is up' in pg.inner_text('#app') and '0 correct out of 65' in pg.inner_text('#app'))
    b.close()

check('no console errors', not errs)
if errs: print(errs)
sys.exit(1 if fails else 0)
