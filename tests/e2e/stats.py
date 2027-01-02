"""Browser test for the Statistics page with a full history: the most important answer first, the rest in sheets.
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/stats.py [url]"""
import sys
from playwright.sync_api import sync_playwright
url = (sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/') + '?view=stats'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)
def sheet(pg, k):
    if pg.locator('dialog').count(): pg.click('[data-sheetclose]')
    pg.click(f'[data-sheet={k}]')

with sync_playwright() as p:
    b = p.chromium.launch()
    pg = b.new_page(viewport={'width': 393, 'height': 852}, locale='sv-SE')
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url)
    check('before the first answer there is no score and no figure', pg.locator('.st-score, [data-sheet=areas]').count() == 0 and '%' not in pg.inner_text('#app'))
    pg.evaluate('''() => { const R = DSCore.learner, now = Date.now(), right = { fordon: 8, miljo: 3, trafiksakerhet: 7, trafikregler: 6 }; let l = R.emptyLearner(), k = 0;
        const items = DSBank.items.filter(i => i.area !== 'personliga');
        for (let d = 40; d >= 0; d--) for (let i = 0; i < 6; i++) { const it = items[(k * 37) % items.length]; k++; l = R.record(l, it, (k * 13) % 10 < right[it.area], now - d * 864e5); }
        localStorage.setItem('drivesim.learner.v1', JSON.stringify(l)); }''')
    pg.reload()
    weak = pg.inner_text('.st-weak')
    est = pg.evaluate('''() => DSCore.learner.readinessOf(DSCore.learner.sanitize(JSON.parse(localStorage.getItem('drivesim.learner.v1'))), { items: DSBank.items, blueprint: DSCore.PROVLAGE }).expectedScore''')
    check('the score shown is the computed one, next to the pass line and the caveat', pg.inner_text('.st-score b') == str(round(est)) and
          '52' in pg.text_content('.st-dial') and 'säger inget om det riktiga provet' in pg.inner_text('.st-ready'))
    tip = pg.evaluate('''() => { const n = document.querySelector('.st-dial .needle'), e = n.getPointAtLength(0); return 65 * (1.08 - Math.atan2(158 - e.y, e.x - 160) / Math.PI) / 1.16; }''')
    check('the needle points at that score', abs(tip - round(est)) < .3)
    check('what to practise next is in view without scrolling', pg.locator('.ck-wide').bounding_box()['y'] + 60 < pg.locator('#mobileNav').bounding_box()['y'])
    sheet(pg, 'score')
    check('what the figure means is one tap away', 'Godkänt 52' in pg.inner_text('dialog') and 'chans' in pg.inner_text('dialog') and 'säger inget om det riktiga provet' in pg.inner_text('dialog'))
    sheet(pg, 'areas')
    vals = pg.eval_on_selector_all('.st-areas b', 'els => els.map(e => parseInt(e.textContent))')
    check('the areas come weakest first, the same one as on the page', vals[:4] == sorted(vals[:4]) and weak.strip().startswith(pg.inner_text('.st-areas li:first-child .arow span').strip()))
    check('an area without answers shows no figure and no bar', pg.locator('[data-area=personliga] .prog').count() == 0 and '%' not in pg.inner_text('[data-area=personliga]') and pg.locator('.st-areas li').last.get_attribute('data-area') == 'personliga')
    pg.keyboard.press('Escape'); pg.wait_for_timeout(50)
    check('Escape closes the sheet and the keyboard is back on its button', pg.locator('dialog').count() == 0 and pg.evaluate('document.activeElement.dataset.sheet') == 'areas')
    sheet(pg, 'practice')
    check('streak, goal, level and the calendar are together', '41' in pg.inner_text('.st-facts') and '6/10' in pg.inner_text('.st-facts') and pg.locator('.practicecal [data-day]').count() == 35)
    for w in (320, 393, 700, 1280):
        pg.set_viewport_size({'width': w, 'height': 852})
        for k in ('score', 'areas', 'practice'):
            sheet(pg, k)
            if pg.evaluate('document.documentElement.scrollWidth > innerWidth || document.querySelector("dialog").scrollWidth > document.querySelector("dialog").clientWidth'): check(f'{k} fits {w} pixels', False)
    pg.click('[data-sheetclose]'); pg.click('.ck-wide')
    check('the button opens the weak-spot training', pg.locator('[data-pr=start]').count() == 1)
    check('no console errors', not errs)
    if errs: print(errs[:5])
    b.close()
sys.exit(1 if fails else 0)
