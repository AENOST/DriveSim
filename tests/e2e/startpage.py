# Start page, display name and theme, in a real browser.
#   python3 -m http.server 8123 --directory apps/web &   then:   python3 tests/e2e/startpage.py
import re, json, sys
from playwright.sync_api import sync_playwright

url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
# The full study dashboard moved from Home to Theory. Test the same existing flows there.
url += ('&' if '?' in url else '?') + 'view=theory'
BASE = 'https://test.supabase.co'
CONFIG_JS = "window.DS_CONFIG = {supabaseUrl: '%s', supabaseAnonKey: 'anon-test-key'};" % BASE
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


server = {'name': None, 'reject': False, 'patches': []}

def handler(route, request):
    u = request.url[len(BASE):]; m = request.method
    body = json.loads(request.post_data) if request.post_data else None
    def j(status, obj):
        route.fulfill(status=status, content_type='application/json',
                      headers={'access-control-allow-origin': '*', 'access-control-allow-headers': '*'}, body=json.dumps(obj))
    if m == 'OPTIONS':
        return route.fulfill(status=204, headers={'access-control-allow-origin': '*', 'access-control-allow-headers': '*', 'access-control-allow-methods': '*'})
    if request.headers.get('apikey') != 'anon-test-key': return j(401, {'message': 'no key'})
    if u.startswith('/auth/v1/otp'): return j(200, {})
    if u == '/auth/v1/verify':
        return j(200, {'access_token': 'at', 'refresh_token': 'rt', 'expires_in': 3600, 'user': {'id': 'user-1', 'email': body['email']}})
    if request.headers.get('authorization') != 'Bearer at': return j(401, {'message': 'JWT invalid'})
    if u.startswith('/rest/v1/profile'):
        if m == 'GET': return j(200, [{'display_name': server['name']}])
        if m == 'PATCH':
            server['patches'].append({'body': body, 'qs': u})
            # Supabase refuses an UPDATE with no WHERE clause, whatever RLS would have allowed. The mock has
            # to refuse it too, or a missing filter passes the test and fails in production. It did once.
            if 'user_id=eq.' not in u:
                return j(400, {'code': '21000', 'message': 'UPDATE requires a WHERE clause'})
            # what the database does when private.valid_display_name() says no
            if server['reject']: return j(400, {'code': '23514', 'message': 'violates check constraint'})
            server['name'] = body['display_name']; return j(204, {})
    if u.startswith('/rest/v1/learner_state'): return j(200, [])
    if u == '/rest/v1/rpc/put_learner': return j(200, 1)
    # the settings panel asks about driving-school links; this learner has none (tests/e2e/school.py covers them)
    if u == '/rest/v1/rpc/learner_links': return j(200, [])
    if u.startswith('/rest/v1/access_log') or u.startswith('/rest/v1/teacher_note') or u.startswith('/rest/v1/assignment'):
        return j(200, [])
    # opening the settings menu polls the chat unread count (tests/e2e/chat.py covers the feature itself)
    if u == '/rest/v1/rpc/message_unread': return j(200, [])
    return j(404, {})

def answer(pg, sessions):
    """A weak-spot session is 10 questions and then a result screen, so run whole sessions."""
    for _ in range(sessions):
        pg.locator('.modes [data-mode=weak]').click(); pg.click('[data-pr=start]'); pg.wait_for_timeout(120)
        for _ in range(10):
            pg.keyboard.press('1'); pg.wait_for_timeout(45); pg.click('[data-pr=next]'); pg.wait_for_timeout(45)
        pg.click('[data-pr=menu]'); pg.wait_for_timeout(150)

