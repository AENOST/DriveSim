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

  /** Signed in: a compact way to the chat thread, with the unread count if there is one. Kept to plain
   * text in parentheses, same as the Settings row, rather than a new badge style - one less thing to style. */
  function messagesButton() {
    const unread = CH.unreadCount();
    return `<button class="ghost small" data-start="chat">${S('messages')}${unread ? ` (${unread})` : ''}</button>`;
  }

  function syncLabel() {
    const last = ctx.sync.lastSync();
    return last ? S('syncedAt') + ' ' + new Date(last).toLocaleDateString(ctx.lang()) : S('notSynced');
  }

  /** Top strip: the greeting, and whether progress is only in this browser. */
  function accountStrip() {
    const name = ctx.displayName();
    const sync = ctx.sync;
    const hello = greetWord(new Date().getHours());
    const greet = name ? `${hello}, ${esc(name)}!` : `${hello}!`;
    const signedIn = sync.configured() && sync.signedIn();
    let state;
    if (signedIn) {
      state = `<span class="dot-ok" aria-hidden="true">●</span> ${esc(sync.session().user.email || '')} · <span data-sync-label>${syncLabel()}</span>`;
    } else {
      state = `${S('guest')}${sync.configured() ? ` <button class="linkbtn" data-start="account">${S('guestCta')}</button>` : ''}`;
    }
    // Signed in but nameless: the account can carry a name to every device, so it is worth one nudge.
    const nudge = signedIn && !name ? `<p class="hint"><button class="linkbtn" data-start="account">${S('nameNudge')}</button></p>` : '';
    const follows = signedIn && name ? `<p class="hint tiny">${S('nameFromAccount')}</p>` : '';
    return `<section class="acctstrip">
      <div><p class="greet">${greet}</p><p class="hint">${state}</p>${nudge}${follows}</div>
      <div class="acctbtns">
        ${signedIn ? messagesButton() : ''}
        <button class="ghost small" data-start="account">${S('account')}</button>
      </div>
    </section>`;
  }

  /** Total XP: derived live from the synced learner document (every theory answer, every cleared map level) plus
   * the old local XP from the junction/quiz/sign games (packages/core/src/xp.js). The one place the start page,
   * the dashboard and the result screen get XP from. Never stored, so it cannot drift from what was done. */
  function xpTotal(learner) { return Core.xp.xpOf(learner, ctx.xp()).total; }

  /** The level line and its bar, as rows inside the status card rather than a card of their own. */
  function levelRows(learner) {
    const lv = Core.xp.levelOf(xpTotal(learner));
    return `<div class="sb-level levelrow">
        <span class="lvl">${U('level')} ${lv.level}</span><span class="xp">${lv.total} ${U('xp')}</span>
      </div>
      <div class="bar" role="img" aria-label="${U('level')} ${lv.level}"><i style="width:${(lv.into / lv.need) * 100}%"></i></div>`;
  }

  /**
   * One compact block above the games: the streak, today's goal, how far off the test you are, and
   * the level. Kept to a single card on purpose - the games have to stay reachable without scrolling.
   */
  function statusBar(learner) {
    if (!learner.answered) return '';
    const est = readiness(learner);
    const stage = PG.stageFor(est ? est.probability : 0);
    const d = PG.dailyProgress(learner, Date.now());
    const pctGoal = Math.min(100, Math.round((d.today / d.goal) * 100));
    const streakText = d.streak === 0
      ? `<span class="muted">${S('streakNone')}</span>`
      : `<b class="flame">${icon('flame')} ${d.streak}</b> <span class="muted">${d.streak === 1 ? S('streakOne') : S('streakMany')}</span>`;
    const right = est
      ? `<span class="sb-ready">${ctx.t(D.UI.start.stages[stage.id])} <b>${chance(est.probability)}</b></span>`
      : '';   // how many answers are missing is said once, in licence()
    return `<section class="statusbar">
      <div class="sb-top"><span>${streakText}</span>${right}</div>
      <div class="sb-goal">
        <span>${d.goalMet ? '✓ ' + S('goalDone') : S('goal')}</span>
        <span class="muted">${Math.min(d.today, d.goal)}/${d.goal}</span>
      </div>
      <div class="prog${d.goalMet ? ' done' : ''}" role="img" aria-label="${S('goal')} ${d.today}/${d.goal}"><i style="width:${pctGoal}%"></i></div>
      ${levelRows(learner)}
    </section>`;
  }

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

  /** Nobody has answered anything yet: one clear way in, and no empty bars. */
  function firstRun() {
    return `<section class="firstrun">
      <h2>${S('firstTitle')}</h2>
      <p>${S('firstBody')}</p>
      <button class="primary" data-mode="weak">${S('firstCta')}</button>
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

  /** The five stages on the way, with the learner's own marked. */
  function stagePath(est, stage) {
    return `<ol class="stagepath">${PG.STAGES.map((st, i) => `<li class="${est && i <= stage.index ? 'on' : ''}${i === stage.index && est ? ' here' : ''}"${i === stage.index && est ? ' aria-current="step"' : ''}>
        <span class="pip" aria-hidden="true"></span><span>${ctx.t(D.UI.start.stages[st.id])}</span></li>`).join('')}</ol>`;
  }

  /** The road to the licence: the stage path, the estimate, and the five exam areas. */
  function licence(learner) {
    const est = readiness(learner);
    const stage = PG.stageFor(est ? est.probability : 0);

    const left = Math.max(0, L.MIN_ANSWERS_FOR_READINESS - L.readinessCount(learner, Bank.items));
    const head = est
      ? `<p class="bigscore"><b>${chance(est.probability)}</b></p><p class="hint">${S('chance')}</p>`
      : `<p class="hint">${S('areaLocked')} · ${S('locked')} <b>${left} ${S('lockedLeft')}</b></p>`;

    const bd = PG.areaBreakdown(learner, Bank.items);
    const weakest = PG.weakestAreas(bd, 1)[0];
    const seen = new Set(learner.seen || []);
    const areas = bd.map(a => {
      const tried = Bank.items.filter(i => i.area === a.area && seen.has(i.id)).length;
      const label = esc(ctx.t(Bank.areas[a.area]) || a.area);
      const flag = weakest && a.area === weakest.area;
      return `<li${flag ? ' class="flag"' : ''}>
        <div class="arow"><span>${label}${flag ? ` <small>${S('nextUp')}</small>` : ''}</span>
          <b>${a.enough ? pct(a.p) + '%' : `<span class="muted">${S('areaLocked')}</span>`}</b></div>
        <div class="prog"><i style="width:${a.enough ? pct(a.p) : 0}%"></i></div>
        <small class="muted">${S('triedOf').replace('{n}', tried).replace('{m}', a.items)}</small>
      </li>`;
    }).join('');

    return `<section class="licence" aria-labelledby="lichead">
      <h2 id="lichead">${S('journey')}</h2>
      ${head}
      ${stagePath(est, stage)}
      ${est ? `<p class="hint">${S('note')}</p>` : ''}
      <h3>${S('areasTitle')}</h3>
      <ul class="arealist">${areas}</ul>
    </section>`;
  }

  // Landing, nav and compact progress share the same data model as the detailed dashboard.
  const A = k => ctx.t(D.UI.dashboard[k]);
  const ICONS = {
    message: '<path d="M3 4h18v13H9l-5 4v-4H3Z" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/><path d="M7 9h10m-10 4h7" stroke="currentColor" stroke-width="2" stroke-linecap="round"/>',
    gear: '<circle cx="12" cy="12" r="3.5" fill="none" stroke="currentColor" stroke-width="2"/><path d="M12 2v3m0 14v3M2 12h3m14 0h3M5 5l2 2m10 10 2 2m0-14-2 2M7 17l-2 2" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"/>',
    info: '<circle cx="12" cy="12" r="9" stroke="currentColor" stroke-width="2" fill="none"/><path d="M12 10v7m0-10h.01" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"/>',
    home: '<path d="m3 10 9-7 9 7v10a1 1 0 0 1-1 1h-5v-7H9v7H4a1 1 0 0 1-1-1Z"/>',
    theory: '<path d="M12 5c-3-3-6-3-10-2v16c4-1 7-1 10 2 3-3 6-3 10-2V3c-4-1-7-1-10 2v16M5 5v11m14-11v11" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"/>',
    simulator: '<path d="M7.5 5h9a4 4 0 0 1 3.8 3l2 8c.7 3-2.4 4.7-4.4 2.8L15 16H9l-2.9 2.8c-2 1.9-5.1.2-4.4-2.8l2-8a4 4 0 0 1 3.8-3Z"/><path d="M7.5 8v6m-3-3h6m6-2h.1m3 3h.1" stroke="#151b37" stroke-width="2" stroke-linecap="round"/>',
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
  function sectionHead(k) {
    return `<header class="dash-page-head">
      <span class="dash-page-icon">${icon(k)}</span>
      <div><h2>${A(k === 'stats' ? 'statsCard' : k)}</h2><p>${A(k === 'stats' ? 'statsDesc' : 'theoryDesc')}</p></div>
    </header>`;
  }
  function settingsIcon(page) {
    const glyphs = {
      account: 'profile', school: 'theory', teacher: 'stats', chat: 'message', app: 'gear', about: 'info'
    };
    return icon(glyphs[page] || 'info');
  }
  /** The score as a ring, for the result screens. The ring is the share of right answers, nothing else. */
  function scoreRing(ok, n, label, pass) {
    return `<div class="ring${pass ? ' pass' : ''}" style="--p:${n ? (ok / n) * 100 : 0}"><span>${ok}/${n}</span><small>${label}</small></div>`;
  }
  function summary(learner) {
    // Theory practice and cleared map levels count too - not only the original three mini-games (#95).
    const lv = Core.xp.levelOf(xpTotal(learner));
    const level = lv.level, into = lv.into, need = lv.need;
    const daily = PG.dailyProgress(learner, Date.now());
    const streak = daily.streak ? `${daily.streak} ${daily.streak === 1 ? A('day') : A('days')}` : A('noStreak');
    return `<section class="dash-progress" aria-label="${A('stats')}">
      <button type="button" class="dash-streak" data-dashboard="stats">
        ${icon('flame')}<span><small>${A('streak')}</small><strong>${streak}</strong></span>
      </button>
      <button type="button" class="dash-level" data-dashboard="stats">
        <span class="dash-level-name"><small>${A('nextLevel')}</small><strong>${U('level')} ${level}</strong></span>
        <span class="dash-xp-bar" aria-hidden="true"><i style="width:${(into / need) * 100}%"></i></span>
        <small class="dash-xp-text" data-xp="${lv.total}">${into} / ${need} XP</small>
      </button>
    </section>`;
  }
  function tile(k, title, description) {
    return `<button type="button" class="dash-tile dash-tile--${k}" data-dashboard="${k}">
      ${icon(k)}<span class="dash-tile-copy"><strong>${A(title)}</strong><small>${A(description)}</small></span>
      <span class="dash-tile-arrow">${icon('go')}</span>
    </button>`;
  }
  /** One small dial of the cockpit: a ring filled to `share`, and the figure it stands for. */
  function dial(share, figure, label, say, state) {
    const C = 2 * Math.PI * 30, ring = part => `<circle cx="38" cy="38" r="30" stroke-dasharray="${(C * .75 * part).toFixed(1)} ${C.toFixed(1)}"/>`;
    return `<div class="ck-dial" data-level="${state}" role="img" aria-label="${esc(say)}"><svg viewBox="0 0 76 68" aria-hidden="true" focusable="false">
      <g transform="rotate(135 38 38)">${ring(1)}${share > 0 ? ring(Math.min(1, share)) : ''}</g><text x="38" y="45">${figure}</text></svg><span aria-hidden="true">${label}</span></div>`;
  }
  /** Home's cockpit: what is left in the tank, the next level, and today's goal. */
  function cockpit(learner) {
    const Fuel = root.DSFuel, left = Fuel.left(), d = PG.dailyProgress(learner, Date.now()), n = Math.min(d.today, d.goal);
    return `<div class="ck-panel" data-cockpit>
      ${dial(left / Fuel.SIZE, left + ' l', A('fuel'), root.DSRoadmap.fuelText(), Fuel.level(left))}
      ${root.DSRoadmap.startButton(learner)}
      ${dial(n / d.goal, `${n}/${d.goal}`, S('goal'), `${S('goal')} ${n}/${d.goal}`, 'goal')}
    </div>`;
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
  function landing(learner) {
    return `<div class="dash-home-grid">
      <section class="dash-hero" aria-labelledby="dash-headline">
        <h2 id="dash-headline">${A('headline')}<span>${A('headlineAccent')}</span></h2>
        <p>${A('intro')}</p>
        ${cockpit(learner)}
        <div class="dash-hero-actions">
          <button type="button" class="dash-primary" data-mode="weak">${icon('play')} ${A('begin')}</button>
          <button type="button" class="dash-secondary" data-dashboard="simulator">${A('playSim')}</button>
        </div>
      </section>
      ${root.DSRoadmap.homeStrip(learner, true)}
      <section class="dash-tiles" aria-label="${A('nav')}">
        ${tile('theory', 'theoryCard', 'theoryDesc')}
        ${tile('simulator', 'simulator', 'simDesc')}
        ${tile('stats', 'statsCard', 'statsDesc')}
      </section>
      ${summary(learner)}
    </div>`;
  }
  function simulator() {
    // Real pictures from the 3D game, and nothing here that looks playable but is not: the cards are not buttons.
    return `<section class="dash-sim-page">
      <div class="dash-sim-hero">
        <h2>${A('simulator')}</h2>
        <p>${A('simComing')} ${A('simAvailable')}</p>
        <button type="button" class="primary" data-mode="cross">${ctx.t(D.UI.modes.cross.name)} <span aria-hidden="true">→</span></button>
      </div>
      <h3>${A('simLessons')}</h3>
      <p class="muted">${A('simPictures')}</p>
      <ul class="dash-sim-lessons">
        ${['round', 'rain', 'fog', 'dark'].map(k => `<li><img src="assets/dashboard/game-${k}.webp" alt="" loading="lazy" decoding="async"><span>${ctx.t(D.UI.simLessons[k])}</span></li>`).join('')}
      </ul>
    </section>`;
  }

  /** Above the games: who you are, and one line on how far you are. */
  function top(learner) {
    if (learner.answered) return accountStrip() + statusBar(learner);
    // No answers in the learner model, so no status card - but XP earned before that model existed is
    // still real, and dropping someone's level without being asked to would be its own small lie.
    return accountStrip() + firstRun() + (xpTotal(learner) > 0 ? `<section class="statusbar">${levelRows(learner)}</section>` : '');
  }
  /** Below the games: the road to the licence, or a promise of it once there is data. The sourcing
   * block used to live here too; it now has its own Settings sub-page (see aboutHtml below). */
  function bottom(learner) {
    return learner.answered ? licence(learner) : `<p class="hint">${S('firstAfter')}</p>`;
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
        <p class="hint">${S('chance')}: <b>${chance(est.probability)}</b>. ${S('note')}</p>` : `<p>${S('locked')} <b>${left} ${S('lockedLeft')}</b></p>`}
      </section>
      <section class="st-card st-next" aria-labelledby="st-next">
        <h3 id="st-next">${S('trainNext')}</h3>
        ${weak ? `<p class="st-weak"><span>${esc(weak.label)}</span> <b>${weak.pct}%</b></p><p class="hint">${S('trainWhy')}</p>` : `<p>${S('trainAny')}</p>`}
        <button type="button" class="primary" data-mode="weak">${S('trainStart')}</button>
      </section>
      ${savedLine()}`;
  }
  /** Where the progress is kept, in one line. */
  function savedLine() {
    const signedIn = ctx.sync.configured() && ctx.sync.signedIn();
    return `<p class="st-saved">${signedIn ? `<span class="dot-ok" aria-hidden="true">●</span> <span data-sync-label>${syncLabel()}</span> ${messagesButton()}`
      : `${S('guest')}${ctx.sync.configured() ? ` <button class="linkbtn" data-start="account">${S('guestCta')}</button>` : ''}`}</p>`;
  }

  /** Tab 2: the five exam areas, weakest first; those without enough answers last, and they say so. */
  function statsAreas(learner) {
    const seen = new Set(learner.seen || []), rows = PG.areaBreakdown(learner, Bank.items);
    const order = rows.filter(a => a.enough).sort((a, b) => a.p - b.p).concat(rows.filter(a => !a.enough));
    return `<section class="st-card" aria-labelledby="st-areas">
      <h3 id="st-areas">${S('areasTitle')}</h3>
      <p class="hint">${S('areasHow')}</p>
      <ol class="st-areas">${order.map(a => {
        const tried = Bank.items.filter(i => i.area === a.area && seen.has(i.id)).length;
        return `<li data-area="${a.area}"><div class="arow"><span>${esc(ctx.t(Bank.areas[a.area]) || a.area)}</span><b>${a.enough ? pct(a.p) + '%' : `<span class="muted">${S('areaLocked')}</span>`}</b></div>
          ${a.enough ? `<div class="st-scale" aria-hidden="true"><i style="width:${pct(a.p)}%"></i><span style="inset-inline-start:${Core.PROVLAGE.pass / Core.PROVLAGE.total * 100}%"></span></div>` : ''}<small class="muted">${S('triedOf').replace('{n}', tried).replace('{m}', a.items)}</small></li>`;
      }).join('')}</ol>
    </section>`;
  }

  /** Tab 3: how much have I practised. */
  function statsPractice(learner) {
    const d = PG.dailyProgress(learner, Date.now()), lv = Core.xp.levelOf(xpTotal(learner));
    return `<section class="st-facts">
        <div><span>${S('factStreak')}</span><b>${d.streak}</b><small>${d.streak === 1 ? S('dayOne') : S('dayMany')}</small></div>
        <div><span>${S('goal')}</span><b>${Math.min(d.today, d.goal)}/${d.goal}</b><small>${d.goalMet ? S('goalDone') : S('answers')}</small></div>
        <div><span>${U('level')}</span><b>${lv.level}</b><small>${lv.total} ${U('xp')}</small></div>
      </section>
      ${calendar(learner)}`;
  }

  function statsPage(learner) {
    if (!learner.answered) return `${sectionHead('stats')}<div class="dash-stats-layout">${top(learner)}${calendar(learner)}${bottom(learner)}</div>`;
    const body = { now: statsNow, areas: statsAreas, practice: statsPractice };
    return `${sectionHead('stats')}<div class="st-tabs" role="tablist" aria-label="${A('statsCard')}">${TABS.map(k =>
        `<button type="button" role="tab" id="st-tab-${k}" data-stab="${k}" aria-controls="st-panel-${k}" aria-selected="${k === statsTab}" tabindex="${k === statsTab ? 0 : -1}">${S('tab_' + k)}</button>`).join('')}</div>
      ${TABS.map(k => `<div class="st-panel st-panel--${k}" role="tabpanel" id="st-panel-${k}" aria-labelledby="st-tab-${k}"${k === statsTab ? '' : ' hidden'}>${body[k](learner)}</div>`).join('')}`;
  }
  function showTab(k, focus) {
    statsTab = k;
    ctx.app.querySelectorAll('[data-stab]').forEach(b => { const on = b.dataset.stab === k; b.setAttribute('aria-selected', on); b.tabIndex = on ? 0 : -1; if (on && focus) b.focus(); });
    TABS.forEach(t => { document.getElementById('st-panel-' + t).hidden = t !== k; });
    root.scrollTo(0, 0);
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
      const tab = e.target.closest('[data-stab]');
      if (tab) { showTab(tab.dataset.stab); return; }
      const b = e.target.closest('[data-start]');
      if (b && b.dataset.start === 'account') { e.preventDefault(); ctx.openSettings('account'); }
      if (b && b.dataset.start === 'chat') { e.preventDefault(); ctx.openSettings('chat'); }
    });
  }

  /** The weakest exam area with enough data, for the Svagpunktsträning card: {label, pct} or null. */
  function weakestArea(learner) {
    const w = PG.weakestAreas(PG.areaBreakdown(learner, Bank.items), 1)[0];
    return w ? { label: ctx.t(Bank.areas[w.area]) || w.area, pct: pct(w.p) } : null;
  }

  root.DSStart = { init, syncLabel, chance, top, statsPage, calendar, bottom, weakestArea, aboutHtml: about, landing, navigation, simulator, sectionHead, settingsIcon, xpTotal, icon, scoreRing };
})(typeof window !== 'undefined' ? window : globalThis);
