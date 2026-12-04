"""Browser smoke test (not part of `npm test`; needs: pip install playwright && playwright install chromium).
Usage:  python3 -m http.server 8123 --directory apps/web &   python3 tests/e2e/smoke.py http://localhost:8123/
Checks: no console errors, language picker switches the whole UI, choice persists, planned languages are
disabled, RTL flips the page but not the road board, a round in progress survives a trip to Settings."""
import sys
from playwright.sync_api import sync_playwright

url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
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
    ctx = b.new_context(viewport={'width': 420, 'height': 900}, locale='sv-SE')
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(400)
    check('starts in Swedish from browser locale', pg.evaluate('document.documentElement.lang') == 'sv' and 'Spela' in pg.inner_text('#app'))

    setpage(pg, 'app')
    opts = pg.locator('.langopt')
    check('four languages listed', opts.count() == 4)
    check('Swedish is the selected one', pg.locator('.langopt[data-lang=sv]').get_attribute('aria-checked') == 'true')
    check('Ukrainian and Arabic are disabled (coming soon)', pg.locator('.langopt[data-lang=uk]').is_disabled() and pg.locator('.langopt[data-lang=ar]').is_disabled())

    pg.click('.langopt[data-lang=en]'); pg.wait_for_timeout(100)
    check('whole page switched to English', pg.inner_text('#settingsLabel') == 'Settings' and 'Language' in pg.inner_text('#app') and 'Practice' not in pg.inner_text('footer') and 'practice game' in pg.inner_text('footer'))
    check('html lang=en dir=ltr', pg.evaluate('document.documentElement.lang') == 'en' and pg.evaluate('document.documentElement.dir') == 'ltr')
    check('focus stays on the chosen option (keyboard users)', pg.evaluate("document.activeElement.dataset.lang") == 'en')

    leaveset(pg)
    check('home shows English modes', 'Intersection Challenge' in pg.inner_text('#app'))
    pg.reload(); pg.wait_for_timeout(300)
    check('choice persisted across reload', pg.evaluate('document.documentElement.lang') == 'en' and 'Rule Quiz' in pg.inner_text('#app'))

    # a round in progress survives a visit to Settings
    pg.click('.modes [data-mode=quiz]'); pg.wait_for_timeout(200)
    q1 = pg.inner_text('.run h2')
    setpage(pg, 'app')
    pg.keyboard.press('Enter'); pg.keyboard.press('1')            # must NOT advance/answer the hidden round
    pg.click('.langopt[data-lang=sv]'); pg.wait_for_timeout(100); leaveset(pg)
    check('round resumed on the same question, now in Swedish', pg.inner_text('.run h2') != q1 and 'fråga 1/' in pg.inner_text('.run').lower())

    # RTL mechanics (Arabic is not selectable yet, so force the document direction and check the board stays ltr)
    pg.evaluate("document.documentElement.dir='rtl'")
    pg.click('[data-act=home]'); pg.click('.modes [data-mode=cross]'); pg.wait_for_timeout(300)
    check('road board stays left-to-right under rtl', pg.evaluate("getComputedStyle(document.getElementById('board')).direction") == 'ltr')
    pg.evaluate("document.documentElement.dir='ltr'")

    # corrupt/unknown saved language must not break the app
    pg.evaluate("localStorage.setItem('drivesim.v1', JSON.stringify({lang:'ar'}))"); pg.reload(); pg.wait_for_timeout(300)
    check('saved-but-unavailable language falls back safely', pg.evaluate('document.documentElement.lang') in ('sv', 'en'))
    pg.screenshot(path='/tmp/settings.png')
    b.close()

check('no console errors', not errs)
if errs: print(errs)
sys.exit(1 if fails else 0)
