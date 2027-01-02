/* DriveSim – from a wrong theory answer straight into the same rule at a junction (Kirill, 2026-12-14: "a user
 * answers a difficult theory question incorrectly ... they can immediately ... experience that exact traffic
 * situation").
 *
 * After a wrong answer, practice, the roadmap and the exam review show offer(item): a button, when one of the
 * junction scenarios shows a rule fact the question tests (links.json via DSBank.scenarioFacts, matched by
 * DSCore.situations.match - by fact, never by topic). Pressing it opens the junction right there, under the explanation: who may go first? Then the cars
 * drive in the right order and the scenario's own explanation is shown. Nothing is scored and nothing is stored -
 * it is a look at the rule, not another question. No match, no button.
 *
 * Markup: the minimum, with data- attributes and existing classes (choice, fb, board-wrap). How it looks is the
 * Visual lane's to change. */
(function (root) {
  'use strict';
  if (!root.DSCore || !root.DSBank || !root.DS) return;
  const D = root.DS, B = root.Board, I = root.I18N, Core = root.DSCore;
  // The scenarios with the rule facts each shows (links.json, bundled as DSBank.scenarioFacts).
  const withFacts = D.SCENARIOS.map(s => Object.assign({}, s, { facts: (root.DSBank.scenarioFacts || {})[s.id] || [] }));
  const byId = new Map(D.SCENARIOS.map(s => [s.id, s]));
  const boards = new Map();   // container -> board, so a re-render or close can stop its animation
  const lang = () => document.documentElement.lang || 'sv';
  const t = o => I.pick(o, lang());
  const S = k => t(D.UI.situation[k]);
  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

  /** The situations a question can show: scenarios sharing a rule fact with it (at most two). */
  function forItem(item) { return item ? Core.situations.match(item.fact_ids, withFacts, 2) : []; }

  /** HTML for the offer under a wrong answer's explanation, or '' when no situation shows the same rule. */
  function offer(item) {
    const hits = forItem(item);
    if (!hits.length) return '';
    return `<div class="situation" data-situation="${esc(hits.map(s => s.id).join(','))}">
      <button class="ghost" data-situation-open>${esc(S('offer'))} <span class="arrow-fwd" aria-hidden="true">→</span></button></div>`;
  }

  /* A picture above a question, from drawings and game pictures the app already has. Chosen by hand, question by
   * question, because a picture must never give the answer away. Left out for that reason, for example:
   * q.trafikregler.007 (which way round? the sign's arrows say it), .075 (the board shows your give-way sign) and
   * .079 (up to which limit? the board shows the 50 sign). Look at the options before adding one. */
  const PICTURES = {
    'q.trafikregler.001': { board: 'h1' }, 'q.trafikregler.005': { board: 'emg1' }, 'q.trafikregler.011': { board: 'ped1' },
    'q.trafikregler.036': { board: 'pol1' }, 'q.trafikregler.078': { board: 'bus1' }, 'q.trafikregler.081': { board: 'bike1' },
    'q.trafikregler.117': { board: 'ped2' }, 'q.trafikregler.119': { board: 'bike2' },
    'q.trafikregler.003': { sign: 'yield' }, 'q.trafikregler.009': { sign: 'yield' }, 'q.trafikregler.004': { sign: 'stop' },
    'q.trafikregler.006': { sign: 'roundabout' }, 'q.trafikregler.008': { sign: 'roundabout' },
    'q.trafikregler.026': { sign: 'crossing' }, 'q.trafikregler.074': { sign: 'crossing' }, 'q.trafikregler.118': { sign: 'crossing' },
    'q.trafiksakerhet.022': { sign: 'crossing' }, 'q.trafiksakerhet.062': { sign: 'crossing' },
    'q.trafikregler.016': { photo: 'fog' }, 'q.trafikregler.129': { photo: 'fog' }, 'q.trafiksakerhet.021': { photo: 'fog' },
    'q.trafiksakerhet.054': { photo: 'dark' }, 'q.trafiksakerhet.057': { photo: 'dark' }, 'q.trafiksakerhet.058': { photo: 'dark' },
    'q.trafiksakerhet.063': { photo: 'dark' }
  };

  /** HTML for a question's picture, or '' when it has none. A still picture: nothing in it can be pressed. */
  function picture(item) {
    const p = item && PICTURES[item.id];
    if (!p) return '';
    const wrap = (kind, inner) => `<div class="qpic qpic--${kind}" data-qpic="${kind}">${inner}</div>`;
    if (p.photo) return wrap('photo', `<img src="assets/dashboard/game-${p.photo}.webp" alt="" decoding="async">`);
    const box = document.createElement('div');
    if (p.sign) {
      const sign = D.SIGNS.find(x => x.id === p.sign);
      B.drawSign(box, p.sign);
      box.firstChild.setAttribute('aria-label', S('signAlt') + ': ' + t(sign.meaning));
      return wrap('sign', box.innerHTML);
    }
    const board = B.render(box, byId.get(p.board), { youLabel: t(D.UI.youShort), alt: S('pictureAlt') });
    board.svg.setAttribute('role', 'img');
    box.querySelectorAll('.actor').forEach(g => { g.classList.add('locked'); ['tabindex', 'role', 'aria-label'].forEach(a => g.removeAttribute(a)); });
    return wrap('board', box.innerHTML);
  }

  function label(id, kind) { return id === 'YOU' ? t(D.UI.you) : D.UI.actorKind[kind] ? t(D.UI.actorKind[kind]) : t(D.UI.car) + ' ' + id; }

  function open(box, k) {
    stop(box);
    const ids = box.dataset.situation.split(',');
    const s = byId.get(ids[k % ids.length]);
    if (!s) return;
    box.innerHTML = `<div class="situation-open" data-situation-step="${k}">
      <p class="qnum">${esc(S('title'))}</p>
      <div class="board-wrap"><div data-situation-board></div></div>
      <h3>${esc(t(D.UI.whoFirst))}</h3>
      <div class="choices" data-situation-choices></div>
      <div data-situation-fb></div></div>`;
    let answered = false;
    const pick = id => {
      if (answered) return; answered = true;
      const ok = id === s.answer;
      box.querySelectorAll('[data-situation-choices] .choice').forEach(b => {
        b.disabled = true;
        if (b.dataset.choice === s.answer) b.classList.add('ok'); else if (b.dataset.choice === id) b.classList.add('bad');
      });
      board.reveal(s.answer, id, s.order);
      board.play(s.order);
      const more = ids.length > 1 ? `<button class="ghost" data-situation-next>${esc(S('another'))}</button>` : '';
      box.querySelector('[data-situation-fb]').innerHTML = `<div class="fb ${ok ? 'ok' : 'bad'}" role="status">
        <h3>${esc(S(ok ? 'right' : 'wrong'))}</h3><p>${esc(t(s.exp))}</p>
        <div class="fbrow">${more}<button class="ghost" data-situation-close>${esc(S('close'))}</button></div></div>`;
      B.focusOn(box.querySelector('[data-situation-fb] button'), box.querySelector('[data-situation-fb]'));
    };
    const board = B.render(box.querySelector('[data-situation-board]'), s, { youLabel: t(D.UI.youShort), alt: t(D.UI.boardAlt), actorLabel: label, onPick: pick });
    boards.set(box, board);
    const list = box.querySelector('[data-situation-choices]');
    ['YOU'].concat(board.ids.filter(i => i !== 'YOU')).forEach(id => {
      const b = document.createElement('button');
      b.className = 'choice'; b.dataset.choice = id;
      b.innerHTML = `<span class="dot" style="background:${root.DSFigures.PALETTE.actor[id]}"></span><span class="ctext">${esc(label(id, board.kinds[id]))}</span>`;
      b.addEventListener('click', () => pick(id));
      list.appendChild(b);
    });
    B.focusOn(box.querySelector('h3'), box);
  }

  function stop(box) { const b = boards.get(box); if (b) { b.destroy(); boards.delete(box); } }

  function close(box) {
    stop(box);
    box.innerHTML = `<button class="ghost" data-situation-open>${esc(S('offer'))} <span class="arrow-fwd" aria-hidden="true">→</span></button>`;
    B.focusOn(box.querySelector('button'));
  }

  // One listener for every screen: the offer can appear in practice, the roadmap and the exam review.
  document.addEventListener('click', e => {
    const box = e.target.closest && e.target.closest('[data-situation]');
    if (!box) return;
    if (e.target.closest('[data-situation-open]')) { e.preventDefault(); open(box, 0); }
    else if (e.target.closest('[data-situation-next]')) { const st = box.querySelector('[data-situation-step]'); open(box, (st ? +st.dataset.situationStep : 0) + 1); }
    else if (e.target.closest('[data-situation-close]')) close(box);
  });

  root.DSSituation = { forItem, offer, picture, PICTURES };
})(window);
