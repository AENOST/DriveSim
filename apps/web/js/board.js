/* DriveSim – SVG board: lays out the junction, places the figures, and animates the correct order.
 * What the figures LOOK like (cars, pedestrians, signs, lights, badges, the big road signs) lives in
 * figures.js, which the Visual lane owns. This file decides where they stand and how they move. */
(function (root) {
  'use strict';
  const NS = 'http://www.w3.org/2000/svg';
  const el = (name, attrs, parent) => {
    const e = document.createElementNS(NS, name);
    if (attrs) for (const k in attrs) e.setAttribute(k, attrs[k]);
    if (parent) parent.appendChild(e);
    return e;
  };

  const F = root.DSFigures;
  const COLORS = F.PALETTE.actor;
  const HEAD = { S: 'N', N: 'S', W: 'E', E: 'W' };                       // travel direction when entering from an arm
  const ROT = { S: 0, N: 180, W: 90, E: 270 };                           // car sprite points up at rot 0
  const CENTER = { S: [200, 292], N: [160, 68], W: [68, 200], E: [292, 160] };
  const LANE = { N: 200, S: 160, E: 200, W: 160 };                       // x for N/S travel, y for E/W travel (drive on the right)
  const EXIT = { N: [200, 40], S: [160, 320], E: [320, 200], W: [40, 160] };
  const TURN = { left: { N: 'W', W: 'S', S: 'E', E: 'N' }, right: { N: 'E', E: 'S', S: 'W', W: 'N' } };
  const SIGPOS = { S: [238, 262], N: [122, 98], W: [98, 238], E: [262, 122] };
  const LIGHTPOS = { S: [238, 236], N: [122, 124], W: [124, 238], E: [236, 122] };
  const ASPHALT = '#3b4047';

  /* ---------- road users beyond the car (2026-12-15). figures.js draws them; this file places and moves them.
   * A scenario's car entry may say kind: 'bike' | 'bus' | 'emergency' (default 'car'), and blink: 'left' | 'right'
   * for its direction indicator. Each kind has its own ring radius and badge offset because the sizes differ.
   * A kind whose figure figures.js does not have yet is drawn as a car marked data-figure-missing - visible in the
   * tests and the console, never silently passed off as the real thing. No scenario uses a kind before its
   * figure exists (tests/e2e/figures.py). See docs/agents/figures.md and docs/agents/briefs/web-new-road-users.md. */
  const VEHICLE = {
    car: { fn: 'car', ring: 29, badge: 22 },
    bike: { fn: 'bike', ring: 20, badge: 14 },
    bus: { fn: 'bus', ring: 44, badge: 22 },
    emergency: { fn: 'emergency', ring: 33, badge: 22 }
  };
  function drawVehicle(g, kind, color, opts) {
    const v = VEHICLE[kind] || VEHICLE.car;
    if (typeof F[v.fn] === 'function') { F[v.fn](g, color, opts || {}); return; }
    F.car(g, color);
    g.setAttribute('data-figure-missing', kind);
    if (root.console) console.warn('figures.js has no ' + v.fn + '() yet - drawn as a car');
  }

  /* ---------- paths ---------- */
  function pathFor(car) {
    const [sx, sy] = CENTER[car.from];
    const h0 = HEAD[car.from];
    if (!car.dir || car.dir === 'straight') {
      const [ex, ey] = EXIT[h0];
      return `M${sx},${sy} L${ex},${ey}`;
    }
    const h1 = TURN[car.dir][h0];
    const [ex, ey] = EXIT[h1];
    const vertical = h0 === 'N' || h0 === 'S';
    const cx = vertical ? LANE[h0] : LANE[h1];
    const cy = vertical ? LANE[h1] : LANE[h0];
    const r = 34;
    const dx0 = Math.sign(cx - sx), dy0 = Math.sign(cy - sy);
    const dx1 = Math.sign(ex - cx), dy1 = Math.sign(ey - cy);
    return `M${sx},${sy} L${cx - dx0 * r},${cy - dy0 * r} Q${cx},${cy} ${cx + dx1 * r},${cy + dy1 * r} L${ex},${ey}`;
  }

  /* ---------- the town around the road ----------
   * Only a backdrop: pavements, roofs and trees in the four corners, kept clear of the road, the signs and the lights
   * (SIGPOS, LIGHTPOS). Nothing in it carries a rule. Which roof stands where follows the scenario's id, so a junction
   * always looks the same. */
  const ROOFS = ['#a8503a', '#8a4736', '#9c5340', '#5b6370', '#6d5a4c'];
  function drawTown(g, s, arms) {
    const t = el('g', { 'data-scenery': '' }, g);
    const box = (x, y, w, h, fill, extra) => el('rect', Object.assign({ x, y, width: w, height: h, fill }, extra), t);
    const PAVE = '#a5a29b';
    if (s.type === 'round') el('circle', { cx: 180, cy: 180, r: 106, fill: PAVE }, t);
    for (const a of arms) {
      if (a === 'N') box(126, 0, 108, 140, PAVE); else if (a === 'S') box(126, 220, 108, 140, PAVE);
      else if (a === 'W') box(0, 126, 140, 108, PAVE); else box(220, 126, 140, 108, PAVE);
    }
    if (s.type !== 'round') box(126, 126, 108, 108, PAVE);
    let n = 0;
    for (const c of String(s.id || '')) n = (n * 31 + c.charCodeAt(0)) >>> 0;
    const roof = (x, y, w, h, fill) => {
      box(x + 4, y + 5, w, h, '#000', { opacity: 0.25, rx: 2 });
      box(x, y, w, h, fill, { rx: 2 });
      if (w > h) { box(x, y, w, h / 2, '#fff', { opacity: 0.12 }); el('path', { d: `M${x} ${y + h / 2}h${w}`, stroke: '#000', opacity: 0.3, 'stroke-width': 1.5 }, t); }
      else { box(x, y, w / 2, h, '#fff', { opacity: 0.12 }); el('path', { d: `M${x + w / 2} ${y}v${h}`, stroke: '#000', opacity: 0.3, 'stroke-width': 1.5 }, t); }
      box(x + w * 0.2, y + h * 0.18, 6, 6, '#5d3428');
    };
    const tree = (x, y, r) => {
      el('circle', { cx: x + 3, cy: y + 4, r, fill: '#000', opacity: 0.22 }, t);
      el('circle', { cx: x, cy: y, r, fill: '#35692f' }, t);
      el('circle', { cx: x - r * 0.3, cy: y - r * 0.3, r: r * 0.6, fill: '#4c8541' }, t);
    };
    // One corner drawn for the top left and mirrored into the others: [right?, bottom?].
    [[0, 0], [1, 0], [0, 1], [1, 1]].forEach(([r, b], i) => {
      if (s.cyclePath !== undefined && !b) return;     // the cycle path runs through the upper corners
      const X = (x, w) => (r ? 360 - x - w : x), Y = (y, h) => (b ? 360 - y - h : y);
      const turned = (n >> i) & 1, pick = k => ROOFS[(n + i * 2 + k) % ROOFS.length];
      if (turned) { roof(X(14, 36), Y(12, 74), 36, 74, pick(0)); roof(X(62, 32), Y(18, 28), 32, 28, pick(1)); tree(X(72, 0), Y(70, 0), 11); tree(X(20, 0), Y(104, 0), 8); }
      else { roof(X(12, 76), Y(14, 34), 76, 34, pick(0)); roof(X(12, 32), Y(64, 30), 32, 30, pick(1)); tree(X(66, 0), Y(76, 0), 11); tree(X(84, 0), Y(66, 0), 8); }
    });
  }

  /* ---------- road ---------- */
  function drawRoad(svg, s) {
    const g = el('g', {}, svg);
    const arms = s.arms || 'NESW';
    el('rect', { x: 0, y: 0, width: 360, height: 360, fill: '#4d7a45' }, g);
    drawTown(g, s, arms);
    const rects = { N: [140, 0, 80, 150], S: [140, 210, 80, 150], W: [0, 140, 150, 80], E: [210, 140, 150, 80] };
    if (s.type === 'round') el('circle', { cx: 180, cy: 180, r: 92, fill: ASPHALT }, g);
    for (const a of arms) el('rect', { x: rects[a][0], y: rects[a][1], width: rects[a][2], height: rects[a][3], fill: ASPHALT }, g);
    if (s.type !== 'round') el('rect', { x: 140, y: 140, width: 80, height: 80, fill: ASPHALT }, g);

    const line = (x1, y1, x2, y2, extra) => el('line', Object.assign({ x1, y1, x2, y2, stroke: '#fff', 'stroke-width': 2 }, extra), g);
    if (s.type === 'round') {
      const cl = { N: [180, 0, 180, 80], S: [180, 280, 180, 360], W: [0, 180, 80, 180], E: [280, 180, 360, 180] };
      for (const a of arms) line(...cl[a], { 'stroke-dasharray': '10 8' });
      el('circle', { cx: 180, cy: 180, r: 40, fill: '#3f7a4a', stroke: '#e9eef2', 'stroke-width': 3 }, g);
      el('circle', { cx: 180, cy: 180, r: 18, fill: '#4f8f5a' }, g);
      for (const th of [45, 135, 225, 315]) {            // counter-clockwise chevrons on the ring
        const r = th * Math.PI / 180;
        el('polygon', { points: '0,-6 5,5 -5,5', fill: '#fff', opacity: 0.3,
          transform: `translate(${180 + 64 * Math.cos(r)} ${180 + 64 * Math.sin(r)}) rotate(${th})` }, g);
      }
      return;
    }
    const cl = { N: [180, 0, 180, 120], S: [180, 240, 180, 360], W: [0, 180, 120, 180], E: [240, 180, 360, 180] };
    for (const a of arms) line(...cl[a], { 'stroke-dasharray': '10 8' });
    // road edges
    const edge = (x1, y1, x2, y2) => line(x1, y1, x2, y2, { opacity: 0.55 });
    if (arms.includes('N')) { edge(140, 0, 140, 140); edge(220, 0, 220, 140); } else edge(140, 140, 220, 140);
    if (arms.includes('S')) { edge(140, 220, 140, 360); edge(220, 220, 220, 360); } else edge(140, 220, 220, 220);
    if (arms.includes('W')) { edge(0, 140, 140, 140); edge(0, 220, 140, 220); } else edge(140, 140, 140, 220);
    if (arms.includes('E')) { edge(220, 140, 360, 140); edge(220, 220, 360, 220); } else edge(220, 140, 220, 220);
  }

  function drawStopLines(svg, s) {
    if (!s.signs) return;
    const pos = { S: [180, 226, 40, 5], N: [140, 129, 40, 5], W: [129, 180, 5, 40], E: [226, 140, 5, 40] };
    for (const a in s.signs) {
      if (s.type === 'round') continue;
      const kind = s.signs[a];
      if (kind !== 'stop' && kind !== 'yield') continue;
      const [x, y, w, h] = pos[a];
      el('rect', { x, y, width: w, height: h, fill: kind === 'stop' ? '#fff' : 'none',
        stroke: '#fff', 'stroke-width': kind === 'yield' ? 1.5 : 0, 'stroke-dasharray': kind === 'yield' ? '4 3' : '' }, svg);
    }
  }

  function drawZebra(svg, s) {
    (s.zebra || []).forEach(a => {
      const rot = { S: 0, N: 180, W: 90, E: 270 }[a];
      const g = el('g', { transform: `rotate(${rot} 180 180)` }, svg);
      for (let i = 0; i < 6; i++) el('rect', { x: 146 + i * 12, y: 238, width: 7, height: 20, fill: '#fff', opacity: 0.9 }, g);
    });
  }

  /* A cycle path (cykelbana) along the far road, crossing the arm you come out of. s.cyclePath = the y of its middle.
   * It is one unbroken surface: here you cross the cyclists' path. A crossing FOR cyclists over a road (cykelpassage)
   * is drawn by drawPassage instead - rows of white squares, and other rules (TrF 3 kap. 59 and 61 §§). */
  function drawCyclePath(svg, s) {
    if (s.cyclePath === undefined) return;
    const y = s.cyclePath, g = el('g', { 'data-road': 'cyclepath' }, svg);
    el('rect', { x: 0, y: y - 10, width: 360, height: 20, fill: '#8a4b42' }, g);
    for (const e of [y - 10, y + 10]) el('line', { x1: 0, y1: e, x2: 360, y2: e, stroke: '#fff', 'stroke-width': 1.5, opacity: 0.8 }, g);
    for (const x of [40, 320]) {                          // the painted bicycle
      const b = el('g', { transform: `translate(${x} ${y})`, stroke: '#fff', 'stroke-width': 1.4, fill: 'none' }, g);
      el('circle', { cx: -6, cy: 2.5, r: 3.8 }, b); el('circle', { cx: 6, cy: 2.5, r: 3.8 }, b);
      el('path', { d: 'M-6 2.5L-3 -3.5H4L0 2.5H-6M4 -3.5L6 2.5M3 -6H6M-4.5 -5.5H-1.5' }, b);
    }
  }

  /* An unsupervised cycle crossing (obevakad cykelpassage) over the east arm: two rows of white squares.
   * s.passage = the x of its middle. */
  function drawPassage(svg, s) {
    if (s.passage === undefined) return;
    const g = el('g', { 'data-road': 'passage' }, svg);
    for (const x of [s.passage - 11, s.passage + 5]) for (let y = 143; y < 218; y += 12) el('rect', { x, y, width: 6, height: 6, fill: '#fff', opacity: 0.95 }, g);
  }

  /* A bus stop in a bay on your right. */
  function drawBusStop(svg, s) {
    if (!s.busStop) return;
    const g = el('g', { 'data-road': 'busstop' }, svg);
    el('path', { d: 'M219 82L254 112V232L219 262Z', fill: ASPHALT }, g);
    el('path', { d: 'M220 82V262', stroke: '#fff', 'stroke-width': 2, 'stroke-dasharray': '5 5', opacity: 0.8 }, g);
    el('rect', { x: 262, y: 146, width: 20, height: 58, rx: 3, fill: '#5e6c78', stroke: '#dfe7ee', 'stroke-width': 1.5 }, g);   // the shelter
    el('text', { x: 272, y: 175, 'text-anchor': 'middle', 'dominant-baseline': 'middle', transform: 'rotate(90 272 175)', 'font-size': 13, 'font-weight': 800, fill: '#fff' }, g).textContent = 'BUSS';
  }

  /* ---------- signs & lights: placed here, drawn by figures.js ---------- */
  function signNode(kind, x, y, svg) {
    const g = el('g', { transform: `translate(${x} ${y})` }, svg);
    F.sign(g, kind);
    return g;
  }

  function lightNode(state, x, y, svg) {
    const g = el('g', { transform: `translate(${x} ${y})` }, svg);
    F.light(g, state);
    return g;
  }

  /* ---------- main render ---------- */
  function render(container, s, opts) {
    opts = opts || {};
    container.innerHTML = '';
    const svg = el('svg', { viewBox: '0 0 360 360', class: 'board', role: 'group', 'aria-label': opts.alt || '' }, container);
    // Scroll anchoring may pick a road user to hold on to; the page then creeps along with the car as it drives.
    svg.style.overflowAnchor = 'none';
    const defs = el('defs', {}, svg);
    // one arrow marker per colour
    Object.keys(COLORS).forEach(k => {
      const m = el('marker', { id: 'arr-' + k, viewBox: '0 0 10 10', refX: 7, refY: 5, markerWidth: 5, markerHeight: 5, orient: 'auto' }, defs);
      el('path', { d: 'M0,0 L10,5 L0,10 z', fill: COLORS[k] }, m);
    });

    drawRoad(svg, s);
    drawZebra(svg, s);
    drawCyclePath(svg, s);
    drawPassage(svg, s);
    drawBusStop(svg, s);
    drawStopLines(svg, s);
    if (s.signs) for (const a in s.signs) signNode(s.signs[a], ...SIGPOS[a], svg);
    if (s.lights) for (const a in s.lights) lightNode(s.lights[a], ...LIGHTPOS[a], svg);
    // One of the big road signs, small, at the roadside - for a rule that depends on it (the speed limit at a bus stop).
    if (s.roadSign) {
      const holder = el('g', { transform: `translate(${s.roadSign.x} ${s.roadSign.y}) scale(.36)`, 'data-fixture': 'roadsign' }, svg);
      F.bigSign(el('g', {}, holder), s.roadSign.id);
    }
    // A police officer directing traffic: a fixture, like a sign - not an actor to pick. pose: 'beckon' (waves the
    // driver it faces forward). rot 0 = facing down the board (towards the driver coming from S).
    if (s.police) {
      const pg = el('g', { transform: `translate(${s.police.x} ${s.police.y}) rotate(${s.police.rot || 0})`, 'data-fixture': 'police' }, svg);
      if (typeof F.police === 'function') F.police(pg, s.police.pose || 'beckon');
      else if (root.console) console.warn('figures.js has no police() yet - nothing drawn');
    }

    const actors = {};
    const addActor = (a, kind) => {
      const color = COLORS[a.id] || F.PALETTE.actorFallback;
      const x0 = a.x, y0 = a.y, rot0 = a.rot;
      const pathLayer = el('path', { d: a.path, fill: 'none', stroke: color, 'stroke-width': 2.6, 'stroke-dasharray': '6 5',
        'stroke-linecap': 'round', opacity: 0.9, 'marker-end': `url(#arr-${COLORS[a.id] ? a.id : 'A'})` }, svg);
      const g = el('g', { class: 'actor', tabindex: 0, role: 'button', 'data-id': a.id, 'aria-label': opts.actorLabel ? opts.actorLabel(a.id, kind) : a.id }, svg);
      if (kind === 'ped') F.ped(g, color); else drawVehicle(g, kind, color, { blink: a.blink });
      const label = el('text', { 'text-anchor': 'middle', class: 'alabel', 'font-size': 11, 'font-weight': 800 }, svg);
      label.textContent = a.id === 'YOU' ? (opts.youLabel || 'YOU') : (kind === 'car' ? a.id : '');   // only cars are named by a letter
      const place = (x, y, rot) => {
        g.setAttribute('transform', `translate(${x} ${y})` + (kind !== 'ped' ? ` rotate(${rot})` : ''));
        label.setAttribute('x', x); label.setAttribute('y', y + 4);
      };
      place(x0, y0, rot0);
      const pick = () => opts.onPick && opts.onPick(a.id);
      g.addEventListener('click', pick);
      g.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); pick(); } });
      actors[a.id] = { id: a.id, kind, g, label, pathLayer, place, d: a.path, x0, y0, rot0 };
    };

    (s.cars || []).forEach(c => {
      const base = c.x !== undefined ? c : Object.assign({}, c, { x: CENTER[c.from][0], y: CENTER[c.from][1], rot: ROT[c.from], path: pathFor(c) });
      addActor(base, c.kind && VEHICLE[c.kind] ? c.kind : 'car');
    });
    (s.peds || []).forEach(p => addActor({ id: p.id, x: p.x, y: p.y, rot: 0, path: p.path }, 'ped'));

    const overlay = el('g', {}, svg);
    let cancelled = false;
    let lastReveal = null;

    function clearOverlay() { while (overlay.firstChild) overlay.removeChild(overlay.firstChild); }

    function reveal(answerId, chosenId, order) {
      lastReveal = { answerId, chosenId, order };
      clearOverlay();
      // Answered: the road users are a picture now, not buttons, so they leave the tab order.
      Object.values(actors).forEach(a => {
        a.g.classList.add('locked');
        a.g.removeAttribute('tabindex');
        a.g.setAttribute('role', 'img');
      });
      const ring = (id, color) => {
        const a = actors[id]; if (!a) return;
        el('circle', { cx: a.x0, cy: a.y0, r: a.kind === 'ped' ? 17 : (VEHICLE[a.kind] || VEHICLE.car).ring, fill: 'none', stroke: color, 'stroke-width': 3.5, opacity: 0.95, class: 'ring', 'data-ring': id }, overlay);
      };
      if (chosenId && chosenId !== answerId) ring(chosenId, F.PALETTE.wrong);
      ring(answerId, F.PALETTE.right);
      order.forEach((id, i) => {
        const a = actors[id]; if (!a) return;
        const b = el('g', { class: 'badge', 'data-badge': id, transform: `translate(${a.x0 + (a.kind === 'ped' ? 14 : (VEHICLE[a.kind] || VEHICLE.car).badge)} ${a.y0 - 24})` }, overlay);
        F.badge(b, i + 1);
      });
    }

    function reset() {
      Object.values(actors).forEach(a => { a.place(a.x0, a.y0, a.rot0); a.g.style.opacity = 1; a.label.style.opacity = 1; a.pathLayer.style.opacity = 0.9; });
      if (lastReveal) reveal(lastReveal.answerId, lastReveal.chosenId, lastReveal.order);
    }

    function animateActor(a) {
      return new Promise(resolve => {
        const probe = el('path', { d: a.d, visibility: 'hidden' }, svg);
        const len = probe.getTotalLength();
        const dur = Math.max(1100, Math.min(2800, len / 0.12));
        const t0 = performance.now();
        const badge = overlay.querySelector(`[data-badge="${a.id}"]`);
        if (badge) badge.style.opacity = 0;
        overlay.querySelectorAll(`[data-ring="${a.id}"]`).forEach(r => { r.style.opacity = 0; });
        a.pathLayer.style.opacity = 0;
        const step = now => {
          if (cancelled || !svg.isConnected) { resolve(); return; }
          const k = Math.min(1, (now - t0) / dur);
          const e = k < 0.5 ? 2 * k * k : 1 - Math.pow(-2 * k + 2, 2) / 2;
          const l = e * len;
          const p1 = probe.getPointAtLength(l), p2 = probe.getPointAtLength(Math.min(len, l + 1.5));
          const dx = p2.x - p1.x, dy = p2.y - p1.y;
          const rot = (Math.abs(dx) + Math.abs(dy) > 0.05) ? Math.atan2(dy, dx) * 180 / Math.PI + 90 : a.rot0;
          a.place(p1.x, p1.y, a.kind !== 'ped' ? rot : 0);
          if (k < 1) requestAnimationFrame(step);
          else { a.g.style.opacity = 0; a.label.style.opacity = 0; probe.remove(); resolve(); }
        };
        requestAnimationFrame(step);
      });
    }

    async function play(order) {
      if (window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
      await new Promise(r => setTimeout(r, 900));
      for (const id of order) {
        if (cancelled || !svg.isConnected) return;
        if (actors[id]) await animateActor(actors[id]);
      }
    }

    return {
      svg, reveal, play, reset,
      ids: Object.keys(actors),
      kinds: Object.keys(actors).reduce((o, id) => { o[id] = actors[id].kind; return o; }, {}),
      destroy() { cancelled = true; }
    };
  }

  /* ---------- big road signs for the "Vägmärken" mode: the frame here, the sign in figures.js ---------- */
  function drawSign(container, id) {
    container.innerHTML = '';
    const svg = el('svg', { viewBox: '0 0 120 120', class: 'bigsign', role: 'img', 'aria-label': 'Road sign' }, container);
    F.bigSign(el('g', { transform: 'translate(60 60)' }, svg), id);
  }

  /** Move the keyboard to `target`, and scroll only as far as needed to see it - with all of `around` if that fits. */
  function focusOn(target, around) {
    if (!target) return;
    if (!target.matches('button, a, input')) target.tabIndex = -1;   // a heading takes focus, but is no tab stop
    if (around) around.scrollIntoView({ block: 'nearest' });
    target.scrollIntoView({ block: 'nearest' });
    target.focus({ preventScroll: true });
  }

  root.Board = { render, drawSign, pathFor, focusOn };
})(typeof window !== 'undefined' ? window : globalThis);
