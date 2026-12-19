"""Browser test for driving-school links against a FAKE Supabase (no network).

The point of this file is not that the buttons work. It is that the learner's own interface
offers no way to state their own readiness figure, that nothing is shown before consent, and
that revoking is immediate — the three claims ADR-0011 makes to the learner.

Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/school.py [url]
"""
import sys, json
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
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


ORG = '11111111-1111-1111-1111-111111111111'
LEARNER_A = 'aaaaaaaa-0000-0000-0000-000000000001'
LEARNER_B = 'bbbbbbbb-0000-0000-0000-000000000002'

def summary(readiness, answered, streak, areas, attempts, last='2026-12-03'):
    return {'v': 2, 'readiness': readiness, 'answered': answered, 'streak': streak,
            'areas': areas, 'area_attempts': attempts, 'last_active': last, 'derived': True}

srv = {
    'links': [],                      # what the learner has consented to
    'log': [], 'notes': [], 'tasks': [],
    'orgs': [],
    'roster': [
        # the server decides these numbers; the client only renders them
        {'learner_id': LEARNER_A, 'display_name': 'Asta', 'readiness': 0.94, 'streak': 6,
         'answered': 240, 'last_active': '2026-12-03', 'updated_at': '2026-12-03T10:00:00Z'},
        {'learner_id': LEARNER_B, 'display_name': 'Bo', 'readiness': None, 'streak': 0,
         'answered': 0, 'last_active': None, 'updated_at': None},
    ],
    'invites': 0, 'rate_limited': False, 'detail_reads': 0, 'sent': [],
    # Provläge results: the learner's own sharing choice (learner side), and what the server returns per learner
    # to a school (teacher side). Like the real functions, sharing needs a live link and is off until turned on.
    'share_at': None, 'share_calls': [],
    'exams': {LEARNER_A: {'shared': True, 'results': [
                  {'finished_at': '2026-12-18T14:00:00Z', 'score': 55, 'total': 65, 'pass_mark': 52, 'passed': True},
                  {'finished_at': '2026-12-17T14:00:00Z', 'score': 48, 'total': 65, 'pass_mark': 52, 'passed': False}]},
              LEARNER_B: {'shared': False, 'results': []}},
}

