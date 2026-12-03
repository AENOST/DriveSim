/* The start page: who you are, and how far you are from the licence.
 * Rendering only - the numbers come from packages/core (progress.js, learner.js), the account state from sync.js. */
(function (root) {
  'use strict';
  const D = root.DS, Core = root.DSCore, Bank = root.DSBank, L = root.DSCore.learner, PG = root.DSCore.progress;
  let ctx = null;
  let cache = { key: null, value: null };          // readiness is a Monte-Carlo run; do it once per state

  const S = k => ctx.t(D.UI.start[k]);
  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const pct = x => Math.round(x * 100);
  /* 200 Monte-Carlo trials cannot tell 0 from 0.4%, so "<1%" is the honest reading of a tiny estimate. */
  const chance = x => (x > 0 && x < 0.01 ? '<1' : x >= 0.995 && x < 1 ? '>99' : String(pct(x))) + '%';

  /** Cached so switching language or finishing a round does not re-run the simulation for the same answers. */
  function readiness(learner) {
    const key = learner.answered + ':' + JSON.stringify(learner.thetas);
    if (cache.key !== key) {
      cache = { key, value: L.readinessOf(learner, { items: Bank.items, blueprint: Core.PROVLAGE, trials: 200, seed: 'start-' + learner.answered }) };
    }
    return cache.value;
  }

  /** Top strip: the greeting and whether progress is only in this browser. */
  function accountStrip() {
    const name = ctx.displayName();
    const sync = ctx.sync;
    const greet = name ? `${S('greet')}, ${esc(name)}!` : S('greetAnon');
    let state;
    if (sync.configured() && sync.signedIn()) {
      const last = sync.lastSync();
      state = `<span class="dot-ok" aria-hidden="true">●</span> ${esc(sync.session().user.email || '')} · ${last ? S('syncedAt') + ' ' + new Date(last).toLocaleDateString(ctx.lang()) : S('notSynced')}`;
    } else {
      state = `${S('guest')}${sync.configured() ? ` <button class="linkbtn" data-start="account">${S('guestCta')}</button>` : ''}`;
    }
    return `<section class="acctstrip">
      <div><p class="greet">${greet}</p><p class="hint">${state}</p></div>
      <button class="ghost small" data-start="account">${S('account')}</button>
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

  function html(learner) { return accountStrip() + licence(learner); }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', e => {
      const b = e.target.closest('[data-start]');
      if (b && b.dataset.start === 'account') { e.preventDefault(); ctx.openSettings(); }
    });
  }

  root.DSStart = { init, html };
})(typeof window !== 'undefined' ? window : globalThis);
