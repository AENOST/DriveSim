/* DriveSim – Svagpunktsträning (adaptive practice) and Blixtprov (short timed test).
 * Both modes read and write ONE learner model (window.DSCore.learner, stored in localStorage): every answer updates
 * the skill estimate of its topic and the spaced-repetition state of the rule facts it covers.
 * Runs fully in the browser; the answer key is in the page, so this is practice, not a secure exam. */
(function (root) {
  'use strict';
  if (!root.DSCore || !root.DSBank || !root.DS) return;
  const Core = root.DSCore, Bank = root.DSBank, D = root.DS;
  const KEY = 'drivesim.learner.v1';
  const L = Core.learner;
  const byId = new Map(Bank.items.map(q => [q.id, q]));
  const topicLabel = {};
  Object.values(Bank.topics).forEach(area => Object.keys(area).forEach(t => { topicLabel[t] = area[t]; }));

  const MODES = {
    weak: { n: 10, minutes: 0 },
    blitz: { n: Core.BLIXT.total, minutes: Core.BLIXT.minutes }
  };

  let ctx = null;
  let kind = null;         // 'weak' | 'blitz'
  let sess = null;         // { kind, seed, itemIds, i, answers, startedAt, endedAt, done, timeUp, view }
  let learner = L.emptyLearner();
  let tick = null, advance = null;
  let estimate;            // cached readiness for the screen being shown (null = not enough data)

  /* ---------- persistence ---------- */
  const PENDING = KEY + '.pending.';
  function read(key) { try { return JSON.parse(ctx.storage.getItem(key)); } catch (e) { return null; } }
  function load() { return L.sanitize(read(KEY)); }

  function applyAnswer(l, op) {
    const item = byId.get(op.item);
    if (!item || !item.options.some(o => o.id === op.option) || !Number.isSafeInteger(op.at)) return l;
    const next = L.record(l, item, op.option === item.correct, op.at);
    if (!op.level || !Number.isInteger(op.percent) || op.percent < 0 || op.percent > 100) return next;
    return L.recordLevel(next, op.level, op.percent, Core.roadmap.isPass(op.percent));
  }

  function updateLearner(op) {
    return ctx.storage.updateCredits(KEY, op, pending => {
      const raw = read(KEY);
      learner = L.sanitize(raw);
      const rounds = ctx.storage.rounds(raw);
      // Older pending answers used the journal key itself as their receipt.
      const applied = Array.isArray(raw?.applied) ? raw.applied : [];
      for (const { id, op } of pending) {
        if (op.roundId ? ctx.storage.credit(rounds, op) : !applied.includes(id)) learner = applyAnswer(learner, op);
      }
      const local = { ...learner, rounds };
      const legacy = pending.filter(entry => !entry.op.roundId).map(entry => entry.id);
      if (legacy.length) local.applied = legacy;
      ctx.markDirty();
      return local;
    });
  }

  function recover() {
    return ctx.storage.keys(PENDING).length ? updateLearner() : Promise.resolve();
  }

  function recordAnswer(round, item, option, level, percent) {
    const saving = updateLearner({ roundId: round.roundId, i: round.i, item: item.id, option, at: Date.now(), level, percent });
    ctx.keepRound();
    return saving;
  }

  /* ---------- helpers ---------- */
  const tx = o => ctx.t(o);
  const P = k => tx(D.UI.pr[k]);
  const q = () => byId.get(sess.itemIds[sess.i]);
  const orderOf = id => Core.shuffle(byId.get(id).options.map(o => o.id), Core.rng(sess.seed + '|' + id));
  const optText = (item, id) => tx(item.options.find(o => o.id === id).text);
  const fmt = s => `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
  const secondsLeft = () => Math.max(0, MODES.blitz.minutes * 60 - Math.round((Date.now() - sess.startedAt) / 1000));
  const topicName = t => (topicLabel[t] ? tx(topicLabel[t]) : t);
  const isRight = id => sess.answers[id] === byId.get(id).correct;
  const correctCount = () => sess.itemIds.filter(isRight).length;
  const stats = () => L.readinessOf(learner, { items: Bank.items, blueprint: Core.PROVLAGE });
  const clearTimers = () => { if (tick) { clearInterval(tick); tick = null; } if (advance) { clearTimeout(advance); advance = null; } };

  function readinessBlock(est) {
    return `<section class="readiness"><h3>${P('readiness')}</h3>
      ${est ? `<p class="bigscore"><b>${root.DSStart.chance(est.probability)}</b></p>`
            : `<p class="muted">${tx(D.UI.start.areaLocked)} · ${P('readinessLocked')} (${L.readinessCount(learner, Bank.items)}/${L.MIN_ANSWERS_FOR_READINESS})</p>`}
      ${est ? `<p class="muted">${P('readinessNote')}</p>` : ''}</section>`;
  }
  function weakBlock() {
    const w = L.weakTopics(learner, 3).filter(x => topicLabel[x.topic]);
    return `<section class="weak"><h3>${P('weakNow')}</h3>${w.length
      ? `<ul>${w.map(x => `<li><span>${topicName(x.topic)}</span><b>${Math.round(x.p * 100)}%</b></li>`).join('')}</ul>`
      : `<p class="muted">${P('noData')}</p>`}</section>`;
  }

  /* ---------- screens ---------- */
  function intro() {
    clearTimers(); sess = null; learner = load(); estimate = stats();
    const due = L.dueCount(learner, Date.now());
    const m = MODES[kind];
    ctx.app.innerHTML = `<section class="exintro prmode">
      <button class="ghost" data-pr="menu"><span class="arrow" aria-hidden="true">←</span> ${P('toMenu')}</button>
      <h2 class="iconhead">${kind === 'weak' ? root.DSStart.icon('weak') + ' ' + P('weakTitle') : root.DSStart.icon('blitz') + ' ' + P('blitzTitle')}</h2>
      <ul class="rules">${D.UI.pr[kind === 'weak' ? 'weakRules' : 'blitzRules'].map(r => `<li>${tx(r)}</li>`).join('')}</ul>
      ${kind === 'weak' ? `<p class="note">${due} ${P('dueNow')}</p>` : ''}
      <p class="note">${P('practiceOnly')}</p>
      <button class="primary" data-pr="start">${P('start')} · ${m.n} ${P('questionsShort')}</button>
      ${kind === 'weak' ? weakBlock() : ''}
      ${readinessBlock(estimate)}
    </section>`;
  }

  function begin() {
    clearTimers(); learner = load();
    const now = Date.now(), seed = kind + '-' + now + '-' + Math.floor(Math.random() * 1e9);
    const itemIds = kind === 'weak'
      ? L.nextSession(learner, Bank.items, { n: MODES.weak.n, seed, now })
      : Core.assemble({ items: Bank.items, blueprint: Core.BLIXT, seed }).itemIds;
    sess = { roundId: ctx.storage.id(), kind, seed, itemIds, i: 0, answers: {}, startedAt: now, done: false, timeUp: false, view: 'question' };
    ctx.keepRound(true);
    openQuestion();
  }

  /** A new question starts at the top of the page, with the keyboard on its text. */
  function openQuestion() {
    question();
    root.scrollTo(0, 0);
    root.Board.focusOn(ctx.app.querySelector('#questionStem'));
  }

  function question() {
    sess.view = 'question';
    const item = q(), chosen = sess.answers[item.id], answered = chosen !== undefined;
    const blitz = kind === 'blitz';
    ctx.app.innerHTML = `<section class="exam prrun">
      <div class="exbar">
        <span class="exqn" id="questionNumber">${P('qOf')} ${sess.i + 1} ${P('of')} ${sess.itemIds.length} · ${topicName(item.topic)}</span>
        ${blitz ? `<span class="extimer" id="extimer" role="timer" aria-live="off" aria-label="${P('timeLeft')}">⏱ ${fmt(secondsLeft())}</span>` : ''}
      </div>
      <div class="prog" role="progressbar" aria-labelledby="questionNumber" aria-valuemin="0" aria-valuemax="${sess.itemIds.length}" aria-valuenow="${sess.i}"><i style="width:${(sess.i / sess.itemIds.length) * 100}%"></i></div>
      <h2 class="exstem" id="questionStem">${tx(item.stem)}</h2>
      ${window.DSSituation ? window.DSSituation.picture(item) : ''}
      <div class="choices" role="group" aria-labelledby="questionStem">
        ${orderOf(item.id).map((id, n) => {
          const cls = !answered ? '' : id === item.correct ? ' ok' : id === chosen ? ' bad' : '';
          return `<button type="button" class="choice${cls}" aria-pressed="${chosen === id}" data-opt="${id}"${answered ? ' disabled' : ''}><span class="ctext">${optText(item, id)}</span><kbd aria-hidden="true">${n + 1}</kbd></button>`;
        }).join('')}
      </div>
      ${answered ? feedback(item, chosen === item.correct) : ''}
      <div class="exfoot"><button class="ghost" data-pr="menu">${P('toMenu')}</button></div>
      <p id="exlive" class="sr" aria-live="polite"></p>
    </section>`;
    if (blitz) startTick();
    const nb = ctx.app.querySelector('[data-pr="next"]'); if (nb) root.Board.focusOn(nb, nb.closest('.fb'));
  }

  function feedback(item, ok) {
    const last = sess.i === sess.itemIds.length - 1;
    const msg = (ok ? D.UI.ok : D.UI.bad)[sess.i % 3];
    const srcs = item.fact_ids.map(f => Bank.facts[f]).filter(Boolean);
    if (kind === 'blitz') return `<div class="fb ${ok ? 'ok' : 'bad'} brief" role="status"><h3>${tx(msg)}</h3></div>`;
    return `<div class="fb ${ok ? 'ok' : 'bad'}" role="status"><h3>${tx(msg)}</h3><p>${tx(item.explanation)}</p>
      <small>${P('source')}: ${srcs.map(s => `<a href="${s.url}" target="_blank" rel="noopener noreferrer">${s.source}</a>`).join(' · ')}</small>
      ${ok ? '' : (window.DSSituation ? window.DSSituation.offer(item) : '')}
      <div class="fbrow"><span></span><button class="primary" data-pr="next">${last ? P('seeResult') : P('next')} <span class="arrow-fwd" aria-hidden="true">→</span></button></div></div>`;
  }

  async function answer(optId) {
    if (!sess || sess.done || sess.view !== 'question') return;
    const item = q();
    if (sess.answers[item.id] !== undefined || !item.options.some(o => o.id === optId)) return;
    sess.answers[item.id] = optId;
    const current = sess;
    const status = ctx.app.querySelector('#exlive');
    status.classList.remove('sr'); status.textContent = tx(D.UI.savingProgress);
    await recordAnswer(sess, item, optId);
    if (sess !== current || sess.done || q() !== item) return;
    if (!ctx.isSettings()) question();
    if (kind === 'blitz') advance = setTimeout(next, 900);
  }

  function next() {
    if (advance) { clearTimeout(advance); advance = null; }
    if (!sess || sess.done || sess.answers[q().id] === undefined) return;
    if (sess.i >= sess.itemIds.length - 1) { finish(false); return; }
    sess.i++;
    if (ctx.isSettings()) return;
    openQuestion();
  }

  function finish(timeUp) {
    clearTimers();
    sess.done = true; sess.timeUp = !!timeUp; sess.endedAt = Math.min(Date.now(), sess.startedAt + (MODES[kind].minutes ? MODES[kind].minutes * 60000 : Infinity));
    ctx.keepRound();
    const mode = kind, score = correctCount();
    ctx.save(p => { p.best[mode] = Math.max(p.best[mode] || 0, score); });
    estimate = stats();
    if (ctx.onSessionDone) ctx.onSessionDone();
    if (!ctx.isSettings()) result();
  }

  function result() {
    sess.view = 'result';
    const n = sess.itemIds.length, ok = correctCount(), blitz = kind === 'blitz';
    const wrong = sess.itemIds.filter(id => !isRight(id)).map(id => byId.get(id));
    const reached = ok >= Core.BLIXT.pass;
    ctx.app.innerHTML = `<section class="result exresult prresult">
      ${sess.timeUp ? `<p class="note">${P('timeUp')}</p>` : ''}
      ${root.DSStart.scoreRing(ok, n, Math.round((ok / n) * 100) + '%', blitz && reached)}
      <h2 class="${blitz ? (reached ? 'pass' : 'fail') : ''}">${blitz ? (reached ? P('blitzReached') : P('blitzMissed')) : P('weakDone')}</h2>
      <p class="bigscore sr"><b>${ok}</b> ${P('scoreOf')} ${n} · ${Math.round((ok / n) * 100)}%</p>
      ${blitz ? `<p class="muted">${P('passLevel')} ${Core.BLIXT.pass}/${n} · ${P('timeUsed')} ${fmt(Math.round((sess.endedAt - sess.startedAt) / 1000))}</p>` : ''}
      ${weakBlock()}
      ${readinessBlock(estimate)}
      <section class="review"><h3>${P('review')}</h3>
        ${wrong.length ? wrong.map(it => {
          const mine = sess.answers[it.id];
          const srcs = it.fact_ids.map(f => Bank.facts[f]).filter(Boolean);
          return `<article class="rv"><h4>${tx(it.stem)}</h4>
            <p class="bad">${P('yourAnswer')}: ${mine ? optText(it, mine) : '<i>' + P('noAnswer') + '</i>'}</p>
            <p class="good">${P('correctAnswer')}: ${optText(it, it.correct)}</p>
            <p>${tx(it.explanation)}</p>
            <p class="src">${P('source')}: ${srcs.map(s => `<a href="${s.url}" target="_blank" rel="noopener noreferrer">${s.source}</a>`).join(' · ')}</p>
            ${window.DSSituation ? window.DSSituation.offer(it) : ''}</article>`;
        }).join('') : `<p>${P('allRight')}</p>`}
      </section>
      <p class="muted">${P('practiceOnly')}</p>
      <div class="exfoot"><button class="primary" data-pr="start">${blitz ? P('blitzAgain') : P('again')}</button><button class="ghost" data-pr="menu">${P('toMenu')}</button></div>
    </section>`;
    root.scrollTo && root.scrollTo(0, 0);
  }

  /* ---------- clock (Blixtprov) ---------- */
  function startTick() {
    if (tick) clearInterval(tick);
    tick = setInterval(() => {
      if (!sess || sess.done) { clearTimers(); return; }
      const s = secondsLeft();
      const el = document.getElementById('extimer'); if (el) { el.textContent = '⏱ ' + fmt(s); el.classList.toggle('low', s <= 60); }
      if (s <= 0) finish(true);
    }, 1000);
  }

  /* ---------- wiring ---------- */
  function render() {
    if (!kind) return;
    if (!sess) { intro(); return; }
    if (sess.done) { result(); return; }
    if (kind === 'blitz' && secondsLeft() <= 0) { finish(true); return; }
    question();
  }

  function onClick(e) {
    if (!ctx.active()) return;
    const opt = e.target.closest('[data-opt]');
    if (opt) { answer(opt.dataset.opt); return; }
    const a = e.target.closest('[data-pr]'); if (!a) return;
    switch (a.dataset.pr) {
      case 'menu': ctx.home(); break;
      case 'start': begin(); break;
      case 'next': next(); break;
    }
  }

  function onKey(e) {
    if (!ctx.active() || ctx.isSettings() || !sess || sess.done || sess.view !== 'question') return;
    const item = q(), answered = sess.answers[item.id] !== undefined;
    if (!answered && /^[1-4]$/.test(e.key)) { const id = orderOf(item.id)[Number(e.key) - 1]; if (id) answer(id); }
    else if (answered && kind === 'weak' && (e.key === 'Enter' || e.key === ' ')) {
      if (e.defaultPrevented || e.target.closest?.('button, a, [data-situation]')) return;
      e.preventDefault(); next();
    }
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', onClick);
    document.addEventListener('keydown', onKey);
  }
  /** Open a mode ('weak' | 'blitz') on its intro screen. */
  function open(k) { kind = k; sess = null; intro(); }
  /** Leave to the menu: stop clocks. A session in progress is discarded; the learner model keeps every answer. */
  function leave() { clearTimers(); kind = null; sess = null; }
  /** The round in progress, for a page that is about to go away (app.js), and back again. */
  function snapshot() { return sess && !sess.done ? sess : null; }
  function validRound(s, n) {
    const ids = s.itemIds, answers = s.answers;
    if (!Array.isArray(ids) || ids.length !== n || new Set(ids).size !== n ||
        s.view !== 'question' || !ids[s.i] || typeof s.seed !== 'string' || !s.seed ||
        !Number.isSafeInteger(s.startedAt) || s.startedAt <= 0 || s.startedAt > Date.now() ||
        !answers || typeof answers !== 'object' || Array.isArray(answers)) return false;
    const count = s.i + (answers[ids[s.i]] !== undefined ? 1 : 0);
    const choices = ctx.storage.rounds(read(KEY)).find(r => r.id === s.roundId)?.choices || [];
    if (Object.keys(answers).length !== count || choices.length !== count) return false;
    return ids.every((id, i) => byId.has(id) && (i >= count ||
      (choices[i]?.item === id && choices[i].option === answers[id] && byId.get(id).options.some(o => o.id === answers[id]))));
  }

  function restore(s) {
    if (!validRound(s, MODES[s.kind].n) || s.timeUp !== false) return false;
    kind = s.kind; sess = s; learner = load();
    if (kind === 'blitz' && s.answers[q().id] !== undefined) advance = setTimeout(next, 900);   // it moves on by itself
    return true;
  }
  /** Facts due for review right now (for the badge on the home screen). */
  function dueNow() { return L.dueCount(load(), Date.now()); }

  /** For sync: read the stored learner, or replace it with a merged one (also updates a session in progress). */
  function getLearner() { return load(); }
  function setLearner(l) {
    return ctx.storage.update(KEY, () => {
      const raw = read(KEY);
      learner = L.merge(L.sanitize(raw), l);
      ctx.storage.setItem(KEY, JSON.stringify({ ...learner, rounds: ctx.storage.rounds(raw), applied: raw?.applied }));
    });
  }

  root.DSPractice = { init, open, render, leave, dueNow, getLearner, setLearner, recordAnswer, validRound, recover, snapshot, restore };
})(typeof window !== 'undefined' ? window : globalThis);