def handler(route, request):
    u = request.url[len(BASE):].split('?')[0]
    q = request.url[len(BASE):]
    m = request.method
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
        return j(200, {'access_token': 'at', 'refresh_token': 'rt', 'expires_in': 3600,
                       'user': {'id': 'user-1', 'email': body['email']}})
    if u == '/auth/v1/logout': return route.fulfill(status=204, headers={'access-control-allow-origin': '*'})
    if request.headers.get('authorization') != 'Bearer at': return j(401, {'message': 'JWT invalid'})
    if u == '/auth/v1/user': return j(200, {'id': 'user-1', 'email': 'kirill@example.test'})
    if u.startswith('/rest/v1/learner_state'): return j(200, [])
    if u.startswith('/rest/v1/profile') and m == 'GET': return j(200, [{'display_name': 'Kirill'}])
    if u == '/rest/v1/rpc/put_learner': return j(200, 1)

    # --- learner side
    if u == '/rest/v1/rpc/learner_links': return j(200, srv['links'])
    if u == '/rest/v1/rpc/learner_redeem_invite':
        if srv['rate_limited']:
            return j(200, [{'ok': False, 'reason': 'rate_limited', 'joined_org': None,
                            'org_name': None, 'invite_kind': None}])
        if body.get('p_code') != 'GOOD1-GOOD2':
            srv['log'].append({'action': 'bad_code', 'at': '2026-12-04T09:00:00Z', 'org_id': None})
            return j(200, [{'ok': False, 'reason': 'no_such_code', 'joined_org': None,
                            'org_name': None, 'invite_kind': None}])
        srv['links'] = [{'org_id': ORG, 'name': 'Malmö Trafikskola',
                         'consented_at': '2026-12-04T09:00:00Z', 'revoked_at': None}]
        srv['log'].insert(0, {'action': 'consent_given', 'at': '2026-12-04T09:00:00Z', 'org_id': ORG})
        return j(200, [{'ok': True, 'reason': None, 'joined_org': ORG,
                        'org_name': 'Malmö Trafikskola', 'invite_kind': 'learner'}])
    if u == '/rest/v1/rpc/learner_revoke':
        srv['links'] = []
        srv['log'].insert(0, {'action': 'consent_revoked', 'at': '2026-12-04T09:30:00Z', 'org_id': ORG})
        return j(200, True)
    if u.startswith('/rest/v1/learner_link'):
        return j(200, [{'org_id': l['org_id'], 'consented_at': l['consented_at'], 'share_exams_at': srv['share_at']}
                       for l in srv['links'] if not l['revoked_at']])
    if u == '/rest/v1/rpc/learner_set_exam_sharing':
        srv['share_calls'].append(body)
        if not any(l['org_id'] == body.get('p_org') and not l['revoked_at'] for l in srv['links']):
            return j(404, {'code': 'P0002', 'message': 'no live link to that school'})
        if body.get('p_share') is None: return j(400, {'code': '22023', 'message': 'say yes or no'})
        srv['share_at'] = '2026-12-04T09:05:00Z' if body['p_share'] else None
        srv['log'].insert(0, {'action': 'exam_sharing_on' if body['p_share'] else 'exam_sharing_off', 'at': '2026-12-04T09:05:00Z', 'org_id': ORG})
        return j(200, None)
    if u.startswith('/rest/v1/access_log'): return j(200, srv['log'])
    if u.startswith('/rest/v1/teacher_note'): return j(200, srv['notes'])
    if u.startswith('/rest/v1/assignment'): return j(200, srv['tasks'])
    # opening the settings menu polls the chat unread count; the teacher detail panel embeds a learner's
    # thread (tests/e2e/chat.py covers the chat feature itself — this suite just needs it not to 404)
    if u == '/rest/v1/rpc/message_unread': return j(200, [])
    if u == '/rest/v1/rpc/message_thread': return j(200, [])
    if u == '/rest/v1/rpc/message_mark_read': return j(200, 0)

    # --- teacher side
    if u == '/rest/v1/rpc/org_mine': return j(200, srv['orgs'])
    if u == '/rest/v1/rpc/org_create':
        srv['orgs'] = [{'org_id': ORG, 'name': body['p_name'], 'role': 'owner', 'learners': 2}]
        return j(200, ORG)
    if u == '/rest/v1/rpc/org_roster':
        if not srv['orgs']: return j(403, {'code': '42501', 'message': 'not your school'})
        return j(200, srv['roster'])
    if u == '/rest/v1/rpc/org_learner_detail':
        srv['detail_reads'] += 1
        if body['p_learner'] == LEARNER_A:
            s = summary(0.94, 240, 6, {'fordon': 0.91, 'trafikregler': 0.82, 'miljo': 0.71},
                        {'fordon': 40, 'trafikregler': 90, 'miljo': 3})
        else:
            s = None
        return j(200, [{'display_name': 'Asta' if body['p_learner'] == LEARNER_A else 'Bo',
                        'summary': s, 'linked_at': '2026-11-01T08:00:00Z', 'updated_at': None}])
    if u == '/rest/v1/rpc/org_learner_exams':
        if not srv['orgs'] or body.get('p_learner') not in srv['exams']: return j(403, {'code': '42501', 'message': 'no access to that learner'})
        return j(200, srv['exams'][body['p_learner']])
    if u == '/rest/v1/rpc/org_invite_create':
        srv['invites'] += 1
        return j(200, 'NEW%02d-CODE1' % srv['invites'])
    if u == '/rest/v1/rpc/org_note_create':
        srv['sent'].append(('note', body.get('p_body'))); return j(200, 1)
    if u == '/rest/v1/rpc/org_assignment_create':
        srv['sent'].append(('task', body.get('p_kind'), body.get('p_area'))); return j(200, 1)
    return j(404, {'message': 'no route ' + q})

CONFIG_JS = "window.DS_CONFIG = {supabaseUrl: '%s', supabaseAnonKey: 'anon-test-key'};" % BASE

def sign_in(pg):
    setpage(pg, 'account')
    pg.fill('#acctEmail', 'kirill@example.test')
    pg.click('[data-acct-form=start] button[type=submit]'); pg.wait_for_timeout(150)
    pg.click('details summary'); pg.fill('#acctCode', '123456')
    pg.click('[data-acct-form=verify] button[type=submit]'); pg.wait_for_timeout(400)

