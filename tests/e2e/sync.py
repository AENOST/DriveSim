"""Browser test for account + sync against a FAKE Supabase (Playwright request interception; no network).
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/sync.py [url]"""
import sys, json, re
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
BASE = 'https://test.supabase.co'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

server = {'row': None, 'puts': [], 'signed_in': False}
def handler(route, request):
    u = request.url[len(BASE):]; m = request.method
    body = json.loads(request.post_data) if request.post_data else None
    def j(status, obj): route.fulfill(status=status, content_type='application/json', headers={'access-control-allow-origin': '*', 'access-control-allow-headers': '*'}, body=json.dumps(obj))
    if m == 'OPTIONS': return route.fulfill(status=204, headers={'access-control-allow-origin': '*', 'access-control-allow-headers': '*', 'access-control-allow-methods': '*'})
    if request.headers.get('apikey') != 'anon-test-key': return j(401, {'message': 'no key'})
    if u == '/auth/v1/otp': return j(200, {})
    if u == '/auth/v1/verify':
        if body['token'] != '123456': return j(403, {'error_code': 'otp_expired', 'msg': 'Token has expired or is invalid'})
        server['signed_in'] = True
        return j(200, {'access_token': 'at', 'refresh_token': 'rt', 'expires_in': 3600, 'user': {'id': 'user-1', 'email': body['email']}})
    if u == '/auth/v1/logout': return route.fulfill(status=204, headers={'access-control-allow-origin': '*'})
    if request.headers.get('authorization') != 'Bearer at': return j(401, {'message': 'JWT invalid'})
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
    ctx0.route('**/js/config.js', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body="window.DS_CONFIG = {supabaseUrl: '', supabaseAnonKey: ''};"))
    pg = ctx0.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)
    pg.click('#settingsBtn'); pg.wait_for_timeout(100)
    t = pg.inner_text('#app')
    check('without config the panel says accounts are not enabled', 'Konto och synk' in t and 'inte påslaget' in t)
    check('and offers no sign-in form', pg.locator('[data-acct-form]').count() == 0)
    pg.close()

    # ---------- 2) configured build
    ctx = b.new_context(viewport={'width': 420, 'height': 860}, locale='sv-SE')
    ctx.route('**/js/config.js', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body=CONFIG_JS))
    ctx.route(BASE + '/**', handler)
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)

    # guest progress first: answer a few weak-spot questions while signed out
    pg.locator('[data-mode=weak]').click(); pg.click('[data-pr=start]'); pg.wait_for_timeout(100)
    for i in range(3):
        pg.keyboard.press('1'); pg.wait_for_timeout(60); pg.click('[data-pr=next]'); pg.wait_for_timeout(60)
    guest = json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))
    check('guest progress is stored locally (3 answers)', guest['answered'] == 3)
    check('nothing was sent to the server while signed out', server['puts'] == [] and not server['signed_in'])
    pg.click('[data-pr=menu]'); pg.wait_for_timeout(100)

    pg.click('#settingsBtn'); pg.wait_for_timeout(100)
    check('sign-in form is shown', pg.locator('#acctEmail').count() == 1)
    check('privacy sentence says what is stored', 'inlärningsdata' in pg.inner_text('#app'))
    pg.fill('#acctEmail', 'not-an-email'); pg.press('#acctEmail', 'Enter'); pg.wait_for_timeout(150)
    check('an invalid e-mail address is rejected with a message', 'Kontrollera e-postadressen' in pg.inner_text('#app') or pg.evaluate("document.getElementById('acctEmail').validity.typeMismatch"))
    pg.fill('#acctEmail', 'kirill@example.test'); pg.click('.acctform button[type=submit]'); pg.wait_for_timeout(200)
    check('after asking for a code, the code field appears', pg.locator('#acctCode').count() == 1 and 'kirill@example.test' in pg.inner_text('#app'))
    pg.fill('#acctCode', '000000'); pg.click('.acctform button[type=submit]'); pg.wait_for_timeout(200)
    check('a wrong code gives a clear error and no session', 'Koden stämmer inte' in pg.inner_text('#app') and not server['signed_in'])
    pg.fill('#acctCode', '123456'); pg.click('.acctform button[type=submit]'); pg.wait_for_timeout(400)
    t = pg.inner_text('#app')
    check('signed in: shows the e-mail and a sync status', 'kirill@example.test' in t and 'Synkat' in t)
    check('first sync pushed the guest progress (guest → account)', len(server['puts']) == 1 and server['puts'][0]['p_state']['answered'] == 3 and server['puts'][0]['p_expected_rev'] == 0)
    st = server['puts'][0]['p_state']
    check('the document sent has exactly the expected sections', sorted(st.keys()) == ['answered', 'attempts', 'last', 'seen', 'srs', 'thetas', 'v'] and st['v'] == 2)
    check('local progress is intact after the first sync', json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))['answered'] == 3)
    stored = pg.evaluate("localStorage.getItem('drivesim.auth.v1')")
    check('only tokens + user id/e-mail are stored for the session', set(json.loads(stored).keys()) == {'access_token', 'refresh_token', 'expires_at', 'user'})

    # finishing a session syncs automatically
    pg.click('[data-act=back-settings]'); pg.wait_for_timeout(100)
    pg.locator('[data-mode=weak]').click(); pg.click('[data-pr=start]'); pg.wait_for_timeout(100)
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
    pg.click('#settingsBtn'); pg.wait_for_timeout(100)
    pg.click('[data-acct=signout]'); pg.wait_for_timeout(200)
    check('sign out shows the sign-in form again', pg.locator('#acctEmail').count() == 1)
    check('sign out keeps local progress', json.loads(pg.evaluate("localStorage.getItem('drivesim.learner.v1')"))['answered'] == 40)
    check('sign out removed the stored session', pg.evaluate("localStorage.getItem('drivesim.auth.v1')") is None)
    pg.fill('#acctEmail', 'kirill@example.test'); pg.click('.acctform button[type=submit]'); pg.wait_for_timeout(200)
    pg.fill('#acctCode', '123456'); pg.click('.acctform button[type=submit]'); pg.wait_for_timeout(400)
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
    # language switch re-renders the panel
    pg.click('[data-lang=en]'); pg.wait_for_timeout(100)
    check('the panel follows the language', 'Account and sync' in pg.inner_text('#app'))

    csp = [e for e in errs if 'Content Security Policy' in e or 'Refused to' in e]
    check('the content security policy blocked nothing', not csp)
    ignorable = [e for e in errs if 'Failed to load resource' in e or 'net::ERR' in e]
    real = [e for e in errs if e not in ignorable]
    check('no console errors (apart from the deliberate offline test)', not real)
    if real: print(real[:5])
    b.close()
sys.exit(1 if fails else 0)
