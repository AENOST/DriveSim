/* The start page: who you are, and how far you are from the licence.
 * Rendering only - the numbers come from packages/core (progress.js, learner.js), the account state from sync.js. */
(function (root) {
  'use strict';
  const D = root.DS, Core = root.DSCore, Bank = root.DSBank, L = root.DSCore.learner, PG = root.DSCore.progress, CH = root.DSChat;
  let ctx = null;
  let cache = { key: null, value: null };          // cheap now, but it still walks the whole bank

  const S = k => ctx.t(D.UI.start[k]);
  const U = k => ctx.t(D.UI[k]);   // the few strings that live at the UI root, e.g. the level/XP labels
  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const pct = x => Math.round(x * 100);
  /* 200 Monte-Carlo trials cannot tell 0 from 0.4%, so "<1%" is the honest reading of a tiny estimate. */
  const chance = x => (x > 0 && x < 0.01 ? '<1' : x >= 0.995 && x < 1 ? '>99' : String(pct(x))) + '%';

  /** Cached so re-rendering for the same answers does not walk the bank again. */
  function readiness(learner) {
    const key = learner.answered + ':' + JSON.stringify(learner.thetas);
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

  /** Top strip: the greeting, and whether progress is only in this browser. */
  function accountStrip() {
    const name = ctx.displayName();
    const sync = ctx.sync;
    const hello = greetWord(new Date().getHours());
    const greet = name ? `${hello}, ${esc(name)}!` : `${hello}!`;
    const signedIn = sync.configured() && sync.signedIn();
    let state;
    if (signedIn) {
      const last = sync.lastSync();
      state = `<span class="dot-ok" aria-hidden="true">●</span> ${esc(sync.session().user.email || '')} · ${last ? S('syncedAt') + ' ' + new Date(last).toLocaleDateString(ctx.lang()) : S('notSynced')}`;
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

  /** XP needed per level. The only home for this math now - app.js used to do it for its own card. */
  const XP_PER_LEVEL = 150;

  /** The level line and its bar, as rows inside the status card rather than a card of their own. */
  function levelRows(xp) {
    const lvl = Math.floor(xp / XP_PER_LEVEL) + 1, into = xp % XP_PER_LEVEL;
    return `<div class="sb-level levelrow">
        <span class="lvl">${U('level')} ${lvl}</span><span class="xp">${xp} ${U('xp')}</span>
      </div>
      <div class="bar" role="img" aria-label="${U('level')} ${lvl}"><i style="width:${(into / XP_PER_LEVEL) * 100}%"></i></div>`;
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
      : `<b class="flame">🔥 ${d.streak}</b> <span class="muted">${d.streak === 1 ? S('streakOne') : S('streakMany')}</span>`;
    const right = est
      ? `<span class="sb-ready">${ctx.t(D.UI.start.stages[stage.id])} <b>${chance(est.probability)}</b></span>`
      : `<span class="sb-ready muted">${Math.max(0, L.MIN_ANSWERS_FOR_READINESS - learner.answered)} ${S('lockedLeft')}</span>`;
    return `<section class="statusbar">
      <div class="sb-top"><span>${streakText}</span>${right}</div>
      <div class="sb-goal">
        <span>${d.goalMet ? '✓ ' + S('goalDone') : S('goal')}</span>
        <span class="muted">${Math.min(d.today, d.goal)}/${d.goal}</span>
      </div>
      <div class="prog${d.goalMet ? ' done' : ''}" role="img" aria-label="${S('goal')} ${d.today}/${d.goal}"><i style="width:${pctGoal}%"></i></div>
      ${levelRows(ctx.xp())}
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

  /** The road to the licence: the stage path, the estimate, and the five exam areas. */
  function licence(learner) {
    const est = readiness(learner);
    const stage = PG.stageFor(est ? est.probability : 0);
    const stages = PG.STAGES.map((st, i) => {
      const on = est && i <= stage.index;
      return `<li class="${on ? 'on' : ''}${i === stage.index && est ? ' here' : ''}">
        <span class="pip" aria-hidden="true"></span><span>${ctx.t(D.UI.start.stages[st.id])}</span></li>`;
    }).join('');

    const left = Math.max(0, L.MIN_ANSWERS_FOR_READINESS - learner.answered);
    const head = est
      ? `<p class="bigscore"><b>${chance(est.probability)}</b></p><p class="hint">${S('chance')}</p>`
      : `<p class="hint">${S('locked')} <b>${left} ${S('lockedLeft')}</b></p>`;

    const bd = PG.areaBreakdown(learner, Bank.items);
    const weakest = PG.weakestAreas(bd, 1)[0];
    const areas = bd.map(a => {
      const label = esc(ctx.t(Bank.areas[a.area]) || a.area);
      const flag = weakest && a.area === weakest.area;
      return `<li${flag ? ' class="flag"' : ''}>
        <div class="arow"><span>${label}${flag ? ` <small>${S('nextUp')}</small>` : ''}</span>
          <b>${a.enough ? pct(a.p) + '%' : `<span class="muted">${S('areaLocked')}</span>`}</b></div>
        <div class="prog"><i style="width:${a.enough ? pct(a.p) : 0}%"></i></div>
        <small class="muted">${a.attempts} ${S('answers')} · ${a.items}</small>
      </li>`;
    }).join('');

    return `<section class="licence" aria-labelledby="lichead">
      <h2 id="lichead">${S('journey')}</h2>
      ${head}
      <ol class="stagepath">${stages}</ol>
      ${est ? `<p class="hint">${S('note')}</p>` : ''}
      <h3>${S('areasTitle')}</h3>
      <ul class="arealist">${areas}</ul>
    </section>`;
  }

  /** Above the games: who you are, and one line on how far you are. */
  function top(learner) {
    if (learner.answered) return accountStrip() + statusBar(learner);
    // No answers in the learner model, so no status card - but XP earned before that model existed is
    // still real, and dropping someone's level without being asked to would be its own small lie.
    const xp = ctx.xp();
    return accountStrip() + firstRun() + (xp > 0 ? `<section class="statusbar">${levelRows(xp)}</section>` : '');
  }
  /** Below the games: the road to the licence, or a promise of it once there is data. The sourcing
   * block used to live here too; it now has its own Settings sub-page (see aboutHtml below). */
  function bottom(learner) {
    return learner.answered ? licence(learner) : `<p class="hint">${S('firstAfter')}</p>`;
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', e => {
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

  root.DSStart = { init, top, bottom, weakestArea, aboutHtml: about };
})(typeof window !== 'undefined' ? window : globalThis);
