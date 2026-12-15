"""Browser test for account + sync against a FAKE Supabase (Playwright request interception; no network).
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/sync.py [url]"""
import sys, json, re
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
# The full study dashboard moved from Home to Theory. Test the same existing flows there.
url += ('&' if '?' in url else '?') + 'view=theory'
BASE = 'https://test.supabase.co'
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


server = {'row': None, 'puts': [], 'signed_in': False, 'otp_urls': []}
def enter_code(pg, c):
    pg.click('details summary'); pg.fill('#acctCode', c); pg.click('[data-acct-form=verify] button[type=submit]')

def handler(route, request):
    u = request.url[len(BASE):]; m = request.method
    body = json.loads(request.post_data) if request.post_data else None
    def j(status, obj): route.fulfill(status=status, content_type='application/json', headers={'access-control-allow-origin': '*', 'access-control-allow-headers': '*'}, body=json.dumps(obj))
    if m == 'OPTIONS': return route.fulfill(status=204, headers={'access-control-allow-origin': '*', 'access-control-allow-headers': '*', 'access-control-allow-methods': '*'})
    if request.headers.get('apikey') != 'anon-test-key': return j(401, {'message': 'no key'})
    if u.startswith('/auth/v1/otp'):
        server['otp_urls'].append(u); return j(200, {})
    if u == '/auth/v1/verify':
        if body['token'] != '123456': return j(403, {'error_code': 'otp_expired', 'msg': 'Token has expired or is invalid'})
        server['signed_in'] = True
        return j(200, {'access_token': 'at', 'refresh_token': 'rt', 'expires_in': 3600, 'user': {'id': 'user-1', 'email': body['email']}})
    if u == '/auth/v1/logout': return route.fulfill(status=204, headers={'access-control-allow-origin': '*'})
    if request.headers.get('authorization') != 'Bearer at': return j(401, {'message': 'JWT invalid'})
    if u == '/auth/v1/user': return j(200, {'id': 'user-1', 'email': 'kirill@example.test'})
    if u.startswith('/rest/v1/learner_state'): return j(200, [server['row']] if server['row'] else [])
    if u == '/rest/v1/rpc/put_learner':
        server['puts'].append(body)
        rev = (server['row']['rev'] if server['row'] else 0)
        if body['p_expected_rev'] != rev: return j(409, {'code': '40001'})
        server['row'] = {'rev': rev + 1, 'state': body['p_state']}; return j(200, rev + 1)
    if u == '/rest/v1/rpc/delete_learner': server['row'] = None; return route.fulfill(status=204, headers={'access-control-allow-origin': '*'})
    return j(404, {})

CONFIG_JS = "window.DS_CONFIG = {supabaseUrl: '%s', supabaseAnonKey: 'anon-test-key'};" % BASE

