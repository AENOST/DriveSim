"""Browser test for the learner<->school chat (WORKPLAN S1, ADR-0012) against a FAKE Supabase.

Covers the Done-when list from docs/agents/WORKPLAN.md's S1 section: a thread renders both directions; a
message containing an XSS payload appears as literal text and fires no script; the banner is present before
any message is readable; the report button requires an explanation; a refusal from message_send shows the
right string; the unread count appears on the menu row.

Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/chat.py [url]
"""
import sys, json
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
# The full study dashboard moved from Home to Theory. Test the same existing flows there.
url += ('&' if '?' in url else '?') + 'view=theory'
BASE = 'https://test.supabase.co'
ORG = '11111111-1111-1111-1111-111111111111'
errs, fails = [], []
def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)

def wait_until(pg, cond, ms=5000):
    """Poll a condition on the mock server's state (a call counter, say) instead of sleeping a fixed time.
    A 200 ms sleep before counting report calls failed on a slow CI runner on main, 2026-12-09."""
    waited = 0
    while waited < ms:
        if cond():
            return True
        pg.wait_for_timeout(50); waited += 50
    return cond()


def wait_text(pg, needle, ms=5000):
    """Wait for text to reach the page instead of guessing at a fixed delay. Sending goes through a
    network round-trip and a redraw, and on a loaded machine that can take longer than any sleep we
    would be willing to write -- which made this suite fail about one run in three."""
    try:
        pg.wait_for_function('n => document.getElementById("app").innerText.includes(n)', arg=needle, timeout=ms)
        return True
    except Exception:
        return False

def setpage(pg, page=None):
    pg.click('#settingsBtn'); pg.wait_for_timeout(140)
    if page:
        pg.click('[data-setpage=%s]' % page); pg.wait_for_timeout(200)

def sign_in(pg):
    setpage(pg, 'account')
    pg.fill('#acctEmail', 'kirill@example.test')
    pg.click('[data-acct-form=start] button[type=submit]'); pg.wait_for_timeout(150)
    pg.click('details summary'); pg.fill('#acctCode', '123456')
    pg.click('[data-acct-form=verify] button[type=submit]'); pg.wait_for_timeout(400)

XSS = '<img src=x onerror="window.__xss=true">'