with sync_playwright() as p:
    b = p.chromium.launch()
    ctx = b.new_context(viewport={'width': 1100, 'height': 900}, locale='sv-SE')
    ctx.route('**/js/config.js*', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body=CONFIG_JS))
    ctx.route(BASE + '/**', handler)
    pg = ctx.new_page()
    pg.on('console', lambda m: errs.append(m.text) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)

    # ---------- 1) signed out: the card is honest and offers nothing
    pg.click('#settingsBtn'); pg.wait_for_timeout(150)
    menu = pg.inner_text('#app')
    check('signed out, the menu offers no driving-school page', pg.locator('[data-setpage=school]').count() == 0)
    check('and no door to the teacher view', pg.locator('[data-act=teacher]').count() == 0)
    check('and the account page offers no code field either', 'joinCode' not in menu)

    # ---------- 2) signed in, nothing shared
    sign_in(pg); pg.wait_for_timeout(400)
    leaveset(pg); setpage(pg, 'school')
    t = pg.inner_text('#app')
    check('signed in with no links, it says nobody can see the practice', 'Ingen trafikskola ser din övning' in t)
    check('the code field is there', pg.locator('#joinCode').count() == 1)

    # THE integrity claim: the learner's own interface has exactly one field, and it is the code.
    inputs = pg.locator('.setcard input, .setcard textarea')
    kinds = [inputs.nth(i).get_attribute('id') or inputs.nth(i).get_attribute('name') for i in range(inputs.count())]
    nums = pg.locator('.setcard input[type=number], .setcard input[inputmode=numeric]').count()
    check('the learner can type a code and a name, and nothing else', set(k for k in kinds if k) <= {'joinCode', 'code', 'dispName', 'name', 'acctEmail', 'email'})
    check('the learner has no numeric field anywhere — no self-reported readiness', nums == 0)

    # ---------- 3) a wrong code fails without leaking whether the school exists
    pg.fill('#joinCode', 'WRONG-CODE1')
    pg.click('[data-school-form=join] button[type=submit]'); pg.wait_for_timeout(400)
    t = pg.inner_text('#app')
    check('a wrong code says only that it does not work', 'fungerar inte' in t)
    check('and nothing was connected', 'Malmö Trafikskola' not in t)

    # ---------- 4) too many tries
    srv['rate_limited'] = True
    pg.fill('#joinCode', 'WRONG-CODE2')
    pg.click('[data-school-form=join] button[type=submit]'); pg.wait_for_timeout(400)
    check('after too many tries it says to wait', 'För många försök' in pg.inner_text('#app'))
    srv['rate_limited'] = False

    # ---------- 5) a good code: the link appears, with the disclaimer
    pg.fill('#joinCode', 'GOOD1-GOOD2')
    pg.click('[data-school-form=join] button[type=submit]'); pg.wait_for_timeout(500)
    t = pg.inner_text('#app')
    check('a good code connects the school', 'Malmö Trafikskola' in t)
    check('and the card says the figures are the learner\'s own practice, not a test',
          'ingen bedömning' in t and 'inget prov' in t)

    # ---------- 5b) Provläge results are a separate choice: off after linking, on and off by the learner
    check('after linking, Provläge results are not shared', pg.locator('[data-school-examshare=off]').count() == 1 and 'delas inte' in pg.inner_text('#app'))
    pg.click('[data-school=share-exams]'); pg.wait_for_timeout(500)
    check('turning sharing on asks the server, for this school', srv['share_calls'][-1] == {'p_org': ORG, 'p_share': True})
    check('and the card then says the results are shared, with a way to stop', pg.locator('[data-school-examshare=on]').count() == 1 and 'Sluta dela' in pg.inner_text('#app'))
    pg.click('[data-school=share-exams]'); pg.wait_for_timeout(500)
    check('stopping asks the server and the card says not shared again', srv['share_calls'][-1] == {'p_org': ORG, 'p_share': False} and pg.locator('[data-school-examshare=off]').count() == 1)

    # ---------- 6) the access log
    srv['log'].insert(0, {'action': 'detail_read', 'at': '2026-12-04T10:00:00Z', 'org_id': ORG})
    pg.click('[data-school=log]'); pg.wait_for_timeout(400)
    t = pg.inner_text('#app')
    check('the learner can see that someone opened their profile', 'öppnade din profil' in t)
    check('and that they themselves gave access', 'du gav tillgång' in t)
    check('the learner sees their own sharing choices in the log', 'du började dela' in t and 'du slutade dela' in t)

    # ---------- 7) revoking is immediate
    pg.click('[data-school=revoke]'); pg.wait_for_timeout(500)
    t = pg.inner_text('#app')
    check('revoking removes the school at once', 'Malmö Trafikskola' not in t)
    check('and we are back to nobody seeing the practice', 'Ingen trafikskola ser din övning' in t)

    # ---------- 8) the teacher view: no school yet. Its door is on the menu, a level up from here.
    pg.click('[data-act=back-menu]'); pg.wait_for_timeout(150)
    pg.click('[data-act=teacher]'); pg.wait_for_timeout(500)
    t = pg.inner_text('#app')
    check('with no school, the teacher view offers to create one', 'Skapa en trafikskola' in t)
    check('and shows no learner data', 'Asta' not in t)

    pg.fill('#orgName', 'Malmö Trafikskola')
    pg.click('[data-school-form=create] button[type=submit]'); pg.wait_for_timeout(600)
    t = pg.inner_text('#app')
    check('creating a school opens its roster', 'Mina elever' in t and 'Asta' in t)
    check('the teacher view always says the practice is self-reported', 'Självrapporterad' in t)
    check('the KPIs count only learners the server gave a figure for',
          'Snitt beredskap' in t and '94%' in t)
    check('a learner who has not practised shows no invented number', 'för lite data' in t)

    # ---------- 9) the detail panel, and the two things it must not invent
    pg.click('[data-school=pick][data-learner="%s"]' % LEARNER_A); pg.wait_for_timeout(500)
    t = pg.inner_text('#app')
    check('the detail panel shows the server figure', '94%' in t)
    check('and per-area bars', 'Trafiksäkerhet' in t or 'Trafikregler' in t)
    check('an area with too few answers is not given a percentage', 'för lite data' in t)
    check('the weakest area is named from the data', 'Svagaste område' in t)
    check('the teacher is told the learner sees every look', 'Eleven ser varje gång' in t)
    # Provläge results the learner shares: computed on the server, shown apart from the self-reported practice
    check('shared Provläge results are shown, marked as server-marked', pg.locator('[data-school-exams=shared]').count() == 1 and 'rättade av servern' in t.lower())
    check('with the server\'s score and verdict, newest first', pg.locator('[data-school-exam]').count() == 2 and '55/65' in pg.locator('[data-school-exam]').first.inner_text() and 'Godkänd' in t and 'Underkänd' in t)
    check('and still called a practice test, not the real one', 'inte det riktiga provet' in t)
    check('the practice figures are still self-reported', 'Självrapporterad' in t)
    pg.click('[data-school=pick][data-learner="%s"]' % LEARNER_B); pg.wait_for_timeout(500)
    t = pg.inner_text('#app')
    check('a learner who does not share shows no results, and says so', pg.locator('[data-school-exams=not-shared]').count() == 1 and pg.locator('[data-school-exam]').count() == 0)
    pg.click('[data-school=pick][data-learner="%s"]' % LEARNER_A); pg.wait_for_timeout(500)

    # ---------- 10) invites are shown once
    pg.click('[data-school=invite][data-kind=learner]'); pg.wait_for_timeout(500)
    t = pg.inner_text('#app')
    check('an invite code is generated', 'NEW01-CODE1' in t)
    check('and the teacher is told it is single-use and shown once', 'bara en gång' in t)

    # ---------- 11) a note and a task reach the server with what the teacher typed
    pg.fill('[data-school-form=note] textarea', 'Fokusera på väjningsplikt.')
    pg.click('[data-school-form=note] button[type=submit]'); pg.wait_for_timeout(500)
    check('a note is sent as typed', ('note', 'Fokusera på väjningsplikt.') in srv['sent'])
    check('and the teacher gets confirmation', 'Skickat' in pg.inner_text('#app'))

    pg.click('[data-school=assign][data-kind=exam]'); pg.wait_for_timeout(500)
    check('a task is sent with its kind', any(x[0] == 'task' and x[1] == 'exam' for x in srv['sent']))

    # ---------- 12) back out, then sign out: nothing of the school is left behind
    pg.click('[data-act=back-settings]'); pg.wait_for_timeout(300)
    check('back from the teacher view lands on the settings menu',
          pg.locator('[data-setpage=account]').count() == 1 and pg.locator('[data-setpage=school]').count() == 1)

    pg.close(); ctx.close(); b.close()

real = [e for e in errs if 'favicon' not in e and 'net::ERR' not in e]
if real:
    print('CONSOLE ERRORS:'); [print('  ' + e) for e in real]
print(('FAILED %d check(s)' % len(fails)) if fails or real else 'school e2e OK')
sys.exit(1 if fails or real else 0)

