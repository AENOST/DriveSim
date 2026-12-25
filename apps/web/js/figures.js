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
    el('rect', { x: -10, y: -19, width: 20, height: 38, rx: 5, fill: color,
      stroke: '#fff', 'stroke-width': 1.5, class: 'fig-car-body' }, g);
    el('path', { d: 'M-8 -11Q0 -14 8 -11L6 -4H-6ZM-6 7H6L8 13Q0 15 -8 13Z',
      fill: '#192c3c', class: 'fig-car-glass' }, g);
    for (const side of [-1, 1]) {
      el('rect', { x: side * 6 - 2.5, y: -18.5, width: 5, height: 3, rx: 1.5,
        fill: '#fff8c4', class: 'fig-car-lamp' }, g);
      el('path', { d: 'M8 -6V10L7 6V-3Z', transform: 'scale(' + side + ' 1)', fill: '#192c3c' }, g);
    }
  }

  /* ---------- pedestrian, seen from above: size box x -7..7, y -14..11 ---------- */
  function ped(g, color) {
    g.setAttribute('data-figure', 'ped');
    // A walking silhouette without a fixed travel direction (the board translates pedestrians).
    el('path', { d: 'M-2 4L-4 9M2 4L4 8', stroke: '#192c3c', 'stroke-width': 3.5,
      'stroke-linecap': 'round' }, g);
    el('rect', { x: -6, y: -4, width: 12, height: 11, rx: 5, fill: color,
      stroke: '#fff', 'stroke-width': 1.5, class: 'fig-ped-body' }, g);
    el('circle', { cx: 0, cy: -7, r: 5, fill: '#ffd8b0', stroke: '#fff', 'stroke-width': 1.5, class: 'fig-ped-head' }, g);
  }

  /* ---------- cyclist: x ±6, y ±14, facing up ---------- */
  function bike(g, color, opts) {
    g.setAttribute('data-figure', 'bike');
    el('path', { d: 'M0 -9V9', stroke: '#c4d5de', 'stroke-width': 1.5 }, g);
    const tyre = { x: -1.3, width: 2.6, height: 7, rx: 1.3, fill: '#101821', stroke: '#fff', 'stroke-width': .8 };
    el('rect', { ...tyre, y: -13.5, class: 'fig-front' }, g);
    el('rect', { ...tyre, y: 6.5 }, g);
    el('path', { d: 'M-5 -6L-3 -7H3L5 -6', stroke: '#fff', 'stroke-width': 1.8,
      'stroke-linecap': 'round', fill: 'none', class: 'fig-front' }, g);
    el('path', { d: 'M-3 0L-4.5 -5.5M3 0L4.5 -5.5', stroke: '#ffd8b0', 'stroke-width': 2,
      'stroke-linecap': 'round' }, g);
    el('path', { d: 'M-4 1V5M4 3V7', stroke: '#192c3c', 'stroke-width': 2.5,
      'stroke-linecap': 'round' }, g);
    el('path', { d: 'M-4 0Q-5 -3 0 -3Q5 -3 4 0L3 5Q0 7 -3 5Z', fill: color,
      stroke: '#fff', 'stroke-width': 1.2, class: 'fig-actor' }, g);
    el('ellipse', { cx: 0, cy: -3, rx: 2.9, ry: 3.4, fill: '#fff', stroke: '#213246' }, g);
    el('path', { d: 'M-1 -5V-2M1 -5V-2', stroke: '#63798c' }, g);
  }

  /* ---------- city bus: x ±13, y ±36, facing up ---------- */
  function bus(g, color, opts) {
    g.setAttribute('data-figure', 'bus');
    const glass = '#192c3c';
    el('rect', { x: -12, y: -35, width: 24, height: 70, rx: 4, fill: color,
      stroke: '#fff', 'stroke-width': 1.5, class: 'fig-actor' }, g);
    el('rect', { x: -10, y: -29, width: 20, height: 8, rx: 2, fill: glass, class: 'fig-front' }, g);
    el('rect', { x: -9, y: 26, width: 18, height: 4, rx: 1, fill: glass }, g);
    for (const side of [-1, 1]) {
      for (let y = -19; y < 24; y += 9) {
        el('rect', { x: side * 9.5 - 1.5, y, width: 3, height: 7, rx: 1, fill: glass }, g);
      }
      el('rect', { x: side * 4 - 1.5, y: -34, width: 3, height: 2, rx: 1, fill: '#fff8c4', class: 'fig-front' }, g);
      const lit = opts && opts.blink === (side < 0 ? 'left' : 'right');
      for (const y of [-32, 32]) {
        el('circle', { cx: side * 9, cy: y, r: 3.5, fill: glass }, g);
        if (lit) {
          el('circle', { cx: side * 9, cy: y, r: 2.9, fill: '#ffac00', stroke: '#fff6ad', class: 'fig-blink-on' }, g);
        }
      }
    }
    // Keep the side indicator visible between the two corner lamps.
    if (opts && (opts.blink === 'left' || opts.blink === 'right')) {
      el('rect', { x: opts.blink === 'left' ? -12 : 8, y: -10, width: 4, height: 6, rx: 1,
        fill: '#ffac00', stroke: '#fff6ad', class: 'fig-blink-on' }, g);
    }
    // Kerb-side folding door and roof ventilation grille.
    el('path', { d: 'M8 -19H11V-12H8ZM8 -15.5H11', stroke: '#fff', fill: 'none' }, g);
    el('rect', { x: -5, y: 1, width: 10, height: 14, rx: 2, fill: '#fff', opacity: .8 }, g);
    el('path', { d: 'M-3 5H3M-3 8H3M-3 11H3', stroke: glass, 'stroke-width': 1.5, opacity: .65 }, g);
  }

  /* ---------- ambulance: x ±12, y ±26, facing up ---------- */
  function emergency(g, color, opts) {
    g.setAttribute('data-figure', 'emergency');
    el('rect', { x: -10, y: -25, width: 20, height: 25, rx: 5, fill: '#ffed63', stroke: '#fff' }, g);
    el('rect', { x: -8, y: -20, width: 16, height: 8, rx: 2, fill: '#192c3c', class: 'fig-front' }, g);
    el('rect', { x: -11, y: -11, width: 22, height: 36, rx: 3, fill: '#ffed63', stroke: '#fff' }, g);
    el('rect', { x: -11, y: 13, width: 22, height: 7, fill: color, class: 'fig-actor' }, g);
    // Yellow body and alternating green blocks along both flanks.
    for (const x of [-11, 7]) {
      el('path', { d: 'M0 -4H4V1H0ZM0 6H4V11H0Z', fill: '#00754a', transform: 'translate(' + x + ' 0)' }, g);
    }
    // Six arms of the blue medical star.
    el('path', { d: 'M0 -2V10M-5.2 1L5.2 7M-5.2 7L5.2 1', stroke: '#1558be', 'stroke-width': 3.5 }, g);
    el('rect', { x: -10, y: -11, width: 20, height: 7, rx: 2, fill: '#14274c' }, g);
    for (const side of [-1, 1]) {
      el('circle', { cx: side * 6, cy: -23, r: 1.6, fill: '#fff', class: 'fig-front' }, g);
      el('rect', { x: side * 5 - 4, y: -10, width: 8, height: 5, rx: 1, fill: '#006aff',
        stroke: '#7deaff', class: 'fig-bluelight' }, g);
      el('rect', { x: side * 7 - 3, y: 21, width: 6, height: 3, rx: 1, fill: '#006aff', class: 'fig-bluelight' }, g);
    }
  }

  /* ---------- officer: ±12, facing the driver below ---------- */
  function police(g, pose) {
    g.setAttribute('data-figure', 'police');
    g.setAttribute('data-figure-kind', pose);
    const navy = '#1d3f78', skin = '#ffd8b0';
    // Shoulders in a navy uniform, with the yellow reflective vest over them.
    el('rect', { x: -10, y: -8.5, width: 20, height: 9.5, rx: 4.5, fill: navy, stroke: '#fff', 'stroke-width': 1.2 }, g);
    el('rect', { x: -7, y: -9.5, width: 14, height: 11.5, rx: 2.5, fill: '#e5fa32' }, g);
    if (pose === 'beckon') {
      // P4 seen from above: right arm beckons, opposite arm extended.
      el('path', { d: 'M7 -4H10V2', fill: 'none', stroke: '#fff', 'stroke-width': 3.5 }, g);
      const arm = { d: 'M-8 -3V6', fill: 'none', 'stroke-linecap': 'round' };
      el('path', { ...arm, stroke: '#fff', 'stroke-width': 6.4 }, g);
      el('path', { ...arm, stroke: navy, 'stroke-width': 4.4, class: 'fig-police-arm' }, g);
      el('path', { d: 'M-8 7Q-7 10 -2 7', fill: 'none', stroke: '#fff', 'stroke-width': 4.2,
        'stroke-linecap': 'round' }, g);
      // The motion is towards the officer, in the driver's direction of travel.
      el('path', { d: 'M2 9L6 5L10 9', fill: 'none', stroke: '#e5fa32',
        'stroke-width': 2.6, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }, g);
    }
    // Face, then the police cap: white-edged crown, gold badge, dark peak on the face side.
    el('path', { d: 'M-4 -.4H4Q3.6 3.8 0 3.8Q-3.6 3.8 -4 -.4Z', fill: skin, class: 'fig-front' }, g);
    el('circle', { cx: 0, cy: -3.2, r: 4.9, fill: navy, stroke: '#fff', 'stroke-width': 1.2 }, g);
    el('path', { d: 'M-4.4 -.6Q0 3 4.4 -.6Q0 1 -4.4 -.6Z', fill: '#0c1626', stroke: '#0c1626', 'stroke-width': 1 }, g);
    el('circle', { cx: 0, cy: -1.6, r: 1.2, fill: '#ffdb4a' }, g);
  }

  // Transportstyrelsen sign faces. Use one coordinate system for both games.
  const red = '#ee3a42', yellow = '#ffd204', blue = '#005596';

  function priorityFace(g, kind) {
    if (kind === 'yield') {
      // B1: rounded outside corners, sharp inside corners.
      el('polygon', { points: '-43,-37 43,-37 0,37.5', fill: red, stroke: red,
        'stroke-width': 17, 'stroke-linejoin': 'round' }, g);
      el('polygon', { points: '-41,-36 41,-36 0,35', fill: yellow }, g);
    } else if (kind === 'stop') {
      // B2: the flat sides, not the vertices, set the width.
      el('polygon', { points: '-20,-49 20,-49 49,-20 49,20 20,49 -20,49 -49,20 -49,-20',
        fill: red, stroke: '#fff', 'stroke-width': 4.5 }, g);
      // Narrow, even strokes keep the counters open without relying on installed fonts.
      el('path', { d: 'M-25 -9C-28 -16 -39 -14 -39 -6C-39 2 -25 -2 -25 6C-25 14 -36 16 -40 8' +
        'M-21 -12H-3M-12 -12V14M4 -5a7 7 0 0 1 14 0V6a7 7 0 0 1 -14 0Z' +
        'M27 14V-12H34a7 7 0 0 1 0 14H27', fill: 'none', stroke: '#fff', 'stroke-width': 4 }, g);
    } else if (kind === 'main') {
      // B4: black edge and a continuous white band, including on the board.
      el('polygon', { points: '0,-52 52,0 0,52 -52,0', fill: '#000' }, g);
      el('polygon', { points: '0,-47 47,0 0,47 -47,0', fill: '#fff' }, g);
      el('polygon', { points: '0,-39 39,0 0,39 -39,0', fill: yellow }, g);
    }
  }

  /* ---------- small sign at a junction arm: size box ±17. kind: yield | stop | main ---------- */
  function sign(g, kind) {
    g.setAttribute('data-figure', 'sign'); g.setAttribute('data-figure-kind', kind);
    priorityFace(el('g', { transform: 'scale(.326)' }, g), kind);
  }

  /* ---------- traffic light: x ±7, y ±16. SIG1 and SIG3, full circular vehicle signals. ---------- */
  function light(g, state) {
    g.setAttribute('data-figure', 'light'); g.setAttribute('data-figure-kind', state);
    el('rect', { x: -6, y: -16, width: 12, height: 32, fill: '#000', class: 'fig-light-box' }, g);
    for (const y of [-10, 0, 10]) {
      const lit = (y === -10 && state === 'red') || (y === 10 && state === 'green');
      el('circle', { cx: 0, cy: y, r: 4, fill: lit ? (y < 0 ? red : '#32c889') : '#000',
        stroke: lit ? 'none' : '#fff', 'stroke-width': .65 }, g);
    }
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
    el('rect', { x: -4, y: 40, width: 8, height: 20, fill: '#8b97a3' }, g);
    switch (id) {
      case 'yield':
      case 'stop':
      case 'main':
        priorityFace(g, id);
        break;
      case 'speed50':
        // C31-5. The same digits also appear at .36 scale beside the bus stop.
        el('circle', { r: 46, fill: yellow, stroke: red, 'stroke-width': 12 }, g);
        el('ellipse', { cx: 18.5, cy: 0, rx: 13, ry: 20, fill: 'none', stroke: '#000', 'stroke-width': 8 }, g);
        el('path', { d: 'M-5 -20H-25L-28 -3Q-24 -5 -18 -5C-2 -5 -2 20 -18 20Q-27 20 -29 12',
          fill: 'none', stroke: '#000', 'stroke-width': 8, 'stroke-miterlimit': 1.8 }, g);
        break;
      case 'nostop':
      case 'noparking':
        el('circle', { r: 46, fill: blue, stroke: red, 'stroke-width': 12 }, g);
        // C35 descends from the upper left. C39 adds the opposite diagonal.
        el('path', { d: id === 'nostop' ? 'M-31 -31L31 31M-31 31L31 -31' : 'M-31 -31L31 31',
          stroke: red, 'stroke-width': 9 }, g);
        break;
      case 'noentry':
        el('circle', { r: 52, fill: red }, g);
        el('path', { d: 'M-46 -10H46Q48 0 46 10H-46Q-48 0 -46 -10Z', fill: yellow }, g);
        break;
      case 'novehicles':
        // C2 has a wider red band than the speed limit.
        el('circle', { r: 42, fill: yellow, stroke: red, 'stroke-width': 20 }, g);
        break;
      case 'roundabout':
        el('circle', { r: 50.5, fill: blue, stroke: '#fff', 'stroke-width': 2.5 }, g);
        // D3: the left arrow points down. Rotate the whole arrow about the centre.
        for (const angle of [0, 120, 240]) {
          el('path', { d: 'M-7 -25A26 26 0 0 0 -25 -7H-34L-22 6L-9 -7H-18A19 19 0 0 1 -5 -19Z',
            fill: '#fff', transform: 'rotate(' + angle + ')' }, g);
        }
        break;
      case 'crossing':
        // B3: leftward stride over four perspective stripes.
        el('rect', { x: -50.5, y: -50.5, width: 101, height: 101, rx: 5, fill: blue,
          stroke: '#fff', 'stroke-width': 2.5 }, g);
        el('polygon', { points: '0,-50 49,36 -49,36', fill: '#fff' }, g);
        el('path', { d: 'M-42 32L-36 22H-27L-31 32ZM-18 32L-15 22H-6L-7 32Z' +
          'M7 32L6 22H15L18 32ZM31 32L27 22H36L42 32Z', fill: '#000' }, g);
        el('path', { d: 'M-3 -29H2V-26L7 -23L12 -14L13 -3Q11 0 9 -3L8 -12L5 -16L6 -5' +
          'L12 9L22 20L19 26H13L16 22L5 12L0 3L-17 26L-25 22L-23 20L-19 21L-4 -5L-4 -13' +
          'L-13 -6Q-17 -5 -15 -9L-8 -14L-6 -22L-3 -26Z', fill: '#000', stroke: '#fff',
          'stroke-width': 1.4, 'paint-order': 'stroke' }, g);
        el('circle', { cx: -1.5, cy: -31.5, r: 4.5, fill: '#000' }, g);
        break;
    }
  }

  root.DSFigures = { PALETTE, car, ped, sign, light, badge, bigSign, bike, bus, emergency, police };
})(typeof window !== 'undefined' ? window : globalThis);
