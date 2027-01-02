/* Sync client tests against an in-memory fake of Supabase (GoTrue + PostgREST). Run: node tests/sync.js */
'use strict';
const assert = require('assert');
const core = require('../packages/core/src/index.js');
const Sync = require('../apps/web/js/sync.js');
const L = core.learner;
let n = 0;
const ok = (c, m) => { assert.ok(c, m); n++; };
const eq = (a, b, m) => { assert.deepStrictEqual(a, b, m); n++; };

const BASE = 'https://abc.supabase.co';
const CONFIG = { supabaseUrl: BASE, supabaseAnonKey: 'anon-key-for-tests' };
const mem = () => { const m = {}; return { getItem: k => (k in m ? m[k] : null), setItem: (k, v) => { m[k] = String(v); }, removeItem: k => { delete m[k]; }, dump: () => m }; };

/** Fake backend. `hooks.beforePut` lets a test inject a concurrent write from "another device". */
function backend() {
  const B = { rows: {}, log: [], codes: { '123456': 'u@example.test' }, tokens: {}, refresh: {}, down: false, hooks: {}, clock: 1e9, ttl: 3600, n: 0 };
  const mint = uid => {
    const a = 'at-' + (++B.n), r = 'rt-' + B.n;
    B.tokens[a] = uid; B.refresh[r] = uid;
    return { access_token: a, refresh_token: r, expires_in: B.ttl, expires_at: Math.floor(B.clock / 1000) + B.ttl, user: { id: uid, email: 'u@example.test' } };
  };
  B.fetch = async (url, init) => {
    if (B.down) throw new TypeError('network down');
    const body = init.body ? JSON.parse(init.body) : undefined;
    const fullPath = url.slice(BASE.length);
    const path = fullPath.startsWith('/auth/v1/otp') ? '/auth/v1/otp' : fullPath;
    const h = init.headers || {};
    B.log.push({ url, method: init.method, headers: h, body });
    const res = (status, json) => ({ status, json: async () => { if (json === undefined) throw new Error('empty'); return json; } });
    if (h.apikey !== CONFIG.supabaseAnonKey) return res(401, { message: 'no apikey' });
    // Two distinct 429s from Supabase: the project's hourly mail quota, and the per-request 60s window.
    if (path === '/auth/v1/otp') return /@/.test(body.email)
      ? (B.rateLimited ? res(429, { error_code: B.rateLimited === 'request' ? 'over_request_rate_limit' : 'over_email_send_rate_limit' }) : res(200, {}))
      : res(422, { msg: 'bad' });
    if (path === '/auth/v1/verify') return B.codes[body.token] === body.email ? res(200, mint('user-1')) : res(403, { error_code: 'otp_expired', msg: 'Token has expired or is invalid' });
    if (path.startsWith('/auth/v1/token?')) {
      if (B.refreshStatus) return res(B.refreshStatus, {});
      if (B.hooks.onRefresh) { const f = B.hooks.onRefresh; B.hooks.onRefresh = null; f(); }
    }
    if (path.startsWith('/auth/v1/token?grant_type=refresh_token')) return B.refresh[body.refresh_token] ? res(200, mint(B.refresh[body.refresh_token])) : res(400, { error_code: 'refresh_token_not_found' });
    if (path === '/auth/v1/user') { const u = B.tokens[(h.Authorization || '').slice(7)]; return u ? res(200, { id: u, email: 'u@example.test' }) : res(401, { message: 'JWT invalid' }); }
    if (path === '/auth/v1/logout') { delete B.tokens[(h.Authorization || '').slice(7)]; return res(204); }
    const uid = B.tokens[(h.Authorization || '').slice(7)];
    if (!uid) return res(401, { message: 'JWT invalid' });
    if (path === '/rest/v1/learner_state?select=rev,state') return res(200, B.rows[uid] ? [B.rows[uid]] : []);
    if (path === '/rest/v1/rpc/put_learner') {
      if (B.hooks.beforePut) { const f = B.hooks.beforePut; B.hooks.beforePut = null; f(uid); }
      const row = B.rows[uid];
      if (body.p_expected_rev === 0 ? !!row : !row || row.rev !== body.p_expected_rev) return res(409, { code: '40001', message: 'revision conflict' });
      B.rows[uid] = { rev: (row ? row.rev : 0) + 1, state: body.p_state };
      return res(200, B.rows[uid].rev);
    }
    if (path === '/rest/v1/rpc/ok') return res(200, 1);
    if (path === '/rest/v1/rpc/not_yours') return res(403, { code: '42501', message: 'not your school' });
    if (path === '/rest/v1/rpc/plain_403') return res(403, {});
    if (path === '/rest/v1/rpc/held_back') return res(404, { code: 'PGRST202' });
    if (path === '/rest/v1/rpc/delete_learner') { delete B.rows[uid]; return res(204); }
    return res(404, {});
  };
  return B;
}

