/* DriveSim – the learning roadmap: a level map from the first, easiest questions to a chapter test per
 * area, covering the whole bank in order. Reads and writes the SAME learner model as Svagpunktsträning and
 * Blixtprov (window.DSCore.learner, packages/core/src/roadmap.js decides which levels are unlocked): every
 * answer updates the skill estimate of its topic and the spaced-repetition state of the rule facts it
 * covers, same as any other mode, so playing the roadmap also moves the daily goal, streak and readiness.
 * Runs fully in the browser; the answer key is in the page, so this is practice, not a secure exam. */
(function (root) {
  'use strict';
  const Core = root.DSCore, Bank = root.DSBank, D = root.DS;
  const KEY = 'drivesim.learner.v1';
  const L = Core.learner, RM = Core.roadmap;
  const byId = new Map(Bank.items.map(q => [q.id, q]));
  const topicLabel = {};
  Object.values(Bank.topics).forEach(area => Object.keys(area).forEach(t => { topicLabel[t] = area[t]; }));

  let ctx = null;
  let roadmap = null;        // built once per page load — pure function of the (static) bank
  let levelById = null;
  let learner = L.emptyLearner();
  let introLevel = null;     // level id shown on the intro screen, or null
  let sess = null;           // { levelId, seed, itemIds, i, answers, startedAt, endedAt, done, view }

  /* ---------- persistence (same learner document every other mode reads and writes) ---------- */
  function load() { try { return L.sanitize(JSON.parse(localStorage.getItem(KEY))); } catch (e) { return L.emptyLearner(); } }
  function store() { try { localStorage.setItem(KEY, JSON.stringify(learner)); } catch (e) { /* storage unavailable */ } }

  /* ---------- helpers ---------- */
  const tx = o => ctx.t(o);
  const R = k => tx(D.UI.rm[k]);
  const areaName = a => (Bank.areas[a] ? tx(Bank.areas[a]) : a);
  const topicName = t => (topicLabel[t] ? tx(topicLabel[t]) : t);
  const q = () => byId.get(sess.itemIds[sess.i]);
  const orderOf = id => Core.shuffle(byId.get(id).options.map(o => o.id), Core.rng(sess.seed + '|' + id));
  const optText = (item, id) => tx(item.options.find(o => o.id === id).text);
  const isRight = id => sess.answers[id] === byId.get(id).correct;
  const correctCount = () => sess.itemIds.filter(isRight).length;
  const rows = () => RM.statuses(roadmap, learner.levels);

  function ensureRoadmap() {
    if (roadmap) return;
    roadmap = RM.build(Bank.items);
    levelById = new Map(RM.flatten(roadmap).map(l => [l.id, l]));
  }

  /** The level right after `levelId` on the path, or null if there is none or it is not open yet. */
  function nextLevelAfter(levelId) {
    const seq = RM.flatten(roadmap);
    const idx = seq.findIndex(l => l.id === levelId);
    if (idx < 0 || idx + 1 >= seq.length) return null;
    const r = rows()[idx + 1];
    return r.status === 'locked' ? null : r.level.id;
  }

  /* ---------- screens ---------- */
  function levelLabel(level) { return level.kind === 'exam' ? R('examShort') : String(level.index + 1); }
  function levelTitle(level) {
    return level.kind === 'exam' ? `${areaName(level.area)} – ${R('examTitle')}` : `${areaName(level.area)} ${R('level')} ${level.index + 1}`;
  }

  function levelButton(r) {
    const l = r.level, locked = r.status === 'locked';
    const sub = r.best !== null ? `${r.best}%` : '';
    const aria = `${l.kind === 'exam' ? R('examAria') : R('levelAria') + ' ' + (l.index + 1)}, ${R('status_' + r.status)}`;
    return `<button type="button" class="rmlevel ${l.kind} ${r.status}" data-rmlevel="${l.id}" ${locked ? 'disabled' : ''} aria-label="${aria}">
      <span class="rmlabel" aria-hidden="true">${l.kind === 'exam' ? '🏁' : levelLabel(l)}</span>
      ${sub ? `<small>${sub}</small>` : ''}
    </button>`;
  }

  function map() {
    learner = load();
    introLevel = null; sess = null;
    const byLevel = new Map(rows().map(r => [r.level.id, r]));
    ctx.app.innerHTML = `<section class="rmmap">
      <button class="ghost" data-rm="menu"><span class="arrow" aria-hidden="true">←</span> ${R('toMenu')}</button>
      <h2>${R('title')}</h2>
      <p class="note">${R('intro').replace('{p}', RM.PASS_PERCENT)}</p>
      ${roadmap.chapters.map(c => {
        const ls = c.levels.map(l => byLevel.get(l.id));
        const completed = ls.filter(r => r.status === 'completed').length;
        return `<section class="rmchapter">
          <h3>${areaName(c.area)} <small>${completed}/${ls.length}</small></h3>
          <div class="rmlevels">${ls.map(levelButton).join('')}</div>
        </section>`;
      }).join('')}
    </section>`;
  }

  function intro(levelId) {
    learner = load();
    introLevel = levelId; sess = null;
    const level = levelById.get(levelId);
    const row = rows().find(r => r.level.id === levelId);
    const retry = row.status !== 'locked' && row.best !== null;
    ctx.app.innerHTML = `<section class="rmintro prmode">
      <button class="ghost" data-rm="map"><span class="arrow" aria-hidden="true">←</span> ${R('toMap')}</button>
      <h2>${levelTitle(level)}</h2>
      <ul class="rules">
        <li>${level.itemIds.length} ${R('questionsShort')}</li>
        <li>${R('passRule').replace('{p}', RM.PASS_PERCENT)}</li>
        ${level.kind === 'exam' ? `<li>${R('examRule')}</li>` : ''}
      </ul>
      ${retry ? `<p class="note">${R('bestSoFar')}: <b>${row.best}%</b>${row.status === 'completed' ? ' · ' + R('status_completed') : ''}</p>` : ''}
      <button class="primary" data-rm="start">${retry ? R('retry') : R('start')}</button>
      <p class="muted">${R('practiceOnly')}</p>
    </section>`;
  }

  function begin(levelId) {
    learner = load();
    const level = levelById.get(levelId);
    const now = Date.now(), seed = levelId + '|' + now + '|' + Math.floor(Math.random() * 1e9);
    const itemIds = Core.shuffle(level.itemIds, Core.rng(seed));
    sess = { levelId, seed, itemIds, i: 0, answers: {}, startedAt: now, done: false, view: 'question' };
    question();
  }

  function question() {
    sess.view = 'question';
    const level = levelById.get(sess.levelId);
    const item = q(), chosen = sess.answers[item.id], answered = chosen !== undefined;
    ctx.app.innerHTML = `<section class="exam rmrun">
      <div class="exbar"><span class="exqn">${R('qOf')} ${sess.i + 1} ${R('of')} ${sess.itemIds.length} · ${topicName(item.topic)}</span></div>
      <div class="prog" role="progressbar" aria-valuemin="0" aria-valuemax="${sess.itemIds.length}" aria-valuenow="${sess.i}"><i style="width:${(sess.i / sess.itemIds.length) * 100}%"></i></div>
      <p class="note">${levelTitle(level)}</p>
      <h2 class="exstem">${tx(item.stem)}</h2>
      <div class="choices" role="radiogroup" aria-label="${tx(item.stem).replace(/"/g, '&quot;')}">
        ${orderOf(item.id).map((id, n) => {
          const cls = !answered ? '' : id === item.correct ? ' ok' : id === chosen ? ' bad' : '';
          return `<button type="button" class="choice${cls}" role="radio" aria-checked="${chosen === id}" data-opt="${id}"${answered ? ' disabled' : ''}><span class="ctext">${optText(item, id)}</span><kbd>${n + 1}</kbd></button>`;
        }).join('')}
      </div>
      ${answered ? feedback(item) : ''}
      <div class="exfoot"><button class="ghost" data-rm="map">${R('toMap')}</button></div>
      <p id="rmlive" class="sr" aria-live="polite"></p>
    </section>`;
    const nb = ctx.app.querySelector('[data-rm="next"]'); if (nb) nb.focus({ preventScroll: true });
  }

  function feedback(item) {
    const ok = isRight(item.id), last = sess.i === sess.itemIds.length - 1;
    const msg = (ok ? D.UI.ok : D.UI.bad)[sess.i % 3];
    const srcs = item.fact_ids.map(f => Bank.facts[f]).filter(Boolean);
    return `<div class="fb ${ok ? 'ok' : 'bad'}" role="status"><h3>${tx(msg)}</h3><p>${tx(item.explanation)}</p>
      <small>${R('source')}: ${srcs.map(s => `<a href="${s.url}" target="_blank" rel="noopener noreferrer">${s.source}</a>`).join(' · ')}</small>
      <div class="fbrow"><span></span><button class="primary" data-rm="next">${last ? R('seeResult') : R('next')} <span class="arrow-fwd" aria-hidden="true">→</span></button></div></div>`;
  }

  function answer(optId) {
    if (!sess || sess.done || sess.view !== 'question') return;
    const item = q();
    if (sess.answers[item.id] !== undefined || !item.options.some(o => o.id === optId)) return;
    sess.answers[item.id] = optId;
    learner = L.record(learner, item, optId === item.correct, Date.now()); store();
    question();
  }

  function next() {
    if (!sess || sess.done || sess.answers[q().id] === undefined) return;
    if (sess.i >= sess.itemIds.length - 1) { finish(); return; }
    sess.i++; question();
    root.scrollTo && root.scrollTo(0, 0);
  }

  function finish() {
    sess.done = true; sess.endedAt = Date.now();
    const total = sess.itemIds.length, correct = correctCount();
    const pct = RM.percent(correct, total), pass = RM.isPass(pct);
    learner = L.recordLevel(learner, sess.levelId, pct, pass); store();
    if (ctx.onSessionDone) ctx.onSessionDone();
    result();
  }

  function result() {
    sess.view = 'result';
    learner = load(); // pick up the just-recorded level before deciding what is unlocked next
    const level = levelById.get(sess.levelId);
    const n = sess.itemIds.length, ok = correctCount(), pct = RM.percent(ok, n), pass = RM.isPass(pct);
    const wrong = sess.itemIds.filter(id => !isRight(id)).map(id => byId.get(id));
    const nextId = pass ? nextLevelAfter(sess.levelId) : null;
    ctx.app.innerHTML = `<section class="result exresult rmresult">
      <h2 class="${pass ? 'pass' : 'fail'}">${pass ? '✅ ' + R('levelPassed') : R('levelMissed')}</h2>
      <p class="bigscore"><b>${ok}</b> ${R('scoreOf')} ${n} · ${pct}%</p>
      <p class="muted">${R('passLevel')} ${RM.PASS_PERCENT}%</p>
      <section class="review"><h3>${R('review')}</h3>
        ${wrong.length ? wrong.map(it => {
          const mine = sess.answers[it.id];
          const srcs = it.fact_ids.map(f => Bank.facts[f]).filter(Boolean);
          return `<article class="rv"><h4>${tx(it.stem)}</h4>
            <p class="bad">${R('yourAnswer')}: ${mine ? optText(it, mine) : '<i>' + R('noAnswer') + '</i>'}</p>
            <p class="good">${R('correctAnswer')}: ${optText(it, it.correct)}</p>
            <p>${tx(it.explanation)}</p>
            <p class="src">${R('source')}: ${srcs.map(s => `<a href="${s.url}" target="_blank" rel="noopener noreferrer">${s.source}</a>`).join(' · ')}</p></article>`;
        }).join('') : `<p>${R('allRight')}</p>`}
      </section>
      <p class="muted">${R('practiceOnly')}</p>
      <div class="exfoot">
        <button class="ghost" data-rm="retry">${R('tryAgain')}</button>
        ${nextId ? `<button class="primary" data-rm="continue">${R('nextLevel')}</button>` : `<button class="primary" data-rm="map">${R('toMap')}</button>`}
      </div>
    </section>`;
    root.scrollTo && root.scrollTo(0, 0);
  }

  /* ---------- wiring ---------- */
  function render() {
    ensureRoadmap();
    if (sess) { sess.done ? result() : question(); return; }
    if (introLevel) { intro(introLevel); return; }
    map();
  }

  function onClick(e) {
    if (!ctx.active()) return;
    const opt = e.target.closest('[data-opt]');
    if (opt) { answer(opt.dataset.opt); return; }
    const lvl = e.target.closest('[data-rmlevel]');
    if (lvl && !lvl.disabled) { intro(lvl.dataset.rmlevel); return; }
    const a = e.target.closest('[data-rm]'); if (!a) return;
    switch (a.dataset.rm) {
      case 'menu': ctx.home(); break;
      case 'map': map(); break;
      case 'start': begin(introLevel); break;
      case 'retry': begin(sess ? sess.levelId : introLevel); break;
      case 'next': next(); break;
      case 'continue': { const n = nextLevelAfter(sess.levelId); sess = null; if (n) intro(n); else map(); break; }
    }
  }

  function onKey(e) {
    if (!ctx.active() || ctx.isSettings() || !sess || sess.done || sess.view !== 'question') return;
    const item = q(), answered = sess.answers[item.id] !== undefined;
    if (!answered && /^[1-4]$/.test(e.key)) { const id = orderOf(item.id)[Number(e.key) - 1]; if (id) answer(id); }
    else if (answered && (e.key === 'Enter' || e.key === ' ')) {
      if (e.target.tagName === 'BUTTON') return;
      e.preventDefault(); next();
    }
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', onClick);
    document.addEventListener('keydown', onKey);
  }
  /** Open on the map (the roadmap has no single "start" screen — the map IS the entry point). */
  function open() { ensureRoadmap(); introLevel = null; sess = null; map(); }
  /** Leave to the home menu. A level in progress is discarded; the learner model keeps every answer already given. */
  function leave() { introLevel = null; sess = null; }
  /** For sync (app.js reads/writes through practice.js's copy; this keeps our in-memory copy fresh too). */
  function getLearner() { return load(); }
  function setLearner(l) { learner = L.sanitize(l); store(); }

  root.DSRoadmap = { init, open, render, leave, getLearner, setLearner };
})(typeof window !== 'undefined' ? window : globalThis);
