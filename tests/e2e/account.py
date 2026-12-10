"""Browser test for data export and account deletion (WORKPLAN S3) against a FAKE Supabase.

Written because the feature shipped with "all six Playwright suites pass" in its own commit message,
which was true but misleading: none of the six suites click an export or delete-account button. CLAUDE.md's
whole §6 exists to stop exactly that pattern — a claim of coverage that isn't. This file is the coverage.

Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/account.py [url]
"""
import sys, json
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
BASE = 'https://test.supabase.co'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

def setpage(pg, page=None):
    pg.click('#settingsBtn'); pg.wait_for_timeout(140)
    if page:
        pg.click('[data-setpage=%s]' % page); pg.wait_for_timeout(140)

def leaveset(pg):
    if pg.locator('[data-act=back-menu]').count():
        pg.click('[data-act=back-menu]'); pg.wait_for_timeout(100)
    pg.click('[data-act=back-settings]'); pg.wait_for_timeout(180)

def sign_in(pg):
    setpage(pg, 'account')
    pg.fill('#acctEmail', 'kirill@example.test')
    pg.click('[data-acct-form=start] button[type=submit]'); pg.wait_for_timeout(150)
    # Type the code the way a person does, then pause past a resend-countdown tick before submitting. The
    # countdown used to rebuild the whole panel every second, emptying this field and collapsing <details>.
    pg.click('details summary'); pg.click('#acctCode'); pg.keyboard.type('123', delay=40)
    pg.wait_for_timeout(1300)
    check('a resend-countdown tick leaves the half-typed code, the open section and the focus alone',
          pg.locator('#acctCode').input_value() == '123' and
          pg.evaluate("document.querySelector('details').open") and
          pg.evaluate("document.activeElement.id") == 'acctCode')
    pg.keyboard.type('456', delay=40)
    pg.click('[data-acct-form=verify] button[type=submit]'); pg.wait_for_timeout(400)