const answered = (topic, count, t) => { const q0 = core.rng && require('../packages/question-bank/src/index.js').load().find(q => q.topic === topic); let x = L.emptyLearner(); for (let i = 0; i < count; i++) x = L.record(x, q0, i % 2 === 0, t + i); return x; };
const topics = Array.from(new Set(require('../packages/question-bank/src/index.js').load().map(q => q.topic)));
const device = (B, storage, startState) => {
  let local = startState || L.emptyLearner();
  const api = Sync.create({ config: CONFIG, storage: storage || mem(), fetch: B.fetch, learner: L, now: () => B.clock });
  return { api, get: () => local, set: l => { local = l; }, sync: () => api.sync(() => local, l => { local = l; }) };
};
const signIn = async d => { const a = await d.api.start('u@example.test'); const b = await d.api.verify('u@example.test', '123456'); return [a, b]; };

(async () => {
  // ---- config validation
  ok(Sync.validConfig(CONFIG), 'https project URL + key is valid');
  ok(Sync.validConfig({ supabaseUrl: 'http://localhost:54321', supabaseAnonKey: 'k' }), 'http on localhost is allowed (local Supabase)');
  ok(Sync.validConfig({ supabaseUrl: 'http://127.0.0.1:54321', supabaseAnonKey: 'k' }), 'http on 127.0.0.1 is allowed');
  ok(!Sync.validConfig({ supabaseUrl: 'http://abc.supabase.co', supabaseAnonKey: 'k' }), 'plain http to a remote host is refused (tokens would travel in clear text)');
  ok(!Sync.validConfig({ supabaseUrl: 'https://user:pw@abc.supabase.co', supabaseAnonKey: 'k' }), 'credentials in the URL are refused');
  ok(!Sync.validConfig({ supabaseUrl: 'https://abc.supabase.co', supabaseAnonKey: '' }) && !Sync.validConfig({}) && !Sync.validConfig(null) && !Sync.validConfig({ supabaseUrl: 'nonsense', supabaseAnonKey: 'k' }), 'empty / garbage config is refused');
  const off = Sync.create({ config: { supabaseUrl: '', supabaseAnonKey: '' }, storage: mem(), fetch: () => { throw new Error('must not be called'); }, learner: L });
  ok(!off.configured(), 'unconfigured client reports it'); eq((await off.start('a@b.se')).error, 'not_configured', 'no request without config');
  eq((await off.sync(() => L.emptyLearner(), () => {})).error, 'not_configured', 'sync without config is a no-op');

  // ---- sign in
  const B = backend();
  const A = device(B);
  eq((await A.api.start('not an email')).error, 'bad_email', 'bad e-mail rejected before any request'); eq(B.log.length, 0, '… without calling the server');
  eq((await A.api.verify('u@example.test', 'abc')).error, 'invalid_code', 'non-numeric code rejected locally'); eq(B.log.length, 0, '… without calling the server');
  B.rateLimited = true;
  eq((await A.api.start('u@example.test')).error, 'email_quota', 'the hourly mail quota is told apart from a plain 429');
  B.rateLimited = 'request';
  eq((await A.api.start('u@example.test')).error, 'rate_limit', 'the per-request 429 is still reported as a rate limit');
  B.rateLimited = false;
  const [s1, s2] = await signIn(A);
  ok(s1.ok && s2.ok, 'sign in with the right code');
  eq(B.log.find(x => x.url.endsWith('/auth/v1/otp')).body, { email: 'u@example.test', create_user: true }, 'OTP request carries only the e-mail');
  ok(!B.log.some(x => JSON.stringify(x.body || '').includes('password')), 'no password is ever sent');
  ok(A.api.signedIn() && A.api.session().user.id === 'user-1', 'session stored');
  eq((await device(B).api.verify('u@example.test', '999999')).error, 'invalid_code', 'wrong code → invalid_code');
  ok(!device(B).api.signedIn(), 'and no session is created');

  // ---- first sync creates the server copy
  A.set(answered(topics[0], 6, 1e12));
  const before = JSON.stringify(A.get());
  let r = await A.sync();
  ok(r.ok && r.pushed, 'first sync pushes');
  {
    const store = mem(); store.setItem('drivesim.owner.v1', JSON.stringify('someone-else'));
    const S = device(B, store); S.set(answered(topics[7], 9, 1e12)); await signIn(S);
    const row = JSON.stringify(B.rows['user-1']);
    ok(S.api.foreign(), 'progress synced by another account is recognised');
    eq((await S.sync()).error, 'other_owner', 'and is not merged without asking'); eq(JSON.stringify(B.rows['user-1']), row, '… nothing reached the server');
    await S.api.signOut(); eq(JSON.parse(store.getItem('drivesim.owner.v1')), 'someone-else', 'signing out again does not claim it');
    ok(!A.api.foreign(), 'one\'s own progress never asks');
  } eq(B.rows['user-1'].rev, 1, 'server has revision 1'); eq(B.rows['user-1'].state.answered, 6, 'with the local answers');
  eq(A.get().answered, 6, 'local data unchanged by a first sync'); ok(A.api.lastSync() !== null, 'last sync time recorded');
  const putsBefore = B.log.filter(x => x.url.endsWith('put_learner')).length;
  r = await A.sync(); ok(r.ok && !r.pushed, 'second sync with nothing new does not write'); eq(B.log.filter(x => x.url.endsWith('put_learner')).length, putsBefore, '… no put_learner call');

  // ---- a second device merges both histories
  const P = device(B, mem(), answered(topics[1], 5, 2e12)); await signIn(P);
  r = await P.sync(); ok(r.ok && r.pushed, 'second device syncs');
  ok(P.get().attempts[topics[0]] === 6 && P.get().attempts[topics[1]] === 5, 'second device now has both devices\' topics');
  eq(B.rows['user-1'].rev, 2, 'server revision bumped');
  await A.sync(); ok(A.get().attempts[topics[1]] === 5, 'first device pulls the other device\'s progress');
  eq(JSON.stringify(Object.keys(A.get().attempts).sort()), JSON.stringify(Object.keys(P.get().attempts).sort()), 'both devices converge');

  // ---- guest → account: local data from before signing in is merged in, not replaced
  const G = device(B, mem(), answered(topics[2], 4, 3e12)); await signIn(G);
  await G.sync(); ok(G.get().attempts[topics[2]] === 4 && G.get().attempts[topics[0]] === 6, 'guest progress kept AND account progress pulled');
  ok(B.rows['user-1'].state.attempts[topics[2]] === 4, 'guest progress reached the server');

  // ---- conflict: another device writes between our read and our write
  const C = device(B, mem(), answered(topics[3], 3, 4e12)); await signIn(C);
  B.hooks.beforePut = () => { B.rows['user-1'] = { rev: B.rows['user-1'].rev + 1, state: L.merge(B.rows['user-1'].state, answered(topics[4], 2, 5e12)) }; };
  r = await C.sync(); ok(r.ok, 'a revision conflict is retried and succeeds');
  ok(B.rows['user-1'].state.attempts[topics[4]] === 2 && B.rows['user-1'].state.attempts[topics[3]] === 3, 'the concurrent write was NOT overwritten');
  ok(C.get().attempts[topics[4]] === 2, 'and the retrying device picked it up');
  B.hooks.beforePut = null;
  let always = 0; const origFetch = B.fetch;
  const stubborn = { api: Sync.create({ config: CONFIG, storage: mem(), learner: L, fetch: async (u, i) => { if (u.endsWith('put_learner')) { always++; return { status: 409, json: async () => ({ code: '40001' }) }; } return origFetch(u, i); } }), get: () => answered(topics[5], 2, 6e12) };
  await stubborn.api.verify('u@example.test', '123456');
  const loc = stubborn.get(); r = await stubborn.api.sync(() => loc, () => { throw new Error('must not store on failure'); });
  eq(r.error, 'conflict', 'permanent conflict gives up with "conflict"'); ok(always <= 3, 'after a bounded number of retries (' + always + ')');

  // ---- answers given while a sync is in flight are kept
  const D = device(B, mem(), answered(topics[0], 2, 7e12)); await signIn(D);
  const extra = answered(topics[6], 3, 8e12);
  let reads = 0;   // the user answers while the request is in flight: every read after the first already contains the new answers
  r = await D.api.sync(() => (reads++ === 0 ? D.get() : L.merge(D.get(), extra)), l => { D.set(l); });
  ok(D.get().attempts[topics[6]] === 3, 'progress made during the request survives');

  // ---- network failure leaves local data alone
  const F = device(B, mem(), answered(topics[0], 3, 9e12)); await signIn(F);
  const snap = JSON.stringify(F.get()); B.down = true;
  r = await F.sync(); eq(r.error, 'network', 'offline → network error'); eq(JSON.stringify(F.get()), snap, 'local data untouched when offline'); B.down = false;
  eq((await device(B).api.start('u@example.test')).ok, true, 'works again when back online');

  // ---- sign-in link (default mail template): the session comes back in the URL fragment
  {
    const Lk = device(B, mem()); B.log.length = 0;
    eq((await Lk.api.start('u@example.test', { redirectTo: 'https://aenost.github.io/DriveSim/' })).ok, true, 'link request accepted');
    ok(B.log[0].url.endsWith('/auth/v1/otp?redirect_to=' + encodeURIComponent('https://aenost.github.io/DriveSim/')), 'the return address is sent as redirect_to');
    eq((await Lk.api.start('u@example.test', { redirectTo: 'javascript:alert(1)' })).ok, true, 'a non-http(s) return address is ignored'); ok(B.log[1].url.endsWith('/auth/v1/otp'), '… and not sent');
    const frag = 'access_token=' + 'at-link&refresh_token=rt-link&expires_in=3600&token_type=bearer&type=magiclink';
    B.tokens['at-link'] = 'user-1'; B.refresh['rt-link'] = 'user-1';
    eq((await Lk.api.link('')).status, 'none', 'empty fragment is not a sign-in return');
    eq((await Lk.api.link('#section-2')).status, 'none', 'unrelated fragment is ignored');
    eq((await Lk.api.link('#error=access_denied&error_code=otp_expired&error_description=Email+link+is+invalid+or+has+expired')).error, 'link_expired', 'an expired link is reported');
    ok(!Lk.api.signedIn(), 'nothing is stored by inspecting a link');
    const r1 = await Lk.api.link('#' + frag);
    eq(r1.status, 'ready', 'a genuine link is ready'); eq(r1.email, 'u@example.test', 'with the verified e-mail'); eq(r1.trusted, true, 'trusted: this browser asked for that e-mail');
    ok(!Lk.api.signedIn(), 'still nothing stored until accept()'); r1.accept();
    ok(Lk.api.signedIn() && Lk.api.session().user.id === 'user-1', 'accept() stores the session');
    eq((await Lk.sync()).ok, true, 'and the session works for sync');
    eq((await Lk.api.link('#access_token=forged&refresh_token=x')).error, 'link_expired', 'a forged token fails the server check');
    // login-CSRF guard: a link for an account this browser never asked for needs confirmation
    const Other = device(B, mem()); const r2 = await Other.api.link('#' + frag);
    eq(r2.status, 'ready', 'link without a pending request is readable'); eq(r2.trusted, false, 'but NOT trusted (the UI must ask first)');
    ok(!Other.api.signedIn(), 'and nothing is stored');
    const stale = device(B, mem()); await stale.api.start('someone-else@example.test'); eq((await stale.api.link('#' + frag)).trusted, false, 'a pending request for a different e-mail is not trusted');
    const old = device(B, mem()); await old.api.start('u@example.test'); B.clock += 61 * 60 * 1000; eq((await old.api.link('#' + frag)).trusted, false, 'a pending request older than an hour is not trusted');
    B.clock -= 61 * 60 * 1000;
    B.down = true; eq((await device(B, mem()).api.link('#' + frag)).error, 'network', 'offline while checking the link → network'); B.down = false;
  }

  // ---- token refresh / revocation
  const T = device(B, mem(), answered(topics[0], 2, 1e13)); await signIn(T);
  B.clock += (3600 + 10) * 1000;                                   // access token expired
  r = await T.sync(); ok(r.ok, 'expired access token is refreshed transparently');
  ok(B.log.some(x => x.url.includes('grant_type=refresh_token')), 'via the refresh endpoint');
  {
    // A server that is busy has not signed anyone out.
    const refreshes = () => B.log.filter(x => x.url.includes('grant_type=refresh_token')).length;
    B.clock += (3600 + 10) * 1000;
    for (const busy of [500, 429, 540]) {
      B.refreshStatus = busy; eq((await T.sync()).error, 'server', `a ${busy} on refresh is a server problem, not a sign-out`);
      ok(T.api.signedIn(), '… and the session stays');
    }
    B.refreshStatus = 0;
    const n0 = refreshes(); const two = await Promise.all([T.api.rpc('ok'), T.api.rpc('ok'), T.sync()]);
    ok(two.every(x => x.ok), 'requests at the same moment all get through'); eq(refreshes() - n0, 1, '… on one shared refresh');
    // Signing out while a refresh is on its way must not sign the person in again.
    const S = device(B, mem()); await signIn(S); B.clock += (3600 + 10) * 1000;
    B.hooks.onRefresh = () => { S.api.signOut(); };
    eq((await S.api.rpc('ok')).error, 'signed_out', 'signed out during a refresh: the request stops'); ok(!S.api.signedIn(), '… and the late answer does not bring the session back');
    eq((await T.api.rpc('not_yours')).error, 'denied', 'a 403 with our own code is "no access", not "signed out"');
    eq((await T.api.rpc('plain_403')).error, 'signed_out', 'a 403 without a code is a sign-in problem');
    eq((await T.api.rpc('held_back')).error, 'missing', 'a function the database does not have is told apart');
  }
  B.clock += (3600 + 10) * 1000; B.refresh = {};                   // refresh token revoked server-side
  r = await T.sync(); eq(r.error, 'signed_out', 'a revoked refresh token signs the user out'); ok(!T.api.signedIn(), 'and the session is removed');
  ok(T.get().answered >= 2, 'local progress is still there after being signed out');
  eq((await device(B).sync()).error, 'signed_out', 'sync without a session says signed_out');

  // ---- sign out keeps local data, clears tokens, revokes
  const O = device(B, mem(), answered(topics[0], 4, 2e13)); await signIn(O); await O.sync();
  await O.api.signOut();
  ok(!O.api.signedIn() && O.api.lastSync() === null, 'sign out clears the session'); const keptO = O.get().answered; await O.api.signOut(); ok(keptO >= 4 && O.get().answered === keptO, 'but keeps local progress');
  ok(B.log.some(x => x.url.endsWith('/auth/v1/logout')), 'and revokes the token on the server');

  // ---- delete synced copy
  const X = device(B, mem(), answered(topics[0], 2, 3e13)); await signIn(X); await X.sync();
  ok(!!B.rows['user-1'], 'there is a server copy'); r = await X.api.deleteRemote(); ok(r.ok && !B.rows['user-1'], 'delete removes the server copy'); ok(X.get().answered >= 2, 'local progress stays');

  // ---- every request goes to the configured host only, and carries only the anon key + (when signed in) our token
  ok(B.log.every(x => x.url.startsWith(BASE + '/')), 'all requests go to the configured Supabase host');
  ok(B.log.every(x => x.headers.apikey === CONFIG.supabaseAnonKey), 'every request carries the anon key');
  ok(B.log.filter(x => /\/auth\/v1\/(otp|verify)$/.test(x.url)).every(x => !x.headers.Authorization), 'sign-in requests carry no bearer token');
  ok(!JSON.stringify(B.log.map(x => x.body)).includes('anon-key-for-tests'), 'the key is never sent in a body');

  console.log(`✔ sync client OK – ${n} assertions (config guard, e-mail code + sign-in link, merge-sync, conflicts, offline, refresh, sign-out, delete)`);
})().catch(e => { console.error(e); process.exit(1); });
