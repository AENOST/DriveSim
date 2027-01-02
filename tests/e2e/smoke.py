"""Browser smoke test (not part of `npm test`; needs: pip install playwright && playwright install chromium).
Usage:  python3 -m http.server 8123 --directory apps/web &   python3 tests/e2e/smoke.py http://localhost:8123/
Checks: no console errors, language picker switches the whole UI, choice persists, planned languages are
disabled, RTL flips the page but not the road board, a round in progress survives a trip to Settings."""
import sys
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
    ctx = b.new_context(viewport={'width': 420, 'height': 900}, locale='sv-SE')
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(400)
    check('starts in Swedish from browser locale', pg.evaluate('document.documentElement.lang') == 'sv' and 'Provläge' in pg.inner_text('#app'))
    card = pg.query_selector('.modes .ck-start[data-rmgo]')
    check('theory opens with one large button for the next roadmap level', card is not None and pg.evaluate("document.querySelector('.ck-start').getBoundingClientRect().top < document.querySelector('.rb-row').getBoundingClientRect().top"))

    setpage(pg, 'app')
    opts = pg.locator('.langopt')
    check('every language is listed', opts.count() == pg.evaluate('I18N.LANGUAGES.length') > 20)
    check('Swedish is the selected one', pg.locator('.langopt[data-lang=sv]').get_attribute('aria-checked') == 'true')
    check('every language but Swedish and English says it is not reviewed', pg.locator('.langopt [data-draft]').count() == pg.evaluate('I18N.LANGUAGES.filter(l => I18N.isDraft(l.code)).length') and pg.locator('[data-draft-note]').count() == 1)

    pg.click('.langopt[data-lang=en]'); pg.wait_for_timeout(100)
    check('whole page switched to English', pg.inner_text('#settingsLabel') == 'Settings' and 'Language' in pg.inner_text('#app') and 'Practice' not in pg.inner_text('footer') and 'practice game' in pg.inner_text('footer'))
    check('html lang=en dir=ltr', pg.evaluate('document.documentElement.lang') == 'en' and pg.evaluate('document.documentElement.dir') == 'ltr')
    check('focus stays on the chosen option (keyboard users)', pg.evaluate("document.activeElement.dataset.lang") == 'en')

    leaveset(pg)
    check('home shows English modes', 'Junctions' in pg.inner_text('#app'))
    pg.reload(); pg.wait_for_timeout(300)
    check('choice persisted across reload', pg.evaluate('document.documentElement.lang') == 'en' and 'Rules' in pg.inner_text('#app'))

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
    pg.evaluate("localStorage.setItem('drivesim.v1', JSON.stringify({lang:'xx'}))"); pg.reload(); pg.wait_for_timeout(300)
    check('saved-but-unavailable language falls back safely', pg.evaluate('document.documentElement.lang') in ('sv', 'en'))
    pg.screenshot(path='/tmp/settings.png')

    # One screen on a phone (Kirill, 2026-12-15): after answering, the junction / sign, the answers, the
    # explanation and "Nästa" fit without scrolling. Checked on a common phone size for every item of a
    # junction round and a sign round. Very short screens (iPhone SE, 667px) are NOT held to this - there
    # the page scrolls the explanation into view instead; that limit is stated in the PR.
    # Fonts differ by machine (system-ui): run once as-is and once with a wide fallback font, which is what CI's
    # runner and some phones have - a check that only passes in this sandbox's font is no check (2026-12-15).
    # On a short phone (360x700) everything cannot fit legibly; there the explanation card must still end up
    # wholly in view after answering, with the picture at its floor rather than cut off.
    # The rounds below are drawn at random, so the junction with the longest explanation is checked on its own, every time.
    lg = b.new_page(viewport={'width': 390, 'height': 844}, locale='sv-SE'); lg.goto(url); lg.wait_for_timeout(200)
    lg.add_style_tag(content='body, button { font-family: "DejaVu Sans" !important; }')
    lg.evaluate("() => { const S = DS.SCENARIOS; S.sort((a, b) => b.exp.sv.length - a.exp.sv.length); S.length = 1; }")
    lg.click('.modes [data-mode=cross]'); lg.click('#choices .choice >> nth=0'); lg.wait_for_timeout(1500)
    check('the junction with the longest explanation fits one screen, with a wide font too',
          lg.evaluate("document.querySelector('.fb').getBoundingClientRect().bottom <= innerHeight + 1 && scrollY === 0"))
    lg.close()
    for (w, h, font) in [(390, 844, None), (412, 915, None), (390, 844, 'DejaVu Sans'), (360, 700, None)]:
        short = h < 800
        ph = b.new_page(viewport={'width': w, 'height': h}, locale='sv-SE')
        ph.on('console', lambda m: m.type == 'error' and errs.append(m.text))
        ph.goto(url); ph.wait_for_timeout(200)
        if font: ph.add_style_tag(content='body, button { font-family: "%s" !important; }' % font)
        tag = '%dx%d%s' % (w, h, ' (%s)' % font if font else '')
        for mode in ['cross', 'signs']:
            ph.click('[data-act=home]') if ph.query_selector('[data-act=home]') else None
            ph.click(f'.modes [data-mode={mode}]'); ph.wait_for_selector('#choices .choice')
            if mode == 'cross' and not short:   # "I overdid it, make it bigger" (2026-12-15): full size until answered
                bw = ph.evaluate("document.querySelector('#board svg').getBoundingClientRect().width")
                check(f'junction at {tag} starts large before answering ({round(bw)}px)', bw >= 300)
            ok_all, n = True, 0
            while n < 12:
                ph.click('#choices .choice >> nth=0'); ph.wait_for_timeout(1500)   # the 0.3 s shrink, up to two 0.34 s re-checks and a smooth scroll
                m = ph.evaluate("() => { const c = document.querySelector('[data-act=next]').closest('.fb').getBoundingClientRect(); const pic = document.querySelector('#board svg, #signbox svg').getBoundingClientRect(); return [c.bottom <= innerHeight + 1, c.top >= 0, scrollY === 0, pic.top >= 0, `card ${Math.round(c.top)}-${Math.round(c.bottom)} of ${innerHeight}, scrolled ${Math.round(scrollY)}, picture ${Math.round(pic.top)} wide ${Math.round(pic.width)}: ` + document.querySelector('[data-act=next]').closest('.fb').innerText.replace(/\\s+/g, ' ').slice(0, 90)]; }")
                fits = m[0] and m[1] if short else m[0] and m[2] and m[3]
                if not fits: print('     did not fit:', m[4])   # this one fails now and then on CI only: say which item, and by how much
                ok_all = ok_all and fits; n += 1
                if ph.query_selector('.run') is None or not ph.query_selector('[data-act=next]'): break
                ph.click('[data-act=next]'); ph.wait_for_timeout(120)
                if ph.query_selector('#choices .choice') is None: break
            if short: check(f'{mode} at {tag}: after answering, the whole explanation and Next are in view ({n} items)', ok_all)
            else: check(f'{mode} at {tag}: picture, answers, explanation and Next fit one screen ({n} items)', ok_all)
        ph.close()
    b.close()

check('no console errors', not errs)
if errs: print(errs)
sys.exit(1 if fails else 0)