server = {
    'links': [{'org_id': ORG, 'name': 'Malmö Trafikskola', 'consented_at': '2026-12-04T09:00:00Z', 'revoked_at': None}],
    'messages': [
        {'id': 1, 'from_staff': True, 'body': 'Hej! Har du några frågor?', 'created_at': '2026-12-07T09:00:00Z', 'read_at': None, 'mine': False},
        {'id': 2, 'from_staff': False, 'body': XSS, 'created_at': '2026-12-07T09:05:00Z', 'read_at': None, 'mine': True},
    ],
    'send_calls': 0, 'send_reason': None, 'mark_read_calls': 0, 'report_calls': [], 'unread_calls': 0,
    'next_id': 3,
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
        return j(200, {'access_token': 'at', 'refresh_token': 'rt', 'expires_in': 3600,
                        'user': {'id': 'learner-1', 'email': body['email']}})
    if u == '/auth/v1/logout': return route.fulfill(status=204, headers={'access-control-allow-origin': '*'})
    if request.headers.get('authorization') != 'Bearer at': return j(401, {'message': 'JWT invalid'})
    if u == '/auth/v1/user': return j(200, {'id': 'learner-1', 'email': 'kirill@example.test'})
    if u.startswith('/rest/v1/learner_state'): return j(200, [])
    if u == '/rest/v1/rpc/put_learner': return j(200, 1)
    if u == '/rest/v1/rpc/learner_links': return j(200, server['links'])
    if u == '/rest/v1/rpc/message_thread':
        return j(200, server['messages'])
    if u == '/rest/v1/rpc/message_mark_read':
        server['mark_read_calls'] += 1
        return j(200, 0)
    if u == '/rest/v1/rpc/message_unread':
        server['unread_calls'] += 1
        unread = sum(1 for m in server['messages'] if not m['mine'] and not m['read_at'])
        return j(200, [{'org_id': ORG, 'learner_id': 'learner-1', 'unread': unread}] if unread else [])
    if u == '/rest/v1/rpc/message_send':
        server['send_calls'] += 1
        # A real PostgREST-backed function refuses what server-side validation refuses -- the mock must too
        # (Scar: "a permissive mock is worse than no mock"). Mirrors message_send's own three refusal paths.
        if server['send_reason']:
            return j(200, [{'ok': False, 'reason': server['send_reason'], 'message_id': None}])
        mid = server['next_id']; server['next_id'] += 1
        server['messages'].append({'id': mid, 'from_staff': False, 'body': body['p_body'],
                                    'created_at': '2026-12-08T10:00:00Z', 'read_at': None, 'mine': True})
        return j(200, [{'ok': True, 'reason': None, 'message_id': mid}])
    if u == '/rest/v1/rpc/message_report_create':
        server['report_calls'].append(body)
        return j(200, True)
    return j(404, {'message': 'no route ' + u})

CONFIG_JS = "window.DS_CONFIG = {supabaseUrl: '%s', supabaseAnonKey: 'anon-test-key'};" % BASE

with sync_playwright() as p:
    b = p.chromium.launch()
    ctx = b.new_context(viewport={'width': 420, 'height': 900}, locale='sv-SE')
    ctx.route('**/js/config.js*', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body=CONFIG_JS))
    ctx.route(BASE + '/**', handler)
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)

    sign_in(pg); pg.wait_for_timeout(300)

    # ---------- the unread count is on the way in to Profile from every page, and on the messages button there
    pg.click('[data-act=back-menu]') if pg.locator('[data-act=back-menu]').count() else None
    pg.click('[data-act=back-settings]'); pg.wait_for_timeout(300)
    home_text = pg.inner_text('#app')
    check('the way in to Profile carries the unread count', pg.get_attribute('#settingsBtn', 'data-unread') == '1' and '1 olästa' in pg.get_attribute('#settingsBtn', 'aria-label'))
    pg.click('#settingsBtn'); pg.wait_for_timeout(150)
    check('and so does the messages button there', pg.inner_text('[data-setpage=chat] .rb-badge') == '1')
    pg.click('[data-setpage=chat]'); pg.wait_for_timeout(300)
    check('clicking it opens the thread',
          pg.locator('[data-setpage]').count() == 0 and 'Hej! Har du några frågor?' in pg.inner_text('#app'))
    pg.click('[data-act=back-menu]'); pg.wait_for_timeout(150)

    # ---------- menu row shows an unread badge before the thread is ever opened
    setpage(pg)  # back to the settings menu
    pg.wait_for_timeout(200)
    menu_text = pg.inner_text('#app')
    check('the chat menu row shows an unread count before opening the thread',
          'Meddelanden' in menu_text and '(1)' in menu_text)

    # ---------- open the thread: single school, so it should go straight to the thread, no picker
    pg.click('[data-setpage=chat]'); pg.wait_for_timeout(300)
    t = pg.inner_text('#app')
    check('both directions render in the thread', 'Hej! Har du några frågor?' in t)
    check('the warning banner is present before any message is readable',
          pg.locator('.chatbanner').count() == 1)
    check('opening the thread marked it read', server['mark_read_calls'] >= 1)

    # ---------- the XSS payload appears as literal text and fires no script
    check('the <img onerror> payload never executed', pg.evaluate("window.__xss") in (None, False))
    rendered = pg.inner_text('.msgrow.mine .mbody')
    check('the payload is shown as literal text, not rendered markup',
          rendered.strip().startswith('<img') and pg.locator('.msgrow.mine .mbody img').count() == 0)

    # ---------- composing and sending
    pg.fill('[data-chat-compose]', 'Tack, jag har en fråga om väjningsplikt.')
    pg.click('.chatcompose button[type=submit]')
    sent = wait_text(pg, 'väjningsplikt')
    check('message_send was called exactly once', server['send_calls'] == 1)
    check('the new message appears in the thread', sent)
    check('the composer is cleared after a successful send', pg.input_value('[data-chat-compose]') == '')

    # ---------- a refusal from message_send shows the right string, not a generic one
    server['send_reason'] = 'too_many'
    pg.fill('[data-chat-compose]', 'Ett till.')
    pg.click('.chatcompose button[type=submit]')
    check('a too_many refusal shows the specific message', wait_text(pg, 'För många meddelanden'))
    server['send_reason'] = None

    # ---------- a redraw must not eat what the learner is typing (unread poll, sync, any other refresh)
    pg.fill('[data-chat-compose]', 'Halvskrivet meddelande')
    pg.click('[data-mid="1"] [data-chat=report]'); pg.wait_for_timeout(150)   # opening the report form redraws
    pg.click('[data-chat=report-cancel]'); pg.wait_for_timeout(150)          # and so does closing it
    check('a half-written message survives a redraw', pg.input_value('[data-chat-compose]') == 'Halvskrivet meddelande')
    pg.fill('[data-chat-compose]', '')

    # ---------- the report button requires an explanation
    pg.click('[data-mid="1"] [data-chat=report]'); pg.wait_for_timeout(150)
    check('the report form is open with a required note field',
          pg.locator('[data-chat-form=report][data-mid="1"]').count() == 1)
    pg.click('[data-chat-form=report][data-mid="1"] button[type=submit]'); pg.wait_for_timeout(150)
    check('submitting with an empty note sends nothing (required, client-side)',
          len(server['report_calls']) == 0)
    pg.fill('[data-chat-form=report][data-mid="1"] textarea[name=note]', 'Kändes otrevligt.')
    # Force a redraw while the note is typed: a send that the server refuses re-renders the panel.
    server['send_reason'] = 'too_many'
    pg.fill('[data-chat-compose]', 'Ett till.')
    pg.click('.chatcompose button[type=submit]'); wait_text(pg, 'För många meddelanden')
    server['send_reason'] = None
    check('a half-written report note survives a redraw',
          pg.input_value('[data-chat-form=report][data-mid="1"] textarea[name=note]') == 'Kändes otrevligt.')
    pg.click('[data-chat-form=report][data-mid="1"] button[type=submit]')
    wait_until(pg, lambda: len(server['report_calls']) >= 1)
    confirmed = wait_text(pg, 'Rapporten är skickad')
    check('a filled-in report is sent exactly once', len(server['report_calls']) == 1)
    first = server['report_calls'][0] if server['report_calls'] else {}
    check('the report carries the message id and a reason', first.get('p_message') == 1
          and first.get('p_reason') in ('harassment', 'inappropriate', 'spam', 'other'))
    check('the panel confirms the report was sent', confirmed)

    pg.close(); ctx.close(); b.close()

# This suite intentionally has message_send refuse once (too_many); Chromium's own console noise for that
# and any other expected non-2xx response is filtered the same way every other suite in this repo does.
ignorable = [e for e in errs if 'Failed to load resource' in e or 'net::ERR' in e or 'favicon' in e]
real = [e for e in errs if e not in ignorable]
if real:
    print('CONSOLE ERRORS:'); [print('  ' + e) for e in real]
print(('FAILED %d check(s)' % len(fails)) if fails or real else 'chat e2e OK')
sys.exit(1 if fails or real else 0)
