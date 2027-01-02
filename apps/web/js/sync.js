/* DriveSim – account + learner-state sync (Supabase), with NO third-party scripts: plain fetch against the
 * GoTrue (auth) and PostgREST endpoints. Offline-first: the app works without an account; syncing only ever
 * MERGES (DSCore.learner.merge), so a failed or partial sync can never lose local progress.
 *
 * Sign-in is passwordless by e-mail: the default Supabase template mails a sign-in LINK that returns to the app with
 * the session in the URL fragment (link()); if the project's template contains {{ .Token }} (needs custom SMTP) the
 * mail carries a one-time CODE instead (verify()). See docs/design/adr/0010-learner-state-sync.md.
 * The anon key is public by design (it only identifies the project; row level security does the protecting).
 * Works as a plain <script> (window.DSSync) and under Node (tests/sync.js, with injected fetch/storage). */
(function (root) {
  'use strict';

  const AUTH_KEY = 'drivesim.auth.v1';
  const SYNC_KEY = 'drivesim.sync.v1';
  const OWNER_KEY = 'drivesim.owner.v1';              // whose account the progress in this browser was last synced with
  const PENDING_KEY = 'drivesim.pending.v1';          // which e-mail this browser asked a link for (login-CSRF guard)
  const PENDING_MAX_MS = 60 * 60 * 1000;
  const EMAIL_RE = /^[^\s@]{1,64}@[^\s@]{1,255}\.[^\s@]{2,}$/;
  const CODE_RE = /^\d{6,10}$/;
  const REFRESH_MARGIN_S = 60;
  const MAX_RETRIES = 2;

  /** A config is usable only with an https project URL (or http on localhost for a local Supabase) and a key. */
  function validConfig(c) {
    if (!c || typeof c.supabaseUrl !== 'string' || typeof c.supabaseAnonKey !== 'string' || !c.supabaseAnonKey) return false;
    try {
      const u = new URL(c.supabaseUrl);
      const local = u.hostname === 'localhost' || u.hostname === '127.0.0.1';
      return (u.protocol === 'https:' || (u.protocol === 'http:' && local)) && !u.username && !u.password;
    } catch (e) { return false; }
  }

  /**
   * @param {object} o
   * @param {{supabaseUrl:string, supabaseAnonKey:string}} o.config
   * @param {Storage-like} o.storage  getItem/setItem/removeItem
   * @param {Function} o.fetch
   * @param {object} o.learner        DSCore.learner (merge, sanitize)
   * @param {Function} [o.now]        ms clock
   */
  /** JSON with sorted keys, so two documents with the same content compare equal whatever their insertion order. */
  function canon(x) {
    if (Array.isArray(x)) return '[' + x.map(canon).join(',') + ']';
    if (x && typeof x === 'object') return '{' + Object.keys(x).sort().map(k => JSON.stringify(k) + ':' + canon(x[k])).join(',') + '}';
    return JSON.stringify(x);
  }

  function create({ config, storage, fetch: doFetch, learner, now }) {
    const clock = now || (() => Date.now());
    const ok = validConfig(config);
    const base = ok ? config.supabaseUrl.replace(/\/+$/, '') : '';

    const read = k => { try { return JSON.parse(storage.getItem(k)); } catch (e) { return null; } };
    const write = (k, v) => { try { storage.setItem(k, JSON.stringify(v)); } catch (e) { /* storage unavailable */ } };
    const drop = k => { try { storage.removeItem(k); } catch (e) { /* ignore */ } };

    const headers = token => {
      const h = { 'Content-Type': 'application/json', apikey: config.supabaseAnonKey };
      if (token) h.Authorization = 'Bearer ' + token;
      return h;
    };

    /** One request. Resolves {status, body}; rejects only on network failure (mapped to {error:'network'} by callers). */
    async function call(method, path, body, token) {
      const res = await doFetch(base + path, { method, headers: headers(token), body: body === undefined ? undefined : JSON.stringify(body) });
      let json = null;
      try { json = await res.json(); } catch (e) { /* empty body (204) */ }
      return { status: res.status, body: json };
    }

    const session = () => {
      const s = read(AUTH_KEY);
      return s && typeof s.access_token === 'string' && typeof s.refresh_token === 'string' && typeof s.expires_at === 'number' && s.user && typeof s.user.id === 'string' ? s : null;
    };
    const keepSession = r => {
      const b = r.body || {};
      if (!b.access_token || !b.refresh_token || !b.user || !b.user.id) return null;
      const s = {
        access_token: b.access_token, refresh_token: b.refresh_token,
        expires_at: typeof b.expires_at === 'number' ? b.expires_at : Math.floor(clock() / 1000) + (Number(b.expires_in) || 3600),
        user: { id: b.user.id, email: b.user.email || '' }
      };
      write(AUTH_KEY, s); return s;
    };
    const errorOf = r => {
      const code = String((r.body && (r.body.error_code || r.body.code)) || '');
      // Two different 429s, and the difference matters: over_email_send_rate_limit is the project-wide
      // hourly mail quota, so "wait a minute" would be a lie - only the per-request one clears that fast.
      if (/over_email_send_rate_limit/.test(code)) return 'email_quota';
      if (r.status === 429 || /rate_limit/.test(code)) return 'rate_limit';
      if (r.status === 401 || r.status === 403) return /otp|expired|invalid/.test(code + ' ' + String((r.body && r.body.msg) || '')) ? 'invalid_code' : 'auth';
      if (r.status === 400 || r.status === 422) return /otp|expired|invalid/.test(code + ' ' + String((r.body && (r.body.msg || r.body.message)) || '')) ? 'invalid_code' : 'bad_request';
      return 'server';
    };

    /* One refresh at a time: several requests can find the token old in the same moment, and a refresh token is spent
     * when it is used. */
    let refreshing = null;
    async function refresh(s) {
      const r = await call('POST', '/auth/v1/token?grant_type=refresh_token', { refresh_token: s.refresh_token });
      // Signed out, switched account or refreshed by another tab meanwhile: what is stored now wins over this answer.
      const now = session();
      if (!now) return null;
      if (now.refresh_token !== s.refresh_token) return now.user.id === s.user.id ? now.access_token : null;
      if (r.status === 200) { const n = keepSession(r); return n ? n.access_token : null; }
      if (r.status === 400 || r.status === 401 || r.status === 403) { drop(AUTH_KEY); return null; }   // refresh token revoked/expired → signed out
      throw Object.assign(new Error('refresh failed'), { sync: 'server' });   // busy or down: still signed in, try later
    }

    /** Valid access token, refreshed when it is about to expire; null if signed out or the refresh was refused.
     *  Throws when the server could not answer: that is not the same as being signed out. */
    async function token() {
      const s = session(); if (!s) return null;
      if (s.expires_at - clock() / 1000 > REFRESH_MARGIN_S) return s.access_token;
      if (!refreshing || refreshing.of !== s.refresh_token) {
        const p = refresh(s), mine = { of: s.refresh_token, p };
        refreshing = mine;
        const done = () => { if (refreshing === mine) refreshing = null; };
        p.then(done, done);
      }
      return refreshing.p;
    }
    const failed = e => ({ ok: false, error: (e && e.sync) || 'network' });

    /** The progress in this browser belongs to another account than the one signed in. Nothing may be merged until
     *  the person has chosen (adopt(), or clearing the browser's copy): on a shared computer it is someone else's. */
    const foreign = () => { const s = session(), o = read(OWNER_KEY); return !!(s && typeof o === 'string' && o !== s.user.id); };

    return {
      configured: () => ok,
      foreign,
      adopt: () => { const s = session(); if (s) write(OWNER_KEY, s.user.id); },
      session,
      signedIn: () => !!session(),
      markDirty: () => drop(SYNC_KEY),
      lastSync: () => { const s = read(SYNC_KEY); return s && typeof s.at === 'number' ? s.at : null; },

      /** Step 1: e-mail a sign-in link (or code, depending on the project's template). `redirectTo` = where the link returns to. */
      async start(email, opts) {
        if (!ok) return { ok: false, error: 'not_configured' };
        email = String(email || '').trim().toLowerCase();
        if (!EMAIL_RE.test(email)) return { ok: false, error: 'bad_email' };
        const to = opts && typeof opts.redirectTo === 'string' && /^https?:\/\//.test(opts.redirectTo) ? opts.redirectTo : '';
        try {
          const r = await call('POST', '/auth/v1/otp' + (to ? '?redirect_to=' + encodeURIComponent(to) : ''), { email, create_user: true });
          if (r.status !== 200) return { ok: false, error: errorOf(r) };
          write(PENDING_KEY, { email, at: clock() });
          return { ok: true };
        } catch (e) { return { ok: false, error: 'network' }; }
      },

      /**
       * Step 2 (link flow): inspect the URL fragment the sign-in link returned with. Nothing is stored here.
       * → {status:'none'}                          not a sign-in return, do nothing
       * → {status:'error', error}                  expired/used link, or the token is not genuine (checked with GET /auth/v1/user)
       * → {status:'ready', email, trusted, accept} `trusted` = this browser asked for exactly this e-mail within the last hour;
       *                                            otherwise the UI must ask before calling accept() (someone could send
       *                                            you a link for THEIR account, so your progress would sync into it).
       */
      async link(hash) {
        const p = new URLSearchParams(String(hash || '').replace(/^#/, ''));
        if (p.has('error') && (p.has('error_code') || p.has('error_description'))) return { status: 'error', error: 'link_expired' };
        const at = p.get('access_token'), rt = p.get('refresh_token');
        if (!at || !rt) return { status: 'none' };
        if (!ok) return { status: 'error', error: 'not_configured' };
        try {
          const r = await call('GET', '/auth/v1/user', undefined, at);
          if (r.status !== 200 || !r.body || typeof r.body.id !== 'string') return { status: 'error', error: 'link_expired' };
          const email = String(r.body.email || '');
          const exp = Number(p.get('expires_at')) || Math.floor(clock() / 1000) + (Number(p.get('expires_in')) || 3600);
          const sess = { access_token: at, refresh_token: rt, expires_at: exp, user: { id: r.body.id, email } };
          const pend = read(PENDING_KEY);
          const trusted = !!(pend && typeof pend.email === 'string' && typeof pend.at === 'number' && clock() - pend.at <= PENDING_MAX_MS && pend.email === email.toLowerCase());
          return { status: 'ready', email, trusted, accept: () => { write(AUTH_KEY, sess); drop(PENDING_KEY); return sess.user; } };
        } catch (e) { return { status: 'error', error: 'network' }; }
      },

      /** Step 2: exchange the code for a session. */
      async verify(email, code) {
        if (!ok) return { ok: false, error: 'not_configured' };
        email = String(email || '').trim().toLowerCase(); code = String(code || '').replace(/\s+/g, '');
        if (!EMAIL_RE.test(email)) return { ok: false, error: 'bad_email' };
        if (!CODE_RE.test(code)) return { ok: false, error: 'invalid_code' };
        try {
          const r = await call('POST', '/auth/v1/verify', { type: 'email', email, token: code });
          if (r.status !== 200) return { ok: false, error: errorOf(r) };
          const s = keepSession(r);
          return s ? { ok: true, user: s.user } : { ok: false, error: 'server' };
        } catch (e) { return { ok: false, error: 'network' }; }
      },

      /**
       * Call one of the database's own functions. Every driving-school operation goes through these rather
       * than through table access, because that is where the authorisation lives (ADR-0011); the client is
       * only a caller and cannot widen what it may see by asking differently.
       * @returns {{ok:true, data:any} | {ok:false, error:string}}
       */
      async rpc(name, args) {
        if (!ok) return { ok: false, error: 'not_configured' };
        try {
          const tk = await token(); if (!tk) return { ok: false, error: 'signed_out' };
          const r = await call('POST', '/rest/v1/rpc/' + name, args || {}, tk);
          if (r.status >= 200 && r.status < 300) return { ok: true, data: r.body };
          const code = String((r.body && r.body.code) || '');
          // 42501 is our own "not yours" from the function, and PostgREST sends it as 403: read the code before the
          // status, or a teacher without access is told to sign in again.
          if (r.status !== 401 && code === '42501') return { ok: false, error: 'denied' };
          if (r.status === 401 || r.status === 403) return { ok: false, error: 'signed_out' };
          if (code === 'PGRST202') return { ok: false, error: 'missing' };  // the database has no such function (a feature held back)
          if (code === '53400') return { ok: false, error: 'too_many' };
          if (code === '22023') return { ok: false, error: 'rejected' };
          if (code === '55000') return { ok: false, error: 'closed' };      // e.g. an exam past its deadline or finished
          if (code === 'P0002') return { ok: false, error: 'not_found' };   // no such thing (or not yours: same answer)
          return { ok: false, error: 'server' };
        } catch (e) { return failed(e); }
      },

      /** Rows the learner may read directly (their own, by row level security). */
      async table(path) {
        if (!ok) return { ok: false, error: 'not_configured' };
        try {
          const tk = await token(); if (!tk) return { ok: false, error: 'signed_out' };
          const r = await call('GET', '/rest/v1/' + path, undefined, tk);
          if (r.status !== 200) return { ok: false, error: r.status === 401 || r.status === 403 ? 'signed_out' : 'server' };
          return { ok: true, data: r.body };
        } catch (e) { return failed(e); }
      },

      /** The display name stored on the account. {ok:true, displayName: string|null} when signed in. */
      async profile() {
        if (!ok) return { ok: false, error: 'not_configured' };
        try {
          const tk = await token(); if (!tk) return { ok: false, error: 'signed_out' };
          const r = await call('GET', '/rest/v1/profile?select=display_name', undefined, tk);
          if (r.status !== 200 || !Array.isArray(r.body)) return { ok: false, error: r.status === 401 || r.status === 403 ? 'signed_out' : 'server' };
          const row = r.body[0];
          return { ok: true, displayName: row && typeof row.display_name === 'string' ? row.display_name : null };
        } catch (e) { return failed(e); }
      },

      /**
       * Store the display name on the account (null clears it). The caller validates first for a quick message,
       * but the database checks again and may refuse: that comes back as invalid_name, never as a silent success.
       */
      async setDisplayName(name) {
        if (!ok) return { ok: false, error: 'not_configured' };
        if (name !== null && typeof name !== 'string') return { ok: false, error: 'invalid_name' };
        const s = session(); if (!s) return { ok: false, error: 'signed_out' };
        try {
          const tk = await token(); if (!tk) return { ok: false, error: 'signed_out' };
          // The filter is required: PostgREST refuses an UPDATE with no WHERE clause ("UPDATE requires a
          // WHERE clause"), whatever row level security would have allowed. RLS still limits it to our row.
          const r = await call('PATCH', '/rest/v1/profile?user_id=eq.' + encodeURIComponent(s.user.id), { display_name: name }, tk);
          if (r.status >= 200 && r.status < 300) return { ok: true };
          if (r.status === 401 || r.status === 403) return { ok: false, error: 'signed_out' };
          // Only a check-constraint violation means "that name is not allowed". Anything else is our bug or
          // the server's, and saying "the server did not accept that name" would send the user hunting for a
          // better name that does not exist.
          if (String((r.body && r.body.code) || '') === '23514') return { ok: false, error: 'invalid_name' };
          return { ok: false, error: 'server' };
        } catch (e) { return failed(e); }
      },

      /** Sign out. Local progress is kept; only the tokens are removed (and revoked on the server, best effort). */
      async signOut() {
        const s = session(); if (s && !foreign()) write(OWNER_KEY, s.user.id);
        drop(AUTH_KEY); drop(SYNC_KEY);
        if (ok && s) { try { await call('POST', '/auth/v1/logout', undefined, s.access_token); } catch (e) { /* offline: the token expires on its own */ } }
        return { ok: true };
      },

      /**
       * Pull → merge → push. `getLocal()` returns the current local learner, `setLocal(l)` stores a new one.
       * Local progress is only ever merged with, never replaced.
       */
      async sync(getLocal, setLocal) {
        if (!ok) return { ok: false, error: 'not_configured' };
        if (foreign()) return { ok: false, error: 'other_owner' };
        try {
          for (let attempt = 0; attempt <= MAX_RETRIES; attempt++) {
            const tk = await token();
            if (!tk) return { ok: false, error: 'signed_out' };
            const got = await call('GET', '/rest/v1/learner_state?select=rev,state', undefined, tk);
            if (got.status === 401 || got.status === 403) return { ok: false, error: 'signed_out' };
            if (got.status !== 200 || !Array.isArray(got.body)) return { ok: false, error: 'server' };
            const remote = got.body[0] || null;
            const merged = learner.merge(getLocal(), remote ? remote.state : null);
            // Normalising an older row can repair an undercount. Upload that repair too.
            const same = remote && remote.state && remote.state.answered === merged.answered &&
              canon(learner.merge(remote.state, null)) === canon(merged);
            if (!same) {
              const put = await call('POST', '/rest/v1/rpc/put_learner', { p_state: merged, p_expected_rev: remote ? remote.rev : 0 }, tk);
              if (put.status < 200 || put.status >= 300) {
                if (put.body && put.body.code === '40001' && attempt < MAX_RETRIES) continue;   // another device wrote first: re-read, re-merge
                if (put.body && put.body.code === '40001') return { ok: false, error: 'conflict' };
                return { ok: false, error: put.status === 401 || put.status === 403 ? 'signed_out' : 'server' };
              }
            }
            write(OWNER_KEY, session() ? session().user.id : null);
            await setLocal(learner.merge(getLocal(), merged));           // keep answers given while the request was in flight
            // A successful POST for an earlier snapshot does not confirm later local answers.
            const current = canon(getLocal()) === canon(merged);
            const at = current ? clock() : null;
            if (current) write(SYNC_KEY, { at }); else drop(SYNC_KEY);
            return { ok: true, at, pushed: !same };
          }
          return { ok: false, error: 'conflict' };
        } catch (e) { return failed(e); }
      },

      /** Delete the synced copy on the server (local progress stays). */
      async deleteRemote() {
        if (!ok) return { ok: false, error: 'not_configured' };
        try {
          const tk = await token(); if (!tk) return { ok: false, error: 'signed_out' };
          const r = await call('POST', '/rest/v1/rpc/delete_learner', {}, tk);
          if (r.status >= 200 && r.status < 300) { drop(SYNC_KEY); return { ok: true }; }
          return { ok: false, error: r.status === 401 || r.status === 403 ? 'signed_out' : 'server' };
        } catch (e) { return failed(e); }
      },

      /** Everything stored about this account, as one JSON document (account_export()). */
      async exportAccount() {
        if (!ok) return { ok: false, error: 'not_configured' };
        try {
          const tk = await token(); if (!tk) return { ok: false, error: 'signed_out' };
          const r = await call('POST', '/rest/v1/rpc/account_export', {}, tk);
          if (r.status >= 200 && r.status < 300) return { ok: true, data: r.body };
          return { ok: false, error: r.status === 401 || r.status === 403 ? 'signed_out' : 'server' };
        } catch (e) { return failed(e); }
      },

      /**
       * Permanently deletes the account: every row it owns, then the account itself (account_delete()).
       * On success the local session is dropped — there is nothing left on the server to be signed in to.
       * Local progress in this browser is untouched; it was never the account's to take with it.
       */
      async deleteAccount() {
        if (!ok) return { ok: false, error: 'not_configured' };
        try {
          const tk = await token(); if (!tk) return { ok: false, error: 'signed_out' };
          const r = await call('POST', '/rest/v1/rpc/account_delete', {}, tk);
          if (r.status >= 200 && r.status < 300) { drop(AUTH_KEY); drop(SYNC_KEY); drop(OWNER_KEY); return { ok: true }; }
          if (r.status === 401 || r.status === 403) return { ok: false, error: 'signed_out' };
          const code = String((r.body && r.body.code) || '');
          if (code === '55000') return { ok: false, error: 'owns_school' };
          return { ok: false, error: 'server' };
        } catch (e) { return failed(e); }
      }
    };
  }

  const api = { create, validConfig, AUTH_KEY, SYNC_KEY };
  if (typeof module !== 'undefined' && module.exports) module.exports = api; else root.DSSyncLib = api;
})(typeof window !== 'undefined' ? window : globalThis);
