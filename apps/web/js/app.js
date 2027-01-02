/* DriveSim – game flow, scoring, progress (localStorage), settings + language picker. */
(function () {
  'use strict';
  const D = window.DS, B = window.Board, I = window.I18N, X = window.DSExam, PR = window.DSPractice, RM = window.DSRoadmap, AC = window.DSAccount, ST = window.DSStart, SC = window.DSSchool, CH = window.DSChat;
  const app = document.getElementById('app');
  // Keep the shell's bilingual retry if a required script could not load.
  if (!D || !B || !I || !X || !PR || !RM || !AC || !ST || !SC || !CH ||
      !window.DSSyncLib || !window.DSTheme || !window.DSFigures) {
    document.getElementById('settingsBtn').disabled = true;
    document.getElementById('retry').addEventListener('click', e => { e.preventDefault(); location.reload(); });
    return;
  }
  const KEY = 'drivesim.v1';

  // If a key becomes unwritable, keep its latest value for this visit. Never replace
  // a newer disk copy from another tab with a stale in-memory fallback.
  const memory = new Map();
  let disk;
  try { disk = window.localStorage; } catch (e) { disk = null; }
  const warning = document.createElement('p');
  warning.setAttribute('role', 'alert');
  warning.dataset.storageWarning = '';
  warning.hidden = !!disk;
  warning.style.cssText = 'width:fit-content;max-width:100%;margin:12px auto 0;padding:0 16px';
  app.before(warning);

  // Chromium can grant the lock before another tab sees the previous write.
  // Acknowledge actual storage events across tabs. Where BroadcastChannel
  // is unavailable, use transient storage events for the same receipts.
  const peers = new Set(), receipts = new Map();
  const tab = Math.random().toString(36);
  const channelKey = 'drivesim.progress';
  let channel;
  try { channel = new BroadcastChannel(channelKey); } catch (e) { /* use storage */ }

  function post(data) {
    if (channel) { channel.postMessage(data); return; }
    if (!disk) return;
    try {
      disk.setItem(channelKey, JSON.stringify(data));
      disk.removeItem(channelKey);
    } catch (e) { /* a missing receipt times out */ }
  }
  function receive(data) {
    if (!data || !data.tab || data.tab === tab) return;
    if (data.left) { peers.delete(data.tab); return; }
    peers.add(data.tab);
    if (data.hello) post({ tab });
    if (receipts.has(data.key)) receipts.get(data.key)(data);
  }
  if (channel) channel.onmessage = e => receive(e.data);
  window.addEventListener('pageshow', () => post({ tab, hello: true }));
  window.addEventListener('pagehide', () => post({ tab, left: true }));
  window.addEventListener('storage', e => {
    if (!channel && e.key === channelKey && e.newValue) {
      try { receive(JSON.parse(e.newValue)); } catch (err) { /* invalid receipt */ }
    }
    if (e.key === KEY || e.key === 'drivesim.learner.v1' || e.key === 'drivesim.exam.v2') {
      post({ tab, key: e.key, value: e.newValue });
    }
  });

  function waitForReaders(key, value) {
    const waiting = new Set(peers);
    return new Promise(resolve => {
      function done() { clearTimeout(timer); receipts.delete(key); resolve(); }
      // A suspended or closed tab must never block study.
      const timer = setTimeout(() => { waiting.forEach(id => peers.delete(id)); done(); }, 200);
      receipts.set(key, data => {
        if (data.value === value) waiting.delete(data.tab);
        if (!waiting.size) done();
      });
    });
  }

  // Only changes without a journal need a last attempt as the page closes.
  const queued = new Set();
  window.addEventListener('pagehide', () => { for (const make of queued) make(); });

  const storage = {
    async lock(key, work) {
      let entered = false;
      try {
        if (disk && navigator.locks) return await navigator.locks.request(key, () => {
          entered = true;
          return work();
        });
      } catch (e) { if (entered) throw e; } // Lock access denied. Never replay a mutation.
      return work();
    },
    // `kept`: the change is already saved on its own and is made at the next start, so a closing page must leave it alone.
    async update(key, change, kept) {
      let made = false, result;
      const write = () => {
        if (!made) { made = true; queued.delete(write); result = change(); }
        return result;
      };
      if (!kept) queued.add(write);
      return this.lock(key, async () => {
        const before = this.getItem(key);
        const result = write();
        const after = this.getItem(key);
        if (peers.size && before !== after && !memory.has(key)) await waitForReaders(key, after);
        return result;
      });
    },
    id() { return window.crypto?.randomUUID?.() || Date.now() + '-' + Math.random(); },
    journal(key, op) {
      const id = key + '.pending.' + this.id();
      return this.writeDisk(id, JSON.stringify(op)) ? id : null;
    },
    updateCredits(key, op, apply) {
      const kept = !op || !!this.journal(key, op);
      return this.update(key, () => {
        const pending = kept ? this.pending(key) : [{ op }];
        if (pending.length) this.commit(key, apply(pending), pending);
      }, kept);
    },
    pending(key) {
      return this.keys(key + '.pending.').map(id => {
        try { return { id, op: JSON.parse(this.getItem(id)) }; } catch (e) { return null; }
      }).filter(entry => entry?.op).sort((a, b) => a.op.at - b.op.at);
    },
    commit(key, record, pending) {
      if (this.setItem(key, JSON.stringify(record))) {
        for (const entry of pending) if (entry.id) this.writeDisk(entry.id, null);
      }
    },
    // One receipt per round, including its choices in order. Keep them local across learner syncs.
    rounds(record) {
      return Array.isArray(record?.rounds) ? record.rounds.filter(r => r && Array.isArray(r.choices)).slice(-32) : [];
    },
    credit(rounds, op) {
      let row = rounds.find(r => r.id === op.roundId);
      if (!row) {
        if (op.finish) return false;
        row = { id: op.roundId, choices: [] };
        rounds.push(row);
        if (rounds.length > 32) rounds.shift();
      }
      if (row.done || row.choices[op.i]) return false;
      if (op.finish) {
        if (row.choices.length !== op.i) return false;
        row.done = true;
      } else row.choices[op.i] = { item: op.item, option: op.option };
      return true;
    },
    keys(prefix) {
      try { return disk ? Object.keys(disk).filter(k => k.startsWith(prefix)) : []; }
      catch (e) { warning.hidden = false; return []; }
    },
    getItem(key) {
      if (!memory.has(key) && disk) {
        try { return disk.getItem(key); } catch (e) { warning.hidden = false; memory.set(key, null); }
      }
      return memory.get(key) || null;
    },
    writeDisk(key, value) {
      if (disk) {
        try {
          if (value === null) disk.removeItem(key); else disk.setItem(key, value);
          return true;
        } catch (e) { warning.hidden = false; }
      }
      return false;
    },
    setItem(key, value) {
      if (!memory.has(key) && this.writeDisk(key, value)) return true;
      memory.set(key, value);
      return false;
    },
    removeItem(key, ownsDisk) {
      // A quota failure may leave both a visit-only copy and an older disk copy.
      if (ownsDisk && memory.has(key) && disk) {
        try {
          if (ownsDisk(disk.getItem(key))) disk.removeItem(key);
          memory.delete(key);
        } catch (e) { warning.hidden = false; memory.set(key, null); }
      } else this.setItem(key, null);
    }
  };

  /* ---------- state ---------- */
  function load() {
    let saved;
    try { saved = JSON.parse(storage.getItem(KEY)); } catch (e) { /* invalid JSON */ }
    const p = Object.assign({ xp: 0, bestStreak: 0, best: {}, topics: {} }, saved);
    const count = n => Number.isSafeInteger(n) && n >= 0;
    const map = value => value && typeof value === 'object' && !Array.isArray(value);
    if (!count(p.xp)) p.xp = 0;
    if (!count(p.bestStreak)) p.bestStreak = 0;
    if (!map(p.best)) p.best = {};
    for (const k of Object.keys(p.best)) if (!count(p.best[k])) delete p.best[k];
    if (!map(p.topics)) p.topics = {};
    for (const [k, row] of Object.entries(p.topics)) {
      if (!row || !count(row.t) || !count(row.c) || row.c > row.t) delete p.topics[k];
    }
    if (p.exams !== undefined) {
      p.exams = Array.isArray(p.exams) ? p.exams.filter(h => h && count(h.at) && h.at <= 8640000000000000 &&
        count(h.correct) && count(h.total) && h.total > 0 && h.correct <= h.total && typeof h.pass === 'boolean').slice(-20) : [];
    }
    // Migrate old browser-scored bests before the first paint. Only server-marked exams count.
    if (!p.bestExamVerified) {
      const scores = (p.exams || []).filter(h => h.verified === true).map(h => h.correct);
      if (scores.length) p.best.exam = Math.max(...scores); else delete p.best.exam;
      p.bestExamVerified = true;
    }
    return p;
  }
  let prog = load();
  function save(change) {
    return storage.update(KEY, () => {
      prog = load();
      change(prog);
      storage.setItem(KEY, JSON.stringify(prog));
    });
  }
  function saveCredit(op) {
    return storage.updateCredits(KEY, op, pending => {
      prog = load();
      prog.rounds = storage.rounds(prog);
      for (const { op } of pending) {
        if (!storage.credit(prog.rounds, op)) continue;
        if (op.finish) {
          prog.xp += op.score;
          prog.best[op.mode] = Math.max(prog.best[op.mode] || 0, op.score);
          prog.bestStreak = Math.max(prog.bestStreak, op.bestStreak);
        } else {
          const tp = prog.topics[op.topic] || (prog.topics[op.topic] = { c: 0, t: 0 });
          tp.t++; if (op.ok) tp.c++;
        }
      }
      return prog;
    });
  }
  const startLang = I.detect(prog.lang, navigator.languages || [navigator.language]);   // saved choice → browser language → Swedish
  let lang = I.needsPack(startLang) ? 'en' : startLang;   // English until the language pack is here (or for good, if it never comes)
  let inSettings = false;
  let inTeacher = false;      // the teacher view, reached from settings; a separate screen, not a card
  let area = null;               // 'exam' (js/exam.js) | 'weak' | 'blitz' (js/practice.js) while one of those areas is showing
  let run = null;       // current round
  let board = null;     // current board controller
  // The simplified landing is the default. Deep links to a study section also work on GitHub Pages.
  const dashboardViews = ['home', 'theory', 'simulator', 'stats'];
  const requestedView = new URLSearchParams(location.search).get('view');
  let dashboardView = dashboardViews.includes(requestedView) ? requestedView : 'home';
  const desktopNav = document.getElementById('desktopNav');
  const mobileNav = document.getElementById('mobileNav');

  function setDashboardScreen(visible) {
    document.body.dataset.dashboardView = visible ? dashboardView : 'inner';
    for (const [nav, mobile] of [[desktopNav, false], [mobileNav, true]]) {
      nav.hidden = !visible;
      if (visible) {
        nav.setAttribute('aria-label', t(D.UI.dashboard.nav));
        nav.innerHTML = ST.navigation(dashboardView, mobile);
      }
    }
    const name = AC.displayName();
    document.querySelector('.dashboard-avatar').textContent = (Array.from(String(name || '').trim())[0] || 'D').toUpperCase();
  }

  function goDashboard(view) {
    if (view === 'profile') { pushPage(null); settings(null); return; }
    if (!dashboardViews.includes(view)) return;
    dashboardView = view;
    const url = new URL(location.href);
    url.searchParams.set('view', view);
    try { history.replaceState(history.state, '', url); } catch (e) { /* file:// may refuse */ }
    home();
    window.scrollTo(0, 0);
    // Focus the newly rendered view for keyboard and screen-reader navigation.
    const heading = app.querySelector('h2') || app;
    heading.setAttribute('tabindex', '-1');
    heading.focus({ preventScroll: true });
  }

  const SY = window.DSSyncLib.create({ config: window.DS_CONFIG, storage: disk || storage, fetch: (u, i) => window.fetch(u, i), learner: window.DSCore.learner });
  const t = o => I.pick(o, lang);
  const ui = k => t(D.UI[k]);
  const pick = a => a[Math.floor(Math.random() * a.length)];
  const shuffle = a => { a = a.slice(); for (let i = a.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [a[i], a[j]] = [a[j], a[i]]; } return a; };
  const MODES = {
    cross: { n: 10, pool: () => D.SCENARIOS },
    quiz: { n: 10, pool: () => D.QUESTIONS },
    signs: { n: 8, pool: () => D.SIGNS }
  };

  /* ---------- header ---------- */
  function header() {
    warning.textContent = ui('storageWarning');
    roundWarning.textContent = ui('roundWarning');
    document.title = ui('pageTitle');
    document.documentElement.lang = lang;
    document.documentElement.dir = I.dirOf(lang);          // 'rtl' languages flip the layout (the road board stays ltr)
    document.getElementById('sub').textContent = ui('sub');
    document.getElementById('settingsLabel').textContent = ui('settings');
    document.getElementById('settingsBtn').setAttribute('aria-label', ui('settings'));
    document.getElementById('disclaimer').textContent = ui('disclaimer');
  }

  /** Show whatever the player was on (home, a round in progress, or its result). */
  function rerender() {
    inSettings = false; inTeacher = false;
    if (area === 'exam') X.render(); else if (area === 'roadmap') RM.render(); else if (area) PR.render();
    else if (!run) home(); else if (run.done) result(); else show(true);
  }

  /* ---------- settings ---------- */
  /* Settings is a menu of sub-pages rather than one long scroll: it already holds five cards, and a phone
   * app should not ask the reader to scroll past the account to reach the language. One page at a time also
   * means the browser's (and later Android's) back button has somewhere sensible to go — see pushPage. */
  let setPage = null;          // null = the menu; otherwise 'account' | 'school' | 'app'

  /** Each row: which page, its heading, the line under it, and whether the reader can reach it at all. */
  function setMenuRows() {
    const su = k => t(D.UI.settingsUi[k]);
    const signedIn = SY.configured() && SY.signedIn();
    const unread = CH.unreadCount();
    return [
      { page: 'account', title: su('account'), desc: su('descAccount') },
      // The school card and the teacher view both need an account: without one there is nothing to share.
      signedIn ? { page: 'school', title: t(D.UI.school.title), desc: su('descSchool') } : null,
      signedIn ? { page: 'chat', title: t(D.UI.chat.title) + (unread ? ` (${unread})` : ''), desc: su('descChat') } : null,
      signedIn ? { act: 'teacher', title: t(D.UI.teacher.title), desc: su('descTeacher') } : null,
      { page: 'app', title: su('appSec'), desc: su('descApp') },
      { page: 'about', title: t(D.UI.start.aboutTitle), desc: su('descAbout') }
    ].filter(Boolean);
  }

  function setMenuHtml() {
    const rows = setMenuRows().map(r => `<button class="setrow" ${r.page ? `data-setpage="${r.page}"` : `data-act="${r.act}"`}>
        <span class="setrow-icon" aria-hidden="true">${ST.settingsIcon(r.page || r.act)}</span>
        <span class="srtxt"><b>${r.title}</b><small>${r.desc}</small></span>
        <span class="srgo" aria-hidden="true">→</span>
      </button>`).join('');
    return `<section class="settings">
      <div class="setbar">
        <button class="ghost" data-act="back-settings">${arrow()} ${ui('back_settings')}</button>
        <h2 tabindex="-1" id="sethead">${ui('settings')}</h2>
      </div>
      <nav class="setmenu" aria-labelledby="sethead">${rows}</nav>
    </section>`;
  }

  /** The body of one sub-page. The cards themselves are unchanged; only where they live has moved. */
  function setPageHtml(page) {
    const su = k => t(D.UI.settingsUi[k]);
    const theme = window.DSTheme;
    let title = '', body = '';

    if (page === 'account') { title = su('account'); body = AC.html(); }

    else if (page === 'school') { title = t(D.UI.school.title); body = SC.learnerHtml(); }

    else if (page === 'chat') { title = t(D.UI.chat.title); body = CH.learnerHtml(); }

    else if (page === 'app') {
      title = su('appSec');
      body = `<section class="setcard" aria-labelledby="themehead">
        <h3 id="themehead">${t(D.UI.theme.title)}</h3>
        <p class="hint">${t(D.UI.theme.hint)}</p>
        <div class="segmented" role="radiogroup" aria-labelledby="themehead">
          ${theme.MODES.map(m => `<button type="button" role="radio" aria-checked="${theme.get() === m}" data-theme-set="${m}">${t(D.UI.theme[m])}</button>`).join('')}
        </div>
      </section>
      <section class="setcard" aria-labelledby="langhead">
        <h3 id="langhead">${ui('language')}</h3>
        <p class="hint">${ui('languageHint')}</p>
        <div class="langlist" role="radiogroup" aria-labelledby="langhead">
          ${I.LANGUAGES.map(l => {
            const on = l.code === lang, can = I.isAvailable(l.code);
            return `<button type="button" class="langopt" role="radio" aria-checked="${on}" data-lang="${l.code}"${can ? '' : ' disabled'}>
              <span><span lang="${l.code}" dir="${l.dir}">${l.name}</span>${l.code !== 'en' && l.code !== lang ? ` <small lang="en">· ${l.english}</small>` : ''}</span>
              ${on ? `<span class="tick">✓ ${ui('selected')}</span>` : (can ? '' : `<small>${ui('comingSoon')}</small>`)}
              ${I.isDraft(l.code) ? `<small data-draft>${ui('draftLanguage')}</small>` : ''}
            </button>`;
          }).join('')}
        </div>
        <p class="hint" role="status" data-lang-status></p>
      </section>`;
    }

    else if (page === 'about') { title = t(D.UI.start.aboutTitle); body = ST.aboutHtml(); }

    return `<section class="settings">
      <div class="setbar">
        <button class="ghost" data-act="back-menu">${arrow()} ${su('back')}</button>
        <h2 tabindex="-1" id="sethead">${title}</h2>
      </div>
      ${body}
    </section>`;
  }

  /** @param page null for the menu, or a sub-page name. @param focusCode a language button to land on. */
  function settings(page, focusCode) {
    inSettings = true; inTeacher = false; setPage = page || null;
    setDashboardScreen(false);
    if (board) { board.destroy(); board = null; }          // a round in progress is kept; "back" resumes it
    app.innerHTML = setPage ? setPageHtml(setPage) : setMenuHtml();
    // Keep the keyboard where the user was: on the language just chosen, otherwise nowhere that Enter would fire.
    const f = focusCode ? app.querySelector(`[data-lang="${focusCode}"]`) : document.getElementById('sethead');
    if (f) f.focus();
    if (setPage === 'school') SC.refreshLearner(false);     // fetches once, then redraws
    if (setPage === 'chat') CH.refreshThread();              // fetches org links + thread once, then redraws
    if (setPage === null) CH.refreshMenu();                   // unread count for the menu row's badge
    CH.paintBodies();                                         // message bodies are painted, never interpolated
  }

  /* One history entry per level inside settings, so the back gesture walks up instead of leaving the app.
   * Only our own entries are acted on: the sign-in link does its own replaceState at boot, and the game
   * screens push nothing, so a popstate without this marker is somebody else's and is left alone. */
  function pushPage(page) {
    try { history.pushState({ ds: 'set', page: page || null }, ''); } catch (e) { /* file:// etc. */ }
  }
  /* Every "back" inside settings goes through history, so the button and the back gesture cannot disagree:
   * one of them moving the view without moving the stack is what leaves a step that appears to do nothing.
   * `want` is the state we expect to be on top; if it is not there (pushState was refused, or the reader
   * arrived some other way) we render directly rather than navigating off the page. */
  function goBack(want, fallback) {
    const st = history.state;
    if (st && st.ds === 'set' && (want === 'any' || (want === 'page' ? !!st.page : !st.page))) history.back();
    else fallback();
  }
  window.addEventListener('popstate', e => {
    const st = e.state;
    if (!st || st.ds !== 'set') { if (inSettings || inTeacher) rerender(); return; }
    if (st.page) settings(st.page); else settings(null);
  });

  /** The teacher view. Nothing here is a permission check: the database decides every call. */
  function teacherView() {
    inSettings = false; inTeacher = true; setPage = null;
    setDashboardScreen(false);
    if (board) { board.destroy(); board = null; }
    app.innerHTML = SC.teacherHtml();
    const h = document.getElementById('sethead');
    if (h) h.focus();
    CH.paintBodies();   // no-op unless the detail panel embeds a learner's thread
  }

  /** Pull → merge → push the learner model. Never blocks the app; safe to call when signed out or offline. */
  let syncing = null, syncAgain = false;
  function syncNow() {
    if (!SY.configured() || !SY.signedIn()) return Promise.resolve({ ok: false, error: SY.configured() ? 'signed_out' : 'not_configured' });
    if (syncing) { syncAgain = true; return syncing; }
    syncing = drainSync();
    return syncing;
  }
  async function drainSync() {
    const before = JSON.stringify(PR.getLearner());
    try {
      let result;
      do {
        syncAgain = false;
        result = await SY.sync(PR.getLearner, PR.setLearner);
      } while (syncAgain && SY.signedIn());
      if (!area && !run && !inSettings && !inTeacher) {
        if (before !== JSON.stringify(PR.getLearner())) home();
        else {
          const label = app.querySelector('[data-sync-label]');
          if (label) label.textContent = ST.syncLabel();
        }
      }
      return result;
    } finally { syncing = null; }
  }
  /** Remove the previous person's practice from this browser, then start over as the signed-in account (the start-up
   *  sync fetches its own progress). Keeps the session, whose progress this now is, and the choice of theme. */
  function clearProgress() {
    const keep = ['drivesim.auth.v1', 'drivesim.owner.v1', 'drivesim.theme.v1', 'drivesim.profile.v1'];
    const wipe = () => [window.localStorage, window.sessionStorage].forEach(s => {
      Object.keys(s).filter(k => k.startsWith('drivesim.') && !keep.includes(k)).forEach(k => s.removeItem(k));
    }) || window.localStorage.setItem(KEY, JSON.stringify({ lang: load().lang || lang }));
    try { wipe(); } catch (e) { return; }              // storage blocked: there was nothing stored to clear
    window.addEventListener('pagehide', wipe);         // after the save-on-close handlers, which were added earlier
    location.reload();
  }

  /** Back/forward arrow that mirrors in right-to-left languages. */
  const arrow = () => '<span class="arrow" aria-hidden="true">←</span>';

  function chooseLanguage(code) {
    if (!I.isAvailable(code)) return;
    wantedLang = code;
    if (code === lang) return;
    loadLanguage(code).then(() => {
      if (wantedLang !== code) return;               // another language was chosen while this one was loading
      lang = code; save(p => { p.lang = code; }); header();
      if (inSettings && setPage === 'app') settings('app', code); else if (inSettings) settings(setPage); else if (!area && !run && !inTeacher) home();
    }, () => {
      const note = app.querySelector('[data-lang-status]');
      if (note && wantedLang === code) note.textContent = ui('languageFailed');
    });
  }
  let wantedLang = startLang;
  const packs = {};
  /** Fetch a language pack once, as a plain script (works from file:// and under the page's CSP). Swedish and English
   *  are built in, so they resolve at once. The ?v= tag is index.html's own, which covers the packs too. */
  function loadLanguage(code) {
    if (!I.needsPack(code)) return { then: done => done() };
    return packs[code] || (packs[code] = new Promise((done, fail) => {
      const s = document.createElement('script');
      const v = (document.querySelector('script[src*="js/app.js"]').getAttribute('src').split('?')[1]);
      s.src = `js/lang/${code}.js${v ? '?' + v : ''}`;
      s.onload = () => {
        const pack = (window.DSLang || {})[code];
        if (!pack) { delete packs[code]; fail(new Error('empty language pack')); return; }
        I.install(code, pack, I.groups(D, window.DSBank));
        done();
      };
      s.onerror = () => { delete packs[code]; s.remove(); fail(new Error('language pack did not load')); };
      document.head.appendChild(s);
    }));
  }
  document.getElementById('settingsBtn').addEventListener('click', () => { if (!inSettings) { pushPage(null); settings(null); } });

  /** Leave Provläge / Svagpunktsträning / Blixtprov / the roadmap (stops Provläge's and Blixtprov's clocks). */
  function leaveArea() {
    if (area === 'exam') X.leave(); else if (area === 'roadmap') RM.leave(); else if (area) PR.leave();
    area = null;
    roundWarning.hidden = true;
  }

  /* ---------- a round survives a reload ---------- */
  const ROUND = 'drivesim.round.v1', BACKUP = ROUND + '.backup.';
  const backup = BACKUP + storage.id();
  const roundWarning = document.createElement('p');
  roundWarning.setAttribute('role', 'alert');
  roundWarning.style.cssText = warning.style.cssText;
  roundWarning.hidden = true;
  app.before(roundWarning);

  function keepRound(probe) {
    let round = null;
    if (area === 'weak' || area === 'blitz') round = PR.snapshot();
    else if (area === 'roadmap') round = RM.snapshot();
    else if (run && !run.done) round = { ...run, items: run.items.map(x => ({ id: x.id, order: x._order, opts: x._opts })) };
    const raw = JSON.stringify({ area, round });
    roundWarning.hidden = true;
    try {
      if (round) sessionStorage.setItem(ROUND, raw);
      if (!round || probe === true) sessionStorage.removeItem(ROUND);
      if (storage.getItem(backup)) storage.writeDisk(backup, null);
    } catch (e) {
      if (!round) return;
      // Never leave an earlier, unanswered question behind. Only this tab knows the backup key.
      try {
        sessionStorage.removeItem(ROUND);
        sessionStorage.setItem(ROUND, JSON.stringify(backup));
        if ((storage.getItem(backup) || storage.keys(BACKUP).length < 16) && storage.writeDisk(backup, raw)) return;
        sessionStorage.removeItem(ROUND);
      } catch (err) { /* not even room for a pointer */ }
      roundWarning.hidden = false;
    }
  }

  function validOptions(mode, k, item, byId, shown) {
    if (mode === 'cross') return k.order === undefined && k.opts === undefined;
    const quiz = mode === 'quiz', list = quiz ? k.order : k.opts;
    if ((quiz ? k.opts : k.order) !== undefined) return false;
    if (!shown && list === undefined) return true;
    if (!Array.isArray(list) || new Set(list).size !== list.length) return false;
    if (quiz) return list.length === item.opts.length && list.every(n => Number.isInteger(n) && n >= 0 && n < list.length);
    return list.length === 4 && list.includes(item.id) && list.every(id => byId.has(id));
  }

  function restoreRun(s) {
    if (!Object.keys(MODES).includes(s.mode) || !Array.isArray(s.items) || !s.items[s.i] ||
        typeof s.answered !== 'boolean' || (!s.answered && s.chosen !== null)) return false;
    const m = MODES[s.mode];
    if (s.items.length !== m.n || new Set(s.items.map(x => x?.id)).size !== m.n) return false;
    const byId = new Map(m.pool().map(x => [x.id, x]));
    const row = storage.rounds(load()).find(r => r.id === s.roundId);
    const choices = row?.choices || [];
    if (row?.done || choices.length !== s.i + Number(s.answered)) return false;
    const restored = newRun(s.mode, [], s.roundId);
    for (const [i, k] of s.items.entries()) {
      const item = byId.get(k?.id);
      if (!item || !validOptions(s.mode, k, item, byId, i <= s.i)) return false;
      if (i < choices.length) {
        const pick = choices[i]?.option;
        const options = s.mode === 'cross' ? item.cars.concat(item.peds || []).map(x => x.id) : k.order || k.opts;
        if (choices[i]?.item !== item.id || !options.includes(pick) || (i === s.i && pick !== s.chosen)) return false;
        const correct = s.mode === 'quiz' ? item.correct : s.mode === 'signs' ? item.id : item.answer;
        score(restored, pick === correct, item.topic);
      }
      restored.items.push({ ...item, _order: k.order, _opts: k.opts });
    }
    if (['score', 'correct', 'streak', 'bestStreak'].some(key => restored[key] !== s[key]) ||
        JSON.stringify(restored.missed) !== JSON.stringify(s.missed)) return false;
    run = { ...restored, i: s.i, answered: s.answered, chosen: s.chosen };
    return true;
  }

  function resumeRound() {
    let kept;
    try {
      const raw = sessionStorage.getItem(ROUND);
      sessionStorage.removeItem(ROUND);
      kept = JSON.parse(raw);
      if (typeof kept === 'string' && kept.startsWith(BACKUP)) {
        const backup = storage.getItem(kept);
        storage.writeDisk(kept, null);
        kept = JSON.parse(backup);
      }
    } catch (e) { return false; }
    const s = kept?.round;
    if (!s || s.done !== false || !Number.isInteger(s.i) || s.i < 0 || typeof s.roundId !== 'string' || !s.roundId) return false;
    if (kept.area === null) {
      if (!restoreRun(s)) return false;
    } else {
      if (kept.area === 'roadmap') {
        if (!RM.restore(s)) return false;
      } else if (!['weak', 'blitz'].includes(kept.area) || kept.area !== s.kind || !PR.restore(s)) return false;
      area = kept.area;
    }
    setDashboardScreen(false);
    rerender();
    return true;
  }

  /* ---------- home ---------- */
  function home() {
    inSettings = false; inTeacher = false;
    leaveArea();
    if (board) { board.destroy(); board = null; }
    run = null;
    CH.refreshMenu();   // unread count for the messages button; same call settings(null) makes for its own badge
    paintDashboard();
  }

  // A storage event must not end a round or start another unread request.
  window.addEventListener('storage', e => {
    if ((e.key === 'drivesim.learner.v1' || e.key === KEY) && !area && !run && !inSettings && !inTeacher) {
      paintDashboard();
    }
  });

  function paintDashboard() {
    prog = load();
    const learner = PR.getLearner();
    setDashboardScreen(true);
    if (dashboardView === 'home') { app.innerHTML = ST.landing(learner); return; }
    if (dashboardView === 'simulator') { app.innerHTML = ST.simulator(); return; }
    if (dashboardView === 'stats') {
      app.innerHTML = `${ST.sectionHead('stats')}<div class="dash-stats-layout">${ST.top(learner)}${ST.calendar(learner)}${RM.homeStrip(learner)}${ST.bottom(learner)}</div>`;
      return;
    }
    // The full study dashboard is kept intact under Theory, not deleted or crowded onto Home.
    const weak = Object.entries(prog.topics).filter(([k, v]) => D.TOPICS[k] && v.t >= 3)
      .map(([k, v]) => [k, v.c / v.t]).filter(([, p]) => p < 0.8).sort((a, b) => a[1] - b[1]).slice(0, 3);
    app.innerHTML = `
      ${ST.sectionHead('theory')}
      <div class="dash-study-layout">
      <div class="dash-study-modes">
      ${RM.continueCard(learner)}
      <section class="modes" aria-label="${t(D.UI.dashboard.theory)}">
        ${Object.keys(D.UI.modes).map(k => {
          const m = D.UI.modes[k], best = prog.best[k], due = k === 'weak' ? PR.dueNow() : 0;
          // Once there is data, the weak-spot card says which area is weakest - more use than a fixed blurb.
          const weak = k === 'weak' ? ST.weakestArea(learner) : null;
          const sub = weak ? `${t(D.UI.start.weakest)}: ${weak.label} ${weak.pct}%` : t(m.desc);
          return `<button class="mode" data-mode="${k}">
            <span class="icon" aria-hidden="true">${ST.icon(m.icon)}</span>
            <span class="mtxt"><strong>${t(m.name)}</strong><small>${sub}</small></span>
            <span class="mbest${due > 0 || best !== undefined ? '' : ' mbest-plain'}">${due > 0 ? due + ' ' + t(D.UI.pr.dueBadge) : best !== undefined ? ui('best') + ' ' + best : ui('play') + ' <span class="arrow-fwd" aria-hidden="true">→</span>'}</span>
          </button>`;
        }).join('')}
      </section>
      <p class="tag">${ui('tag')}</p>
      ${weak.length ? `<section class="weak"><h3>${ui('weak')}</h3><ul>${weak.map(([k, p]) => `<li><span>${t(D.TOPICS[k])}</span><b>${Math.round(p * 100)}%</b></li>`).join('')}</ul></section>` : ''}
      <p class="hint keyshint">${ui('keys')}</p>
      </div>
      <aside class="dash-study-summary">
        ${ST.top(learner)}
        ${RM.homeStrip(learner)}
        ${ST.bottom(learner)}
      </aside>
      </div>`;
  }

  /* ---------- run flow ---------- */
  function newRun(mode, items, roundId) {
    return { roundId, mode, items, i: 0, score: 0, correct: 0, streak: 0, bestStreak: 0, answered: false, missed: [], done: false, chosen: null };
  }

  function start(mode) {
    inSettings = false;
    setDashboardScreen(false);
    leaveArea();
    const m = MODES[mode];
    const items = shuffle(m.pool()).slice(0, m.n).map(item => ({ ...item }));
    run = newRun(mode, items, storage.id());
    keepRound(true);
    openQuestion();
  }

  function frame(inner) {
    const pct = (run.i / run.items.length) * 100;
    return `<section class="run">
      <div class="runbar">
        <button class="ghost" data-act="home">${arrow()} ${ui('menu')}</button>
        <div class="prog" role="progressbar" aria-labelledby="roundQuestion" aria-valuemin="0" aria-valuemax="${run.items.length}" aria-valuenow="${run.i}"><i style="width:${pct}%"></i></div>
        <div class="stats"><b>${run.score}</b> ${ui('pts')} · <span class="streakicon">${ST.icon('flame')}</span>${run.streak}</div>
      </div>${inner}</section>`;
  }

  function show(keepAnswer) {
    if (board) { board.destroy(); board = null; }
    const keep = keepAnswer && run.answered;
    const item = run.items[run.i];
    if (run.mode === 'cross') showScenario(item, keep);
    else if (run.mode === 'quiz') showQuiz(item, keep);
    else showSign(item, keep);
    if (!run.answered) fitScreen();   // after answering, feedback() fits it
  }

  /* ----- Intersection Challenge ----- */
  function actorLabel(id, kind) {
    if (id === 'YOU') return ui('you');
    if (D.UI.actorKind[kind]) return t(D.UI.actorKind[kind]);
    return ui('car') + ' ' + id;
  }
  function legendFor(s) {
    const kinds = new Set(Object.values(s.signs || {}));
    const parts = [];
    ['main', 'yield', 'stop'].forEach(k => { if (kinds.has(k)) parts.push(t(D.UI.legend[k])); });
    if (s.lights) parts.push(t(D.UI.legend.light));
    // "No signs: the right-hand rule" is only true where nothing else decides who goes first.
    const other = s.zebra || s.police || s.type === 'round' || (s.cars || []).some(c => c.kind);
    if (!parts.length && !other) parts.push(t(D.UI.legend.none));
    return parts.join(' · ');
  }
  function showScenario(s, keep) {
    app.innerHTML = frame(`
      <div class="cols">
        <div class="board-wrap"><div id="board"></div><p class="legend">${legendFor(s)}</p></div>
        <div class="panel">
          <p class="qnum" id="roundQuestion">${ui('scenario')} ${run.i + 1}/${run.items.length}</p>
          <h2>${ui('whoFirst')}</h2>
          <div class="choices" id="choices"></div>
          <div id="fb"></div>
        </div>
      </div>`);
    board = B.render(document.getElementById('board'), s, { youLabel: t(D.UI.youShort), alt: ui('boardAlt'), actorLabel, onPick: id => answerScenario(id) });
    const ids = ['YOU'].concat(board.ids.filter(i => i !== 'YOU'));
    const box = document.getElementById('choices');
    ids.forEach((id, n) => {
      const b = document.createElement('button');
      b.className = 'choice'; b.dataset.choice = id;
      b.innerHTML = `<span class="dot" style="background:${window.DSFigures.PALETTE.actor[id]}"></span><span class="ctext">${actorLabel(id, board.kinds[id])}</span><kbd aria-hidden="true">${n + 1}</kbd>`;
      b.addEventListener('click', () => answerScenario(id));
      box.appendChild(b);
    });
    if (keep) markScenario(s, run.chosen, false);
  }
  function markScenario(s, chosen, animate) {
    const ok = chosen === s.answer;
    document.querySelectorAll('.choice').forEach(b => {
      b.disabled = true;
      if (b.dataset.choice === s.answer) b.classList.add('ok');
      else if (b.dataset.choice === chosen) b.classList.add('bad');
    });
    board.reveal(s.answer, chosen, s.order);
    feedback(ok, s, true);
    if (animate) board.play(s.order);
  }
  function answerScenario(id) {
    if (!run || run.answered || run.mode !== 'cross') return;
    const s = run.items[run.i];
    run.answered = true; run.chosen = id;
    grade(id === s.answer, s.topic);
    markScenario(s, id, true);
  }

  /* ----- Rule Quiz ----- */
  function showQuiz(q, keep) {
    if (!q._order) q._order = shuffle(q.opts.map((_, i) => i));
    app.innerHTML = frame(`
      <div class="panel solo">
        <p class="qnum" id="roundQuestion">${ui('question')} ${run.i + 1}/${run.items.length} · ${t(D.TOPICS[q.topic])}</p>
        <h2>${t(q.q)}</h2>
        <div class="choices" id="choices"></div>
        <div id="fb"></div>
      </div>`);
    const box = document.getElementById('choices');
    q._order.forEach((oi, n) => {
      const b = document.createElement('button');
      b.className = 'choice'; b.dataset.choice = String(oi);
      b.innerHTML = `<span class="ctext">${t(q.opts[oi])}</span><kbd aria-hidden="true">${n + 1}</kbd>`;
      b.addEventListener('click', () => answerQuiz(oi));
      box.appendChild(b);
    });
    if (keep) markQuiz(q, run.chosen);
  }
  function markQuiz(q, chosen) {
    document.querySelectorAll('.choice').forEach(b => {
      b.disabled = true;
      if (Number(b.dataset.choice) === q.correct) b.classList.add('ok');
      else if (Number(b.dataset.choice) === chosen) b.classList.add('bad');
    });
    feedback(chosen === q.correct, q, false);
  }
  function answerQuiz(oi) {
    if (!run || run.answered || run.mode !== 'quiz') return;
    const q = run.items[run.i];
    run.answered = true; run.chosen = oi;
    grade(oi === q.correct, q.topic);
    markQuiz(q, oi);
  }

  /* ----- Road signs ----- */
  function showSign(sg, keep) {
    if (!sg._opts) {
      const others = shuffle(D.SIGNS.filter(x => x.id !== sg.id)).slice(0, 3);
      sg._opts = shuffle([sg].concat(others)).map(x => x.id);
    }
    app.innerHTML = frame(`
      <div class="cols">
        <div class="board-wrap"><div id="signbox" class="signbox"></div></div>
        <div class="panel">
          <p class="qnum" id="roundQuestion">${ui('sign')} ${run.i + 1}/${run.items.length}</p>
          <h2>${ui('signQ')}</h2>
          <div class="choices" id="choices"></div>
          <div id="fb"></div>
        </div>
      </div>`);
    B.drawSign(document.getElementById('signbox'), sg.id);
    const box = document.getElementById('choices');
    sg._opts.forEach((id, n) => {
      const m = D.SIGNS.find(x => x.id === id);
      const b = document.createElement('button');
      b.className = 'choice'; b.dataset.choice = id;
      b.innerHTML = `<span class="ctext">${t(m.meaning)}</span><kbd aria-hidden="true">${n + 1}</kbd>`;
      b.addEventListener('click', () => answerSign(id));
      box.appendChild(b);
    });
    if (keep) markSign(sg, run.chosen);
  }
  function markSign(sg, chosen) {
    document.querySelectorAll('.choice').forEach(b => {
      b.disabled = true;
      if (b.dataset.choice === sg.id) b.classList.add('ok');
      else if (b.dataset.choice === chosen) b.classList.add('bad');
    });
    feedback(chosen === sg.id, sg, false);
  }
  function answerSign(id) {
    if (!run || run.answered || run.mode !== 'signs') return;
    const sg = run.items[run.i];
    run.answered = true; run.chosen = id;
    grade(id === sg.id, sg.topic);
    markSign(sg, id);
  }

  /* ---------- shared: grading + feedback ---------- */
  function score(round, ok, topic) {
    if (ok) {
      round.streak++; round.bestStreak = Math.max(round.bestStreak, round.streak);
      round.score += 10 + Math.min(round.streak - 1, 5) * 2; round.correct++;
    } else { round.streak = 0; round.missed.push(topic); }
  }
  function grade(ok, topic) {
    score(run, ok, topic);
    saveCredit({ roundId: run.roundId, i: run.i, item: run.items[run.i].id, option: run.chosen, topic, ok, at: Date.now() });
    keepRound();
    const st = app.querySelector('.stats');
    if (st) st.innerHTML = `<b>${run.score}</b> ${ui('pts')} · <span class="streakicon">${ST.icon('flame')}</span>${run.streak}`;
  }
  function feedback(ok, item, canReplay) {
    const last = run.i === run.items.length - 1;
    const idx = Math.floor(Math.random() * 3);
    const msg = (ok ? D.UI.ok : D.UI.bad)[idx];
    document.getElementById('fb').innerHTML = `
      <div class="fb ${ok ? 'ok' : 'bad'}" role="status">
        <h3>${t(msg)}</h3>
        <p>${t(item.exp)}</p>
        <small>${ui('source')}: ${item.src}</small>
        <div class="fbrow">
          ${canReplay ? `<button class="ghost" data-act="replay">${ui('replay')}</button>` : '<span></span>'}
          <button class="primary" data-act="next">${last ? ui('finish') : ui('next')} <span class="arrow-fwd" aria-hidden="true">→</span></button>
        </div>
      </div>`;
    const nb = document.querySelector('[data-act="next"]');
    if (window.innerWidth < 820) { nb.focus({ preventScroll: true }); fitScreen(); }   // fitScreen() does the scrolling
    else B.focusOn(nb, nb.closest('.fb'));
  }

  /* Phones: the picture is as big as the screen allows, and after answering the picture, the answers,
   * the explanation and "Nästa" still fit on one screen (Kirill, 2026-12-15: first "no scrolling", then
   * "I overdid it, make it bigger"). So the picture starts at full width, and only what actually overflows
   * is trimmed: before answering, down to the bottom of the answer buttons; after answering, down to the
   * bottom of the explanation card (its length varies per question). Never below MIN_PX: 150 for a
   * junction, where it stops being readable; 90 for a single sign. If even that is not enough (very short
   * screens) the page scrolls the card into view rather than hiding text. Wide layouts are untouched. */
  const MIN_PX = { board: 150, sign: 90 };
  function fitScreen() {
    if (window.innerWidth >= 820) return;
    const pic = document.querySelector('#board svg, #signbox svg');
    const nb = document.querySelector('[data-act="next"]');
    const last = nb ? (nb.closest('.fb') || nb) : document.getElementById('choices');
    if (!last) return;
    let over = last.getBoundingClientRect().bottom + 8 - window.innerHeight;
    if (pic && over > 0) {
      const w = pic.getBoundingClientRect().width;
      const min = pic.closest('#signbox') ? MIN_PX.sign : MIN_PX.board;
      const to = Math.max(min, Math.floor(w - over));
      if (!nb) pic.style.transition = 'none';      // a new question: no shrink animation
      if (to < w) { pic.style.width = to + 'px'; over -= w - to; }   // square picture: height drops as much
      if (!nb) { void pic.getBoundingClientRect(); pic.style.transition = ''; }
    }
    // After answering the width is still animating, so look again once it has settled (the transition is 0.3 s).
    // The first shrink is a prediction and can be a few pixels short (the card can still be settling too), so a
    // second look trims what is left. Then: if everything fits from the top, be at the top - the page can have
    // been nudged down while the new card was taller than the screen; if it still does not fit (very short
    // screens, picture at its floor), bring the whole card into view.
    if (nb) {
      const settle = tries => setTimeout(() => {
        if (!last.isConnected) return;
        const left = last.getBoundingClientRect().bottom + window.scrollY + 8 - window.innerHeight;
        if (left > 0 && pic && tries > 0) {
          const w = pic.getBoundingClientRect().width;
          const min = pic.closest('#signbox') ? MIN_PX.sign : MIN_PX.board;
          if (w > min) { pic.style.width = Math.max(min, Math.floor(w - left)) + 'px'; settle(tries - 1); return; }
        }
        if (left <= 0) { if (window.scrollY > 0) window.scrollTo({ top: 0, behavior: 'smooth' }); }
        else last.scrollIntoView({ block: 'end', behavior: 'smooth' });
      }, 340);
      settle(1);
    }
  }

  /** A new question starts at the top of the page, with the keyboard on its heading.
   *  Scroll first: fitScreen() measures against the window, so a scrolled page would leave the picture too big. */
  function openQuestion() {
    window.scrollTo(0, 0);
    show();
    B.focusOn(app.querySelector('.panel h2'));
  }

  function next() {
    if (!run || !run.answered) return;
    run.i++; run.answered = false; run.chosen = null;
    if (run.i >= run.items.length) { finish(); return; }
    openQuestion();
  }

  /* ---------- result ---------- */
  async function finish() {
    const current = run;
    current.done = true;
    keepRound();
    await saveCredit({ roundId: current.roundId, i: current.i, finish: true, mode: current.mode,
      score: current.score, bestStreak: current.bestStreak, at: Date.now() });
    if (run === current && !inSettings && !inTeacher) result();
  }
  function result() {
    if (board) { board.destroy(); board = null; }
    const pct = Math.round((run.correct / run.items.length) * 100);
    const rank = D.RANKS.find(r => pct >= r.min);
    const missed = Array.from(new Set(run.missed));
    app.innerHTML = `
      <section class="result">
        <p class="qnum">${ui('result')}</p>
        <div class="ring" style="--p:${pct}"><span>${run.correct}/${run.items.length}</span><small>${ui('correct')}</small></div>
        <h2>${t(rank.t)}</h2>
        <div class="kpis">
          <div><b>+${run.score}</b><small>${ui('earned')}</small></div>
          <div><b>${run.bestStreak}</b><small>${ui('bestStreak')}</small></div>
          <div><b>${ST.xpTotal(PR.getLearner())}</b><small>${ui('xp')}</small></div>
        </div>
        ${missed.length ? `<div class="weak"><h3>${ui('missed')}</h3><ul>${missed.map(k => `<li><span>${t(D.TOPICS[k])}</span></li>`).join('')}</ul></div>` : ''}
        <div class="actions">
          <button class="primary" data-mode="${run.mode}">${ui('again')}</button>
          <button class="ghost" data-act="home">${ui('back')}</button>
        </div>
      </section>`;
  }

  /* ---------- events ---------- */
  document.addEventListener('click', e => {
    const nav = e.target.closest('[data-dashboard]');
    if (nav && !nav.closest('[hidden]')) goDashboard(nav.dataset.dashboard);
  });
  app.addEventListener('click', e => {
    // "Continue" on the start page or the map: straight into the next open level of the roadmap.
    const go = e.target.closest('[data-rmgo]');
    if (go) {
      setDashboardScreen(false);
      if (area !== 'roadmap') { inSettings = false; run = null; leaveArea(); if (board) { board.destroy(); board = null; } area = 'roadmap'; }
      RM.openAt(go.dataset.rmgo);
      return;
    }
    // A stop on Home's piece of the map: make the roadmap the open page, and its own click handler opens the stop.
    if (area !== 'roadmap' && e.target.closest('[data-rmhome] :is([data-rmlevel]:not(:disabled), [data-rmdriveopen], [data-rmrewardopen]:not(:disabled))')) {
      setDashboardScreen(false); inSettings = false; run = null; leaveArea(); if (board) { board.destroy(); board = null; } area = 'roadmap';
      return;
    }
    const m = e.target.closest('[data-mode]');
    if (m && ['exam', 'weak', 'blitz', 'roadmap'].includes(m.dataset.mode)) {
      setDashboardScreen(false);
      inSettings = false; run = null; leaveArea(); if (board) { board.destroy(); board = null; }
      area = m.dataset.mode;
      if (area === 'exam') X.open(); else if (area === 'roadmap') RM.open(); else PR.open(area);
      return;
    }
    if (m) { start(m.dataset.mode); return; }
    const sp = e.target.closest('[data-setpage]');
    if (sp) { pushPage(sp.dataset.setpage); settings(sp.dataset.setpage); return; }
    const l = e.target.closest('[data-lang]');
    if (l) { chooseLanguage(l.dataset.lang); return; }
    const th = e.target.closest('[data-theme-set]');
    if (th) { window.DSTheme.set(th.dataset.themeSet); settings('app'); const f = app.querySelector(`[data-theme-set="${th.dataset.themeSet}"]`); if (f) f.focus(); return; }
    const a = e.target.closest('[data-act]');
    if (!a) return;
    if (a.dataset.act === 'back-settings') {
      if (inTeacher) { inTeacher = false; goBack('page', () => settings(null)); }
      else goBack('none', () => rerender());
    }
    else if (a.dataset.act === 'back-menu') { goBack('page', () => settings(null)); }
    else if (a.dataset.act === 'teacher') { pushPage('teacher'); teacherView(); SC.openTeacher(); }
    else if (a.dataset.act === 'home') home();
    else if (a.dataset.act === 'next') next();
    else if (a.dataset.act === 'replay' && board) { board.reset(); board.play(run.items[run.i].order); }
  });

  document.addEventListener('keydown', e => {
    if (!run || run.done || inSettings || area) return;
    if (e.target.closest && e.target.closest('.actor')) return;       // let the SVG handle Enter/Space
    if (!run.answered && /^[1-9]$/.test(e.key)) {
      const btns = document.querySelectorAll('.choice');
      const b = btns[Number(e.key) - 1];
      if (b) b.click();
    } else if (run.answered && (e.key === 'Enter' || e.key === ' ')) {
      if (e.target.tagName === 'BUTTON') return;                      // button handles its own activation
      e.preventDefault(); next();
    }
  });

  X.init({ storage, load, app, t, ex: k => t(D.UI.ex[k]), save, lang: () => lang, home, inExam: () => area === 'exam', isSettings: () => inSettings || inTeacher, sync: SY, openAccount: () => settings('account') });
  PR.init({ storage, keepRound, markDirty: SY.markDirty, app, t, save, lang: () => lang, home, active: () => area === 'weak' || area === 'blitz', isSettings: () => inSettings || inTeacher, onSessionDone: syncNow });
  RM.init({ storage, keepRound, validRound: PR.validRound, getLearner: PR.getLearner, recordAnswer: PR.recordAnswer, app, t, lang: () => lang, home, active: () => area === 'roadmap', isSettings: () => inSettings || inTeacher, onSessionDone: syncNow });
  AC.init({ app, t, sync: SY, lang: () => lang, inSettings: () => inSettings, redraw: () => { if (inSettings) settings(setPage); }, syncNow, openSettings: () => settings('account'), forget: () => { SC.forget(); CH.forget(); }, clearProgress,
    onProfileChange: () => { SC.forget(); CH.forget(); if (!inSettings && !area && !run) home(); } });
  SC.init({ app, t, sync: SY, lang: () => lang, redraw: () => { if (inTeacher) teacherView(); else if (inSettings) settings(setPage); } });
  // Unlike school.js's redraw, chat's unread count is also shown on the home page now (the messages
  // button in ST.accountStrip), so a background refresh there needs to redraw home too, not just settings.
  CH.init({ app, t, sync: SY, lang: () => lang, redraw: () => { if (inTeacher) teacherView(); else if (inSettings) settings(setPage); else if (!area && !run) home(); } });
  ST.init({ app, t, sync: SY, lang: () => lang, displayName: () => AC.displayName(), xp: () => prog.xp,
            openSettings: page => settings(page || 'account') });
  // Returning from an e-mail sign-in link: the session sits in the URL fragment. Remove it from the address bar first.
  const returnHash = location.hash;
  if (/access_token=|error_code=/.test(returnHash)) history.replaceState(null, '', location.pathname + location.search);
  // Reload restores the dashboard. Its history entry must describe that screen.
  if (history.state?.ds === 'set') {
    try { history.replaceState(null, ''); } catch (e) { /* file:// may refuse */ }
  }
  header();
  // A slow or missing language pack must not keep anyone out: after four seconds the app opens in English.
  const startPack = !I.needsPack(startLang) ? null : Promise.race([
    loadLanguage(startLang).then(() => true, () => false), new Promise(done => setTimeout(done, 4000, false))
  ]).then(ok => { if (ok) { lang = startLang; header(); } });
  Promise.all([startPack, PR.recover(), storage.keys(KEY + '.pending.').length && saveCredit()]).then(() => {
    home();
    resumeRound();
    window.addEventListener('pagehide', () => keepRound());
    document.addEventListener('visibilitychange', () => { if (document.hidden) keepRound(); });
    if (/access_token=|error_code=/.test(returnHash)) AC.handleLink(returnHash); else syncNow();
  });
})();
