/* DriveSim – Provläge (practice theory test) UI.
 * Server-scored (ADR-0013, Kirill 2026-12-18: requires sign-in and a network connection). The server draws the
 * 65 items (exam_start), records every answer as it is given (exam_answer) and computes the score and pass/fail
 * itself (exam_finish); the browser only renders the items from window.DSBank and shows what the server returns.
 * It never scores a Provläge session itself. Note what this does not fix: the bundle still carries every key for
 * practice mode, so a learner can read one in devtools - what it closes is fabricating the score.
 * State survives reloads (localStorage), and a running exam resumes against the same server session. */
(function (root) {
  'use strict';
  if (!root.DSCore || !root.DSBank || !root.DS) return;
  const Core = root.DSCore, Bank = root.DSBank, D = root.DS;
  const KEY = 'drivesim.exam.v2';      // v1 held locally scored exams; those cannot be resumed against a server session
  const OLD_KEY = 'drivesim.exam.v1';
  const BP = Core.PROVLAGE;
  const byId = new Map(Bank.items.map(q => [q.id, q]));

  let ctx = null;          // supplied by app.js: { app, t, ex, load, save, home, isSettings, inExam, lang, sync, openAccount }
  let exam = null;         // { session, itemIds, optionOrder, answers, unsent, flags, i, startedAt, done, endedAt, result, view }
  let busy = null;         // 'starting' | 'finishing' while a request is out
  let message = null;      // an error to show on the intro or the overview
  let sendChain = Promise.resolve();   // serialize flushes so edits to the same question arrive in order
  let tick = null;
  let lastAnnounced = null;
  let screen = 'none';     // 'intro' | 'question' | 'overview' | 'result'
  let pending = null;      // a saved, still-running exam offered on the intro screen

  /* ---------- persistence ---------- */
  function persist() {
    if (exam && !exam.done) ctx.storage.setItem(KEY, JSON.stringify(exam));
    else ctx.storage.removeItem(KEY);
  }
  function restore() {
    try {
      const s = JSON.parse(ctx.storage.getItem(KEY));
      if (!s || typeof s.session !== 'string' || !Array.isArray(s.itemIds) || s.itemIds.length !== BP.total || !s.itemIds.every(id => byId.has(id))) return null;
      if (!Number.isFinite(s.startedAt)) return null;
      // The order is deterministic for this server draw, even if the cached map is damaged.
      s.optionOrder = orderFor(s.session, s.itemIds);
      s.answers = s.answers || {}; s.unsent = s.unsent || {}; s.flags = s.flags || {}; s.i = Math.min(Math.max(0, s.i | 0), s.itemIds.length - 1); s.view = 'question';
      return s;
    } catch (e) { return null; }
  }

  /* ---------- helpers ---------- */
  const L = () => ctx.lang();
  const tx = o => ctx.t(o);
  const E = k => tx(D.UI.ex[k]);
  const area = a => tx(D.UI.ex.areas[a]);
  const secondsLeft = () => Core.secondsLeft(BP, exam.startedAt, Date.now());
  const expired = s => s.closed || s.timeUp || Core.secondsLeft(BP, s.startedAt, Date.now()) <= 0;
  const fmt = s => `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
  const q = () => byId.get(exam.itemIds[exam.i]);
  const answeredCount = () => exam.itemIds.filter(id => exam.answers[id]).length;
  const flaggedCount = () => exam.itemIds.filter(id => exam.flags[id]).length;

  const canAsk = () => !!(ctx.sync && ctx.sync.configured());
  const signedIn = () => canAsk() && ctx.sync.signedIn();
  const errorKey = e => ({ signed_out: 'errSignedOut', network: 'errNetwork', too_many: 'errTooMany', closed: 'errClosed' }[e] || 'errServer');
  const orderFor = (sid, ids) => { const o = {}; ids.forEach(id => { o[id] = Core.shuffle(byId.get(id).options.map(x => x.id), Core.rng(sid + '|' + id)); }); return o; };

  /** Ask the server for a new exam: it draws the items. Nothing is drawn or scored here. */
  async function startNew() {
    if (busy || !signedIn()) { intro(); return; }
    busy = 'starting'; message = null; intro();
    const r = await ctx.sync.rpc('exam_start', { p_blueprint: BP.id });
    busy = null;
    if (!r.ok) { message = errorKey(r.error); if (ctx.inExam() && !ctx.isSettings()) intro(); return; }
    const d = r.data || {}, ids = Array.isArray(d.items) ? d.items : [];
    // the server drew from its copy of the bank; if this page's bundle is older it cannot show every item
    if (!d.session || typeof d.session !== 'string' || new Set(ids).size !== BP.total || ids.length !== BP.total || !ids.every(id => byId.has(id))) { message = 'errBank'; if (ctx.inExam() && !ctx.isSettings()) intro(); return; }
    exam = { session: d.session, itemIds: ids, optionOrder: orderFor(d.session, ids), answers: {}, unsent: {}, flags: {}, i: 0,
             startedAt: Date.now(), done: false, view: 'question' };
    persist(); lastAnnounced = null;
    if (ctx.inExam() && !ctx.isSettings()) question();
  }

  /** Try one answer first (the session may have closed), then drain distinct questions
   * in small batches. Later edits wait for this flush and stay queued until acknowledged. */
  function flush() {
    const current = exam;
    sendChain = sendChain.then(async () => {
      if (exam !== current || current.closed || current.done) return;
      const ids = Object.keys(current.unsent);
      for (let size = 1; ids.length; size = 4) {
        const saved = await Promise.all(ids.splice(0, size).map(async id => {
          const opt = current.unsent[id];
          const r = await ctx.sync.rpc('exam_answer', { p_session: current.session, p_item: id, p_option: opt });
          if (r.ok && current.unsent[id] === opt) delete current.unsent[id];
          if (r.error === 'closed') current.closed = true;
          return r.ok;
        }));
        if (exam !== current) return;
        if (saved.includes(false)) break;
      }
      persist(); showSaveState();
      // The server can close the session before the device clock reaches zero.
      if (current.closed && !busy) setTimeout(() => { if (exam === current && !current.timeUp) finish(true); }, 0);
    });
    return sendChain.then(() => exam === current && Object.keys(current.unsent).length === 0);
  }
  function choose(opt) {
    const id = q().id; exam.answers[id] = opt; exam.unsent[id] = opt; question();
    const b = ctx.app.querySelector('.choice.picked'); if (b) b.focus();
    flush();
  }
  function saveState() { if (!exam) return 'ok'; const n = Object.keys(exam.unsent).length; return n === 0 ? 'ok' : exam.closed ? 'failed' : 'pending'; }
  function showSaveState() {
    const el = document.getElementById('exsave'); if (!el) return;
    const st = saveState(); el.dataset.exsave = st; el.textContent = E(st === 'ok' ? 'saveOk' : st === 'pending' ? 'savePending' : 'saveFailed');
  }

  /* ---------- screens ---------- */
  function intro() {
    stopTick(); screen = 'intro';
    const saved = restore();
    ctx.storage.removeItem(OLD_KEY);
    const hist = (ctx.load().exams || []).filter(h => h.verified === true).slice(-5).reverse();   // only results the server computed
    const small = Bank.items.length < BP.total * 3;
    const ended = saved && expired(saved);
    ctx.app.innerHTML = `<section class="exintro">
      <button class="ghost" data-ex="menu"><span class="arrow" aria-hidden="true">←</span> ${E('toMenu')}</button>
      <h2>🎓 ${E('title')}</h2>
      <ul class="rules">${D.UI.ex.rules.map(r => `<li>${tx(r)}</li>`).join('')}</ul>
      <p class="note">${E('notOfficial')}</p>
      ${small ? `<p class="note">${E('smallBank')}</p>` : ''}
      ${!canAsk() ? `<p class="note" data-exgate="unavailable">${E('unavailable')}</p>`
        : !signedIn() ? `<p class="note" data-exgate="signin">${E('needSignIn')}</p><button class="primary" data-ex="signin">${E('signIn')}</button>`
        : `${root.navigator && root.navigator.onLine === false ? `<p class="note" data-exgate="offline">${E('offline')}</p>` : ''}
          ${message ? `<p class="note" role="alert" data-exerror>${E(message)}</p>` : ''}
          ${busy === 'starting' ? `<p class="muted" data-exbusy>${E('starting')}</p>`
          : saved ? `<div class="resume"><p>${ended ? E('expired') : E('resumeInfo') + ' ' + E('timeLeft') + ': ' + fmt(Core.secondsLeft(BP, saved.startedAt, Date.now()))}</p>
            <button class="primary" data-ex="resume">${E(ended ? 'finish' : 'resume')}</button>
            <button class="ghost" data-ex="new">${E('startNew')}</button></div>`
          : `<button class="primary" data-ex="new">${E('start')}</button>`}`}
      ${hist.length ? `<section class="exhist"><h3>${E('history')}</h3><ul>${hist.map(h => `<li><span>${new Date(h.at).toLocaleDateString(L())}</span><b>${h.correct}/${h.total}</b><span class="${h.pass ? 'pass' : 'fail'}">${h.pass ? E('passedShort') : E('failedShort')}</span></li>`).join('')}</ul></section>` : ''}
    </section>`;
    pending = saved; exam = null;
  }

  function question() {
    screen = 'question'; exam.view = 'question';
    const item = q(), order = exam.optionOrder[item.id], chosen = exam.answers[item.id], flagged = !!exam.flags[item.id];
    const optText = id => item.options.find(o => o.id === id).text;
    ctx.app.innerHTML = `<section class="exam">
      <div class="exbar">
        <span class="exqn">${E('qOf')} ${exam.i + 1} ${E('of')} ${exam.itemIds.length}</span>
        <span class="extimer" id="extimer" role="timer" aria-live="off" aria-label="${E('timeLeft')}">⏱ ${fmt(secondsLeft())}</span>
      </div>
      <p class="exsave muted" id="exsave" data-exsave="${saveState()}" aria-live="polite">${E(saveState() === 'ok' ? 'saveOk' : saveState() === 'pending' ? 'savePending' : 'saveFailed')}</p>
      <div class="prog" role="progressbar" aria-label="${E('answered')}" aria-valuemin="0" aria-valuemax="${exam.itemIds.length}" aria-valuenow="${answeredCount()}"><i style="width:${(answeredCount() / exam.itemIds.length) * 100}%"></i></div>
      <h2 class="exstem" id="questionStem">${tx(item.stem)}</h2>
      <div class="choices" role="group" aria-labelledby="questionStem">
        ${order.map((id, n) => `<button type="button" class="choice${chosen === id ? ' picked' : ''}" aria-pressed="${chosen === id}" data-opt="${id}"><span class="ctext">${tx(optText(id))}</span><kbd aria-hidden="true">${n + 1}</kbd></button>`).join('')}
      </div>
      <div class="exnav">
        <button class="ghost" data-ex="prev"${exam.i === 0 ? ' disabled' : ''}><span class="arrow" aria-hidden="true">←</span> ${E('prev')}</button>
        <button class="ghost flagbtn${flagged ? ' on' : ''}" data-ex="flag" aria-pressed="${flagged}"><span aria-hidden="true">⚑</span> ${flagged ? E('unflag') : E('flag')}</button>
        <button class="ghost" data-ex="next"${exam.i === exam.itemIds.length - 1 ? ' disabled' : ''}>${E('next')} <span class="arrow-fwd" aria-hidden="true">→</span></button>
      </div>
      <div class="exfoot">
        <button class="ghost" data-ex="overview"><span aria-hidden="true">▦</span> ${E('overview')}</button>
        <button class="primary small" data-ex="finish">${E('finish')}</button>
      </div>
      <p id="exlive" class="sr" aria-live="polite"></p>
    </section>`;
    persist(); startTick();
  }

  function overview(confirm) {
    screen = 'overview'; exam.view = 'overview';
    const ended = expired(exam);
    const un = exam.itemIds.length - answeredCount();
    ctx.app.innerHTML = `<section class="exam">
      <div class="exbar"><h2 class="exqn" id="overviewTitle">${E('overview')}</h2><span class="extimer" id="extimer" role="timer" aria-live="off" aria-label="${E('timeLeft')}">⏱ ${fmt(secondsLeft())}</span></div>
      <p class="exsum"><b>${answeredCount()}</b> ${E('answered')} · <b>${un}</b> ${E('unansweredN')} · <b>${flaggedCount()}</b> ${E('flaggedN')}</p>
      <div class="grid" role="group" aria-labelledby="overviewTitle">${exam.itemIds.map((id, n) => {
        const cls = ['cell', exam.answers[id] ? 'done' : '', exam.flags[id] ? 'flag' : '', n === exam.i ? 'cur' : ''].join(' ');
        return `<button type="button" aria-current="${n === exam.i}" class="${cls}" data-goto="${n}"${busy || ended ? ' disabled' : ''} aria-label="${E('qOf')} ${n + 1}${exam.answers[id] ? ', ' + E('answered') : ', ' + E('noAnswer')}${exam.flags[id] ? ', ' + E('flaggedN') : ''}">${n + 1}</button>`;
      }).join('')}</div>
      ${message ? `<p class="note" role="alert" data-exerror>${E(message)}</p>` : ''}
      ${busy === 'finishing' ? `<p class="muted" data-exbusy>${E('finishing')}</p>`
        : ended ? `<p>${E('expired')}</p><button class="primary" data-ex="finish-yes">${E('finish')}</button>
          <button class="ghost" data-ex="menu">${E('toMenu')}</button>`
        : confirm ? `<div class="confirm" role="alertdialog" aria-labelledby="cft"><h3 id="cft">${E('confirmTitle')}</h3>
         <p>${un} ${E('unansweredN')} · ${flaggedCount()} ${E('flaggedN')}. ${E('confirmBody')}</p>
         <button class="primary" data-ex="finish-yes">${E('confirmYes')}</button>
         <button class="ghost" data-ex="overview">${E('confirmNo')}</button></div>`
        : `<div class="exfoot"><button class="ghost" data-ex="back">${E('backToQuestion')}</button><button class="primary small" data-ex="finish">${E('finish')}</button></div>`}
    </section>`;
    persist(); startTick();
    const f = ctx.app.querySelector('.confirm button'); if (f) f.focus();
  }

  /** Hand in: make sure the server has every answer, then let it score. Nothing is scored in this browser. */
  async function finish(timeUp) {
    stopTick();
    if (!exam || exam.done || busy) return;
    exam.timeUp = !!timeUp || !!expired(exam);
    busy = 'finishing'; message = null; exam.view = 'overview'; persist();
    if (ctx.inExam() && !ctx.isSettings()) overview(true);
    const saved = await flush();
    if (!exam) { busy = null; return; }
    // Past the deadline the server takes no more answers: hand in what it has, and say how many did not make it.
    if (expired(exam)) exam.timeUp = true;
    if (!saved && !exam.closed) { busy = null; message = 'errUnsaved'; if (ctx.inExam() && !ctx.isSettings()) overview(true); return; }
    const r = await ctx.sync.rpc('exam_finish', { p_session: exam.session });
    if (!exam) { busy = null; return; }
    if (expired(exam)) exam.timeUp = true;
    const d = r.data || {}, review = Array.isArray(d.review) ? d.review : [];
    if (!r.ok || d.session !== exam.session || d.total !== exam.itemIds.length ||
        !Number.isInteger(d.score) || d.score < 0 || d.score > d.total ||
        !Number.isInteger(d.pass_mark) || typeof d.passed !== 'boolean' ||
        review.length !== d.total || !review.every((x, i) => x && x.item === exam.itemIds[i])) {
      busy = null; message = errorKey(r.error);
      if (ctx.inExam() && !ctx.isSettings()) overview(true);
      return;
    }
    const byArea = {};
    review.forEach(x => {
      const it = byId.get(x.item); if (!it) return;
      const a = byArea[it.area] || (byArea[it.area] = { correct: 0, total: 0 });
      a.total++; if (x.chosen != null && x.chosen === x.correct) a.correct++;
    });
    exam.result = {
      correct: d.score, total: d.total, pass: d.passed === true, passMark: d.pass_mark,
      percent: Math.round((d.score / d.total) * 100), byArea,
      review: review.map(x => ({ item: x.item, chosen: x.chosen == null ? null : x.chosen, correct: x.correct })),
      lost: review.filter(x => exam.unsent[x.item] && x.chosen == null).length,
      previous: review.filter(x => exam.unsent[x.item] && x.chosen != null && x.chosen !== exam.unsent[x.item]).length
    };
    exam.done = true; exam.endedAt = Math.min(Date.now(), exam.startedAt + BP.minutes * 60000);
    const row = { at: exam.endedAt, correct: d.score, total: d.total, pass: d.passed === true, verified: true };
    await ctx.save(p => {
      p.exams = (p.exams || []).concat([row]).slice(-20);
      p.best.exam = Math.max(p.best.exam || 0, d.score);
    });
    busy = null; persist();
    if (ctx.inExam() && !ctx.isSettings()) result();
  }

  function result() {
    screen = 'result';
    const r = exam.result, used = Math.round((exam.endedAt - exam.startedAt) / 1000);
    const wrong = r.review.filter(x => x.chosen !== x.correct && byId.has(x.item));
    ctx.app.innerHTML = `<section class="result exresult">
      ${exam.timeUp ? `<p class="note">${E('timeUp')}</p>` : ''}
      ${r.lost ? `<p class="note" data-exlost="${r.lost}">${E('lostAnswers').replace('{n}', r.lost)}</p>` : ''}
      ${r.previous ? `<p class="note">${E('previousAnswers').replace('{n}', r.previous)}</p>` : ''}
      <p class="muted" data-exverified>${E('verified')}</p>
      <h2 class="${r.pass ? 'pass' : 'fail'}">${r.pass ? '✅ ' + E('resultPass') : E('resultFail')}</h2>
      <p class="bigscore"><b>${r.correct}</b> ${E('score')} ${r.total} · ${r.percent}%</p>
      <p class="muted">${E('passMark')} ${r.passMark}/${r.total} · ${E('timeUsed')} ${fmt(used)}</p>
      <section class="areas"><h3>${E('byArea')}</h3>${Core.AREAS.filter(a => r.byArea[a]).map(a => {
        const v = r.byArea[a], pct = Math.round((v.correct / v.total) * 100);
        return `<div class="arow"><span>${area(a)}</span><div class="abar" role="img" aria-label="${v.correct}/${v.total}"><i style="width:${pct}%"></i></div><b>${v.correct}/${v.total}</b></div>`;
      }).join('')}</section>
      <section class="review"><h3>${E('review')}</h3>
        ${wrong.length ? wrong.map(x => {
          const it = byId.get(x.item), mine = x.chosen, opt = id => { const o = it.options.find(v => v.id === id); return o ? tx(o.text) : id; };
          const srcs = it.fact_ids.map(f => Bank.facts[f]).filter(Boolean);
          return `<article class="rv"><h4>${tx(it.stem)}</h4>
            <p class="bad">${E('yourAnswer')}: ${mine ? opt(mine) : '<i>' + E('noAnswer') + '</i>'}</p>
            <p class="good">${E('correctAnswer')}: ${opt(x.correct)}</p>
            <p>${tx(it.explanation)}</p>
            <p class="src">${E('source')}: ${srcs.map(s => `<a href="${s.url}" target="_blank" rel="noopener noreferrer">${s.source}</a>`).join(' · ')}</p>
            ${window.DSSituation ? window.DSSituation.offer(it) : ''}</article>`;
        }).join('') : `<p>${E('allRight')}</p>`}
      </section>
      <p class="muted">${E('disclaimerResult')}</p>
      <div class="exfoot"><button class="primary" data-ex="new">${E('again')}</button><button class="ghost" data-ex="menu">${E('toMenu')}</button></div>
    </section>`;
    root.scrollTo && root.scrollTo(0, 0);
  }

  /* ---------- clock ---------- */
  function startTick() {
    stopTick();
    if (busy || exam.closed || exam.timeUp) return;
    tick = setInterval(() => {
      if (!exam || exam.done) { stopTick(); return; }
      const s = secondsLeft();
      const el = document.getElementById('extimer'); if (el) { el.textContent = '⏱ ' + fmt(s); el.classList.toggle('low', s <= 300); }
      const mins = Math.ceil(s / 60);
      if ([10, 5, 1].includes(mins) && s % 60 === 0 && lastAnnounced !== mins) {
        lastAnnounced = mins; const live = document.getElementById('exlive'); if (live) live.textContent = `${mins} ${E('minutesLeft')}`;
      }
      if (s <= 0) finish(true);
    }, 1000);
  }
  function stopTick() { if (tick) { clearInterval(tick); tick = null; } }

  /* ---------- actions ---------- */
  function go(n) { exam.i = Math.max(0, Math.min(exam.itemIds.length - 1, n)); question(); }
  function render() {
    if (!exam) { if (screen === 'none') return; intro(); return; }
    if (exam.done) { result(); return; }
    if (busy || exam.timeUp || exam.closed) { overview(true); return; }
    if (secondsLeft() <= 0) { finish(true); return; }
    if (exam.view === 'overview') overview(!!message); else question();
  }

  function onClick(e) {
    if (!ctx.inExam() || ctx.isSettings() || busy) return;
    if (exam && !exam.done && expired(exam)) {
      const action = e.target.closest('[data-ex]');
      if (action && action.dataset.ex === 'menu') ctx.home();
      else if (!exam.timeUp || (action && action.dataset.ex === 'finish-yes')) finish(true);
      return;
    }
    const opt = e.target.closest('[data-opt]');
    if (opt && screen === 'question') { choose(opt.dataset.opt); return; }
    const g = e.target.closest('[data-goto]');
    if (g && screen === 'overview') { go(Number(g.dataset.goto)); return; }
    const a = e.target.closest('[data-ex]'); if (!a) return;
    switch (a.dataset.ex) {
      case 'menu': ctx.home(); break;
      case 'new': startNew(); break;
      case 'signin': if (ctx.openAccount) ctx.openAccount(); break;
      case 'resume':
        exam = pending; lastAnnounced = null; message = null;
        if (expired(exam)) finish(true);
        else { question(); flush(); }
        break;
      case 'prev': go(exam.i - 1); break;
      case 'next': go(exam.i + 1); break;
      case 'flag': exam.flags[q().id] = !exam.flags[q().id]; if (!exam.flags[q().id]) delete exam.flags[q().id]; question(); break;
      case 'overview': overview(); break;
      case 'back': question(); break;
      case 'finish': overview(true); break;
      case 'finish-yes': finish(exam.timeUp); break;
    }
  }

  function onKey(e) {
    if (!ctx.inExam() || ctx.isSettings() || screen !== 'question' || !exam || exam.done || busy || expired(exam)) return;
    if (/^[1-4]$/.test(e.key)) { const order = exam.optionOrder[q().id]; const id = order[Number(e.key) - 1]; if (id) choose(id); }
    else if (e.key === 'ArrowRight') { e.preventDefault(); go(exam.i + 1); }
    else if (e.key === 'ArrowLeft') { e.preventDefault(); go(exam.i - 1); }
    else if (e.key === 'f' || e.key === 'F') { exam.flags[q().id] = !exam.flags[q().id]; if (!exam.flags[q().id]) delete exam.flags[q().id]; question(); }
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', onClick);
    document.addEventListener('keydown', onKey);
    root.addEventListener('online', () => {
      if (exam && !exam.done && exam.timeUp && !busy && message) finish(true);
    });
  }
  function open() { exam = null; message = null; intro(); }
  /** Leave the exam area (menu): stop the clock; an unfinished exam stays saved and can be resumed. */
  function leave() { stopTick(); exam = null; pending = null; screen = 'none'; }

  root.DSExam = { init, open, render, leave };
})(typeof window !== 'undefined' ? window : globalThis);
