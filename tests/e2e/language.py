"""Browser test: a language that comes as a language pack (js/lang/<code>.js).
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/language.py [url]

Most of it serves a pretend pack, in which every text is its English with a mark in front and one answer is missing.
The real packs are opened at the end."""
import json, re, sys
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

MAKE = """([code, mark]) => { const pack = {}; const list = I18N.groups(DS, DSBank);
    list.forEach(g => g.forEach(x => { pack[I18N.key(x.text)] = mark + x.text.en; }));
    delete pack[I18N.key(I18N.leaves(DS.QUESTIONS[0])[1].text)];
    return `(window.DSLang = window.DSLang || {})[${JSON.stringify(code)}] = ${JSON.stringify(pack)};`; }"""

with sync_playwright() as p:
    b = p.chromium.launch()
    plain = b.new_page(); plain.goto(url); plain.wait_for_selector('.dashboard-avatar')
    packs = {c: plain.evaluate(MAKE, [c, f'[{c}] ']) for c in ('uk', 'ar')}
    plain.close()

    def open_app(mode='ok', locale='sv-SE'):
        ctx = b.new_context(viewport={'width': 390, 'height': 800}, locale=locale, reduced_motion='reduce')
        state = {'mode': mode, 'asked': []}
        def lang(route):
            state['asked'].append(route.request.url)
            if state['mode'] == 'missing': route.fulfill(status=404, body='')
            elif state['mode'] == 'real': route.continue_()
            elif state['mode'] == 'hang': pass
            else: route.fulfill(body=packs[re.search(r'lang/(\w+)\.js', route.request.url).group(1)], content_type='text/javascript')
        ctx.route(re.compile(r'/js/lang/'), lang)
        pg = ctx.new_page(); pg.on('pageerror', lambda e: errs.append(str(e)))
        pg.goto(url)
        return pg, state
    def picker(pg):
        pg.click('#settingsBtn'); pg.click('[data-setpage=app]'); pg.wait_for_selector('.langopt')
    html = lambda pg: pg.evaluate('[document.documentElement.lang, document.documentElement.dir]')

    pg, st = open_app(locale='uk-UA'); pg.wait_for_selector('#app h2')
    check('a draft is never chosen from the browser language', html(pg)[0] == 'sv' and not st['asked'])
    picker(pg)
    check('the picker says a draft is not reviewed', pg.locator('.langopt[data-lang=uk] [data-draft]').count() == 1 and pg.locator('.langopt[data-lang=en] [data-draft]').count() == 0)
    pg.click('.langopt[data-lang=uk]'); pg.wait_for_selector('.langopt[data-lang=uk][aria-checked=true]')
    check('choosing it switches the page', html(pg) == ['uk', 'ltr'] and '[uk] ' in pg.inner_text('#langhead'))
    check('the pack carries the cache tag', len(st['asked']) == 1 and '?v=' in st['asked'][0])
    pg.click('.langopt[data-lang=sv]'); pg.wait_for_selector('.langopt[data-lang=sv][aria-checked=true]')
    check('and back to Swedish', '[uk]' not in pg.inner_text('#app'))
    pg.click('.langopt[data-lang=ar]'); pg.wait_for_selector('.langopt[data-lang=ar][aria-checked=true]')
    check('Arabic turns the page right-to-left', html(pg) == ['ar', 'rtl'])
    pg.reload(); pg.wait_for_selector('#app h2')
    check('the choice survives a reload', html(pg) == ['ar', 'rtl'] and '[ar] ' in pg.inner_text('#app'))
    mixed = pg.evaluate("""() => I18N.groups(DS, DSBank).slice(0, DSBank.items.length + DS.QUESTIONS.length)
        .filter(g => new Set(g.map(x => !!x.text.ar)).size > 1).length""")
    gone = pg.evaluate("() => I18N.groups(DS, DSBank).filter(g => !g[0].text.ar).length")
    check('a question with a missing text is English all through', mixed == 0 and gone >= 1)
    st['mode'] = 'missing'; pg.reload(); pg.wait_for_selector('#app h2')
    check('without its pack the app opens in English', html(pg) == ['en', 'ltr'])
    st['mode'] = 'hang'; pg.reload(wait_until='commit'); pg.wait_for_selector('#app h2', timeout=9000)
    check('a pack that never arrives does not keep the app shut', html(pg)[0] == 'en')
    st['mode'] = 'ok'; pg.reload(wait_until='commit'); pg.wait_for_selector('#app h2')
    check('the choice is still remembered afterwards', html(pg)[0] == 'ar')

    pg, st = open_app('missing'); pg.wait_for_selector('#app h2'); picker(pg)
    pg.click('.langopt[data-lang=uk]'); pg.wait_for_selector('[data-lang-status]:not(:empty)')
    check('a failed download says so and keeps the language', html(pg)[0] == 'sv')
    st['mode'] = 'ok'; pg.click('.langopt[data-lang=uk]'); pg.wait_for_selector('.langopt[data-lang=uk][aria-checked=true]')
    check('and a second try works', html(pg)[0] == 'uk')

    pg, st = open_app('real'); pg.wait_for_selector('#app h2'); picker(pg)
    for code in pg.evaluate("I18N.LANGUAGES.filter(l => I18N.needsPack(l.code) && I18N.isAvailable(l.code)).map(l => l.code)"):
        pg.click(f'.langopt[data-lang={code}]'); pg.wait_for_selector(f'.langopt[data-lang={code}][aria-checked=true]')
        check(f'{code}: the pack loads and the page does not scroll sideways', html(pg)[0] == code and pg.inner_text('#langhead') not in ('Språk', 'Language')
              and pg.evaluate('document.documentElement.scrollWidth <= innerWidth'))
    b.close()
check('no page errors', not errs)
if errs: print(errs)
sys.exit(1 if fails or errs else 0)