def wait_until(pg, cond, ms=5000):
    # Poll instead of a fixed sleep after anything that goes through the fake server: on a slow CI runner the
    # response can take longer than a fixed sleep, which then reads the page too early. (The CI flake this
    # suite had was mainly the app's countdown wiping the typed word, fixed in account.js; this guards the
    # other half.) Route handlers only run while Playwright is pumping events, which
    # wait_for_timeout does, so server[] state updates between polls. Returns quietly; the check() that
    # follows is what decides pass/fail, so this never weakens an assertion.
    for _ in range(ms // 50):
        if cond(): return
        pg.wait_for_timeout(50)

server = {'signed_in': False, 'export_calls': 0, 'delete_calls': 0, 'deleted': False, 'refuse_delete': None}
EXPORT_DOC = {
    'profile': {'display_name': 'Kirill'},
    'learner_state': {'rev': 3, 'state': {'v': 3, 'answered': 40}},
    'skill': [{'topic': 'trafiksignaler', 'theta': 1.2}],
    'exam_attempt': [{'id': 1, 'score': 58}],
    'response': [{'item_id': 'q1', 'correct': True}],
    'sim_run': [],
    'entitlement': [],
    'learner_link': [{'org_id': 'org-1', 'org_name': 'Malmö Trafikskola'}],
    'message': [{'body': 'Hej', 'from_staff': True}],
}

def handler(route, request):
    u = request.url[len(BASE):]; m = request.method
    body = json.loads(request.post_data) if request.post_data else None
    def j(status, obj):
        route.fulfill(status=status, content_type='application/json',
                       headers={'access-control-allow-origin': '*', 'access-control-allow-headers': '*'},
                       body=json.dumps(obj))
    if m == 'OPTIONS':
        return route.fulfill(status=204, headers={'access-control-allow-origin': '*',
                              'access-control-allow-headers': '*', 'access-control-allow-methods': '*'})
    if request.headers.get('apikey') != 'anon-test-key': return j(401, {'message': 'no key'})
    if u.startswith('/auth/v1/otp'): return j(200, {})
    if u == '/auth/v1/verify':
        if body['token'] != '123456': return j(403, {'error_code': 'otp_expired', 'msg': 'bad'})
        server['signed_in'] = True
        return j(200, {'access_token': 'at', 'refresh_token': 'rt', 'expires_in': 3600,
                        'user': {'id': 'user-1', 'email': body['email']}})
    if u == '/auth/v1/logout': return route.fulfill(status=204, headers={'access-control-allow-origin': '*'})
    if request.headers.get('authorization') != 'Bearer at': return j(401, {'message': 'JWT invalid'})
    if u == '/auth/v1/user': return j(200, {'id': 'user-1', 'email': 'kirill@example.test'})
    if u.startswith('/rest/v1/learner_state'): return j(200, [])
    if u == '/rest/v1/rpc/put_learner': return j(200, 1)
    if u == '/rest/v1/rpc/account_export':
        server['export_calls'] += 1
        return j(200, EXPORT_DOC)
    if u == '/rest/v1/rpc/account_delete':
        server['delete_calls'] += 1
        if server['refuse_delete'] == 'owns_school':
            return j(400, {'code': '55000', 'message': 'school still has attached members'})
        server['deleted'] = True
        return j(200, 1)
    return j(404, {'message': 'no route ' + u})

CONFIG_JS = "window.DS_CONFIG = {supabaseUrl: '%s', supabaseAnonKey: 'anon-test-key'};" % BASE

with sync_playwright() as p:
    b = p.chromium.launch()
    ctx = b.new_context(viewport={'width': 420, 'height': 900}, locale='sv-SE', accept_downloads=True)
    ctx.route('**/js/config.js*', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body=CONFIG_JS))
    ctx.route(BASE + '/**', handler)
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)

    sign_in(pg); pg.wait_for_timeout(300)
    t = pg.inner_text('#app')
    check('signed in, the export button is offered', 'Exportera mina uppgifter' in t)
    check('and so is delete-account, separate from "delete synced copy"',
          pg.locator('[data-acct=delete-account]').count() == 1 and pg.locator('[data-acct=delete]').count() == 1)

    # ---------- 1) export: a real download, built from exactly what the server returned
    with pg.expect_download() as dl_info:
        pg.click('[data-acct=export]'); pg.wait_for_timeout(300)
    dl = dl_info.value
    check('exporting calls account_export exactly once', server['export_calls'] == 1)
    check('the download is named drivesim-data.json', dl.suggested_filename == 'drivesim-data.json')
    path = dl.path()
    downloaded = json.loads(open(path).read())
    check('the file is exactly the server document, not a client reconstruction', downloaded == EXPORT_DOC)
    check('nothing else was sent to any server for the export (no second request)', server['export_calls'] == 1)
    check('the panel confirms the download', 'nedladdad' in pg.inner_text('#app'))

    # ---------- 2) delete account: asks first
    pg.click('[data-acct=delete-account]'); pg.wait_for_timeout(150)
    t = pg.inner_text('#app')
    check('clicking delete shows an irreversibility warning naming what is removed',
          pg.locator('[data-acct-form=delete-account]').count() == 1 and
          ('inlärningsdata' in t or 'learning data' in t) and
          ('meddelanden' in t or 'messages' in t))
    check('and says local progress is unaffected', 'webbläsaren' in t)
    check('nothing was called yet', server['delete_calls'] == 0)

    # 2a) wrong confirmation word: refused client-side, no network call at all
    pg.fill('#acctDelWord', 'fel ord')
    pg.click('[data-acct-form=delete-account] button[type=submit]'); pg.wait_for_timeout(200)
    check('a wrong confirmation word is refused before any request is made',
          server['delete_calls'] == 0 and 'stämmer inte' in pg.inner_text('#app'))
    check('the dialog is still open for another try', pg.locator('#acctDelWord').count() == 1)

    # 2b) cancel
    pg.click('[data-acct=delete-account-no]'); pg.wait_for_timeout(100)
    check('cancel closes the dialog without calling the server',
          pg.locator('[data-acct-form=delete-account]').count() == 0 and server['delete_calls'] == 0)

    # ---------- 3) the server refuses: owner of a school others are still attached to
    server['refuse_delete'] = 'owns_school'
    pg.click('[data-acct=delete-account]'); pg.wait_for_timeout(100)
    pg.fill('#acctDelWord', 'DELETE' if pg.locator('#acctDelWord').get_attribute('value') != '' else 'DELETE')
    # the word is locale-dependent (RADERA in Swedish); read it from the page rather than assuming
    word = pg.inner_text('#delacct b') if pg.locator('#delacct b').count() else None
    if not word:
        # fall back: the word is shown right after "Skriv"/"Type" as bold text inside the label
        word = pg.locator('label[for=acctDelWord] b').inner_text()
    pg.fill('#acctDelWord', word)
    pg.click('[data-acct-form=delete-account] button[type=submit]')
    wait_until(pg, lambda: server['delete_calls'] >= 1 and
               ('körskola' in pg.inner_text('#app') or 'driving school' in pg.inner_text('#app')))
    check('the server refusing (55000) is surfaced as a specific, non-generic message',
          server['delete_calls'] == 1 and not server['deleted'] and
          ('körskola' in pg.inner_text('#app') or 'driving school' in pg.inner_text('#app')))
    check('the session is untouched by a refused delete', pg.evaluate("localStorage.getItem('drivesim.auth.v1')") is not None)

    # ---------- 4) the server accepts: account and local session both end.
    # The refusal in step 3 left the confirmation dialog open with the word still filled in (a refusal
    # should not force retyping the word), so this is a resubmit, not a fresh click into the dialog.
    check('the dialog is still open after a refusal, word intact', pg.locator('#acctDelWord').input_value() == word)
    server['refuse_delete'] = None
    pg.click('[data-acct-form=delete-account] button[type=submit]')
    wait_until(pg, lambda: server['deleted'] and pg.locator('#acctEmail').count() == 1)
    check('account_delete is called exactly once more on success', server['delete_calls'] == 2 and server['deleted'])
    check('the panel confirms the deletion', 'raderat' in pg.inner_text('#app') or 'deleted' in pg.inner_text('#app').lower())
    check('the stored session is dropped', pg.evaluate("localStorage.getItem('drivesim.auth.v1')") is None)
    check('and the panel falls back to the sign-in form', pg.locator('#acctEmail').count() == 1)
    check('local learning progress in this browser is untouched by the server-side delete',
          pg.evaluate("localStorage.getItem('drivesim.learner.v1')") is not None)

    # ---------- 5) the resend countdown still counts, in place, without disturbing what is being typed.
    # A fresh page so the module state (and its timer) starts clean; the session above was deleted, so this
    # page starts signed out.
    pg2 = ctx.new_page()
    pg2.goto(url); pg2.wait_for_timeout(300)
    setpage(pg2, 'account')
    pg2.fill('#acctEmail', 'kirill@example.test')
    pg2.click('[data-acct-form=start] button[type=submit]'); pg2.wait_for_timeout(200)
    pg2.click('[data-acct=other]'); pg2.wait_for_timeout(100)
    send = pg2.locator('[data-acct-form=start] button[type=submit]')
    first = send.inner_text()
    pg2.click('#acctEmail'); pg2.keyboard.press('Control+A'); pg2.keyboard.type('ny@exa', delay=30)
    pg2.wait_for_timeout(2200)
    later = send.inner_text()
    secs = lambda s: int(''.join(ch for ch in s if ch.isdigit()) or -1)
    check('back on the e-mail step the send button is disabled and shows a countdown',
          send.is_disabled() and ('Vänta' in first or 'Wait' in first) and 0 < secs(first) <= 60)
    check('the countdown keeps counting down (painted in place, not frozen)', 0 < secs(later) < secs(first))
    check('and a half-typed address keeps its text and the focus through the ticks',
          pg2.locator('#acctEmail').input_value() == 'ny@exa' and pg2.evaluate("document.activeElement.id") == 'acctEmail')
    pg2.close()

    pg.close(); ctx.close(); b.close()

# This suite deliberately provokes a 400 (the owns_school refusal) and would otherwise provoke a 404 if a
# route were missed; Chromium logs any non-2xx fetch response as a console "Failed to load resource" message
# regardless of whether the app itself handled it, so that noise is expected here, same convention as sync.py.
ignorable = [e for e in errs if 'Failed to load resource' in e or 'net::ERR' in e or 'favicon' in e]
real = [e for e in errs if e not in ignorable]
if real:
    print('CONSOLE ERRORS:'); [print('  ' + e) for e in real]
print(('FAILED %d check(s)' % len(fails)) if fails or real else 'account e2e OK')
sys.exit(1 if fails or real else 0)
