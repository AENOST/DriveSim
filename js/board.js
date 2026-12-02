/* DriveSim – SVG board: draws junctions, cars, signs, lights and animates the correct order. */
(function (root) {
  'use strict';
  const NS = 'http://www.w3.org/2000/svg';
  const el = (name, attrs, parent) => {
    const e = document.createElementNS(NS, name);
    if (attrs) for (const k in attrs) e.setAttribute(k, attrs[k]);
    if (parent) parent.appendChild(e);
    return e;
  };

  const COLORS = { YOU: '#2f7df6', A: '#e5484d', B: '#f5a524', C: '#30a46c', P: '#f76b15' };
  const HEAD = { S: 'N', N: 'S', W: 'E', E: 'W' };                       // travel direction when entering from an arm
  const ROT = { S: 0, N: 180, W: 90, E: 270 };                           // car sprite points up at rot 0
  const CENTER = { S: [200, 292], N: [160, 68], W: [68, 200], E: [292, 160] };
  const LANE = { N: 200, S: 160, E: 200, W: 160 };                       // x for N/S travel, y for E/W travel (drive on the right)
  const EXIT = { N: [200, 40], S: [160, 320], E: [320, 200], W: [40, 160] };
  const TURN = { left: { N: 'W', W: 'S', S: 'E', E: 'N' }, right: { N: 'E', E: 'S', S: 'W', W: 'N' } };
  const SIGPOS = { S: [238, 262], N: [122, 98], W: [98, 238], E: [262, 122] };
  const LIGHTPOS = { S: [238, 236], N: [122, 124], W: [124, 238], E: [236, 122] };
  const ASPHALT = '#3b4047';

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

  /* ---------- road ---------- */
  function drawRoad(svg, s) {
    const g = el('g', {}, svg);
    const arms = s.arms || 'NESW';
    el('rect', { x: 0, y: 0, width: 360, height: 360, fill: '#2d5a3d' }, g);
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

  /* ---------- signs & lights ---------- */
  function signNode(kind, x, y, svg) {
    const g = el('g', { transform: `translate(${x} ${y})` }, svg);
    if (kind === 'yield') {
      el('polygon', { points: '-15,-12 15,-12 0,14', fill: '#fff', stroke: '#d6001c', 'stroke-width': 4, 'stroke-linejoin': 'round' }, g);
    } else if (kind === 'stop') {
      const pts = []; for (let i = 0; i < 8; i++) { const a = (22.5 + i * 45) * Math.PI / 180; pts.push((15 * Math.cos(a)).toFixed(1) + ',' + (15 * Math.sin(a)).toFixed(1)); }
      el('polygon', { points: pts.join(' '), fill: '#d6001c', stroke: '#fff', 'stroke-width': 1.5 }, g);
      el('text', { x: 0, y: 3, 'text-anchor': 'middle', 'font-size': 8, 'font-weight': 800, fill: '#fff', 'font-family': 'Arial,sans-serif' }, g).textContent = 'STOP';
    } else if (kind === 'main') {
      el('polygon', { points: '0,-17 17,0 0,17 -17,0', fill: '#fecb00', stroke: '#fff', 'stroke-width': 3, 'stroke-linejoin': 'round' }, g);
    }
    return g;
  }

  function lightNode(state, x, y, svg) {
    const g = el('g', { transform: `translate(${x} ${y})` }, svg);
    el('rect', { x: -7, y: -16, width: 14, height: 32, rx: 4, fill: '#111', stroke: '#666', 'stroke-width': 1 }, g);
    el('circle', { cx: 0, cy: -9, r: 4, fill: state === 'red' ? '#ff4d4f' : '#4a2224' }, g);
    el('circle', { cx: 0, cy: 0, r: 4, fill: '#4a4020' }, g);
    el('circle', { cx: 0, cy: 9, r: 4, fill: state === 'green' ? '#3ddc84' : '#1f3a2a' }, g);
    return g;
  }

  /* ---------- actors ---------- */
  function carSprite(color, g) {
    el('rect', { x: -11, y: -20, width: 22, height: 40, rx: 6, fill: color, stroke: '#fff', 'stroke-width': 1.5 }, g);
    el('rect', { x: -8, y: -12, width: 16, height: 9, rx: 2, fill: 'rgba(15,23,32,.8)' }, g);
    el('rect', { x: -8, y: 7, width: 16, height: 7, rx: 2, fill: 'rgba(15,23,32,.6)' }, g);
    el('circle', { cx: -7, cy: -19, r: 2, fill: '#fff8c4' }, g);
    el('circle', { cx: 7, cy: -19, r: 2, fill: '#fff8c4' }, g);
  }
  function pedSprite(color, g) {
    el('ellipse', { cx: 0, cy: 2, rx: 6, ry: 8, fill: color, stroke: '#fff', 'stroke-width': 1.5 }, g);
    el('circle', { cx: 0, cy: -8, r: 5, fill: '#ffd8b0', stroke: '#fff', 'stroke-width': 1.5 }, g);
  }

  /* ---------- main render ---------- */
  function render(container, s, opts) {
    opts = opts || {};
    container.innerHTML = '';
    const svg = el('svg', { viewBox: '0 0 360 360', class: 'board', role: 'img', 'aria-label': opts.alt || '' }, container);
    const defs = el('defs', {}, svg);
    // one arrow marker per colour
    Object.keys(COLORS).forEach(k => {
      const m = el('marker', { id: 'arr-' + k, viewBox: '0 0 10 10', refX: 7, refY: 5, markerWidth: 5, markerHeight: 5, orient: 'auto' }, defs);
      el('path', { d: 'M0,0 L10,5 L0,10 z', fill: COLORS[k] }, m);
    });

    drawRoad(svg, s);
    drawZebra(svg, s);
    drawStopLines(svg, s);
    if (s.signs) for (const a in s.signs) signNode(s.signs[a], ...SIGPOS[a], svg);
    if (s.lights) for (const a in s.lights) lightNode(s.lights[a], ...LIGHTPOS[a], svg);

    const actors = {};
    const addActor = (a, kind) => {
      const color = COLORS[a.id] || '#999';
      const x0 = a.x, y0 = a.y, rot0 = a.rot;
      const pathLayer = el('path', { d: a.path, fill: 'none', stroke: color, 'stroke-width': 2.6, 'stroke-dasharray': '6 5',
        'stroke-linecap': 'round', opacity: 0.9, 'marker-end': `url(#arr-${COLORS[a.id] ? a.id : 'A'})` }, svg);
      const g = el('g', { class: 'actor', tabindex: 0, role: 'button', 'data-id': a.id, 'aria-label': a.id }, svg);
      (kind === 'car' ? carSprite : pedSprite)(color, g);
      const label = el('text', { 'text-anchor': 'middle', class: 'alabel', 'font-size': 11, 'font-weight': 800 }, svg);
      label.textContent = a.id === 'YOU' ? (opts.youLabel || 'YOU') : (a.id === 'P' ? '' : a.id);
      const place = (x, y, rot) => {
        g.setAttribute('transform', `translate(${x} ${y})` + (kind === 'car' ? ` rotate(${rot})` : ''));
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
      addActor(base, 'car');
    });
    (s.peds || []).forEach(p => addActor({ id: p.id, x: p.x, y: p.y, rot: 0, path: p.path }, 'ped'));

    const overlay = el('g', {}, svg);
    let cancelled = false;
    let lastReveal = null;

    function clearOverlay() { while (overlay.firstChild) overlay.removeChild(overlay.firstChild); }

    function reveal(answerId, chosenId, order) {
      lastReveal = { answerId, chosenId, order };
      clearOverlay();
      Object.values(actors).forEach(a => a.g.classList.add('locked'));
      const ring = (id, color) => {
        const a = actors[id]; if (!a) return;
        el('circle', { cx: a.x0, cy: a.y0, r: a.kind === 'car' ? 29 : 17, fill: 'none', stroke: color, 'stroke-width': 3.5, opacity: 0.95, class: 'ring', 'data-ring': id }, overlay);
      };
      if (chosenId && chosenId !== answerId) ring(chosenId, '#e5484d');
      ring(answerId, '#30a46c');
      order.forEach((id, i) => {
        const a = actors[id]; if (!a) return;
        const b = el('g', { class: 'badge', 'data-badge': id, transform: `translate(${a.x0 + (a.kind === 'car' ? 22 : 14)} ${a.y0 - 24})` }, overlay);
        el('circle', { r: 10, fill: '#fecb00', stroke: '#14181d', 'stroke-width': 1.5 }, b);
        el('text', { 'text-anchor': 'middle', y: 4, 'font-size': 12, 'font-weight': 800, fill: '#14181d' }, b).textContent = String(i + 1);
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
          a.place(p1.x, p1.y, a.kind === 'car' ? rot : 0);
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
      destroy() { cancelled = true; }
    };
  }

  /* ---------- big road signs for the "Vägmärken" mode ---------- */
  function drawSign(container, id) {
    container.innerHTML = '';
    const svg = el('svg', { viewBox: '0 0 120 120', class: 'bigsign', role: 'img', 'aria-label': 'Road sign' }, container);
    const g = el('g', { transform: 'translate(60 60)' }, svg);
    const font = 'Arial,Helvetica,sans-serif';
    el('rect', { x: -4, y: 40, width: 8, height: 20, fill: '#8b97a3', transform: 'translate(0 0)' }, g);
    switch (id) {
      case 'yield':
        el('polygon', { points: '-48,-38 48,-38 0,46', fill: '#fff', stroke: '#d6001c', 'stroke-width': 12, 'stroke-linejoin': 'round' }, g); break;
      case 'stop': {
        const pts = []; for (let i = 0; i < 8; i++) { const a = (22.5 + i * 45) * Math.PI / 180; pts.push((48 * Math.cos(a)).toFixed(1) + ',' + (48 * Math.sin(a)).toFixed(1)); }
        el('polygon', { points: pts.join(' '), fill: '#d6001c', stroke: '#fff', 'stroke-width': 4 }, g);
        el('text', { x: 0, y: 9, 'text-anchor': 'middle', 'font-size': 26, 'font-weight': 800, fill: '#fff', 'font-family': font }, g).textContent = 'STOP'; break; }
      case 'main':
        el('polygon', { points: '0,-52 52,0 0,52 -52,0', fill: '#fff', stroke: '#222', 'stroke-width': 2, 'stroke-linejoin': 'round' }, g);
        el('polygon', { points: '0,-44 44,0 0,44 -44,0', fill: '#fecb00', 'stroke-linejoin': 'round' }, g); break;
      case 'speed50':
        el('circle', { r: 48, fill: '#fff', stroke: '#d6001c', 'stroke-width': 11 }, g);
        el('text', { x: 0, y: 14, 'text-anchor': 'middle', 'font-size': 38, 'font-weight': 800, fill: '#111', 'font-family': font }, g).textContent = '50'; break;
      case 'nostop':
        el('circle', { r: 48, fill: '#1d5fbf', stroke: '#d6001c', 'stroke-width': 9 }, g);
        el('line', { x1: -30, y1: -30, x2: 30, y2: 30, stroke: '#d6001c', 'stroke-width': 9, 'stroke-linecap': 'round' }, g);
        el('line', { x1: 30, y1: -30, x2: -30, y2: 30, stroke: '#d6001c', 'stroke-width': 9, 'stroke-linecap': 'round' }, g); break;
      case 'noparking':
        el('circle', { r: 48, fill: '#1d5fbf', stroke: '#d6001c', 'stroke-width': 9 }, g);
        el('line', { x1: -30, y1: 30, x2: 30, y2: -30, stroke: '#d6001c', 'stroke-width': 9, 'stroke-linecap': 'round' }, g); break;
      case 'noentry':
        el('circle', { r: 48, fill: '#d6001c', stroke: '#fff', 'stroke-width': 3 }, g);
        el('rect', { x: -32, y: -8, width: 64, height: 16, rx: 2, fill: '#fff' }, g); break;
      case 'novehicles':
        el('circle', { r: 48, fill: '#fff', stroke: '#d6001c', 'stroke-width': 11 }, g); break;
      case 'roundabout':
        el('circle', { r: 48, fill: '#1d5fbf', stroke: '#fff', 'stroke-width': 3 }, g);
        // three arrows chasing each other counter-clockwise (screen angle decreases)
        for (let k = 0; k < 3; k++) {
          const startDeg = k * 120 + 100, endDeg = k * 120 + 30, r = 26, rad = Math.PI / 180;
          const xs = r * Math.cos(startDeg * rad), ys = r * Math.sin(startDeg * rad);
          const xe = r * Math.cos(endDeg * rad), ye = r * Math.sin(endDeg * rad);
          el('path', { d: `M${xs.toFixed(1)},${ys.toFixed(1)} A${r} ${r} 0 0 0 ${xe.toFixed(1)},${ye.toFixed(1)}`,
            fill: 'none', stroke: '#fff', 'stroke-width': 7 }, g);
          // arrow head at the end of the arc, pointing along the direction of travel
          el('polygon', { points: '0,-10 10,6 -10,6', fill: '#fff',
            transform: `translate(${xe.toFixed(1)} ${ye.toFixed(1)}) rotate(${endDeg})` }, g);
        }
        break;
      case 'crossing':
        el('rect', { x: -48, y: -48, width: 96, height: 96, rx: 8, fill: '#1d5fbf', stroke: '#fff', 'stroke-width': 3 }, g);
        el('polygon', { points: '0,-36 34,26 -34,26', fill: '#fff', stroke: '#111', 'stroke-width': 2.5, 'stroke-linejoin': 'round' }, g);
        el('circle', { cx: 0, cy: -8, r: 5, fill: '#111' }, g);
        el('path', { d: 'M0,-3 L0,10 M0,2 L-8,7 M0,2 L8,6 M0,10 L-6,19 M0,10 L6,19', stroke: '#111', 'stroke-width': 3.5, fill: 'none', 'stroke-linecap': 'round' }, g);
        break;
    }
  }

  root.Board = { render, drawSign, pathFor };
})(typeof window !== 'undefined' ? window : globalThis);