with sync_playwright() as p:
    b = p.chromium.launch()

    # ---------- 1) the start page a new visitor sees
    ctx = b.new_context(viewport={'width': 420, 'height': 900}, locale='sv-SE')
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)
    greetings = ('Hej!', 'God morgon!', 'God kväll!')
    # a brand new visitor gets one way in, not a page of empty bars
    check('a new visitor is offered level 1', pg.inner_text('.modes .ck-start').endswith('Nivå 1'))
    check('and no figure on any button before the first answer', pg.locator('.rb-badge').count() == 0 and '%' not in pg.inner_text('#app'))
    pg.click('#mobileNav [data-dashboard=stats]')
    check('Statistics promises a score instead of inventing one', '20 frågor kvar' in pg.inner_text('.st-ready') and pg.locator('.st-score').count() == 0)
    pg.click('#mobileNav [data-dashboard=profile]'); pg.wait_for_timeout(150)
    t = pg.inner_text('#app')
    check('a visitor is greeted without a name', any(g in t for g in greetings))
    check('and told progress stays in this browser', 'bara i den här webbläsaren' in t)
    check('the sourcing block is not on the page itself', pg.locator('.about').count() == 0)
    pg.click('[data-setpage=about]'); pg.wait_for_timeout(150)
    check('where the questions come from is in its own Settings page',
          'faktaposter' in pg.inner_text('#app') and 'granskad av en människa' in pg.inner_text('#app'))
    leaveset(pg); pg.wait_for_timeout(150)
    check('leaving Profile goes back to the page it was opened over', pg.locator('.ck-page--stats').count() == 1)
    pg.click('#mobileNav [data-dashboard=profile]'); pg.click('#mobileNav [data-dashboard=theory]')
    pg.click('#mobileNav [data-dashboard=profile]'); pg.wait_for_timeout(100); pg.click('[data-act=back-settings]'); pg.wait_for_timeout(200)
    check('also after moving on with the menu: back never lands on Profile again', pg.locator('.modes').count() == 1)

    # ---------- 2) answering unlocks the estimate
    answer(pg, 3)   # 30 answers, past the 20 the estimate needs
    check('the weak-spot button names the weakest area once there is data',
          'Svagast:' in pg.text_content('.modes [data-mode=weak]'))
    pg.click('#mobileNav [data-dashboard=stats]'); pg.click('[data-stab=practice]')
    sb = pg.inner_text('.st-facts')
    check('Statistics shows the streak started today', re.search(r'I rad\s+1\s+dag', sb) is not None)
    check('and 30 answers in one day meet the daily goal', '10/10' in sb and 'Klart för idag' in sb)
    pg.click('[data-stab=now]')
    check('after enough answers the chance is a percentage', '%' in pg.inner_text('.st-ready'))
    pg.click('[data-stab=areas]')
    check('all five exam areas are listed', pg.locator('.st-areas li').count() == 5)
    check('the area that was practised now shows a figure', pg.inner_text('.st-areas').count('för lite data') < 5)
    pg.click('#mobileNav [data-dashboard=theory]')

    # The practice calendar is drawn from the saved days and nothing else.
    shape = pg.evaluate("""() => {
        const L = JSON.parse(localStorage.getItem('drivesim.learner.v1')), box = document.createElement('div');
        const today = DSCore.learner.dayKey(Date.now()), ago = n => { let k = today; while (n--) k = DSCore.progress.prevDay(k); return k; };
        const q = s => [...box.querySelectorAll('[data-day]' + s)].map(e => e.dataset.day);
        box.innerHTML = DSStart.calendar(Object.assign({}, L, { days: { [ago(4)]: 3, [ago(2)]: 12, [today]: 1 } }));
        const ok = box.querySelectorAll('[data-day]').length === 35 && q('.some').join() === [ago(4), today].join() && q('.full').join() === ago(2)
          && q('.none').join() === [ago(3), ago(1)].join() && q('.unknown').every(k => k < ago(4)) && /^3 .*16 /.test(box.querySelector('.calsum').textContent.trim());
        return ok && DSStart.calendar(Object.assign({}, L, { days: {} })) === '';
    }""")
    check('the practice calendar shows exactly the saved days, and nothing when none are saved', shape)

    # ---------- 3) the display name and its rules
    setpage(pg, 'account')
    check('settings asks what you want to be called', 'Vad vill du bli kallad?' in pg.inner_text('#app'))
    for bad, msg in [('K', 'Minst 2 tecken'), ('Admin', 'reserverat'), ('<script>alert(1)</script>', 'Bara bokstäver'),
                     ('123', 'minst en bokstav'), ('a' * 31, 'Högst 30 tecken')]:
        pg.fill('#acctName', bad); pg.click('[data-acct-form=name] button[type=submit]'); pg.wait_for_timeout(120)
        check('rejects %r with a reason' % bad[:18], msg in pg.inner_text('#app'))
    check('nothing was stored while the name was refused', pg.evaluate("localStorage.getItem('drivesim.profile.v1')") is None)

    pg.fill('#acctName', '  Kirill   K  '); pg.click('[data-acct-form=name] button[type=submit]'); pg.wait_for_timeout(150)
    check('a valid name is accepted and tidied up', json.loads(pg.evaluate("localStorage.getItem('drivesim.profile.v1')"))['name'] == 'Kirill K')
    leaveset(pg); pg.wait_for_timeout(150)
    pg.click('#settingsBtn'); pg.wait_for_timeout(150)
    check('Profile greets you by name', any(g[:-1] + ', Kirill K!' in pg.inner_text('#app') for g in greetings))
    pg.reload(); pg.wait_for_timeout(350); pg.click('#settingsBtn'); pg.wait_for_timeout(150)
    check('and still does after a reload', any(g[:-1] + ', Kirill K!' in pg.inner_text('#app') for g in greetings))

    # a name that arrives from storage or a server is escaped, never executed
    pg.evaluate("localStorage.setItem('drivesim.profile.v1', JSON.stringify({name: '<img src=x onerror=\"window.__xss=1\">'}))")
    pg.reload(); pg.wait_for_timeout(350); pg.click('#settingsBtn'); pg.wait_for_timeout(150)
    check('a hostile stored name is printed, not executed', pg.evaluate('window.__xss === undefined') and pg.locator('#app img').count() == 0)
    check('and shows up as plain text', '<img' in pg.inner_text('.greet'))
    pg.evaluate("localStorage.setItem('drivesim.profile.v1', JSON.stringify({name: 'Kirill K'}))")

    setpage(pg, 'account')
    pg.click('[data-acct=name-clear]'); pg.wait_for_timeout(150)
    check('the name can be removed', pg.evaluate("localStorage.getItem('drivesim.profile.v1')") is None)
    leaveset(pg); pg.wait_for_timeout(150)
    pg.click('#settingsBtn'); pg.wait_for_timeout(150)
    check('and the greeting goes back to no name', any(g in pg.inner_text('#app') for g in greetings))
    leaveset(pg)

    # ---------- 3b) the settings menu: one page per section, and the back gesture walks up
    pg.click('#settingsBtn'); pg.wait_for_timeout(150)
    check('settings opens as a menu, not a long scroll',
          pg.locator('.setmenu .rb').count() >= 2 and pg.locator('#acctName').count() == 0)
    check('every row says what is behind it', all(
        len(pg.locator('.setmenu .rb small').nth(i).text_content().strip()) > 0
        for i in range(pg.locator('.setmenu .rb small').count())))

    pg.click('[data-setpage=account]'); pg.wait_for_timeout(150)
    check('the account page shows the account and nothing else',
          pg.locator('#acctName').count() == 1 and pg.locator('[data-theme-set]').count() == 0)
    check('and the heading takes the keyboard', pg.evaluate("document.activeElement.id") == 'sethead')

    pg.go_back(); pg.wait_for_timeout(200)
    check('the browser back gesture goes up to the menu, not out of settings',
          pg.locator('.setmenu .rb').count() >= 2)
    pg.click('[data-setpage=app]'); pg.wait_for_timeout(150)
    check('the app page holds theme and language together',
          pg.locator('[data-theme-set]').count() == 3 and pg.locator('.langopt').count() == pg.evaluate('I18N.LANGUAGES.length'))
    pg.click('[data-act=back-menu]'); pg.wait_for_timeout(150)
    check('and its own back button does the same', pg.locator('.setmenu .rb').count() >= 2)
    pg.go_back(); pg.wait_for_timeout(250)
    check('one more step back leaves settings for the app', pg.locator('.modes').count() == 1)

    # ---------- 4) theme
    setpage(pg, 'app')
    check('the appearance section offers three choices', pg.locator('[data-theme-set]').count() == 3)
    pg.click('.segmented [data-theme-set=light]'); pg.wait_for_timeout(120)
    check('choosing light switches the page', pg.get_attribute('html', 'data-theme') == 'light')
    check('and the browser is told, for form controls and scrollbars',
          pg.evaluate("getComputedStyle(document.documentElement).colorScheme") == 'light')
    ink_light = pg.evaluate("getComputedStyle(document.body).color")
    pg.click('.segmented [data-theme-set=dark]'); pg.wait_for_timeout(120)
    check('choosing dark switches back', pg.get_attribute('html', 'data-theme') == 'dark')
    check('the two themes really look different', pg.evaluate("getComputedStyle(document.body).color") != ink_light)
    pg.reload(); pg.wait_for_timeout(300)
    check('the choice survives a reload', pg.get_attribute('html', 'data-theme') == 'dark')
    check('and is applied before the page is drawn', pg.evaluate("document.documentElement.getAttribute('data-theme')") == 'dark')
    ctx.close()

    # the 1-4 shortcut is desktop-only: most learners practise on a phone
    cph = b.new_context(viewport={'width': 390, 'height': 844}, locale='sv-SE', is_mobile=True, has_touch=True)
    pph = cph.new_page(); pph.goto(url); pph.wait_for_timeout(300)
    check('the keyboard tip is hidden on a touch device', pph.locator('.keyshint').count() == 1
          and pph.evaluate("getComputedStyle(document.querySelector('.keyshint')).display") == 'none')
    check('and every button is big enough to tap', pph.locator('.modes button').count() == 8 and all(
        min(box['height'], box['width']) >= 48 for box in [pph.locator('.modes button').nth(i).bounding_box() for i in range(8)]))
    cph.close()
    cde = b.new_context(viewport={'width': 1100, 'height': 900}, locale='sv-SE')
    pde = cde.new_page(); pde.goto(url); pde.wait_for_timeout(300)
    check('but shown with a mouse and keyboard', 'tryck 1' in pde.inner_text('#app'))
    cde.close()

    # system mode follows the operating system
    for scheme, expect in [('light', 'light'), ('dark', 'dark')]:
        c = b.new_context(viewport={'width': 420, 'height': 900}, locale='sv-SE', color_scheme=scheme)
        p2 = c.new_page(); p2.on('pageerror', lambda e: errs.append(str(e)))
        p2.goto(url); p2.wait_for_timeout(250)
        check('a fresh visitor defaults to the new dark design', p2.get_attribute('html', 'data-theme') == 'dark')
        setpage(p2, 'app')
        p2.click('[data-theme-set=system]')
        check('with system selected, %s system means a %s page' % (scheme, expect), p2.get_attribute('html', 'data-theme') == expect)
        c.close()

    # ---------- 5) signed in: the account's name wins, and a refusal by the database rolls back
    ctx = b.new_context(viewport={'width': 420, 'height': 900}, locale='sv-SE')
    ctx.route('**/js/config.js*', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body=CONFIG_JS))
    ctx.route(BASE + '/**', handler)
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    server['name'] = 'Kirill from the account'
    pg.goto(url); pg.wait_for_timeout(250)
    setpage(pg, 'account')
    pg.fill('#acctName', 'Local Name'); pg.click('[data-acct-form=name] button[type=submit]'); pg.wait_for_timeout(150)
    pg.fill('#acctEmail', 'kirill@example.test'); pg.click('[data-acct-form=start] button[type=submit]'); pg.wait_for_timeout(200)
    pg.click('details summary'); pg.fill('#acctCode', '123456'); pg.click('[data-acct-form=verify] button[type=submit]'); pg.wait_for_timeout(500)
    check('signing in takes the name from the account', json.loads(pg.evaluate("localStorage.getItem('drivesim.profile.v1')"))['name'] == 'Kirill from the account')

    pg.click('[data-act=back-menu]'); pg.wait_for_timeout(200)
    check('the account name reaches the greeting on Profile',
          any(g[:-1] + ', Kirill from the account!' in pg.inner_text('#app') for g in greetings))
    check('and the page says which account it is saved to', 'kirill@example.test' in pg.inner_text('.acctstrip'))
    leaveset(pg)
    setpage(pg, 'account')

    server['reject'] = True
    pg.click('[data-acct=name-edit]'); pg.wait_for_timeout(100)
    pg.fill('#acctName', 'Something Else'); pg.click('[data-acct-form=name] button[type=submit]'); pg.wait_for_timeout(300)
    check('a name the database refuses is reported', 'godkände inte' in pg.inner_text('#app'))
    check('and rolled back locally, so the two cannot drift apart',
          json.loads(pg.evaluate("localStorage.getItem('drivesim.profile.v1')"))['name'] == 'Kirill from the account')
    server['reject'] = False
    pg.fill('#acctName', 'Nina O\'Brien'); pg.click('[data-acct-form=name] button[type=submit]'); pg.wait_for_timeout(300)
    check('a valid name is sent to the account', server['name'] == "Nina O'Brien")
    check('and the client never sends an untidied name',
          all(p['body']['display_name'] is None or p['body']['display_name'].strip() == p['body']['display_name'] for p in server['patches']))
    check('every update is filtered to the signed-in user', all('user_id=eq.' in p['qs'] for p in server['patches']))
    ctx.close()

    # ---------- 6) signed in on an account with no name yet: one nudge, and setting it reaches the account
    server['name'] = None; server['patches'] = []
    ctx = b.new_context(viewport={'width': 420, 'height': 900}, locale='sv-SE')
    ctx.route('**/js/config.js*', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body=CONFIG_JS))
    ctx.route(BASE + '/**', handler)
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(250)
    setpage(pg, 'account')
    pg.fill('#acctEmail', 'nameless@example.test'); pg.click('[data-acct-form=start] button[type=submit]'); pg.wait_for_timeout(200)
    pg.click('details summary'); pg.fill('#acctCode', '123456'); pg.click('[data-acct-form=verify] button[type=submit]'); pg.wait_for_timeout(500)
    pg.click('[data-act=back-menu]'); pg.wait_for_timeout(200)
    check('an account with no name is asked for one on Profile', 'Vad vill du bli kallad?' in pg.inner_text('.acctstrip'))
    pg.click('.acctstrip [data-start=account]'); pg.wait_for_timeout(150)
    check('and that nudge opens the account page', pg.locator('#acctName').count() == 1)
    pg.fill('#acctName', 'Nina'); pg.click('[data-acct-form=name] button[type=submit]'); pg.wait_for_timeout(300)
    check('the new name is stored on the account, not only locally', server['name'] == 'Nina')
    pg.click('[data-act=back-menu]'); pg.wait_for_timeout(200)
    check('and the nudge is gone', 'Vad vill du bli kallad?' not in pg.inner_text('.acctstrip'))
    ctx.close()

    # ---------- every study card with saved results, at every width: nothing on top of anything else (Kirill's phone, 2027-01-02)
    cards = b.new_page(locale='sv-SE')
    cards.goto(url)
    cards.evaluate('''() => { const now = Date.now(), L = DSCore.learner; let l = L.emptyLearner();
        DSBank.items.slice(0, 60).forEach((it, i) => { l = L.record(l, it, i % 3 === 0, now - 9 * 864e5); });
        localStorage.setItem('drivesim.learner.v1', JSON.stringify(l));
        const best = {}; Object.keys(DS.UI.modes).forEach(k => { best[k] = 170; });
        localStorage.setItem('drivesim.v1', JSON.stringify({ best })); }''')
    bad = []
    for theme in ('dark', 'light'):
        cards.evaluate("t => localStorage.setItem('drivesim.theme.v1', t)", theme)
        for w in (320, 360, 393, 520, 600, 700, 900, 1280):
            cards.set_viewport_size({'width': w, 'height': 850}); cards.reload(); cards.wait_for_selector('.modes .rb')
            bad += [f'{theme} {w} {x}' for x in cards.eval_on_selector_all('.modes .rb', '''els => { const box = (m, s) => m.querySelector(s)?.getBoundingClientRect();
                const hit = (a, b) => a && b && a.left < b.right - 1 && b.left < a.right - 1 && a.top < b.bottom - 1 && b.top < a.bottom - 1;
                return els.filter(m => { const i = box(m, '.rb-pic svg'), t = box(m, '.rb-label'), g = box(m, '.rb-note'), own = m.getBoundingClientRect();
                  const out = c => c && (c.left < own.left || c.right > own.right + 1 || c.top < own.top || c.bottom > own.bottom + 1);
                  return hit(i, t) || hit(i, g) || hit(t, g) || [i, t, g].some(out) || own.right > innerWidth || els.some(o => o !== m && hit(own, o.getBoundingClientRect())); }).map(m => m.dataset.mode); }''')]
    check('study buttons with saved results: icon, word and figure never overlap ' + ', '.join(bad), not bad)
    check('the buttons in that check do have figures', cards.locator('.rb-note').count() == 6)
    cards.close()
    b.close()

# the mocked database refuses one name on purpose, which the browser logs as a failed 400 request
real = [e for e in errs if 'status of 400' not in e]
check('no console errors (apart from the deliberate refusal)', not real)
if real: print('  ' + '\n  '.join(real[:6]))
print(('FAILED: %d' % len(fails)) if fails else 'All start-page / name / theme tests passed.')
sys.exit(1 if fails or real else 0)
