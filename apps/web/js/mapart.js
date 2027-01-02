/* DriveSim — the picture under the level map: a winding road through a drawn landscape, one kind of country per chapter.
 * Pure drawing: it takes a chapter, how many stops it has and how many are done, and gives back an SVG and where the
 * stops lie on the road. The scenery is placed by a fixed seed, so a chapter always looks the same. */
(function (root) {
  'use strict';
  const W = 360, TOP = 112, STEP = 80, END = 112;
  const at = i => ({ x: 180 - 98 * Math.cos(i * Math.PI / 4), y: TOP + STEP * i });
  const height = n => TOP + STEP * (n - 1) + END;
  const f = v => +v.toFixed(1);

  /* ground light/dark, hill light/dark, leaf light/dark, pine light/dark */
  const LAND = {
    fordon:         ['#a9cf7a', '#7fb35c', '#bfdc8c', '#6fa553', '#7fbf57', '#4f8f43', '#4a8a58', '#2c6544'],
    miljo:          ['#8fc79a', '#5ca37c', '#a9d8ab', '#4c936e', '#67b27a', '#3a8560', '#3a7f68', '#1f5b4d'],
    trafiksakerhet: ['#e3c478', '#c79a50', '#efd692', '#b88843', '#e58f3c', '#b95f24', '#6f8a4a', '#4b6a38'],
    trafikregler:   ['#a7bfd6', '#7c98bb', '#bfd2e4', '#6b87ad', '#8fb58c', '#5d8a6a', '#4f7f79', '#33605f'],
    personliga:     ['#e6b9a8', '#c78c8c', '#f2cfb8', '#b57a82', '#d98a9a', '#a85672', '#6d7f78', '#4a5f60']
  };

  function rng(seed) { let s = 0; for (const c of seed) s = (s * 31 + c.charCodeAt(0)) >>> 0; return () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 4294967296; }; }

  /* ---------- things in the landscape; each stands with its foot at 0,0 ---------- */
  const shade = (rx, ry = rx * .32, dx = 6) => `<ellipse cx="${dx}" cy="0" rx="${rx}" ry="${f(ry)}" fill="#10281f" opacity=".2"/>`;
  const pine = id => `${shade(11)}<path d="M-2 0h4v-7h-4z" fill="#6b4a33"/><path d="M0-42L12-20H7L14-6H-14L-7-20H-12Z" fill="url(#p${id})"/><path d="M0-42L-12-20H-7L-14-6H-4Z" fill="#fff" opacity=".13"/>`;
  const leafy = id => `${shade(13)}<path d="M-2.200 0h4.400v-12h-4.400z" fill="#7a5638"/><circle cx="0" cy="-24" r="15" fill="url(#l${id})"/><circle cx="-5" cy="-29" r="7" fill="#fff" opacity=".16"/>`;
  const bush = id => `${shade(8, 2.6, 3)}<path d="M-9 0a7 7 0 0 1 4-10 7 7 0 0 1 11 1 6 6 0 0 1 3 9z" fill="url(#l${id})"/>`;
  const stone = () => `${shade(8, 2.5, 3)}<path d="M-8 0l2-7 6-3 6 4 2 6z" fill="#b9bec2"/><path d="M-8 0l2-7 6-3-2 10z" fill="#dfe3e5"/>`;
  function house(wall = '#b5382f', roof = '#4a4f58') {
    const win = (x, y) => `<rect x="${x}" y="${y}" width="8" height="9" class="ma-pane" stroke="#fff" stroke-width="1.600"/><path d="M${x + 4} ${y}v9" stroke="#fff"/>`;
    return `<ellipse cx="12" cy="1" rx="42" ry="9" fill="#10281f" opacity=".2"/>
      <path d="M-26 0V-25H16V0Z" fill="${wall}"/><path d="M16 0V-25L26-40 36-29V-5Z" fill="${wall}"/><path d="M16 0V-25L26-40 36-29V-5Z" fill="#000" opacity=".22"/>
      <path d="M-30-24L-18-42H27L16-24Z" fill="${roof}"/><path d="M-30-24L-18-42H27L24-37H-19L-27-24Z" fill="#fff" opacity=".16"/><path d="M16-24L27-42 38-28 36-26 27-37 18-22Z" fill="#fff" opacity=".85"/>
      <path d="M-8-38v-10h7v10z" fill="#8c4a3a"/><path d="M-26 0v-25M16 0v-24" stroke="#fff" stroke-width="2"/>${win(-21, -18)}${win(2, -18)}<path d="M-9 0v-16h8V0z" fill="#fff"/><path d="M-7.500 0v-14h5V0z" fill="#3c5d4a"/>`;
  }
  const block = (c, h) => { let w = ''; for (let y = -h + 8; y < -8; y += 11) for (let x = -14; x < 12; x += 9) w += `<rect x="${x}" y="${y}" width="5" height="6" ${(x * 7 + y * 3) % 4 ? 'class="ma-pane"' : 'fill="#dcebf4"'}/>`;
    return `<ellipse cx="12" cy="1" rx="30" ry="8" fill="#10281f" opacity=".2"/><path d="M-18 0V${-h}H14V0Z" fill="${c}"/><path d="M14 0V${-h}L26 ${-h - 7}V-7Z" fill="${c}"/><path d="M14 0V${-h}L26 ${-h - 7}V-7Z" fill="#000" opacity=".25"/><path d="M-18 ${-h}L-6 ${-h - 7}H26L14 ${-h}Z" fill="#fff" opacity=".55"/>${w}`; };
  const lake = id => `<path d="M-58-6C-62-34-20-44 8-38 40-46 66-26 58-4 54 20 18 22-6 17-32 24-56 14-58-6Z" fill="#f4e6bd" opacity=".75"/><path d="M-52-7C-54-30-18-38 8-32 36-39 59-23 52-4 48 14 16 16-6 11-30 18-50 10-52-7Z" fill="url(#w${id})"/>
      <path d="M-34-14h22M-6-22h26M10 0h22M-26 2h14" stroke="#fff" stroke-width="2" stroke-linecap="round" opacity=".55"/><path d="M20 20l-6-18 6-2 7 18z" fill="#a9794f"/><path d="M-16-4q8 7 18 0l-3 6h-12z" fill="#b5382f"/>`;
  const mill = () => `${shade(12)}<path d="M-2 0L-1-58H1L2 0Z" fill="#f5f7f9"/><g><path d="M0-58l-3-30 5 2zM0-58l27 13-5 3zM0-58l-24 18 0-6z" fill="#fff" stroke="#c9d3da" stroke-width=".6"/></g><circle cy="-58" r="2.600" fill="#c9d3da"/>`;
  const pump = () => `<ellipse cx="6" cy="1" rx="46" ry="9" fill="#10281f" opacity=".2"/><path d="M-36 2l10-9H44L34 2Z" fill="#c9ced3"/><path d="M-24-2v-32M26-2v-32" stroke="#eef1f4" stroke-width="4"/><path d="M-36-34h70v-9h-70z" fill="#fecb00"/><path d="M-36-43l10-7H44l-10 7z" fill="#fff"/><path d="M34-34v-9l10-7v9z" fill="#c79a00"/><path d="M-9-2v-18h9v18zM6-2v-18h9v18z" fill="#c41d26"/><path d="M-7-17h5v5h-5zM8-17h5v5H8z" fill="#fff"/>`;
  const sign = kind => `${shade(6, 2, 3)}<path d="M-1.300 0h2.600v-30h-2.600z" fill="#98a2ab"/>${{
    zebra: '<rect x="-12" y="-50" width="24" height="24" rx="3" fill="#1464b4" stroke="#fff" stroke-width="1.500"/><path d="M0-47L9-30H-9Z" fill="#fff"/><path d="M0-43v6l-3 5m3-5l3 5m-5-7h5" stroke="#111" stroke-width="1.600" fill="none" stroke-linecap="round"/>',
    yield: '<path d="M-14-50H14L0-26Z" fill="#fecb00" stroke="#c41d26" stroke-width="4" stroke-linejoin="round"/>',
    main: '<path d="M0-54L14-40 0-26-14-40Z" fill="#fff" stroke="#3a4148"/><path d="M0-48L8-40 0-32-8-40Z" fill="#fecb00"/>',
    fifty: '<circle cy="-40" r="12.500" fill="#fecb00" stroke="#c41d26" stroke-width="4"/><text y="-35.500" text-anchor="middle" font-size="12" font-weight="700" fill="#111" font-family="sans-serif">50</text>',
    lights: '<rect x="-6" y="-54" width="12" height="30" rx="4" fill="#232930"/><circle cy="-48" r="3.400" fill="#e5484d"/><circle cy="-39" r="3.400" fill="#6b5a1d"/><circle cy="-30" r="3.400" fill="#1f5b3a"/>'
  }[kind]}`;
  const church = () => `<ellipse cx="10" cy="1" rx="44" ry="9" fill="#10281f" opacity=".2"/><path d="M-8 0v-24h34V0z" fill="#f7f3ea"/><path d="M-10-23L-2-38H32L28-23Z" fill="#4a4f58"/><path d="M-26 0v-46h20V0z" fill="#fff"/><path d="M-6 0v-46l6-4V-4z" fill="#d8d2c4"/><path d="M-28-45L-15-80-2-48Z" fill="#3c6b5c"/><path d="M-15-80v-8m-3 4h6" stroke="#c79a00" stroke-width="1.800"/><path d="M-19 0v-12a3 3 0 0 1 7 0V0z" fill="#8c4a3a"/><path d="M0-16h5v9H0zM11-16h5v9h-5z" fill="#9fc3d8"/><circle cx="-16" cy="-35" r="4" fill="#9fc3d8"/>`;
  const tower = () => `<path d="M-30 4q6-16 26-14 22-4 32 12 2 8-10 9-30 4-44 0-8-2-4-7z" fill="#a9adb3"/><path d="M-9-6L-6-62H6L9-6Z" fill="#fff"/><path d="M-8.200-20L-7.400-34H7.400L8.200-20ZM-6.600-48L-6-62H6L6.600-48Z" fill="#c41d26"/><path d="M0-6V-62H6L9-6Z" fill="#000" opacity=".12"/><path d="M-8-62h16v-3H-8z" fill="#3a4148"/><path d="M-5-65v-9H5v9z" fill="#ffe08a"/><path d="M-7-74L0-82 7-74Z" fill="#c41d26"/><path d="M5-70L60-82V-58Z" fill="#fff3b0" opacity=".35"/>`;
  const field = () => `<path d="M-48-4L-20-34 48-26 26 10Z" fill="#e2c65e"/><path d="M-38-6L-12-33M-26-3L0-32M-12 0L12-30M2 4L24-28M15 7L36-27" stroke="#c4a33e" stroke-width="3"/>`;
  const sea = id => `<path d="M-90-52C-50-60-40-38-22-22-2-6-6 20-30 44-44 58-66 66-90 62Z" fill="#f7e3bf" opacity=".8"/><path d="M-90-44C-56-52-48-32-32-18-14-2-18 18-38 38-50 50-70 56-90 54Z" fill="url(#w${id})"/><path d="M-78-20h22M-70 4h26M-82 26h20" stroke="#fff" stroke-width="2" stroke-linecap="round" opacity=".6"/><path d="M-62-2l12 0-3 6h-7zM-57-4v-18l10 15z" fill="#fff"/>`;

  /* the big things, by half bend: on the right of stops 1-2, on the left of stops 4-6 */
  const SET = {
    fordon: [() => pump(), () => house('#d9a441', '#8c4a3a'), () => field(), () => house('#b5382f')],
    miljo: [id => lake(id), () => mill(), () => house('#b5382f'), id => lake(id)],
    trafiksakerhet: [() => church(), () => house('#b5382f'), () => field(), () => house('#e9d9a8', '#8c4a3a')],
    trafikregler: [() => block('#c98a6a', 58), () => block('#e0c48a', 46), () => block('#8fa3b5', 66), () => house('#b5382f')],
    personliga: [() => house('#b5382f'), () => tower(), () => house('#f0e2c0', '#5d4a5e'), () => church()]
  };
  const SMALL = { fordon: ['fifty', 'main'], miljo: ['fifty', 'main'], trafiksakerhet: ['zebra', 'fifty'], trafikregler: ['lights', 'yield'], personliga: ['main', 'zebra'] };

  const CAR = `<ellipse cx="2" cy="3" rx="10" ry="18" fill="#000" opacity=".3"/><rect x="-9" y="-17" width="18" height="34" rx="6.500" fill="#c41d26"/><path d="M-9-10q9-9 18 0v-1q0-6-6.500-6h-5q-6.500 0-6.500 6z" fill="#ff8f8a" opacity=".55"/><path d="M-6.500-5.500q6.500-4 13 0l-1.500 5q-5-1.600-10 0z" fill="#1c2733"/><path d="M-6 11.500q6 2.500 12 0l-1-4q-5 1.200-10 0z" fill="#1c2733"/><rect x="-5.500" y="0" width="11" height="7" rx="2" fill="#dd3a40"/><path d="M-11-4h2v3h-2zM9-4h2v3H9z" fill="#8f1219"/><path d="M-7-16h4M3-16h4" stroke="#fff6cf" stroke-width="2" stroke-linecap="round"/>`;

  function roadPath(n, from = 0, to = n - 1, ends = true) {
    const k = STEP / 3, slope = i => 98 * Math.PI / 4 * Math.sin(i * Math.PI / 4) / 3;
    let d = ends ? `M82-10V${TOP}` : `M${f(at(from).x)} ${at(from).y}`;
    for (let i = from; i < to; i++) { const a = at(i), b = at(i + 1); d += `C${f(a.x + slope(i))} ${f(a.y + k)} ${f(b.x - slope(i + 1))} ${f(b.y - k)} ${f(b.x)} ${b.y}`; }
    if (ends) { const a = at(n - 1), y = height(n) + 10; d += `C${f(a.x + slope(n - 1) * 1.3)} ${f(a.y + k * 1.3)} 82 ${y - 64} 82 ${y}`; }
    return d;
  }

  /** @param area chapter id, @param n stops, @param above the chapter before it, whose country ends at the top edge (or null), @param here index of the stop the learner is at (-1: none; n: all done) */
  function scene(area, n, here, above = null) {
    const c = LAND[area] || LAND.fordon, H = height(n), r = rng(area + n), id = 'ma' + area, things = [], big = [];
    const road = y => { const i = Math.max(-.2, Math.min(n - .6, (y - TOP) / STEP)); return 180 - 98 * Math.cos(Math.max(0, i) * Math.PI / 4); };
    const put = (x, y, s, art) => things.push([y, `<g transform="translate(${f(x)} ${f(y)}) scale(${s})">${art}</g>`]);
    for (let h = 0; h * 4 + 1 < n; h++) {
      const right = h % 2 === 0, y = at(h * 4).y + (right ? 62 : 56), x = right ? 276 : 78;
      if (y > H - 30) break;
      big.push([x, y, 62]); put(x, y, right ? 1.12 : 1.05, SET[area][h % 4](id));
    }
    if (area === 'personliga') big.push([350, at(0).y + 148, 82]), things.push([-1, `<g transform="translate(360 ${at(0).y + 120}) scale(-1 1) translate(90 0)">${sea(id)}</g>`]);
    for (let h = 0; h * 4 + 3 < n; h++) { const i = h * 4 + 2, a = at(i), side = h % 2 ? 1 : -1; put(a.x + side * 62, a.y + 28, .8, sign(SMALL[area][h % 2])); big.push([a.x + side * 62, a.y + 16, 26]); }
    for (let t = 0; t < n * 17; t++) {
      const x = r() * W, y = 40 + r() * (H - 46), s = .62 + r() * .5, kind = r();
      if (Math.abs(x - road(y)) < 47 || Math.abs(x - road(y - 22)) < 45) continue;
      if (y > at(n - 1).y && x > 34 && x < at(n - 1).x + 62) continue;   // where the road swings back to the left
      if (big.some(([bx, by, br]) => Math.hypot(x - bx, (y - by + 20) * 1.15) < br)) continue;
      if (things.some(([ty, , tx]) => tx !== undefined && Math.hypot(x - tx, y - ty) < 15)) continue;
      const city = area === 'trafikregler';
      things.push([y, `<g transform="translate(${f(x)} ${f(y)}) scale(${f(s)})">${kind < (area === 'miljo' ? .6 : city ? .15 : .35) ? pine(id) : kind < .78 ? leafy(id) : kind < .93 ? bush(id) : stone()}</g>`, x]);
    }
    let hills = '';
    for (let y = 20; y < H - 170; y += 118) hills += `<ellipse cx="${f(r() * 120 + 250)}" cy="${y + 30}" rx="${f(110 + r() * 50)}" ry="${f(44 + r() * 20)}" fill="${c[2]}" opacity=".55"/><ellipse cx="${f(r() * 100)}" cy="${y + 90}" rx="${f(110 + r() * 50)}" ry="${f(40 + r() * 20)}" fill="${c[3]}" opacity=".32"/>`;
    const d = roadPath(n), done = here > 0 ? `<path d="M82-10V${TOP}${roadPath(n, 0, Math.min(here, n - 1), false).replace(/^M[^C]*/, '')}" class="ma-done"/>` : '';
    let car = '';
    if (here >= 0 && here < n) { const u = here === 0 ? null : here - .5, a = u === null ? { x: 82, y: TOP - 46 } : at(u), turn = u === null ? 180 : 180 - Math.atan2(98 * Math.PI / 4 * Math.sin(u * Math.PI / 4), STEP) * 180 / Math.PI;
      car = `<g transform="translate(${f(a.x)} ${f(a.y)}) rotate(${f(turn)}) scale(.8)">${CAR}</g>`; }
    return `<svg class="ma" viewBox="0 0 ${W} ${H}" aria-hidden="true" focusable="false">
      <defs><linearGradient id="g${id}" x1="0" y1="0" x2="0" y2="1"><stop stop-color="${c[0]}"/><stop offset="1" stop-color="${c[1]}"/></linearGradient>
        <radialGradient id="l${id}" cx=".35" cy=".3" r=".8"><stop stop-color="${c[4]}"/><stop offset="1" stop-color="${c[5]}"/></radialGradient>
        <linearGradient id="p${id}" x1="0" x2="1"><stop stop-color="${c[6]}"/><stop offset="1" stop-color="${c[7]}"/></linearGradient>
        <linearGradient id="w${id}" x1="0" y1="0" x2="1" y2="1"><stop stop-color="#8fd6ec"/><stop offset="1" stop-color="#3b8fbf"/></linearGradient></defs>
      <rect width="${W}" height="${H}" fill="url(#g${id})"/>${hills}${above ? `<path d="M0 0H360V16Q280 44 190 22T0 30Z" fill="${LAND[above][1]}"/>` : ''}
      <g fill="none" stroke-linecap="butt"><path d="${d}" stroke="#10281f" stroke-opacity=".16" stroke-width="56" transform="translate(4 5)"/><path d="${d}" stroke="#e9dfc4" stroke-width="51"/>
        <path d="${d}" stroke="#59616b" stroke-width="44"/><path d="${d}" stroke="#eef1f4" stroke-width="38.500"/><path d="${d}" stroke="#4d555f" stroke-width="35.500"/>
        <path d="${d}" stroke="#fff" stroke-width="2.400" stroke-dasharray="11 10" opacity=".9"/>${done}</g>${car}
      ${things.sort((a, b) => a[0] - b[0]).map(x => x[1]).join('')}
      <rect class="ma-night" width="${W}" height="${H}"/></svg>`;
  }

  root.DSMapArt = { scene, place: (i, n) => `left:${f(at(i).x / W * 100)}%;top:${(at(i).y / height(n) * 100).toFixed(2)}%` };
})(typeof window !== 'undefined' ? window : globalThis);
