/* The start page: who you are, and how far you are from the licence.
 * Rendering only - the numbers come from packages/core (progress.js, learner.js), the account state from sync.js. */
(function (root) {
  'use strict';
  if (!root.DSCore || !root.DSBank || !root.DS) return;
  const D = root.DS, Core = root.DSCore, Bank = root.DSBank, L = root.DSCore.learner, PG = root.DSCore.progress, CH = root.DSChat;
  let ctx = null;
  let cache = { key: null, value: null };          // cheap now, but it still walks the whole bank

  const S = k => ctx.t(D.UI.start[k]);
  const U = k => ctx.t(D.UI[k]);   // the few strings that live at the UI root, e.g. the level/XP labels
  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const pct = x => Math.round(x * 100);
  /* Keep positive probabilities distinct from zero, and near-certainty distinct from certainty. */
  const chance = x => (x > 0 && x < 0.01 ? '<1' : x >= 0.995 && x < 1 ? '>99' : String(pct(x))) + '%';

  /** Cached so re-rendering for the same answers does not walk the bank again. */
  function readiness(learner) {
    const key = L.readinessCount(learner, Bank.items) + ':' + JSON.stringify(learner.thetas);
    if (cache.key !== key) cache = { key, value: L.readinessOf(learner, { items: Bank.items, blueprint: Core.PROVLAGE }) };
    return cache.value;
  }

  /** God morgon / Hej / God kväll, by the clock on this device. */
  function greetWord(hour) {
    if (hour >= 5 && hour < 10) return S('greetMorning');
    if (hour >= 17 && hour < 23) return S('greetEvening');
    return S('greetDay');
  }

  function syncLabel() {
    const last = ctx.sync.lastSync();
    return last ? S('syncedAt') + ' ' + new Date(last).toLocaleDateString(ctx.lang()) : S('notSynced');
  }

  /** Top of Profile: the greeting, and whether progress is only in this browser. */
  function accountStrip() {
    const name = ctx.displayName(), sync = ctx.sync, signedIn = sync.configured() && sync.signedIn();
    const hello = greetWord(new Date().getHours());
    // Signed in but nameless: the account can carry a name to every device, so it is worth one nudge.
    const nudge = signedIn && !name ? `<p class="hint"><button class="linkbtn" data-start="account">${S('nameNudge')}</button></p>` : '';
    return `<section class="acctstrip">
      <p class="greet">${name ? `${hello}, ${esc(name)}!` : `${hello}!`}</p>${savedLine()}${nudge}
    </section>`;
  }
  /** Where the progress is kept, in one line. */
  function savedLine() {
    const sync = ctx.sync;
    return `<p class="st-saved">${sync.configured() && sync.signedIn()
      ? `<span class="dot-ok" aria-hidden="true">●</span> ${esc(sync.session().user.email || '')} · <span data-sync-label>${syncLabel()}</span>`
      : `${S('guest')}${sync.configured() ? ` <button class="linkbtn" data-start="account">${S('guestCta')}</button>` : ''}`}</p>`;
  }

  /** Total XP: derived live from the synced learner document (every theory answer, every cleared map level) plus
   * the old local XP from the junction/quiz/sign games (packages/core/src/xp.js). The one place the start page,
   * the dashboard and the result screen get XP from. Never stored, so it cannot drift from what was done. */
  function xpTotal(learner) { return Core.xp.xpOf(learner, ctx.xp()).total; }

  /** The last five weeks, one square a day, from the saved answers per day and nothing else. Days before the
   *  first saved one are drawn as unknown, not as "no practice": older answers were saved without a date. */
  const WEEKS = 5;
  function calendar(learner) {
    const days = learner.days || {}, first = Object.keys(days).sort()[0];
    if (!first) return '';
    const today = Core.learner.dayKey(Date.now());
    const date = key => { const [y, m, d] = key.split('-').map(Number); return new Date(y, m - 1, d, 12); };
    const at = key => (date(key).getDay() + 6) % 7;   // Monday first
    const lang = document.documentElement.lang || 'sv';
    const name = (key, opts) => date(key).toLocaleDateString(lang, opts);
    const shift = (key, n) => { const t = date(key); t.setDate(t.getDate() + n); return Core.learner.dayKey(t.getTime()); };
    const start = shift(today, -at(today) - 7 * (WEEKS - 1));
    const keys = Array.from({ length: 7 * WEEKS }, (x, i) => shift(start, i));
    const seen = keys.filter(k => k <= today && days[k] > 0);
    const cells = keys.map(k => {
      const n = days[k] || 0, later = k > today, unknown = k < first;
      const cls = later ? 'later' : unknown ? 'unknown' : n >= PG.DAILY_GOAL ? 'full' : n ? 'some' : 'none';
      const say = later ? '' : `${name(k, { day: 'numeric', month: 'long' })}: ${unknown ? S('calUnknown') : n + ' ' + (n === 1 ? S('answerOne') : S('answers'))}`;
      return `<li class="${cls}${k === today ? ' today' : ''}" data-day="${k}"${say ? ` title="${esc(say)}"` : ' aria-hidden="true"'}><span aria-hidden="true">${date(k).getDate()}</span>${say ? `<span class="sr">${esc(say)}</span>` : ''}</li>`;
    }).join('');
    const total = seen.reduce((sum, k) => sum + days[k], 0);
    return `<section class="practicecal" aria-labelledby="calhead">
      <div><h2 id="calhead">${S('calTitle')}</h2>
        <p class="calsum"><b>${seen.length}</b> ${seen.length === 1 ? S('calDay') : S('calDays')} · <b>${total}</b> ${total === 1 ? S('answerOne') : S('answers')}</p>
        <p class="hint">${S('calSpan')}</p>
        <ul class="calkey" aria-hidden="true"><li><i class="some"></i>1–${PG.DAILY_GOAL - 1} ${S('answers')}</li><li><i class="full"></i>${PG.DAILY_GOAL}+ ${S('answers')}</li></ul>
      </div>
      <div class="calgrid"><ol class="calhead" aria-hidden="true">${keys.slice(0, 7).map(k => `<li>${esc(name(k, { weekday: 'narrow' }))}</li>`).join('')}</ol><ol>${cells}</ol></div>
    </section>`;
  }

  /** Where the questions come from, how old the check is, and what is still missing.
   * Lives in its own Settings sub-page; the page chrome supplies the heading, so no h3 here. */
  function about() {
    const m = (Bank.meta || {});
    const fill = (k, vals) => String(S(k)).replace(/\{(\w)\}/g, (x, g) => vals[g]);
    return `<section class="about">
      <p class="hint tiny">${fill('aboutCounts', { q: m.questions, f: m.facts, s: m.sources })}</p>
      <p class="hint tiny">${fill('aboutChecked', { d: m.checked })} ${S('aboutUnreviewed')}</p>
      <p class="hint tiny"><a href="https://github.com/AENOST/DriveSim/issues/new?labels=question" target="_blank" rel="noopener noreferrer">${S('aboutReport')}</a></p>
    </section>`;
  }

  /* ---------- the five main pages: a picture, one red button and round glass buttons. Explanations open in a sheet. ---------- */
  const A = k => ctx.t(D.UI.dashboard[k]);
  const ICONS = {
    message: '<path d="M3 4h18v13H9l-5 4v-4H3Z" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/><path d="M7 9h10m-10 4h7" stroke="currentColor" stroke-width="2" stroke-linecap="round"/>',
    gear: '<circle cx="12" cy="12" r="3.5" fill="none" stroke="currentColor" stroke-width="2"/><path d="M12 2v3m0 14v3M2 12h3m14 0h3M5 5l2 2m10 10 2 2m0-14-2 2M7 17l-2 2" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"/>',
    info: '<circle cx="12" cy="12" r="9" stroke="currentColor" stroke-width="2" fill="none"/><path d="M12 10v7m0-10h.01" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"/>',
    home: '<path d="m3 10 9-7 9 7v10a1 1 0 0 1-1 1h-5v-7H9v7H4a1 1 0 0 1-1-1Z"/>',
    theory: '<path d="M12 5c-3-3-6-3-10-2v16c4-1 7-1 10 2 3-3 6-3 10-2V3c-4-1-7-1-10 2v16M5 5v11m14-11v11" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"/>',
    simulator: '<path d="M7.5 5h9a4 4 0 0 1 3.8 3l2 8c.7 3-2.4 4.7-4.4 2.8L15 16H9l-2.9 2.8c-2 1.9-5.1.2-4.4-2.8l2-8a4 4 0 0 1 3.8-3Z"/><path d="M7.5 8v6m-3-3h6m6-2h.1m3 3h.1" class="cut" stroke-width="2" stroke-linecap="round"/>',
    stats: '<rect x="2" y="13" width="5" height="9" rx="1"/><rect x="9.5" y="7" width="5" height="15" rx="1"/><rect x="17" y="2" width="5" height="20" rx="1"/>',
    profile: '<circle cx="12" cy="7" r="4.3"/><path d="M4.5 21v-2.4a7.5 7.5 0 0 1 15 0V21Z"/>',
    // One line style for the whole app; emoji looked different on every phone.
    exam: '<path d="M2 9.5 12 5l10 4.5L12 14Zm4.5 2.4v4.6c3 2.3 8 2.3 11 0v-4.6M22 9.5V15" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"/>',
    weak: '<circle cx="12" cy="12" r="9" fill="none" stroke="currentColor" stroke-width="2"/><circle cx="12" cy="12" r="5" fill="none" stroke="currentColor" stroke-width="2"/><circle cx="12" cy="12" r="1.5"/>',
    blitz: '<path d="M13 2.5 5 13.5h6l-1 8 8-11h-6Z" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/>',
    roadmap: '<circle cx="6" cy="18.5" r="2.5" fill="none" stroke="currentColor" stroke-width="2"/><circle cx="18" cy="5.5" r="2.5" fill="none" stroke="currentColor" stroke-width="2"/><path d="M8.5 18.5H16a3.2 3.2 0 0 0 0-6.5H8a3.2 3.2 0 0 1 0-6.5h7.5" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"/>',
    cross: '<path d="M9 2v7H2m13-7v7h7M9 22v-7H2m13 7v-7h7M12 2v3m0 14v3M2 12h3m14 0h3" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"/>',
    quiz: '<circle cx="12" cy="12" r="9" fill="none" stroke="currentColor" stroke-width="2"/><path d="M9.3 9.5a2.7 2.7 0 1 1 3.9 2.4c-.8.4-1.2.9-1.2 1.8m0 3h.01" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round"/>',
    signs: '<path d="M4 4h16l-8 13.5Z" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/><path d="M12 17.5V22" stroke="currentColor" stroke-width="2" stroke-linecap="round"/>',
    car: '<path d="M3 16v-3.5l2-1L7 7h10l2 4.5 2 1V16Zm3-4.5h12" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/><circle cx="7.5" cy="16.5" r="2"/><circle cx="16.5" cy="16.5" r="2"/>',
    flag: '<path d="M6 22V3m0 1h13l-3 4.5 3 4.5H6" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"/>',
    lock: '<rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3" fill="none" stroke="currentColor" stroke-width="2.4"/>',
    play: '<path d="M6 3.5a1 1 0 0 1 1.55-.84l13 8.5a1 1 0 0 1 0 1.68l-13 8.5A1 1 0 0 1 6 20.5Z"/>',
    go: '<path d="m9 5 7 7-7 7" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"/>',
    flame: '<path d="M12.5 1.5c2.4 6.8-1 8.3-1 11 1.6-.7 2.7-2 3.1-4.1 3.3 2.8 5.2 5.4 5.2 8.3a7.8 7.8 0 1 1-15.6 0c0-3.1 1.8-5.8 4.4-8.6-.6 3 .3 4.3 1 5 .4-4.3 4-6.1 2.9-11.6Z"/>'
  };
  function icon(name) {
    return `<svg viewBox="0 0 24 24" fill="currentColor" class="dash-icon" aria-hidden="true" focusable="false">${ICONS[name]}</svg>`;
  }
  function navigation(view, mobile) {
    return (mobile ? ['home', 'theory', 'simulator', 'stats', 'profile'] : ['home', 'theory', 'simulator', 'stats'])
      .map(k => `<button type="button" class="dash-nav-btn" data-dashboard="${k}"${k === view ? ' aria-current="page"' : ''}>
        ${mobile ? icon(k) : ''}<span>${A(k)}</span>
      </button>`).join('');
  }
  /* What the learner opened last on Theory and Profile, in this browser only. It only decides which button is large. */
  const RECENT = 'drivesim.recent.v1';
  let recentMemory = null;
  function recent() {
    try { return recentMemory || JSON.parse(root.localStorage.getItem(RECENT)) || {}; } catch (e) { return {}; }
  }
  function remember(kind, k) {
    const now = { ...recent(), [kind]: k };
    recentMemory = null;
    try { root.localStorage.setItem(RECENT, JSON.stringify(now)); } catch (e) { recentMemory = now; }
  }

  /** A glass button with a drawing. `note` is the small line under the name, `say` the full text for screen readers. */
  function tile(attrs, art, big, label, { note, badge, say }) {
    const [a, b, drawing] = root.DSArt[art] || root.DSArt.about;
    return `<button type="button" class="rb${big ? ' rb-big' : ''}" ${attrs} style="--a:${a};--b:${b}"><span class="rb-pic">${drawing}${badge ? `<b class="rb-badge" aria-hidden="true">${esc(badge)}</b>` : ''}</span>
      <span class="rb-label">${label}</span>${note ? `<span class="rb-note" aria-hidden="true">${esc(note)}</span>` : ''}${say ? `<small class="visually-hidden">${say}</small>` : ''}</button>`;
  }
  /** The large ones first, then the rest in their usual order, `small` of them to share the rows below. */
  const tiles = (keys, big, draw) => { const rest = keys.filter(k => !big.includes(k)); return { small: rest.length, html: big.concat(rest).map(k => draw(k, big.includes(k))).join('') }; };
  /** One of the five pages. The picture comes from the stylesheet; the content sits low, where the thumb is. */
  const page = (k, title, body, corner = '') => `<div class="ck-page ck-page--${k}"><header class="ck-head"><h2>${title}</h2>${corner}</header><div class="ck-air" aria-hidden="true"></div>${body}</div>`;

  /** The score as a ring, for the result screens. The ring is the share of right answers, nothing else. */
  function scoreRing(ok, n, label, pass) {
    return `<div class="ring${pass ? ' pass' : ''}" style="--p:${n ? (ok / n) * 100 : 0}"><span>${ok}/${n}</span><small>${label}</small></div>`;
  }
  /** One small dial of the cockpit: a ring filled to `share`, and the figure it stands for. It opens its sheet. */
  function dial(share, figure, label, say, state, sheet) {
    const C = 2 * Math.PI * 30, ring = part => `<circle cx="38" cy="38" r="30" stroke-dasharray="${(C * .75 * part).toFixed(1)} ${C.toFixed(1)}"/>`;
    return `<button type="button" class="ck-dial" data-level="${state}" data-sheet="${sheet}" aria-label="${esc(say)}"><svg viewBox="0 0 76 68" aria-hidden="true" focusable="false">
      <g transform="rotate(135 38 38)">${ring(1)}${share > 0 ? ring(Math.min(1, share)) : ''}</g><text x="38" y="45">${figure}</text></svg><span aria-hidden="true">${label}</span></button>`;
  }
  /** Home: what is left in the tank, the next level and today's goal, with the learner's piece of the map under it. */
  function landing(learner) {
    const Fuel = root.DSFuel, left = Fuel.left(), d = PG.dailyProgress(learner, Date.now()), n = Math.min(d.today, d.goal);
    return page('home', `<span id="dash-headline">${A('headline')} <span>${A('headlineAccent')}</span></span>`, `<div class="ck-panel" data-cockpit>
        ${dial(left / Fuel.SIZE, left + ' l', A('fuel'), root.DSRoadmap.fuelText(), Fuel.level(left), 'fuel')}
        ${root.DSRoadmap.startButton(learner)}
        ${dial(n / d.goal, `${n}/${d.goal}`, S('goal'), `${S('goal')} ${n}/${d.goal}`, d.goalMet ? 'high' : 'goal', 'practice')}
      </div>
      ${root.DSRoadmap.homeMap(learner)}`).replace('ck-page--home', `ck-page--home${learner.answered ? '' : ' ck-new'}`);
  }

  const SHORT = { weak: 'weak', cross: 'junctions', quiz: 'rules', signs: 'signs' };   // the others are short already
  const MODES = ['exam', 'weak', 'blitz', 'cross', 'quiz', 'signs'];
  const mapDone = learner => !Core.roadmap.nextUp(Core.roadmap.build(Bank.items), learner.levels || {});
  /** Theory. On top the level that opened last; once the whole map is passed, practice in the area that is furthest behind.
   * Under it two large buttons (what was opened last, and the weakest area) and the rest small. `best`: saved best results. */
  function theory(learner, best) {
    const due = root.DSPractice.dueNow(), weak = weakestArea(learner), done = mapDone(learner), last = recent().mode;
    const keys = MODES.filter(k => !(done && k === 'weak')), behind = done ? 'exam' : 'weak';
    const first = keys.includes(last) && last !== behind ? last : keys.find(k => k !== behind);
    const mode = (k, big) => {
      const m = D.UI.modes[k], record = best[k] !== undefined && k !== 'weak' ? `${U('best')} ${best[k]}` : '';
      const figure = k === 'weak' ? (due ? `${due} ${ctx.t(D.UI.pr.dueBadge)}. ` : '') : record && record + '. ';
      const note = k === 'weak' ? (big && weak ? `${weak.label} ${weak.pct}%` : due ? `${due} ${ctx.t(D.UI.pr.dueBadge)}` : '')
        : record || (k === 'exam' ? `${Core.PROVLAGE.total} ${ctx.t(D.UI.rm.questionsShort)}` : '');
      return tile(`data-mode="${k}"`, k, big, SHORT[k] ? A(SHORT[k]) : ctx.t(m.name),
        { note, say: figure + (k === 'weak' && weak ? `${S('weakest')}: ${weak.label} ${weak.pct}%` : ctx.t(m.desc)) });
    };
    const list = tiles(keys, done ? [first, behind].filter((k, i, a) => a.indexOf(k) === i) : [first, behind], mode);
    return page('theory', A('theory'), `<section class="modes" aria-label="${A('theory')}">
        <div class="ck-go">${done ? `<button type="button" class="ck-start ck-wide" data-mode="weak">${icon('play')}<span>${weak ? `${esc(weak.label)} ${weak.pct}%` : ctx.t(D.UI.modes.weak.name)}</span></button>` : root.DSRoadmap.startButton(learner, true)}
          <button type="button" class="ck-round" data-mode="roadmap" aria-label="${ctx.t(D.UI.modes.roadmap.name)}">${icon('roadmap')}</button></div>
        <div class="rb-row" data-small="${list.small}">${list.html}</div>
      </section>
      <p class="hint keyshint">${U('keys')}</p>`);
  }

  /** The big dial on Statistics: expected score of the mock test, with the pass mark where the green part begins. */
  function scoreDial(right, total, pass) {
    const at = (v, r) => { const a = Math.PI * (1.08 - 1.16 * v / total); return `${(160 + r * Math.cos(a)).toFixed(1)} ${(158 - r * Math.sin(a)).toFixed(1)}`; };
    const label = (v, cls) => { const [x, y] = at(v, 104).split(' '); return `<text class="n${cls}" x="${x}" y="${+y + 5}">${v}</text>`; };
    let marks = '';
    for (let v = 0; v <= total; v += 2.5) {
      const ten = v % 10 === 0;
      marks += `<path class="tick${ten ? ' ten' : ''}${v >= pass ? ' ok' : ''}" d="M${at(v, 138)}L${at(v, ten ? 122 : 130)}"/>${ten && Math.abs(v - pass) > 4 ? label(v, v >= pass ? ' ok' : '') : ''}`;
    }
    return `<svg class="st-dial" viewBox="0 0 320 206" aria-hidden="true" focusable="false">
      <path class="zone" d="M${at(pass, 138)}A138 138 0 0 1 ${at(total, 138)}"/>${marks}${label(pass, ' ok')}
      <path class="needle" d="M${at(right, 118)}L${at(right, 66)}"/></svg>`;
  }
  const LESSONS = ['round', 'rain', 'fog', 'dark'];
  /* The driving lesson on the map that each picture belongs to (packages/question-bank, drive scenarios). */
  const DRIVE = { round: 'sc.trafikregler.korsningar', rain: 'sc.trafiksakerhet.halka', fog: 'sc.trafikregler.dimma', dark: 'sc.trafiksakerhet.morker' };
  /** The lesson to show large: the one the map opened last, or, with the whole map passed, the one in the area that is
   * furthest behind. Nobody can drive these yet, so nothing here says that a lesson was driven. */
  function topLesson(learner) {
    const drive = k => Bank.driveScenarios.find(s => s.id === DRIVE[k]);
    if (mapDone(learner)) {
      const areas = LESSONS.map(k => drive(k).area);
      const low = PG.weakestAreas(PG.areaBreakdown(learner, Bank.items), Infinity).find(a => areas.includes(a.area));
      if (low) return { k: LESSONS.find(k => drive(k).area === low.area), why: `${ctx.t(Bank.areas[low.area])} ${pct(low.p)}%` };
    }
    const order = Core.roadmap.flatten(Core.roadmap.build(Bank.items)).map(l => l.id), at = k => order.indexOf(Core.scenarios.opensAfter(drive(k)));
    const open = LESSONS.filter(k => Core.scenarios.unlocked(drive(k), learner.levels)).sort((a, b) => at(b) - at(a));
    return open.length ? { k: open[0], why: A('simNewest') } : { k: LESSONS[0], why: '' };
  }
  /** Real pictures from the 3D game. The page and every sheet say that the game itself is not here yet. */
  function simulator(learner) {
    const top = topLesson(learner), pic = (k, why) => `<button type="button" class="sim-pic" data-sheet="sim-${k}"><img src="assets/dashboard/game-${k}.webp" alt="" decoding="async"><span>${ctx.t(D.UI.simLessons[k])}${why ? ` <small>${esc(why)}</small>` : ''}</span></button>`;
    return page('simulator', A('simulator'), `<p class="ck-say">${A('simComing')}</p>
      <div class="sim-row">${pic(top.k, top.why)}${LESSONS.filter(k => k !== top.k).map(k => pic(k)).join('')}</div>
      <button type="button" class="ck-start ck-wide" data-mode="cross">${icon('play')}<span>${A('junctions')}</span></button>`);
  }

  /** Profile: who you are, and a button per page of settings (`rows` from app.js). Large: unread messages, else the account
   * while progress is only in this browser, else the page opened last. */
  function profile(rows, back) {
    const id = r => r.page || r.act, byId = k => rows.find(r => id(r) === k), unread = rows.find(r => r.badge), signedIn = ctx.sync.configured() && ctx.sync.signedIn();
    const top = unread ? id(unread) : signedIn && byId(recent().page) ? recent().page : 'account';
    const list = tiles(rows.map(id), [top], (k, big) => { const r = byId(k); return tile(r.page ? `data-setpage="${k}"` : `data-act="${k}"`, k, big, r.title, { note: big ? r.desc : '', badge: r.badge, say: r.desc }); });
    return `<section class="settings">${page('profile', A('profile'), `${accountStrip()}
      <nav class="setmenu rb-row" data-small="${list.small}" aria-labelledby="sethead">${list.html}</nav>`, back)
      .replace('<h2>', '<h2 tabindex="-1" id="sethead">')}</section>`;
  }

  /* ---------- the Statistics page: one question per tab, the most important one first ---------- */
  const TABS = ['now', 'areas', 'practice'];
  let statsTab = 'now';   // stays chosen while the app is open

  /** Tab 1: how far along am I, and what should I do next. */
  function statsNow(learner) {
    const est = readiness(learner), weak = weakestArea(learner), total = Core.PROVLAGE.total, pass = Core.PROVLAGE.pass;
    const left = Math.max(0, L.MIN_ANSWERS_FOR_READINESS - L.readinessCount(learner, Bank.items));
    const right = est ? Math.round(est.expectedScore) : 0, gap = pass - right;
    return `<section class="st-card st-ready" aria-labelledby="st-ready">
        <h3 id="st-ready">${S('ifToday')}</h3>
        ${est ? `<div class="st-gauge">${scoreDial(right, total, pass)}<p class="st-score"><span>${S('about')}</span> <b>${right}</b> <span>${S('ofRight').replace('{t}', total)}</span></p></div>
        <p class="st-pass">${S('passAt')} ${pass}</p>
        <p class="st-gap">${gap > 0 ? S('gapLeft').replace('{n}', gap) : S('gapNone')}</p>
        <p class="st-note">${S('chance')}: <b>${chance(est.probability)}</b>. ${S('note')}</p>` : `<p class="st-locked">${S('locked')} <b>${left} ${S('lockedLeft')}</b></p>`}
      </section>
      <section class="st-card st-next" aria-labelledby="st-next">
        <h3 id="st-next">${S('trainNext')}</h3>
        ${weak ? `<p class="st-weak"><span>${esc(weak.label)}</span> <b>${weak.pct}%</b></p>` : `<p>${S('trainAny')}</p>`}
        <button type="button" class="ck-start ck-wide" data-mode="weak">${icon('play')}<span>${S('trainStart')}</span></button>
      </section>`;
  }
  function statsPage(learner) {
    if (!learner.answered) return page('stats', A('statsCard'), `<div class="st-panel">${statsNow(learner)}</div>`);
    const body = { now: statsNow, areas: l => `<section class="st-card" aria-labelledby="st-areas"><h3 id="st-areas">${S('areasTitle')}</h3>${statsAreas(l)}</section>`, practice: statsPractice };
    return page('stats', A('statsCard'), `<div class="st-tabs" role="tablist" aria-label="${A('statsCard')}">${TABS.map(k =>
        `<button type="button" role="tab" id="st-tab-${k}" data-stab="${k}" aria-controls="st-panel-${k}" aria-selected="${k === statsTab}" tabindex="${k === statsTab ? 0 : -1}">${S('tab_' + k)}</button>`).join('')}</div>
      ${TABS.map(k => `<div class="st-panel st-panel--${k}" role="tabpanel" id="st-panel-${k}" aria-labelledby="st-tab-${k}"${k === statsTab ? '' : ' hidden'}>${body[k](learner)}</div>`).join('')}`);
  }
  function showTab(k, focus) {
    statsTab = k;
    ctx.app.querySelectorAll('[data-stab]').forEach(b => { const on = b.dataset.stab === k; b.setAttribute('aria-selected', on); b.tabIndex = on ? 0 : -1; if (on && focus) b.focus(); });
    TABS.forEach(t => { document.getElementById('st-panel-' + t).hidden = t !== k; });
    root.DSNav.move(ctx.app.querySelector('.st-tabs'));
    root.scrollTo(0, 0);
  }

  /** The five exam areas, weakest first; those without enough answers last, and they say so. */
  function statsAreas(learner) {
    const seen = new Set(learner.seen || []), rows = PG.areaBreakdown(learner, Bank.items);
    const order = rows.filter(a => a.enough).sort((a, b) => a.p - b.p).concat(rows.filter(a => !a.enough));
    return `<p class="hint">${S('areasHow')}</p>
      <ol class="st-areas">${order.map(a => {
        const tried = Bank.items.filter(i => i.area === a.area && seen.has(i.id)).length;
        return `<li data-area="${a.area}"><div class="arow"><span>${esc(ctx.t(Bank.areas[a.area]) || a.area)}</span><b>${a.enough ? pct(a.p) + '%' : `<span class="muted">${S('areaLocked')}</span>`}</b></div>
          ${a.enough ? `<div class="st-scale" aria-hidden="true"><i style="width:${pct(a.p)}%"></i><span style="inset-inline-start:${Core.PROVLAGE.pass / Core.PROVLAGE.total * 100}%"></span></div>` : ''}<small class="muted">${S('triedOf').replace('{n}', tried).replace('{m}', a.items)}</small></li>`;
      }).join('')}</ol>${weakTopics()}`;
  }
  /** Topics of the junction, rule and sign games with under 80% right after at least three tries, weakest first. */
  function weakTopics() {
    const list = Object.entries(ctx.topics()).filter(([k, v]) => D.TOPICS[k] && v.t >= 3).map(([k, v]) => [k, v.c / v.t])
      .filter(([, p]) => p < 0.8).sort((a, b) => a[1] - b[1]).slice(0, 3);
    return list.length ? `<section class="weak"><h3>${U('weak')}</h3><ul>${list.map(([k, p]) => `<li><span>${ctx.t(D.TOPICS[k])}</span><b>${pct(p)}%</b></li>`).join('')}</ul></section>` : '';
  }

  /** How much have I practised. */
  function statsPractice(learner) {
    const d = PG.dailyProgress(learner, Date.now()), lv = Core.xp.levelOf(xpTotal(learner));
    return `<section class="st-facts">
        <div><span>${S('factStreak')}</span><b>${d.streak}</b><small>${d.streak === 1 ? S('dayOne') : S('dayMany')}</small></div>
        <div><span>${S('goal')}</span><b>${Math.min(d.today, d.goal)}/${d.goal}</b><small>${d.goalMet ? S('goalDone') : S('answers')}</small></div>
        <div><span>${U('level')}</span><b>${lv.level}</b><small>${lv.total} ${U('xp')}</small></div>
      </section>
      ${calendar(learner)}`;
  }

  /* ---------- sheets: one thing explained, over the page it was opened from ---------- */
  const SHEETS = {
    fuel: () => [A('fuel'), `<p>${root.DSRoadmap.fuelText('fuelRule')}</p><p>${ctx.t(D.UI.rm.fuelFree)}</p>`],
    practice: l => [S('tab_practice'), statsPractice(l)]
  };
  LESSONS.forEach(k => { SHEETS['sim-' + k] = () => [ctx.t(D.UI.simLessons[k]), `<img src="assets/dashboard/game-${k}.webp" alt=""><p>${A('simSheet')}</p>
    <button type="button" class="ck-start ck-wide" data-mode="cross">${icon('play')}<span>${A('junctions')}</span></button>`]; });
  function openSheet(k) {
    const [title, body] = SHEETS[k](ctx.learner()), el = document.createElement('dialog');
    el.className = 'ck-sheet'; el.dataset.sheetOpen = k; el.setAttribute('aria-labelledby', 'sheethead');
    el.innerHTML = `<div class="ck-sheet-in"><header><h2 id="sheethead" tabindex="-1" autofocus>${title}</h2><button type="button" class="ck-round" data-sheetclose aria-label="${ctx.t(D.UI.situation.close)}">✕</button></header>${body}</div>`;
    el.addEventListener('close', () => el.remove());
    el.addEventListener('click', e => { if (e.target === el || e.target.closest('[data-sheetclose]')) el.close(); });
    ctx.app.append(el);
    el.showModal();
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('keydown', e => {
      const tab = e.target.closest('[data-stab]'), step = { ArrowRight: 1, ArrowLeft: -1 }[e.key];
      if (!tab || !step) return;
      e.preventDefault();
      const way = document.documentElement.dir === 'rtl' ? -step : step;
      showTab(TABS[(TABS.indexOf(tab.dataset.stab) + way + TABS.length) % TABS.length], true);
    });
    ctx.app.addEventListener('click', e => {
      const own = e.target.closest('.rb');
      if (own) { if (own.dataset.mode) remember('mode', own.dataset.mode); else remember('page', own.dataset.setpage || own.dataset.act); }
      const tab = e.target.closest('[data-stab]');
      if (tab) { showTab(tab.dataset.stab); return; }
      const sh = e.target.closest('[data-sheet]');
      if (sh) { openSheet(sh.dataset.sheet); return; }
      const b = e.target.closest('[data-start]');
      if (b && b.dataset.start === 'account') { e.preventDefault(); ctx.openSettings('account'); }
    });
  }

  /** The weakest exam area with enough data, for the Svagpunktsträning card: {label, pct} or null. */
  function weakestArea(learner) {
    const w = PG.weakestAreas(PG.areaBreakdown(learner, Bank.items), 1)[0];
    return w ? { label: ctx.t(Bank.areas[w.area]) || w.area, pct: pct(w.p) } : null;
  }

  root.DSStart = { init, syncLabel, chance, statsPage, calendar, aboutHtml: about, landing, theory, navigation, simulator, profile, xpTotal, icon, scoreRing };
})(typeof window !== 'undefined' ? window : globalThis);
