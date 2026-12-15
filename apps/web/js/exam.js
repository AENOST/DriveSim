/* DriveSim – Provläge (practice theory test) UI.
 * Uses window.DSCore (exam assembly + scoring) and window.DSBank (questions) from the generated bundle.
 * v1 runs fully in the browser: the answer key is in the page, so this is a PRACTICE test, not a secure exam
 * (the server-scored, signed version is Phase 3 in docs/design). State survives reloads (localStorage). */
(function (root) {
  'use strict';
  const Core = root.DSCore, Bank = root.DSBank, D = root.DS;
  const KEY = 'drivesim.exam.v1';
  const BP = Core.PROVLAGE;
  const byId = new Map(Bank.items.map(q => [q.id, q]));

  let ctx = null;          // supplied by app.js: { app, t, ex, prog, save, home, isSettings }
  let exam = null;         // { seed, itemIds, optionOrder, answers, flags, i, startedAt, done, endedAt, view }
  let tick = null;
  let lastAnnounced = null;
  let screen = 'none';     // 'intro' | 'question' | 'overview' | 'result'
  let pending = null;      // a saved, still-running exam offered on the intro screen

  /* ---------- persistence ---------- */
  function persist() { try { if (exam && !exam.done) localStorage.setItem(KEY, JSON.stringify(exam)); else localStorage.removeItem(KEY); } catch (e) { /* storage unavailable */ } }
  function restore() {
    try {
      const s = JSON.parse(localStorage.getItem(KEY));
      if (!s || !Array.isArray(s.itemIds) || s.itemIds.length !== BP.total || !s.itemIds.every(id => byId.has(id))) return null;
      if (typeof s.startedAt !== 'number') return null;
      s.answers = s.answers || {}; s.flags = s.flags || {}; s.i = Math.min(Math.max(0, s.i | 0), s.itemIds.length - 1); s.view = 'question';
      return s;
    } catch (e) { return null; }
  }

  /* ---------- helpers ---------- */
  const L = () => ctx.lang();
  const tx = o => ctx.t(o);
  const E = k => tx(D.UI.ex[k]);
  const area = a => tx(D.UI.ex.areas[a]);
  const secondsLeft = () => Core.secondsLeft(BP, exam.startedAt, Date.now());
  const fmt = s => `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
  const q = () => byId.get(exam.itemIds[exam.i]);
  const answeredCount = () => exam.itemIds.filter(id => exam.answers[id]).length;
  const flaggedCount = () => exam.itemIds.filter(id => exam.flags[id]).length;

  function makeExam() {
    const seed = 'exam-' + Date.now() + '-' + Math.floor(Math.random() * 1e9);
    const a = Core.assemble({ items: Bank.items, blueprint: BP, seed });
    return { seed, itemIds: a.itemIds, optionOrder: a.optionOrder, answers: {}, flags: {}, i: 0, startedAt: Date.now(), done: false, view: 'question' };
  }

  /* ---------- screens ---------- */
  function intro() {
    stopTick(); screen = 'intro';
    const saved = restore();
    const hist = (ctx.prog.exams || []).slice(-5).reverse();
    const small = Bank.items.length < BP.total * 3;
    const resumable = saved && Core.secondsLeft(BP, saved.startedAt, Date.now()) > 0;
    ctx.app.innerHTML = `<section class="exintro">
      <button class="ghost" data-ex="menu"><span class="arrow" aria-hidden="true">←</span> ${E('toMenu')}</button>
      <h2>🎓 ${E('title')}</h2>
      <ul class="rules">${D.UI.ex.rules.map(r => `<li>${tx(r)}</li>`).join('')}</ul>
      <p class="note">${E('notOfficial')}</p>
      ${small ? `<p class="note">${E('smallBank')}</p>` : ''}
      ${resumable ? `<div class="resume"><p>${E('resumeInfo')} <b>${E('timeLeft')}: ${fmt(Core.secondsLeft(BP, saved.startedAt, Date.now()))}</b></p>
        <button class="primary" data-ex="resume">${E('resume')}</button>
        <button class="ghost" data-ex="new">${E('startNew')}</button></div>`
        : `<button class="primary" data-ex="new">${E('start')}</button>`}
      ${hist.length ? `<section class="exhist"><h3>${E('history')}</h3><ul>${hist.map(h => `<li><span>${new Date(h.at).toLocaleDateString(L())}</span><b>${h.correct}/${h.total}</b><span class="${h.pass ? 'pass' : 'fail'}">${h.pass ? E('passedShort') : E('failedShort')}</span></li>`).join('')}</ul></section>` : ''}
    </section>`;
    pending = resumable ? saved : null; exam = null;
  }

  function question() {
    screen = 'question'; exam.view = 'question';
    const item = q(), order = exam.optionOrder[item.id], chosen = exam.answers[item.id], flagged = !!exam.flags[item.id];
    const optText = id => item.options.find(o => o.id === id).text;
    ctx.app.innerHTML = `<section class="exam">
      <div class="exbar">
        <span class="exqn">${E('qOf')} ${exam.i + 1} ${E('of')} ${exam.itemIds.length}</span>
        <span class="extimer" id="extimer" aria-label="${E('timeLeft')}">⏱ ${fmt(secondsLeft())}</span>
      </div>
      <div class="prog" role="progressbar" aria-valuemin="0" aria-valuemax="${exam.itemIds.length}" aria-valuenow="${answeredCount()}"><i style="width:${(answeredCount() / exam.itemIds.length) * 100}%"></i></div>
      <h2 class="exstem">${tx(item.stem)}</h2>
      <div class="choices" role="radiogroup" aria-label="${tx(item.stem).replace(/"/g, '&quot;')}">
        ${order.map((id, n) => `<button type="button" class="choice${chosen === id ? ' picked' : ''}" role="radio" aria-checked="${chosen === id}" data-opt="${id}"><span class="ctext">${tx(optText(id))}</span><kbd>${n + 1}</kbd></button>`).join('')}
      </div>
      <div class="exnav">
        <button class="ghost" data-ex="prev"${exam.i === 0 ? ' disabled' : ''}><span class="arrow" aria-hidden="true">←</span> ${E('prev')}</button>
        <button class="ghost flagbtn${flagged ? ' on' : ''}" data-ex="flag" aria-pressed="${flagged}">⚑ ${flagged ? E('unflag') : E('flag')}</button>
        <button class="ghost" data-ex="next"${exam.i === exam.itemIds.length - 1 ? ' disabled' : ''}>${E('next')} <span class="arrow-fwd" aria-hidden="true">→</span></button>
      </div>
      <div class="exfoot">
        <button class="ghost" data-ex="overview">▦ ${E('overview')}</button>
        <button class="primary small" data-ex="finish">${E('finish')}</button>
      </div>
      <p id="exlive" class="sr" aria-live="polite"></p>
    </section>`;
    persist(); startTick();
  }

  function overview(confirm) {
    screen = 'overview'; exam.view = 'overview';
    const un = exam.itemIds.length - answeredCount();
    ctx.app.innerHTML = `<section class="exam">
      <div class="exbar"><span class="exqn">${E('overview')}</span><span class="extimer" id="extimer">⏱ ${fmt(secondsLeft())}</span></div>
      <p class="exsum"><b>${answeredCount()}</b> ${E('answered')} · <b>${un}</b> ${E('unansweredN')} · <b>${flaggedCount()}</b> ${E('flaggedN')}</p>
      <div class="grid" role="list">${exam.itemIds.map((id, n) => {
        const cls = ['cell', exam.answers[id] ? 'done' : '', exam.flags[id] ? 'flag' : '', n === exam.i ? 'cur' : ''].join(' ');
        return `<button type="button" role="listitem" class="${cls}" data-goto="${n}" aria-label="${E('qOf')} ${n + 1}${exam.answers[id] ? '' : ', ' + E('noAnswer')}${exam.flags[id] ? ', ⚑' : ''}">${n + 1}</button>`;
      }).join('')}</div>
      ${confirm ? `<div class="confirm" role="alertdialog" aria-labelledby="cft"><h3 id="cft">${E('confirmTitle')}</h3>
         <p>${un} ${E('unansweredN')} · ${flaggedCount()} ${E('flaggedN')}. ${E('confirmBody')}</p>
         <button class="primary" data-ex="finish-yes">${E('confirmYes')}</button>
         <button class="ghost" data-ex="overview">${E('confirmNo')}</button></div>`
        : `<div class="exfoot"><button class="ghost" data-ex="back">${E('backToQuestion')}</button><button class="primary small" data-ex="finish">${E('finish')}</button></div>`}
    </section>`;
    persist(); startTick();
    const f = ctx.app.querySelector('.confirm button'); if (f) f.focus();
  }

  function finish(timeUp) {
    stopTick();
    const keys = {}, areaOf = {};
    exam.itemIds.forEach(id => { keys[id] = byId.get(id).correct; areaOf[id] = byId.get(id).area; });
    const res = Core.score({ blueprint: BP, itemIds: exam.itemIds, answers: exam.answers, keys, areaOf: id => areaOf[id] });
    exam.done = true; exam.endedAt = Math.min(Date.now(), exam.startedAt + BP.minutes * 60000);
    exam.result = res; exam.timeUp = !!timeUp;
    const p = ctx.prog;
    p.exams = (p.exams || []).concat([{ at: exam.endedAt, correct: res.correct, total: res.total, pass: res.pass }]).slice(-20);
    p.best = p.best || {}; p.best.exam = Math.max(p.best.exam || 0, res.correct);
    ctx.save(); persist();                         // persist() removes the in-progress copy
    if (!ctx.isSettings()) result();
  }

  function result() {
    screen = 'result';
    const r = exam.result, used = Math.round((exam.endedAt - exam.startedAt) / 1000);
    const wrong = r.wrong.map(id => byId.get(id));
    ctx.app.innerHTML = `<section class="result exresult">
      ${exam.timeUp ? `<p class="note">${E('timeUp')}</p>` : ''}
      <h2 class="${r.pass ? 'pass' : 'fail'}">${r.pass ? '✅ ' + E('resultPass') : E('resultFail')}</h2>
      <p class="bigscore"><b>${r.correct}</b> ${E('score')} ${r.total} · ${r.percent}%</p>
      <p class="muted">${E('passMark')} ${r.passMark}/${r.total} · ${E('timeUsed')} ${fmt(used)}</p>
      <section class="areas"><h3>${E('byArea')}</h3>${Core.AREAS.filter(a => r.byArea[a]).map(a => {
        const v = r.byArea[a], pct = Math.round((v.correct / v.total) * 100);
        return `<div class="arow"><span>${area(a)}</span><div class="abar" role="img" aria-label="${v.correct}/${v.total}"><i style="width:${pct}%"></i></div><b>${v.correct}/${v.total}</b></div>`;
      }).join('')}</section>
      <section class="review"><h3>${E('review')}</h3>
        ${wrong.length ? wrong.map(it => {
          const mine = exam.answers[it.id], opt = id => tx(it.options.find(o => o.id === id).text);
          const srcs = it.fact_ids.map(f => Bank.facts[f]).filter(Boolean);
          return `<article class="rv"><h4>${tx(it.stem)}</h4>
            <p class="bad">${E('yourAnswer')}: ${mine ? opt(mine) : '<i>' + E('noAnswer') + '</i>'}</p>
            <p class="good">${E('correctAnswer')}: ${opt(it.correct)}</p>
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
    if (secondsLeft() <= 0) { finish(true); return; }
    if (exam.view === 'overview') overview(); else question();
  }

  function onClick(e) {
    if (!ctx.inExam()) return;
    const opt = e.target.closest('[data-opt]');
    if (opt && screen === 'question') { exam.answers[q().id] = opt.dataset.opt; question(); const b = ctx.app.querySelector('.choice.picked'); if (b) b.focus(); return; }
    const g = e.target.closest('[data-goto]');
    if (g && screen === 'overview') { go(Number(g.dataset.goto)); return; }
    const a = e.target.closest('[data-ex]'); if (!a) return;
    switch (a.dataset.ex) {
      case 'menu': ctx.home(); break;
      case 'new': stopTick(); exam = makeExam(); persist(); lastAnnounced = null; question(); break;
      case 'resume': exam = pending; lastAnnounced = null; render(); break;
      case 'prev': go(exam.i - 1); break;
      case 'next': go(exam.i + 1); break;
      case 'flag': exam.flags[q().id] = !exam.flags[q().id]; if (!exam.flags[q().id]) delete exam.flags[q().id]; question(); break;
      case 'overview': overview(); break;
      case 'back': question(); break;
      case 'finish': overview(true); break;
      case 'finish-yes': finish(false); break;
    }
  }

  function onKey(e) {
    if (!ctx.inExam() || ctx.isSettings() || screen !== 'question' || !exam || exam.done) return;
    if (/^[1-4]$/.test(e.key)) { const order = exam.optionOrder[q().id]; const id = order[Number(e.key) - 1]; if (id) { exam.answers[q().id] = id; question(); } }
    else if (e.key === 'ArrowRight') { e.preventDefault(); go(exam.i + 1); }
    else if (e.key === 'ArrowLeft') { e.preventDefault(); go(exam.i - 1); }
    else if (e.key === 'f' || e.key === 'F') { exam.flags[q().id] = !exam.flags[q().id]; if (!exam.flags[q().id]) delete exam.flags[q().id]; question(); }
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', onClick);
    document.addEventListener('keydown', onKey);
    // an exam left running in another session / before a reload is resumed from the intro screen
  }
  function open() { exam = null; intro(); }
  /** Leave the exam area (menu): stop the clock; an unfinished exam stays saved and can be resumed. */
  function leave() { stopTick(); exam = null; pending = null; screen = 'none'; }

  root.DSExam = { init, open, render, leave };
})(typeof window !== 'undefined' ? window : globalThis);
