/* DriveSim – the figures in the junction game and the road-sign game: cars, pedestrians, small junction
 * signs, traffic lights, order badges and the big road signs.
 *
 * ===================================================================================================
 *  VISUAL LANE (Gemini) OWNS THIS FILE. Change shapes, colours, details and proportions freely.
 *  board.js (Core lane) decides WHERE a figure stands, which way it faces, how it moves and who goes
 *  first; this file only decides what it looks like. The contract and the rules are in
 *  docs/agents/figures.md — read it before changing anything here. In short:
 *    1. Keep every function and its arguments. board.js calls them.
 *    2. Draw around (0,0), inside the size box given above each function, so figures still fit the lanes.
 *    3. A car points UP (towards -y) at rotation 0. board.js rotates it.
 *    4. Road signs must stay recognisable as the real Swedish sign (shape + colours ARE the meaning).
 *    5. Actor colours: YOU stays blue (the alt text says "you are the blue car") and A/B/C/P stay
 *       clearly different from each other. The answer buttons read the same PALETTE, so they always match.
 *    6. Keep the data-figure attributes on the groups. The browser tests find figures by them.
 *  tests/e2e/figures.py checks all of this.
 * ===================================================================================================
 *
 * Plain functions over an SVG <g>, no state. Loaded before board.js. */
(function (root) {
  'use strict';
  const NS = 'http://www.w3.org/2000/svg';
  const el = (name, attrs, parent) => {
    const e = document.createElementNS(NS, name);
    if (attrs) for (const k in attrs) e.setAttribute(k, attrs[k]);
    if (parent) parent.appendChild(e);
    return e;
  };

  /* ---------- PALETTE: the colours with a meaning. Change values, keep the keys. ---------- */
  const PALETTE = {
    actor: { YOU: '#2f7df6', A: '#e5484d', B: '#f5a524', C: '#30a46c', P: '#f76b15' },  // YOU = blue, see rule 5
    actorFallback: '#999',
    right: '#30a46c',          // ring around the correct answer after answering
    wrong: '#e5484d',          // ring around the learner's wrong pick
    badge: '#fecb00', badgeInk: '#14181d'
  };

  /* ---------- car: size box x -11..11, y -20..20, nose at -y ---------- */
  function car(g, color) {
    g.setAttribute('data-figure', 'car');
    el('rect', { x: -11, y: -20, width: 22, height: 40, rx: 6, fill: color, stroke: '#fff', 'stroke-width': 1.5, class: 'fig-car-body' }, g);
    el('rect', { x: -8, y: -12, width: 16, height: 9, rx: 2, fill: 'rgba(15,23,32,.8)', class: 'fig-car-glass' }, g);
    el('rect', { x: -8, y: 7, width: 16, height: 7, rx: 2, fill: 'rgba(15,23,32,.6)', class: 'fig-car-glass' }, g);
    el('circle', { cx: -7, cy: -19, r: 2, fill: '#fff8c4', class: 'fig-car-lamp' }, g);
    el('circle', { cx: 7, cy: -19, r: 2, fill: '#fff8c4', class: 'fig-car-lamp' }, g);
  }

  /* ---------- pedestrian, seen from above: size box x -7..7, y -14..11 ---------- */
  function ped(g, color) {
    g.setAttribute('data-figure', 'ped');
    el('ellipse', { cx: 0, cy: 2, rx: 6, ry: 8, fill: color, stroke: '#fff', 'stroke-width': 1.5, class: 'fig-ped-body' }, g);
    el('circle', { cx: 0, cy: -8, r: 5, fill: '#ffd8b0', stroke: '#fff', 'stroke-width': 1.5, class: 'fig-ped-head' }, g);
  }

  /* ---------- small sign at a junction arm: size box ±17. kind: yield | stop | main ---------- */
  function sign(g, kind) {
    g.setAttribute('data-figure', 'sign'); g.setAttribute('data-figure-kind', kind);
    if (kind === 'yield') {
      el('polygon', { points: '-15,-12 15,-12 0,14', fill: '#fff', stroke: '#d6001c', 'stroke-width': 4, 'stroke-linejoin': 'round' }, g);
    } else if (kind === 'stop') {
      const pts = []; for (let i = 0; i < 8; i++) { const a = (22.5 + i * 45) * Math.PI / 180; pts.push((15 * Math.cos(a)).toFixed(1) + ',' + (15 * Math.sin(a)).toFixed(1)); }
      el('polygon', { points: pts.join(' '), fill: '#d6001c', stroke: '#fff', 'stroke-width': 1.5 }, g);
      el('text', { x: 0, y: 3, 'text-anchor': 'middle', 'font-size': 8, 'font-weight': 800, fill: '#fff', 'font-family': 'Arial,sans-serif' }, g).textContent = 'STOP';
    } else if (kind === 'main') {
      el('polygon', { points: '0,-17 17,0 0,17 -17,0', fill: '#fecb00', stroke: '#fff', 'stroke-width': 3, 'stroke-linejoin': 'round' }, g);
    }
  }

  /* ---------- traffic light: size box x -7..7, y -16..16. state: red | green. Red on top, green at the bottom. */
  function light(g, state) {
    g.setAttribute('data-figure', 'light'); g.setAttribute('data-figure-kind', state);
    el('rect', { x: -7, y: -16, width: 14, height: 32, rx: 4, fill: '#111', stroke: '#666', 'stroke-width': 1, class: 'fig-light-box' }, g);
    el('circle', { cx: 0, cy: -9, r: 4, fill: state === 'red' ? '#ff4d4f' : '#4a2224' }, g);
    el('circle', { cx: 0, cy: 0, r: 4, fill: '#4a4020' }, g);
    el('circle', { cx: 0, cy: 9, r: 4, fill: state === 'green' ? '#3ddc84' : '#1f3a2a' }, g);
  }

  /* ---------- order badge after answering ("1", "2", …): size box ±11 ---------- */
  function badge(g, n) {
    el('circle', { r: 10, fill: PALETTE.badge, stroke: PALETTE.badgeInk, 'stroke-width': 1.5 }, g);
    el('text', { 'text-anchor': 'middle', y: 4, 'font-size': 12, 'font-weight': 800, fill: PALETTE.badgeInk }, g).textContent = String(n);
  }

  /* ---------- big road sign for the "Vägmärken" game: drawn around (0,0) in a 120×120 viewBox, size box ±52,
   * the post below it to y 60. Each must stay the real Swedish sign (Transportstyrelsen, vägmärkesförordningen). */
  function bigSign(g, id) {
    g.setAttribute('data-figure', 'bigsign'); g.setAttribute('data-figure-kind', id);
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

  root.DSFigures = { PALETTE, car, ped, sign, light, badge, bigSign };
})(typeof window !== 'undefined' ? window : globalThis);
