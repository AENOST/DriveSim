/* DriveSim — the fuel tank of the map: 8 litres a day, a wrong answer on a level costs one, and an empty tank closes
 * the levels until the next day (Kirill, 2027-01-02). Free practice, the mock test and the traffic situations never use fuel.
 * Kept in this browser only: it is not synced and not a measurement of anything, just a daily limit on the map. */
(function (root) {
  'use strict';
  const KEY = 'drivesim.fuel.v1', SIZE = 8;
  let memory = null; // used when the browser refuses storage
  const today = () => root.DSCore.learner.dayKey(Date.now());

  function used() {
    let s;
    try { s = memory || JSON.parse(root.localStorage.getItem(KEY)); } catch (e) { s = null; }
    return s && s.day === today() && Number.isInteger(s.used) ? Math.max(0, Math.min(SIZE, s.used)) : 0;
  }
  const left = () => SIZE - used();
  function burn() {
    const now = { day: today(), used: Math.min(SIZE, used() + 1) };
    memory = null;
    try { root.localStorage.setItem(KEY, JSON.stringify(now)); } catch (e) { memory = now; }
    return left();
  }

  const level = n => n > 4 ? 'high' : n > 2 ? 'mid' : 'low';
  const PUMP = '<svg viewBox="0 0 24 24" aria-hidden="true" focusable="false"><path d="M4 21V5a2 2 0 0 1 2-2h6a2 2 0 0 1 2 2v16M2.500 21h13M6.500 7h5v4h-5zM14 12h2a2 2 0 0 1 2 2v3a1.700 1.700 0 0 0 3.400 0V9l-3.400-3.400"/></svg>';

  /** The small tank in the header. CSS shows it only on Home and on the map's own pages. */
  function paint(label, spent) {
    const at = root.document.getElementById('settingsBtn'); if (!at) return;
    let el = root.document.getElementById('fuel');
    if (!el) { el = root.document.createElement('span'); el.id = 'fuel'; el.setAttribute('role', 'img'); at.before(el); }
    const n = left();
    el.dataset.fuel = n; el.dataset.level = level(n); el.setAttribute('aria-label', label);
    el.innerHTML = `${PUMP}<span class="fuel-bars">${Array.from({ length: SIZE }, (_, i) => `<i${i < n ? ' class="on"' : ''}></i>`).join('')}</span><b>${n}</b>${spent ? '<em>−1</em>' : ''}`;
  }

  /** The gauge of the empty-tank page: eight marks, the needle at what is left. */
  function gauge() {
    const n = left(), at = (a, r) => `${(110 + r * Math.cos(a)).toFixed(1)} ${(112 - r * Math.sin(a)).toFixed(1)}`;
    const marks = Array.from({ length: SIZE }, (_, i) => `<path${i < n ? ' class="on"' : ''} d="M${at(Math.PI * (1 - (i + .07) / SIZE), 88)}A88 88 0 0 1 ${at(Math.PI * (1 - (i + .93) / SIZE), 88)}"/>`).join('');
    return `<svg class="fuel-gauge" viewBox="0 0 220 136" aria-hidden="true" focusable="false">${marks}<path class="needle" d="M110 112L${at(Math.PI * (1 - Math.max(n, .12) / SIZE), 70)}"/><circle cx="110" cy="112" r="10"/><text x="22" y="134">E</text><text x="198" y="134">F</text></svg>`;
  }

  root.DSFuel = { SIZE, left, level, burn, paint, gauge };
})(typeof window !== 'undefined' ? window : globalThis);