with sync_playwright() as p:
    b = p.chromium.launch()
    # ---------- 1) default build: no config → honest "not enabled" message, app works
    ctx0 = b.new_context(viewport={'width': 420, 'height': 860}, locale='sv-SE')
    # the repo's own config.js now points at the real project; force the empty-config path for this scenario
    ctx0.route('**/js/config.js*', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body="window.DS_CONFIG = {supabaseUrl: '', supabaseAnonKey: ''};"))
    pg = ctx0.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)
    setpage(pg, 'account')
    t = pg.inner_text('#app')
    check('without config the panel says accounts are not enabled', 'Konto och synk' in t and 'inte påslaget' in t)
    check('and offers no sign-in form', pg.locator('[data-acct-form=start]').count() == 0)
    pg.close()

    # ---------- 2) configured build
    ctx = b.new_context(viewport={'width': 420, 'height': 860}, locale='sv-SE')
    ctx.route('**/js/config.js*', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body=CONFIG_JS))
    ctx.route(BASE + '/**', handler)
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)

    # guest progress first: answer a few weak-spot questions while signed out
    pg.locator('.modes [data-mode=weak]').click(); pg.click('[data-pr=start]'); pg.wait_for_timeout(100)
    for i in range(3):
        pg.keyboard.press('1'); pg.wait_for_timeout(60); pg.click('[data-pr=next]'); pg.wait_for_timeout(60)
    guest = json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))
    check('guest progress is stored locally (3 answers)', guest['answered'] == 3)
    check('nothing was sent to the server while signed out', server['puts'] == [] and not server['signed_in'])
    pg.click('[data-pr=menu]'); pg.wait_for_timeout(100)

    setpage(pg, 'account')
    check('sign-in form is shown', pg.locator('#acctEmail').count() == 1)
    check('privacy sentence says what is stored', 'inlärningsdata' in pg.inner_text('#app'))
    pg.fill('#acctEmail', 'not-an-email'); pg.press('#acctEmail', 'Enter'); pg.wait_for_timeout(150)
    check('an invalid e-mail address is rejected with a message', 'Kontrollera e-postadressen' in pg.inner_text('#app') or pg.evaluate("document.getElementById('acctEmail').validity.typeMismatch"))
    pg.fill('#acctEmail', 'kirill@example.test'); pg.click('[data-acct-form=start] button[type=submit]'); pg.wait_for_timeout(200)
    check('after asking, the page says a sign-in link was sent and where to open it', 'inloggningslänk' in pg.inner_text('#app') and 'kirill@example.test' in pg.inner_text('#app') and 'den här enheten' in pg.inner_text('#app'))
    check('the link request carries the app address as redirect_to', len(server['otp_urls']) == 1 and 'redirect_to=http' in server['otp_urls'][0])
    check('a code field is still offered (for templates that carry a code)', pg.locator('#acctCode').count() == 1)
    enter_code(pg, '000000'); pg.wait_for_timeout(200)
    check('a wrong code gives a clear error and no session', 'Koden stämmer inte' in pg.inner_text('#app') and not server['signed_in'])
    enter_code(pg, '123456'); pg.wait_for_timeout(400)
    t = pg.inner_text('#app')
    check('signed in: shows the e-mail and a sync status', 'kirill@example.test' in t and 'Synkat' in t)
    check('first sync pushed the guest progress (guest → account)', len(server['puts']) == 1 and server['puts'][0]['p_state']['answered'] == 3 and server['puts'][0]['p_expected_rev'] == 0)
    st = server['puts'][0]['p_state']
    check('the document sent has exactly the expected sections',
          sorted(st.keys()) == ['answered', 'attempts', 'days', 'last', 'levels', 'seen', 'srs', 'thetas', 'v'] and st['v'] == 4)
    check('and an empty roadmap level map (no levels played yet, nothing invented)', st['levels'] == {})
    check('and a day history the server will accept', all(len(k) == 10 and k[4] == '-' and isinstance(v, int) and v > 0 for k, v in st['days'].items()))
    check('local progress is intact after the first sync', json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))['answered'] == 3)
    stored = pg.evaluate("localStorage.getItem('drivesim.auth.v1')")
    check('only tokens + user id/e-mail are stored for the session', set(json.loads(stored).keys()) == {'access_token', 'refresh_token', 'expires_at', 'user'})

    # finishing a session syncs automatically
    leaveset(pg); pg.wait_for_timeout(100)
    pg.locator('.modes [data-mode=weak]').click(); pg.click('[data-pr=start]'); pg.wait_for_timeout(100)
    for i in range(10):
        pg.keyboard.press('1'); pg.wait_for_timeout(50); pg.click('[data-pr=next]'); pg.wait_for_timeout(50)
    pg.wait_for_timeout(500)
    check('finishing a session pushes the new progress automatically', len(server['puts']) == 2 and server['puts'][1]['p_state']['answered'] == 13 and server['puts'][1]['p_expected_rev'] == 1)

    json.dump(server['puts'][1]['p_state'], open('/tmp/ds_browser_state.json', 'w'))   # lets CI/devs replay what the browser really sends against the SQL validator

    # another device wrote in the meantime: reload pulls and merges it, nothing is lost
    other = json.loads(json.dumps(server['row']['state'])); other['answered'] = 40
    topic = 'trafiksignaler-test'
    other['thetas'][topic] = 1.0; other['attempts'][topic] = 40
    server['row'] = {'rev': server['row']['rev'] + 1, 'state': other}
    pg.reload(); pg.wait_for_timeout(600)
    merged = json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))
    check('on start the other device\'s progress is pulled and merged', merged['answered'] == 40 and merged['attempts'].get(topic) == 40)
    check('and our own progress is still there', sum(v for k, v in merged['attempts'].items() if k != topic) >= 13)

    # sign out keeps local progress, then delete flow
    setpage(pg, 'account')
    pg.click('[data-acct=signout]'); pg.wait_for_timeout(200)
    check('sign out shows the sign-in form again', pg.locator('#acctEmail').count() == 1)
    check('sign out keeps local progress', json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))['answered'] == 40)
    check('sign out removed the stored session', pg.evaluate("localStorage.getItem('drivesim.auth.v1')") is None)
    pg.fill('#acctEmail', 'kirill@example.test'); pg.click('[data-acct-form=start] button[type=submit]'); pg.wait_for_timeout(200)
    enter_code(pg, '123456'); pg.wait_for_timeout(400)
    pg.click('[data-acct=delete]'); pg.wait_for_timeout(100)
    check('deleting asks for confirmation first', pg.locator('[data-acct=delete-yes]').count() == 1 and server['row'] is not None)
    pg.click('[data-acct=delete-no]'); pg.wait_for_timeout(100)
    check('cancel keeps the server copy', server['row'] is not None)
    pg.click('[data-acct=delete]'); pg.click('[data-acct=delete-yes]'); pg.wait_for_timeout(300)
    check('confirming deletes the server copy but not local progress', server['row'] is None and json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))['answered'] >= 40)

    # offline: the app keeps working and says so
    pg.click('[data-acct=sync]'); pg.wait_for_timeout(200)
    ctx.unroute(BASE + '/**'); ctx.route(BASE + '/**', lambda r, req: r.abort())
    pg.click('[data-acct=sync]'); pg.wait_for_timeout(300)
    check('offline sync fails gracefully with a clear message', 'Ingen kontakt' in pg.inner_text('#app'))
    # the language lives on its own settings page now, so this also checks the panel survives the trip
    pg.click('[data-act=back-menu]'); pg.wait_for_timeout(120)
    pg.click('[data-setpage=app]'); pg.wait_for_timeout(120)
    pg.click('[data-lang=en]'); pg.wait_for_timeout(120)
    pg.click('[data-act=back-menu]'); pg.wait_for_timeout(120)
    pg.click('[data-setpage=account]'); pg.wait_for_timeout(150)
    check('the panel follows the language', 'Account and sync' in pg.inner_text('#app'))

    # ---------- 3) returning from the e-mail sign-in link
    HASH = '#access_token=at&refresh_token=rt&expires_in=3600&token_type=bearer&type=magiclink'
    def fresh():
        c = b.new_context(viewport={'width': 420, 'height': 860}, locale='sv-SE')
        c.route('**/js/config.js*', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body=CONFIG_JS))
        c.route(BASE + '/**', handler)
        p2 = c.new_page(); p2.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None); p2.on('pageerror', lambda e: errs.append(str(e)))
        return c, p2
    server['row'] = None; server['puts'] = []
    # (a) the link was asked for in this browser → signed in without extra questions
    c3, p3 = fresh(); p3.goto(url); p3.wait_for_timeout(200)
    setpage(p3, 'account'); p3.fill('#acctEmail', 'kirill@example.test'); p3.click('[data-acct-form=start] button[type=submit]'); p3.wait_for_timeout(200)
    p3.close(); p3 = c3.new_page(); p3.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)   # the mail opens the link in a new tab
    p3.goto(url + HASH); p3.wait_for_timeout(700)
    check('link: the tokens are removed from the address bar', 'access_token' not in p3.url and '#' not in p3.url)
    check('link: a link requested in this browser signs in directly', 'kirill@example.test' in p3.inner_text('#app') and 'Inloggad som' in p3.inner_text('#app'))
    check('link: session stored and first sync done', p3.evaluate("localStorage.getItem('drivesim.auth.v1')") is not None and len(server['puts']) == 1)
    check('link: the pending marker is cleared', p3.evaluate("localStorage.getItem('drivesim.pending.v1')") is None)
    c3.close()
    # (b) link from another browser/device → must be confirmed (login-CSRF guard); "No" signs nothing in
    c4, p4 = fresh(); p4.goto(url + HASH); p4.wait_for_timeout(700)
    check('link: an unrequested link asks before signing in', p4.locator('[data-acct=link-yes]').count() == 1 and 'kirill@example.test' in p4.inner_text('#app'))
    check('link: nothing is stored while the question is open', p4.evaluate("localStorage.getItem('drivesim.auth.v1')") is None)
    p4.click('[data-acct=link-no]'); p4.wait_for_timeout(150)
    check('link: declining keeps the user signed out', p4.evaluate("localStorage.getItem('drivesim.auth.v1')") is None and p4.locator('#acctEmail').count() == 1)
    c4.close()
    c5, p5 = fresh(); p5.goto(url + HASH); p5.wait_for_timeout(700); p5.click('[data-acct=link-yes]'); p5.wait_for_timeout(500)
    check('link: accepting signs in', 'Inloggad som' in p5.inner_text('#app') and p5.evaluate("localStorage.getItem('drivesim.auth.v1')") is not None)
    c5.close()
    # (c) expired link
    c6, p6 = fresh(); p6.goto(url + '#error=access_denied&error_code=otp_expired&error_description=Email+link+is+invalid+or+has+expired'); p6.wait_for_timeout(500)
    check('link: an expired link gives a clear message and no session', 'gått ut' in p6.inner_text('#app') and p6.evaluate("localStorage.getItem('drivesim.auth.v1')") is None and '#' not in p6.url)
    c6.close()
    # (d) forged token
    c7, p7 = fresh(); p7.goto(url + '#access_token=forged&refresh_token=x&expires_in=3600&token_type=bearer&type=magiclink'); p7.wait_for_timeout(500)
    check('link: a forged token is rejected', p7.evaluate("localStorage.getItem('drivesim.auth.v1')") is None and 'gått ut' in p7.inner_text('#app'))
    c7.close()

    csp = [e for e in errs if 'Content Security Policy' in e or 'Refused to' in e]
    check('the content security policy blocked nothing', not csp)
    ignorable = [e for e in errs if 'Failed to load resource' in e or 'net::ERR' in e]
    real = [e for e in errs if e not in ignorable]
    check('no console errors (apart from the deliberate offline test)', not real)
    if real: print(real[:5])
    b.close()
sys.exit(1 if fails else 0)
