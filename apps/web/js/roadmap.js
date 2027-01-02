/* DriveSim – the learning roadmap: a level map from the first, easiest questions to a chapter test per
 * area, covering the whole bank in order. Reads and writes the SAME learner model as Svagpunktsträning and
 * Blixtprov (window.DSCore.learner, packages/core/src/roadmap.js decides which levels are unlocked): every
 * answer updates the skill estimate of its topic and the spaced-repetition state of the rule facts it
 * covers, same as any other mode, so playing the roadmap also moves the daily goal, streak and readiness.
 * Runs fully in the browser; the answer key is in the page, so this is practice, not a secure exam. */
(function (root) {
  'use strict';
  if (!root.DSCore || !root.DSBank || !root.DS) return;
  const Core = root.DSCore, Bank = root.DSBank, D = root.DS;
  const L = Core.learner, RM = Core.roadmap;
  const byId = new Map(Bank.items.map(q => [q.id, q]));
  const topicLabel = {};
  Object.values(Bank.topics).forEach(area => Object.keys(area).forEach(t => { topicLabel[t] = area[t]; }));

  let ctx = null;
  let roadmap = null;        // built once per page load — pure function of the (static) bank
  let levelById = null;
  let learner = L.emptyLearner();
  let outOfFuel = false;     // the empty-tank page is open
  let giftArea = null;       // chapter whose reward page is open, or null
  let introLevel = null;     // level id shown on the intro screen, or null
  let driveId = null;        // driving scenario shown on its own screen, or null
  let sess = null;           // { levelId, seed, itemIds, i, answers, startedAt, endedAt, done, view }

  /* ---------- persistence (same learner document every other mode reads and writes) ---------- */
  function load() { return ctx.getLearner(); }

  /* ---------- helpers ---------- */
  const tx = o => ctx.t(o);
  const R = k => tx(D.UI.rm[k]);
  const areaName = a => (Bank.areas[a] ? tx(Bank.areas[a]) : a);
  /* Guided driving scenarios (ADR-0016), derived from the learner's recorded levels. `drives` is the
   * synced driving progress when the 3D game has written one; until then it is null and nothing can read as
   * "completed". The state is never stored here. */
  function driveState(area, levels, drives) {
    const row = Core.scenarios.chapterState(Bank.driveScenarios, area, levels, drives);
    return row ? { id: row.scenario.id, state: row.state } : { id: null, state: 'none' };
  }
  const driveById = id => Bank.driveScenarios.find(s => s.id === id);
  const drivesAfter = levelId => Bank.driveScenarios.filter(s => Core.scenarios.opensAfter(s) === levelId);
  const driveLabel = d => R('drive_' + d.state);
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

  /* The map is one route: chapters in path order, each an ordered list of steps. Everything a stylesheet
   * needs to draw the road is on the elements as data- attributes (status, kind, current, chapter state),
   * so the Visual lane can restyle it from CSS alone. Classes are free to rename; the data- attributes are
   * the contract (docs/agents/roadmap-hooks.md). Class names carry an rm- prefix: a bare "exam" class once
   * picked up the exam card's styling by accident. */
  function chapterState(ls) {
    if (ls.every(r => r.status === 'completed')) return 'done';
    return ls.some(r => r.status !== 'locked') ? 'active' : 'locked';
  }

  function step(r, currentId) {
    const l = r.level, locked = r.status === 'locked', cur = l.id === currentId;
    // A best score is shown only once a level has been played: r.best is null until then, never 0.
    const best = r.best !== null ? `<small class="rm-best" data-rmbest>${r.best}%</small>` : '';
    const aria = `${l.kind === 'exam' ? R('examAria') : R('levelAria') + ' ' + (l.index + 1)}, ${R('status_' + r.status)}` +
      (r.best !== null ? `, ${R('bestSoFar')} ${r.best}%` : '') + (cur ? `, ${R('youAreHere')}` : '');
    return `<li class="rm-step" data-rmstep data-rmstatus="${r.status}" data-rmkind="${l.kind}"${cur ? ' data-rmcurrent' : ''}>
      <button type="button" class="rm-node" data-rmlevel="${l.id}" ${locked ? 'disabled' : ''}${cur ? ' aria-current="step"' : ''} aria-label="${aria}">
        <span class="rm-label" aria-hidden="true">${l.kind === 'exam' ? root.DSStart.icon('flag') : levelLabel(l)}</span>${locked ? `<span class="rm-lock" aria-hidden="true">${root.DSStart.icon('lock')}</span>` : ''}
      </button>${best}
    </li>`;
  }

  /* A drive is a stop of its own right after the level that opens it. It is not a level: it has no data-rmstep, it is
   * not counted in "levels done" and the path never waits for it. data-rmstatus gives it the look of an open or a
   * locked stop; what it really is stands in data-rmdrive and in the label. It can always be opened, to read what
   * the drive is about - nothing here can start one (Kirill, 2026-12-24: not until the web app and the game are one). */
  function driveStop(sc) {
    const state = Core.scenarios.status(sc, learner.levels, null);
    const look = state === 'planned' ? 'locked' : state;
    return `<li class="rm-step rm-drive" data-rmdrive="${state}" data-rmdrive-id="${sc.id}" data-rmkind="drive" data-rmstatus="${look}">
      <button type="button" class="rm-node" data-rmdriveopen="${sc.id}" title="${tx(sc.title)}" aria-label="${tx(sc.title)}. ${R('drive_' + state)}">
        <span class="rm-label" aria-hidden="true">${root.DSStart.icon('car')}</span>${look === 'locked' ? `<span class="rm-lock" aria-hidden="true">${root.DSStart.icon('lock')}</span>` : ''}
      </button>
    </li>`;
  }

  /* ---------- the end of a chapter: a thing for the glove compartment, a revision round and the driving lesson ----------
   * Nothing is stored: a thing is yours when the chapter test has a recorded pass, as the map itself counts it. */
  const REVIEW_N = 5;
  const owned = area => !!(learner.levels[RM.examId(area)] || {}).passed;
  const goodie = area => `<img src="assets/dashboard/goodie-${area}.svg" alt="" width="96" height="96">`;
  const GIFT = '<svg class="dash-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false"><path d="M4 12v8h16v-8M3 8h18v4H3zM12 8v12M12 8S10 3 7.500 4 9 8 12 8s7-3 4.500-4S12 8 12 8"/></svg>';

  function giftStop(area) {
    const open = owned(area);
    return `<li class="rm-step rm-gift" data-rmreward="${open ? 'open' : 'locked'}" data-rmstatus="${open ? 'available' : 'locked'}">
      <button type="button" class="rm-node" data-rmrewardopen="${area}" ${open ? '' : 'disabled'} aria-label="${open ? R('giftOpen') : R('giftLocked')}">
        <span class="rm-label" aria-hidden="true">${open ? goodie(area) : GIFT}</span>${open ? '' : `<span class="rm-lock" aria-hidden="true">${root.DSStart.icon('lock')}</span>`}
      </button>
    </li>`;
  }

  function gift(area) {
    learner = load();
    if (!owned(area)) { map(); return; }
    introLevel = null; sess = null; driveId = null; outOfFuel = false; giftArea = area; showFuel();
    const drives = Bank.driveScenarios.filter(s => s.area === area), all = roadmap.chapters.map(c => c.area), have = all.filter(owned);
    ctx.app.innerHTML = `<section class="rmintro rm-reward" data-rmrewardpage="${area}">
      <button class="ghost" data-rm="map"><span class="arrow" aria-hidden="true">←</span> ${R('toMap')}</button>
      <div class="rm-prize">${CONFETTI}${goodie(area)}
        <h2>${areaName(area)}</h2><p>${R('giftDone')}. ${R('giftGot')}: <b>${R('goodie_' + area)}</b></p></div>
      <h3>${R('reviewTitle')}</h3>
      <p>${R('reviewText')}</p>
      <button type="button" class="primary" data-rm="review">${R('reviewStart')}</button>
      <h3>${R('lessonTitle')}</h3>
      ${drives.length ? `<div class="rm-lessons">${drives.map(d => `<button type="button" class="ghost" data-rmdriveopen="${d.id}">${root.DSStart.icon('car')} ${tx(d.title)}</button>`).join('')}</div><p class="muted">${R('driveWait')}</p>` : `<p class="muted">${R('lessonNone')}</p>`}
      <h3>${R('gloveBox')} <small>${R('gloveCount').replace('{n}', have.length).replace('{t}', all.length)}</small></h3>
      <ul class="rm-glove">${all.map(a => `<li${owned(a) ? '' : ' class="missing"'}>${goodie(a)}<span>${R('goodie_' + a)}${owned(a) ? '' : `<small>${R('goodieMissing')}</small>`}</span></li>`).join('')}</ul>
    </section>`;
    root.scrollTo(0, 0);
  }

  function beginReview(area) {
    learner = load();
    const items = roadmap.chapters.find(c => c.area === area).levels.flatMap(l => l.itemIds).map(id => byId.get(id));
    const now = Date.now(), seed = 'review|' + area + '|' + now + '|' + Math.floor(Math.random() * 1e9);
    const itemIds = Core.learner.nextSession(learner, [...new Set(items)], { n: REVIEW_N, seed, now });
    giftArea = null;
    sess = { roundId: ctx.storage.id(), review: area, seed, itemIds, i: 0, answers: {}, startedAt: now, done: false, view: 'question' };
    ctx.keepRound(true);
    openQuestion();
  }
  /** What the round is called: its level, or the chapter it revises. */
  const roundTitle = () => sess.review ? `${R('reviewTitle')}: ${areaName(sess.review)}` : levelTitle(levelById.get(sess.levelId));

  function driveIntro(id) {
    learner = load();
    introLevel = null; sess = null; giftArea = null; driveId = id;
    const sc = driveById(id), state = Core.scenarios.status(sc, learner.levels, null);
    ctx.app.innerHTML = `<section class="rmintro prmode" data-rmdriveintro="${id}" data-rmdrive="${state}">
      <button class="ghost" data-rm="map"><span class="arrow" aria-hidden="true">←</span> ${R('toMap')}</button>
      <h2 class="iconhead">${root.DSStart.icon('car')} ${tx(sc.title)}</h2>
      <p>${tx(sc.goal)}</p>
      <ul class="rules">
        <li>${R('driveAfter')}: <b>${levelTitle(levelById.get(Core.scenarios.opensAfter(sc)))}</b></li>
        <li>${R('drive_' + state)}</li>
      </ul>
      <p class="note">${R('driveWait')}</p>
    </section>`;
    root.scrollTo && root.scrollTo(0, 0);
  }

  function map() {
    learner = load(); outOfFuel = false; giftArea = null; showFuel();
    introLevel = null; sess = null; driveId = null;
    const all = rows();
    const byLevel = new Map(all.map(r => [r.level.id, r]));
    const current = RM.nextUp(roadmap, learner.levels);
    const done = all.filter(r => r.status === 'completed').length;
    ctx.app.innerHTML = `<section class="rmmap" data-rmmap>
      <button class="ghost" data-rm="menu"><span class="arrow" aria-hidden="true">←</span> ${R('toMenu')}</button>
      <h2>${R('title')}</h2>
      <p class="note">${R('intro').replace('{p}', RM.PASS_PERCENT)}</p>
      <p class="rm-summary" data-rmsummary>${R('levelsDone').replace('{n}', done).replace('{t}', all.length)}</p>
      ${current ? `<p><button class="primary" data-rmgo="${current.id}">${R('continue')}: ${levelTitle(current)}</button></p>` : ''}
      <ol class="rm-route" data-rmroute>
      ${roadmap.chapters.map((c, i) => {
        const ls = c.levels.map(l => byLevel.get(l.id));
        const completed = ls.filter(r => r.status === 'completed').length;
        const stops = ls.reduce((n, r) => n + 1 + drivesAfter(r.level.id).length, 1);   // and the reward
        return `<li class="rm-chapter" data-rmchapter="${c.area}" data-rmchapter-state="${chapterState(ls)}">
          <h3 class="rm-chapter-head">${areaName(c.area)} <small>${completed}/${ls.length}</small></h3>
          <ol class="rm-steps" style="--rm-art:${artCycles(stops)}">${ls.map(r => step(r, current && current.id) + drivesAfter(r.level.id).map(driveStop).join('')).join('')}${giftStop(c.area)}</ol>${i < roadmap.chapters.length - 1 ? roadOn(stops) : ''}
        </li>`;
      }).join('')}
      </ol>
    </section>`;
    // A learner who has begun lands where they are; a new one reads the page from the top.
    const here = done ? ctx.app.querySelector('[data-rmcurrent]') : null;
    if (here) here.scrollIntoView({ block: 'center' }); else root.scrollTo && root.scrollTo(0, 0);
  }

  /** The road from a chapter's last stop over to the left, where the next chapter's first stop is. 100 = one sway. */
  function roadOn(stops) {
    const x = [-100, -61.74, 0, 61.74, 100, 61.74, 0, -61.74][(stops - 1) % 8];
    return `<svg class="rm-join" aria-hidden="true" viewBox="-110 0 220 100" preserveAspectRatio="none"><path d="M${x} 0C${x} 62 -100 38 -100 100"/></svg>`;
  }

  /** How many bends of the road (8 stops each) have whole scenery beside them: one picture by stops 1-3, one by 4-6. */
  function artCycles(stops) {
    const right = Math.floor((stops + 5) / 8), left = Math.floor((stops + 2) / 8);
    return right > left ? left + .3 : left ? left - .3 : 0;
  }

  /** Home: the bend of the map (8 stops) where the learner is now. Whole bends, so stops, road and scenery line up as on the map. */
  function bendOf(current, byLevel) {
    const c = roadmap.chapters.find(x => x.area === current.area), ls = c.levels.map(l => byLevel.get(l.id));
    const stops = [];
    ls.forEach(r => { stops.push([r.level.id, step(r, current.id)]); drivesAfter(r.level.id).forEach(d => stops.push([d.id, driveStop(d)])); });
    stops.push(['gift', giftStop(c.area)]);
    const from = Math.floor(stops.findIndex(x => x[0] === current.id) / 8) * 8, bend = stops.slice(from, from + 8);
    return `<div class="rmmap rm-home-bend" data-rmmap><ol class="rm-route"><li class="rm-chapter" data-rmchapter="${c.area}" data-rmchapter-state="${chapterState(ls)}">
      <h3 class="rm-chapter-head">${areaName(c.area)} <small>${ls.filter(r => r.status === 'completed').length}/${ls.length}</small></h3>
      <ol class="rm-steps" style="--rm-art:${artCycles(bend.length)}">${bend.map(x => x[1]).join('')}</ol>
    </li></ol></div>`;
  }

  /** The start-page strip: the same route in one line per chapter, and a way straight back in. Shown only
   * once a level has been played on Theory/Statistics; on Home the route is the main entry even for a new learner. */
  function homeStrip(l, onHome = false, drives = null) {
    ensureRoadmap();
    const lv = (l && l.levels) || {};
    if (!onHome && !Object.keys(lv).length) return '';
    const all = RM.statuses(roadmap, lv);
    const byLevel = new Map(all.map(r => [r.level.id, r]));
    const current = RM.nextUp(roadmap, lv);
    const done = all.filter(r => r.status === 'completed').length;
    const chapters = roadmap.chapters.map((c, i) => {
      const ls = c.levels.map(x => byLevel.get(x.id));
      const n = ls.filter(r => r.status === 'completed').length;
      const here = current && current.area === c.area;
      if (onHome) { const d = driveState(c.area, lv, drives); return `<li data-rmchapter="${c.area}" data-rmchapter-state="${chapterState(ls)}" style="flex-grow:${ls.length}"${here ? ' data-rmcurrent aria-current="step"' : ''}>
        <i style="width:${n / ls.length * 100}%" aria-hidden="true"></i><span class="visually-hidden">${areaName(c.area)} ${n}/${ls.length}
        <span data-rmdrive="${d.state}"${d.id ? ` data-rmdrive-id="${d.id}"` : ''} role="img" aria-label="${driveLabel(d)}"></span></span>
      </li>`; }
      return `<li class="rm-home-chapter" data-rmchapter="${c.area}" data-rmchapter-state="${chapterState(ls)}"${here ? ' data-rmcurrent aria-current="step"' : ''}>
        <span class="rm-home-dot" aria-hidden="true"></span><span class="rm-home-name">${areaName(c.area)}</span> <small>${n}/${ls.length}</small></li>`;
    }).join('');
    if (onHome) showFuel();
    if (onHome) return `<section class="rm-home--dashboard" data-rmhome aria-labelledby="rmhomehead">
      <h2 id="rmhomehead">${R('homeTitle')}</h2>
      ${current ? bendOf(current, byLevel) : `<p class="rm-home-next">${R('allDone')}</p>`}
      <p class="rm-summary" data-rmsummary>${R('levelsDone').replace('{n}', done).replace('{t}', all.length)}</p>
      <ol class="rm-home-bar" data-rmroute>${chapters}</ol>
      <div class="rm-home-actions">
        ${current ? `<button class="primary" data-rmgo="${current.id}">${R('continue')}: ${current.kind === 'exam' ? R('examTitle') : `${R('level')} ${current.index + 1}`}</button>` : ''}
        <button class="ghost" data-mode="roadmap">${R('showMap')}</button>
      </div>
    </section>`;
    return `<section class="rm-home" data-rmhome aria-labelledby="rmhomehead">
      <h2 id="rmhomehead">${R('title')}</h2>
      <p class="rm-summary" data-rmsummary>${R('levelsDone').replace('{n}', done).replace('{t}', all.length)}</p>
      <ol class="rm-home-route" data-rmroute>${chapters}</ol>
      ${current ? `<p class="rm-home-next">${R('nextUp')}: <b>${levelTitle(current)}</b></p>` : `<p class="rm-home-next">${R('allDone')}</p>`}
      <div class="rm-home-actions">
        ${current ? `<button class="primary" data-rmgo="${current.id}">${R('continue')}</button>` : ''}
        <button class="ghost" data-mode="roadmap">${R('showMap')}</button>
      </div>
    </section>`;
  }

  /** Home's round start button: the next level, or the map when every level is done. */
  function startButton(l) {
    ensureRoadmap();
    const next = RM.nextUp(roadmap, (l && l.levels) || {});
    if (!next) return `<button type="button" class="ck-start" data-mode="roadmap"><span>${R('showMap')}</span></button>`;
    return `<button type="button" class="ck-start" data-rmgo="${next.id}"><span class="visually-hidden">${R('continue')}: ${areaName(next.area)} </span>
      <span>${next.kind === 'exam' ? R('examTitle') : `${R('level')} ${next.index + 1}`}</span><small>${next.itemIds.length} ${R('questionsShort')}</small></button>`;
  }

  /** Theory page: the one thing to do next, as a large card. Nothing when every level is done. */
  function continueCard(l) {
    ensureRoadmap();
    const current = RM.nextUp(roadmap, (l && l.levels) || {});
    if (!current) return '';
    const started = l && l.levels && Object.keys(l.levels).length;
    return `<section class="nextcard" data-rmcontinue>
      <p>${R(started ? 'nextUp' : 'homeTitle')}</p>
      <h3>${levelTitle(current)}</h3>
      <button type="button" class="primary" data-rmgo="${current.id}">${R(started ? 'continue' : 'start')} · ${current.itemIds.length} ${R('questionsShort')}</button>
    </section>`;
  }

  /* ---------- the fuel tank (fuel.js) ---------- */
  const Fuel = root.DSFuel;
  const fuelText = k => R(k).replace('{n}', Fuel.left()).replace('{t}', Fuel.SIZE);
  function showFuel(spent) { Fuel.paint(fuelText('fuelLeft'), spent); }

  /** No fuel, no levels: where every way into a level leads until tomorrow. A level under way ends here too. */
  function emptyTank() {
    introLevel = null; sess = null; driveId = null; giftArea = null; outOfFuel = true;
    ctx.keepRound(); showFuel();
    ctx.app.innerHTML = `<section class="rmintro fuel-empty" data-rmfuelempty>
      ${Fuel.gauge()}
      <h2 tabindex="-1">${R('fuelEmpty')}</h2>
      <p>${R('fuelTomorrow')}</p>
      <button type="button" class="primary" data-mode="weak">${R('fuelPractise')}</button>
      <button type="button" class="ghost" data-rm="map">${R('toMap')}</button>
      <p class="muted">${R('fuelFree')}</p>
    </section>`;
    root.scrollTo(0, 0);
    root.Board.focusOn(ctx.app.querySelector('h2'));
  }

  function intro(levelId) {
    if (!Fuel.left()) { emptyTank(); return; }
    outOfFuel = false; giftArea = null; showFuel();
    learner = load();
    introLevel = levelId; sess = null; driveId = null;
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
        <li>${fuelText('fuelRule')}</li>
      </ul>
      ${retry ? `<p class="note">${R('bestSoFar')}: <b>${row.best}%</b>${row.status === 'completed' ? ' · ' + R('status_completed') : ''}</p>` : ''}
      <button class="primary" data-rm="start">${retry ? R('retry') : R('start')}</button>
      <p class="muted">${R('practiceOnly')}</p>
    </section>`;
  }

  function begin(levelId) {
    if (!Fuel.left()) { emptyTank(); return; }
    learner = load();
    const level = levelById.get(levelId);
    const now = Date.now(), seed = levelId + '|' + now + '|' + Math.floor(Math.random() * 1e9);
    const itemIds = Core.shuffle(level.itemIds, Core.rng(seed));
    sess = { roundId: ctx.storage.id(), levelId, seed, itemIds, i: 0, answers: {}, startedAt: now, done: false, view: 'question' };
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
    sess.view = 'question'; showFuel(!sess.review && sess.answers[q().id] !== undefined && !isRight(q().id));
    const item = q(), chosen = sess.answers[item.id], answered = chosen !== undefined;
    ctx.app.innerHTML = `<section class="exam rmrun">
      <div class="exbar"><span class="exqn" id="questionNumber">${R('qOf')} ${sess.i + 1} ${R('of')} ${sess.itemIds.length} · ${topicName(item.topic)}</span></div>
      <div class="prog" role="progressbar" aria-labelledby="questionNumber" aria-valuemin="0" aria-valuemax="${sess.itemIds.length}" aria-valuenow="${sess.i}"><i style="width:${(sess.i / sess.itemIds.length) * 100}%"></i></div>
      <p class="note">${roundTitle()}</p>
      <h2 class="exstem" id="questionStem">${tx(item.stem)}</h2>
      ${window.DSSituation ? window.DSSituation.picture(item) : ''}
      <div class="choices" role="group" aria-labelledby="questionStem">
        ${orderOf(item.id).map((id, n) => {
          const cls = !answered ? '' : id === item.correct ? ' ok' : id === chosen ? ' bad' : '';
          return `<button type="button" class="choice${cls}" aria-pressed="${chosen === id}" data-opt="${id}"${answered ? ' disabled' : ''}><span class="ctext">${optText(item, id)}</span><kbd aria-hidden="true">${n + 1}</kbd></button>`;
        }).join('')}
      </div>
      ${answered ? feedback(item) : ''}
      <div class="exfoot"><button class="ghost" data-rm="map">${R('toMap')}</button></div>
      <p id="rmlive" aria-live="polite">${sess.saving ? tx(D.UI.savingProgress) : ''}</p>
    </section>`;
    const nb = ctx.app.querySelector('[data-rm="next"]'); if (nb) root.Board.focusOn(nb, nb.closest('.fb'));
  }

  function feedback(item) {
    const ok = isRight(item.id), last = sess.i === sess.itemIds.length - 1;
    const msg = (ok ? D.UI.ok : D.UI.bad)[sess.i % 3];
    const srcs = item.fact_ids.map(f => Bank.facts[f]).filter(Boolean);
    return `<div class="fb ${ok ? 'ok' : 'bad'}" role="status"><h3>${tx(msg)}</h3><p>${tx(item.explanation)}</p>
      ${ok || sess.review ? '' : `<p class="fuel-spent">${fuelText('fuelSpent')}</p>`}
      <small>${R('source')}: ${srcs.map(s => `<a href="${s.url}" target="_blank" rel="noopener noreferrer">${s.source}</a>`).join(' · ')}</small>
      ${ok ? '' : (window.DSSituation ? window.DSSituation.offer(item) : '')}
      <div class="fbrow"><span></span><button class="primary" data-rm="next">${last ? R('seeResult') : R('next')} <span class="arrow-fwd" aria-hidden="true">→</span></button></div></div>`;
  }

  function answer(optId) {
    if (!sess || sess.done || sess.view !== 'question') return;
    const item = q();
    if (sess.answers[item.id] !== undefined || !item.options.some(o => o.id === optId)) return;
    sess.answers[item.id] = optId;
    if (!sess.review && !isRight(item.id)) Fuel.burn();
    const current = sess, last = sess.i === sess.itemIds.length - 1;
    const saving = ctx.recordAnswer(sess, item, optId, last ? sess.levelId : undefined,
      last && sess.levelId ? RM.percent(correctCount(), sess.itemIds.length) : undefined);
    current.saving = saving;
    question();
    saving.then(() => {
      if (current.saving !== saving) return;
      current.saving = null;
      const status = ctx.app.querySelector('#rmlive');
      if (current === sess && status) status.textContent = '';
    });
  }

  function next() {
    if (!sess || sess.done || sess.answers[q().id] === undefined) return;
    if (sess.i >= sess.itemIds.length - 1) { finish(); return; }
    if (!sess.review && !Fuel.left()) { emptyTank(); return; }
    sess.i++; openQuestion();
  }

  async function finish() {
    sess.done = true; sess.endedAt = Date.now();
    const current = sess;
    ctx.keepRound();
    await current.saving;
    if (ctx.onSessionDone) ctx.onSessionDone();
    if (sess === current && !ctx.isSettings()) result();
  }

  /* A few coloured slips behind the ring when a level is passed. Fixed places, so it is the same every time; it only
   * moves when the learner has not asked for less motion (dashboard.css). */
  const CONFETTI = `<svg class="confetti" viewBox="0 0 350 210" aria-hidden="true" focusable="false">${Array.from({ length: 40 }, (_, i) => {
    const x = (i * 83) % 345, y = (i * 57) % 200;
    return `<rect x="${x}" y="${y}" width="${5 + i % 4}" height="${9 + i % 5}" rx="1.5" transform="rotate(${i * 37} ${x} ${y})" class="c${i % 4}"/>`;
  }).join('')}</svg>`;

  /** The level just played and its neighbours on the path: at most five stops. */
  function around(all, id) {
    const at = all.findIndex(r => r.level.id === id), from = Math.max(0, Math.min(at - 1, all.length - 5));
    return all.slice(from, from + 5);
  }

  function result() {
    sess.view = 'result';
    learner = load(); // pick up the just-recorded level before deciding what is unlocked next
    const level = levelById.get(sess.levelId), review = sess.review;
    const n = sess.itemIds.length, ok = correctCount(), pct = RM.percent(ok, n), pass = !review && RM.isPass(pct);
    const reward = pass && level.kind === 'exam' ? level.area : null;
    const wrong = sess.itemIds.filter(id => !isRight(id)).map(id => byId.get(id));
    const all = rows();
    const nextId = pass ? nextLevelAfter(sess.levelId) : null;
    ctx.app.innerHTML = `<section class="result exresult rmresult">
      ${pass ? CONFETTI : ''}
      ${root.DSStart.scoreRing(ok, n, pct + '%', pass)}
      <h2 class="${review ? '' : pass ? 'pass' : 'fail'}">${review ? R('reviewDone') : pass ? R('levelPassed') : R('levelMissed')}</h2>
      <p class="bigscore sr"><b>${ok}</b> ${R('scoreOf')} ${n} · ${pct}%</p>
      <p class="muted">${roundTitle()}${review ? '' : ` · ${R('passLevel')} ${RM.PASS_PERCENT}%`}</p>
      <div class="kpis two">
        <div><b>+${n * Core.xp.XP_PER_ANSWER}</b><small>${R('xpAnswers')}</small></div>
        <div><b>${all.filter(r => r.status === 'completed').length}/${all.length}</b><small>${R('levelsShort')}</small></div>
      </div>
      ${nextId ? `<ol class="rm-after" aria-hidden="true">${around(all, sess.levelId).map(r => `<li class="${r.status}${r.level.id === nextId ? ' here' : ''}">${r.level.kind === 'exam' ? root.DSStart.icon('flag') : levelLabel(r.level)}</li>`).join('')}</ol>` : ''}
      ${pass ? drivesAfter(sess.levelId).map(sc => `<p class="note" data-rmdriveoffer="${sc.id}">${root.DSStart.icon('car')} ${R('driveNext')}: <button type="button" class="ghost" data-rmdriveopen="${sc.id}">${tx(sc.title)}</button></p>`).join('') : ''}
      <section class="review">${wrong.length ? `<h3>${R('review')}</h3>` : ''}
        ${wrong.length ? wrong.map(it => {
          const mine = sess.answers[it.id];
          const srcs = it.fact_ids.map(f => Bank.facts[f]).filter(Boolean);
          return `<article class="rv"><h4>${tx(it.stem)}</h4>
            <p class="bad">${R('yourAnswer')}: ${mine ? optText(it, mine) : '<i>' + R('noAnswer') + '</i>'}</p>
            <p class="good">${R('correctAnswer')}: ${optText(it, it.correct)}</p>
            <p>${tx(it.explanation)}</p>
            <p class="src">${R('source')}: ${srcs.map(s => `<a href="${s.url}" target="_blank" rel="noopener noreferrer">${s.source}</a>`).join(' · ')}</p>
            ${window.DSSituation ? window.DSSituation.offer(it) : ''}</article>`;
        }).join('') : `<p class="allright">${R('allRight')}</p>`}
      </section>
      <p class="muted">${R('practiceOnly')}</p>
      <div class="exfoot rm-next">
        <button class="ghost" data-rm="retry">${R('tryAgain')}</button>
        ${reward ? `<button class="ghost" data-rm="map">${R('toMap')}</button><button class="primary" data-rmrewardopen="${reward}">${R('giftFetch')}</button>` : nextId ? `<button class="ghost" data-rm="map">${R('toMap')}</button><button class="primary" data-rm="continue">${R('nextLevel')}</button>` : `<button class="primary" data-rm="map">${R('toMap')}</button>`}
      </div>
    </section>`;
    root.scrollTo && root.scrollTo(0, 0);
  }

  /* ---------- wiring ---------- */
  function render() {
    ensureRoadmap();
    if (sess) { sess.done ? result() : question(); return; }
    if (outOfFuel) { emptyTank(); return; }
    if (introLevel) { intro(introLevel); return; }
    if (driveId) { driveIntro(driveId); return; }
    if (giftArea) { gift(giftArea); return; }
    map();
  }

  function onClick(e) {
    if (!ctx.active()) return;
    const opt = e.target.closest('[data-opt]');
    if (opt) { answer(opt.dataset.opt); return; }
    const lvl = e.target.closest('[data-rmlevel]');
    if (lvl && !lvl.disabled) { intro(lvl.dataset.rmlevel); return; }
    const dr = e.target.closest('[data-rmdriveopen]');
    if (dr) { driveIntro(dr.dataset.rmdriveopen); return; }
    const gf = e.target.closest('[data-rmrewardopen]');
    if (gf && !gf.disabled) { gift(gf.dataset.rmrewardopen); return; }
    const a = e.target.closest('[data-rm]'); if (!a) return;
    switch (a.dataset.rm) {
      case 'menu': ctx.home(); break;
      case 'map': map(); break;
      case 'start': begin(introLevel); break;
      case 'retry': if (sess && sess.review) beginReview(sess.review); else begin(sess ? sess.levelId : introLevel); break;
      case 'review': if (giftArea) beginReview(giftArea); break;
      case 'next': next(); break;
      case 'continue': { const n = nextLevelAfter(sess.levelId); sess = null; if (n) intro(n); else map(); break; }
    }
  }

  function onKey(e) {
    if (!ctx.active() || ctx.isSettings() || !sess || sess.done || sess.view !== 'question') return;
    const item = q(), answered = sess.answers[item.id] !== undefined;
    if (!answered && /^[1-4]$/.test(e.key)) { const id = orderOf(item.id)[Number(e.key) - 1]; if (id) answer(id); }
    else if (answered && (e.key === 'Enter' || e.key === ' ')) {
      if (e.defaultPrevented || e.target.closest?.('button, a, [data-situation]')) return;
      e.preventDefault(); next();
    }
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', onClick);
    document.addEventListener('keydown', onKey);
  }
  /** Open on the map (the roadmap has no single "start" screen — the map IS the entry point). */
  function open() { ensureRoadmap(); map(); }
  /** Open straight on a level's intro (the start page's and the map's "continue"). A level that is locked,
   * or an id that does not exist, lands on the map instead: the button can be stale after a sync. */
  function openAt(levelId) {
    ensureRoadmap(); sess = null; learner = load();
    const r = rows().find(x => x.level.id === levelId);
    const next = r && r.status !== 'locked' && RM.nextUp(roadmap, learner.levels);
    if (next) intro(next.id); else map();
  }
  /** The level in progress, for a page that is about to go away (app.js), and back again. */
  function snapshot() { return sess && !sess.done ? { ...sess, saving: null } : null; }
  function restore(s) {
    ensureRoadmap();
    const chapter = s.review && roadmap.chapters.find(c => c.area === s.review), level = levelById.get(s.levelId);
    const allowed = chapter ? chapter.levels.flatMap(l => l.itemIds) : level ? level.itemIds : null;
    if (!allowed || !ctx.validRound(s, chapter ? REVIEW_N : allowed.length) || !s.itemIds.every(id => allowed.includes(id))) return false;
    sess = s; learner = load();
    return true;
  }
  /** Leave to the home menu. A level in progress is discarded; the learner model keeps every answer already given. */
  function leave() { outOfFuel = false; giftArea = null; introLevel = null; sess = null; driveId = null; }

  root.DSRoadmap = { startButton, fuelText: () => fuelText('fuelLeft'), continueCard, init, open, openAt, render, leave, homeStrip, snapshot, restore };
})(typeof window !== 'undefined' ? window : globalThis);
