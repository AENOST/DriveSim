"""Browser test for Provläge, server-scored (ADR-0013).
Usage: python3 -m http.server 8123 --directory apps/web &  python3 tests/e2e/exam.py [url]

The Supabase side is a mock that behaves like the real functions in migration 20261218000002, refusals included
(Scar: "a permissive mock is worse than no mock"): exam_start draws the items itself, exam_answer refuses an
unknown session, an item outside the session, an option the item does not have, a finished session and a
passed deadline, and exam_finish scores from ITS OWN keys and is idempotent. To prove the page shows the
server's verdict rather than computing its own, the mock's key for one answered item differs from the bundle's.
"""
import sys, json
from playwright.sync_api import sync_playwright

url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
url += ('&' if '?' in url else '?') + 'view=theory'
BASE = 'https://test.supabase.co'
errs, fails = [], []


def check(name, cond):
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond: fails.append(name)


def setpage(pg, page=None):
    pg.click('#settingsBtn'); pg.wait_for_timeout(140)
    if page:
        pg.click('[data-setpage=%s]' % page); pg.wait_for_timeout(200)


def leaveset(pg):
    if pg.locator('[data-act=back-menu]').count():
        pg.click('[data-act=back-menu]'); pg.wait_for_timeout(100)
    pg.click('[data-act=back-settings]'); pg.wait_for_timeout(180)


def sign_in(pg):
    setpage(pg, 'account')
    pg.fill('#acctEmail', 'kirill@example.test')
    pg.click('[data-acct-form=start] button[type=submit]'); pg.wait_for_timeout(150)
    pg.click('details summary'); pg.fill('#acctCode', '123456')
    pg.click('[data-acct-form=verify] button[type=submit]'); pg.wait_for_timeout(400)
    leaveset(pg)


def wait_for(pg, sel, ms=4000):
    try:
        pg.wait_for_selector(sel, timeout=ms); return True
    except Exception:
        return False


S = {'keys': {}, 'options': {}, 'draws': [], 'sessions': {}, 'starts': 0, 'start_calls': 0, 'answer_calls': 0,
     'finish_calls': 0, 'too_many': False, 'drop_finish': False, 'next': 1}


def err(code, msg):
    return 400, {'code': code, 'message': msg}


def rpc_exam(name, body):
    if name == 'exam_start':
        S['start_calls'] += 1
        if body.get('p_blueprint') != 'bp.provlage.v1': return err('22023', 'unknown blueprint')
        if S['too_many'] or S['starts'] >= 30: return err('53400', 'too many exams started')
        S['starts'] += 1
        sid = '00000000-0000-4000-8000-%012d' % S['next']; S['next'] += 1
        items = S['draws'].pop(0)
        S['sessions'][sid] = {'items': items, 'answers': {}, 'late': False, 'result': None}
        return 200, {'session': sid, 'items': items, 'started_at': '2026-12-18T12:00:00Z', 'deadline': '2026-12-18T12:51:00Z', 'pass_mark': 52}
    if name == 'exam_answer':
        S['answer_calls'] += 1
        s = S['sessions'].get(body.get('p_session'))
        if not s: return err('P0002', 'no such session')
        if s['result'] is not None: return err('55000', 'session already finished')
        if s['late']: return err('55000', 'time is up')
        it, opt = body.get('p_item'), body.get('p_option')
        if it not in s['items']: return err('22023', 'item not in this session')
        if opt not in S['options'].get(it, []): return err('22023', 'unknown option')
        rev = body.get('p_rev')                 # migration 20261226000001: a lower number than the last is ignored
        if set(body) - {'p_session', 'p_item', 'p_option', 'p_rev'}: return 404, {'code': 'PGRST202', 'message': 'no such function'}
        if rev is not None and rev < 0: return err('22023', 'bad revision')
        if rev is not None and rev < s.setdefault('revs', {}).get(it, 0): return 200, None
        if rev is not None: s['revs'][it] = rev
        s['answers'][it] = opt
        return 200, None
    if name == 'exam_finish':
        S['finish_calls'] += 1
        s = S['sessions'].get(body.get('p_session'))
        if not s: return err('P0002', 'no such session')
        if s['result'] is None:
            score = sum(1 for i in s['items'] if s['answers'].get(i) == S['keys'][i])
            s['result'] = {'score': score, 'total': len(s['items']), 'pass_mark': 52, 'passed': score >= 52,
                           'finished_at': '2026-12-18T12:40:00Z'}
        r = dict(s['result'])
        r['session'] = body['p_session']
        r['review'] = [{'item': i, 'chosen': s['answers'].get(i), 'correct': S['keys'][i]} for i in s['items']]
        return 200, r
    return None


def handler(route, request):
    u = request.url[len(BASE):]; m = request.method
    body = json.loads(request.post_data) if request.post_data else None
    def j(status, obj):
        route.fulfill(status=status, content_type='application/json',
                      headers={'access-control-allow-origin': '*', 'access-control-allow-headers': '*'},
                      body=json.dumps(obj))
    if m == 'OPTIONS':
        return route.fulfill(status=204, headers={'access-control-allow-origin': '*', 'access-control-allow-headers': '*', 'access-control-allow-methods': '*'})
    if request.headers.get('apikey') != 'anon-test-key': return j(401, {'message': 'no key'})
    if u.startswith('/auth/v1/otp'): return j(200, {})
    if u == '/auth/v1/verify':
        return j(200, {'access_token': 'at', 'refresh_token': 'rt', 'expires_in': 3600, 'user': {'id': 'learner-1', 'email': body['email']}})
    if u == '/auth/v1/logout': return route.fulfill(status=204, headers={'access-control-allow-origin': '*'})
    if request.headers.get('authorization') != 'Bearer at': return j(401, {'message': 'JWT invalid'})
    if u == '/auth/v1/user': return j(200, {'id': 'learner-1', 'email': 'kirill@example.test'})
    if u.startswith('/rest/v1/learner_state'): return j(200, [])
    if u == '/rest/v1/rpc/put_learner': return j(200, 1)
    if u.startswith('/rest/v1/profile') and m == 'GET': return j(200, [{'display_name': None}])
    if u == '/rest/v1/rpc/message_unread': return j(200, [])
    if u.startswith('/rest/v1/rpc/exam_'):
        if u == '/rest/v1/rpc/exam_finish' and S['drop_finish']: return route.abort()
        if u == '/rest/v1/rpc/exam_answer' and S.get('hold'): S['hold'] = False; S['held'], S['route'] = body, route; return   # still on its way
        out = rpc_exam(u[len('/rest/v1/rpc/'):], body or {})
        if out is not None: return j(out[0], out[1])
    return j(404, {'message': 'no route ' + u})


CONFIG_JS = "window.DS_CONFIG = {supabaseUrl: '%s', supabaseAnonKey: 'anon-test-key'};" % BASE
EMPTY_CONFIG_JS = "window.DS_CONFIG = {supabaseUrl: '', supabaseAnonKey: ''};"

with sync_playwright() as p:
    b = p.chromium.launch()

    # ---- no server configured: Provläge says so, and offers nothing to start
    c0 = b.new_context(viewport={'width': 420, 'height': 860}, locale='sv-SE')
    c0.route('**/js/config.js*', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body=EMPTY_CONFIG_JS))
    p0 = c0.new_page(); p0.goto(url); p0.wait_for_timeout(300)
    p0.locator('.modes [data-mode=exam]').click(); p0.wait_for_timeout(100)
    check('without a server, Provläge says it cannot be marked here and offers no start', p0.locator('[data-exgate=unavailable]').count() == 1 and p0.locator('[data-ex=new]').count() == 0)
    c0.close()

    ctx = b.new_context(viewport={'width': 420, 'height': 860}, locale='sv-SE')
    ctx.route('**/js/config.js*', lambda r, req: r.fulfill(status=200, content_type='application/javascript', body=CONFIG_JS))
    ctx.route(BASE + '/**', handler)
    pg = ctx.new_page()
    # The browser logs every non-2xx response as a failed load. Two are deliberate here - the rate-limited start
    # and the answer refused after the deadline, both 400 - so 400s are counted and checked, anything else is an error.
    refusals = []
    pg.on('console', lambda m: (refusals.append(m.text) if 'status of 400' in m.text else None if 'ERR_FAILED' in m.text else errs.append(m.text)) if m.type == 'error' else None)
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)

    # the server's copy of the bank: same keys as the bundle, plus draws shaped like the blueprint
    bank = pg.evaluate("""() => {
      const items = window.DSBank.items, keys = {}, options = {};
      items.forEach(q => { keys[q.id] = q.correct; options[q.id] = q.options.map(o => o.id); });
      const draws = [1, 2, 3, 4, 5, 6].map(n => window.DSCore.assemble({ items, blueprint: window.DSCore.PROVLAGE, seed: 'mock-' + n }).itemIds);
      return { keys, options, draws };
    }""")
    S['keys'], S['options'], S['draws'] = bank['keys'], bank['options'], bank['draws']

    # ---- a best score from before server marking (scored in the browser) no longer counts
    pg.evaluate("localStorage.setItem('drivesim.v1', JSON.stringify({ best: { exam: 60 }, exams: [{ at: Date.now() - 86400000, correct: 60, total: 65, pass: true }] }))")
    pg.reload(); pg.wait_for_timeout(300)
    check('an old browser-scored best is not shown on the home card', '60' not in pg.inner_text('.modes [data-mode=exam]'))

    # ---- signed out: the intro explains, and there is no way to start
    check('Provläge card is first on the home screen', 'Provläge' in pg.locator('.mode').first.inner_text())
    pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_timeout(100)
    t = pg.inner_text('#app')
    check('intro states 65 questions, 52 to pass, 50 minutes', '65 frågor' in t and '52' in t and '50 minuter' in t)
    check('intro is honest that it is not the official test', 'inte identiskt' in t)
    check('signed out: Provläge asks you to sign in and cannot start', pg.locator('[data-exgate=signin]').count() == 1 and pg.locator('[data-ex=new]').count() == 0)
    check('the sign-in button opens the account page', (pg.click('[data-ex=signin]'), pg.wait_for_timeout(200), pg.locator('#acctEmail').count() == 1)[2])
    leaveset(pg)

    # ---- signed in
    sign_in(pg)
    pg.goto(url); pg.wait_for_timeout(300)
    pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_timeout(100)
    check('signed in: the start button is there', pg.locator('[data-ex=new]').count() == 1 and pg.locator('[data-exgate]').count() == 0)

    S['too_many'] = True
    pg.click('[data-ex=new]'); wait_for(pg, '[data-exerror]')
    check('a refused start (rate limit) is explained and starts nothing', 'många prov' in pg.inner_text('[data-exerror]') and pg.locator('.exqn').count() == 0)
    S['too_many'] = False

    pg.click('[data-ex=new]'); wait_for(pg, '.exqn')
    sid = list(S['sessions'].keys())[0]; sess = S['sessions'][sid]
    check('the exam shows the items the server drew, in its order', pg.evaluate("JSON.parse(localStorage.getItem('drivesim.exam.v2')).itemIds") == sess['items'])
    check('question 1 of 65 with a timer starting at ~50:00', 'av 65' in pg.inner_text('.exqn') and pg.inner_text('#extimer').replace('⏱ ', '') in ('50:00', '49:59', '49:58'))
    n = pg.locator('.choice').count(); check('2-4 answer options', 2 <= n <= 4)
    stem1 = pg.inner_text('.exstem'); first = sess['items'][0]
    pg.locator('.choice').nth(0).click(); pg.wait_for_timeout(250)
    picked = pg.locator('.choice.picked').get_attribute('data-opt')
    check('the answer reaches the server', sess['answers'].get(first) == picked)
    check('no right/wrong feedback while answering', 'Rätt svar' not in pg.inner_text('#app'))
    check('the save indicator says saved', pg.get_attribute('#exsave', 'data-exsave') == 'ok')
    pg.keyboard.press('2'); pg.wait_for_timeout(250)
    picked2 = pg.locator('.choice').nth(1).get_attribute('data-opt')
    check('changing the answer replaces it on the server', sess['answers'].get(first) == picked2)
    pg.click('[data-ex=next]'); pg.wait_for_timeout(80)
    check('next moves to question 2', '2' in pg.inner_text('.exqn') and pg.inner_text('.exstem') != stem1)
    pg.keyboard.press('ArrowLeft'); pg.wait_for_timeout(80)
    check('arrow-left returns and the answer was kept', pg.inner_text('.exstem') == stem1 and pg.locator('.choice.picked').count() == 1)
    # Saving waits its turn behind other tabs. Closing the page in that wait must not lose the flag (hold the turn here).
    pg.evaluate("() => new Promise(got => { navigator.locks.request('drivesim.exam.v2', () => { got(); return new Promise(() => {}); }); })")
    pg.click('[data-ex=flag]'); check('flag toggles on', pg.locator('.flagbtn.on').count() == 1)

    # reload mid-exam: resumes the same server session
    starts_before = S['start_calls']
    pg.reload(); pg.wait_for_timeout(300)
    pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_timeout(100)
    check('a running exam is offered for resume after reload', pg.locator('[data-ex=resume]').count() == 1)
    pg.click('[data-ex=resume]'); pg.wait_for_timeout(100)
    check('resume keeps answer and flag, and starts no new session', pg.locator('.choice.picked').count() == 1 and pg.locator('.flagbtn.on').count() == 1 and S['start_calls'] == starts_before)

    setpage(pg, 'app'); pg.click('.langopt[data-lang=en]'); pg.wait_for_timeout(100); leaveset(pg)
    check('language switch mid-exam keeps position and answer, UI is English', 'Question 1 of 65' in pg.inner_text('.exqn') and pg.locator('.choice.picked').count() == 1 and 'Finish the test' in pg.inner_text('#app'))

    pg.click('[data-ex=overview]'); pg.wait_for_timeout(80)
    check('overview has 65 cells, 1 answered, 1 flagged', pg.locator('.cell').count() == 65 and pg.locator('.cell.done').count() == 1 and pg.locator('.cell.flag').count() == 1)
    pg.click('[data-ex=finish]'); check('finish asks for confirmation', pg.locator('.confirm').count() == 1)
    pg.click('.confirm [data-ex=overview]'); pg.wait_for_timeout(50)
    check('"keep going" cancels', pg.locator('.confirm').count() == 0)

    # Answers queued while "offline" (written as unsent), then sent on resume. 51 right by the bundle's keys -
    # but the SERVER's key for the first item is different, so the server's count is 50. The page must show 50.
    def queue(n_right):
        pg.evaluate("""(n) => {
          const s = JSON.parse(localStorage.getItem('drivesim.exam.v2'));
          s.itemIds.forEach((id, i) => { const q = window.DSBank.items.find(y => y.id === id);
            const opt = i < n ? q.correct : q.options.map(o => o.id).find(o => o !== q.correct);
            s.answers[id] = opt; s.unsent[id] = opt; });
          localStorage.setItem('drivesim.exam.v2', JSON.stringify(s)); }""", n_right)
    queue(51)
    S['keys'][first] = [o for o in S['options'][first] if o != bank['keys'][first]][0]
    pg.reload(); pg.wait_for_timeout(300); pg.locator('.modes [data-mode=exam]').click(); pg.click('[data-ex=resume]'); pg.wait_for_timeout(600)
    check('queued answers are sent on resume', len(sess['answers']) == 65 and pg.get_attribute('#exsave', 'data-exsave') == 'ok')

    # the hand-in fails on the network: nothing is scored locally, the exam stays open, and a retry works
    S['drop_finish'] = True
    pg.click('[data-ex=finish]'); pg.click('[data-ex=finish-yes]'); wait_for(pg, '[data-exerror]')
    check('a failed hand-in says so and shows no result', pg.locator('[data-exerror]').count() == 1 and pg.locator('.exresult').count() == 0)
    S['drop_finish'] = False
    # ... in a fresh page too. No new test before time is up; after that a server that never answers must not block one.
    pg.click('[data-ex=menu]'); pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_selector('[data-ex=resume]')
    check('a handed-in test without a result can only be retried', pg.locator('[data-ex=new]').count() == 0)
    begun = pg.evaluate("() => { const s = JSON.parse(localStorage['drivesim.exam.v2']), t = s.startedAt; s.startedAt -= 3600e3; localStorage['drivesim.exam.v2'] = JSON.stringify(s); return t; }")
    pg.click('[data-ex=menu]'); pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_selector('[data-ex=resume]')
    check('after the time is up a new test can be started again', pg.locator('[data-ex=new]').count() == 1)
    pg.evaluate("t => { const s = JSON.parse(localStorage['drivesim.exam.v2']); s.startedAt = t; localStorage['drivesim.exam.v2'] = JSON.stringify(s); }", begun)
    pg.click('[data-ex=menu]'); pg.locator('.modes [data-mode=exam]').click(); pg.click('[data-ex=resume]'); wait_for(pg, '.exresult')
    r = pg.inner_text('#app')
    check('the result is the server\'s: 50, not the 51 the bundle\'s keys would give', '50 correct out of 65' in r)
    check('50/65 is not passed', 'Not passed' in r)
    check('the result says it was marked by the server', pg.locator('[data-exverified]').count() == 1)
    check('the review uses the server\'s answers and keys: 15 mistakes with sources', pg.locator('.rv').count() == 15 and pg.locator('.rv a').count() >= 15)
    check('area breakdown shown (5 rows)', pg.locator('.arow').count() == 5)
    check('in-progress exam cleared after finishing', pg.evaluate("localStorage.getItem('drivesim.exam.v2')") is None)
    check('after the failed attempt, the retry asked the server to mark it exactly once', S['finish_calls'] == 1 and sess['result']['score'] == 50)

    # second exam: exactly 52 → PASS
    pg.click('[data-ex=new]'); wait_for(pg, '.exqn')
    queue(52)
    pg.reload(); pg.wait_for_timeout(300); pg.locator('.modes [data-mode=exam]').click(); pg.click('[data-ex=resume]'); pg.wait_for_timeout(600)
    pg.click('[data-ex=finish]'); pg.click('[data-ex=finish-yes]'); wait_for(pg, '.exresult')
    check('52/65 PASSES', 'Passed!' in pg.inner_text('#app') and '52 correct out of 65' in pg.inner_text('#app'))
    pg.click('[data-ex=menu]'); pg.wait_for_timeout(100)
    check('best exam score shown on the home card', 'Best 52' in pg.inner_text('.modes [data-mode=exam]') or 'Bäst 52' in pg.inner_text('.modes [data-mode=exam]'))
    pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_timeout(100)
    check('history lists both server-marked results', pg.locator('.exhist li').count() == 2)

    # an answer is still on its way when the page closes, and arrives after the learner has changed it
    pg.click('[data-ex=new]'); wait_for(pg, '.exqn')
    sid = [k for k in S['sessions']][-1]; first = S['sessions'][sid]['items'][0]; S['hold'] = True
    pg.locator('.choice').nth(0).click(); pg.wait_for_timeout(300)
    pg.reload(); pg.wait_for_timeout(300); pg.locator('.modes [data-mode=exam]').click(); pg.click('[data-ex=resume]'); wait_for(pg, '.choice')
    pg.wait_for_timeout(300); pg.locator('.choice').nth(1).click(); pg.wait_for_timeout(500)
    newer = S['sessions'][sid]['answers'].get(first)
    rpc_exam('exam_answer', S['held'])
    try: S['route'].abort()
    except Exception: pass                      # its page is gone
    check('an answer that arrives late does not replace the newer one', newer not in (None, S['held']['p_option']) and S['sessions'][sid]['answers'][first] == newer)
    pg.evaluate("localStorage.removeItem('drivesim.exam.v2')"); pg.reload(); pg.wait_for_timeout(300); pg.locator('.modes [data-mode=exam]').click(); pg.wait_for_timeout(100)

    # this device's clock runs out (the server has not closed yet): it hands in by itself, unanswered = wrong
    pg.click('[data-ex=new]'); wait_for(pg, '.exqn')
    pg.evaluate("() => { const s = JSON.parse(localStorage.getItem('drivesim.exam.v2')); s.startedAt = Date.now() - (50 * 60 - 2) * 1000; localStorage.setItem('drivesim.exam.v2', JSON.stringify(s)); }")
    pg.reload(); pg.wait_for_timeout(300); pg.locator('.modes [data-mode=exam]').click(); pg.click('[data-ex=resume]')
    wait_for(pg, '.exresult', 8000)
    r = pg.inner_text('#app')
    check('time running out on this device hands in and the server marks it (unanswered = wrong)', 'Time is up' in r and '0 correct out of 65' in r)

    # the SERVER has closed the session while this device still shows 30 minutes (a wrong clock): the refused answer
    # makes the page hand in at once, with what the server has, and say one answer was lost
    pg.click('[data-ex=new]'); wait_for(pg, '.exqn')
    late_sid = [k for k in S['sessions']][-1]
    S['sessions'][late_sid]['late'] = True
    pg.evaluate("""() => { const s = JSON.parse(localStorage.getItem('drivesim.exam.v2'));
      const id = s.itemIds[0]; s.answers[id] = window.DSBank.items.find(q => q.id === id).correct; s.unsent[id] = s.answers[id];
      s.startedAt = Date.now() - 20 * 60 * 1000; localStorage.setItem('drivesim.exam.v2', JSON.stringify(s)); }""")
    pg.reload(); pg.wait_for_timeout(300); pg.locator('.modes [data-mode=exam]').click(); pg.click('[data-ex=resume]')
    wait_for(pg, '.exresult', 4000)
    r = pg.inner_text('#app')
    check('when the server says time is up, the page hands in at once despite its own clock', 'Time is up' in r and '0 correct out of 65' in r)
    check('the answer the server refused is reported as lost', pg.locator('[data-exlost="1"]').count() == 1)
    check('the only failed loads are the two deliberate refusals (a refused late answer is not retried)', len(refusals) == 2)
    b.close()

check('no console errors', not errs)
if errs: print(errs)
sys.exit(1 if fails else 0)
