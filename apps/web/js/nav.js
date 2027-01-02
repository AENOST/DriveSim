/* DriveSim — the floating menu on phones: one glass marker that glides to the page you chose, like the tab bar on an iPhone.
 * It can also be held and dragged. The tabs on Statistics use it too. Only looks: the buttons under it are ordinary buttons and work without this file's help. */
(function (root) {
  'use strict';
  const calm = () => root.matchMedia && root.matchMedia('(prefers-reduced-motion: reduce)').matches;
  const buttons = nav => [...nav.querySelectorAll('[data-dashboard], [data-stab]')];
  const isOn = b => b.getAttribute('aria-current') === 'page' || b.getAttribute('aria-selected') === 'true';
  const rtl = () => root.document.documentElement.dir === 'rtl';
  const put = (nav, at) => nav.style.setProperty('--at', rtl() ? buttons(nav).length - 1 - at : at);

  /** Put the marker on the current page. It swells a little on the way when it has somewhere to go. */
  function move(nav) {
    const at = buttons(nav).findIndex(isOn);
    if (at < 0) return;
    const went = nav.dataset.at !== undefined && nav.dataset.at !== String(at);
    nav.dataset.at = at;
    put(nav, at);
    const drop = nav.querySelector('.nav-pill i');
    if (went && !calm() && drop.animate) drop.animate([{ transform: 'scale(1)' }, { transform: 'scale(1.18, 1.1)', offset: .35 }, { transform: 'scale(1)' }], { duration: 560, easing: 'ease-in-out' });
  }

  /** After the menu's buttons are (re)built: add the marker, and the dragging once. */
  function attach(nav) {
    nav.insertAdjacentHTML('afterbegin', '<span class="nav-pill" aria-hidden="true"><i></i></span>');
    delete nav.dataset.at; nav.style.setProperty('--n', buttons(nav).length);
    if (nav.dataset.drag) return;
    nav.dataset.drag = 'on';
    let from = null, over = 0, dragged = false;
    const spot = x => { const r = nav.getBoundingClientRect(), n = buttons(nav).length, at = Math.max(0, Math.min(n - 1, (x - r.left - 4) / ((r.width - 8) / n) - .5)); return rtl() ? n - 1 - at : at; };
    const end = go => {
      if (from === null) return;
      from = null; nav.classList.remove('nav-held', 'nav-dragged');
      if (!dragged) return;
      const b = buttons(nav)[Math.round(over)];
      if (go && b && !isOn(b)) b.click(); else move(nav);
    };
    nav.addEventListener('pointerdown', e => { if (e.button) return; from = e.clientX; dragged = false; nav.classList.add('nav-held'); });
    nav.addEventListener('pointermove', e => {
      if (from === null || (!dragged && Math.abs(e.clientX - from) < 10)) return;
      if (!dragged) { dragged = true; nav.classList.add('nav-dragged'); nav.setPointerCapture(e.pointerId); }
      over = spot(e.clientX); put(nav, over);
    });
    nav.addEventListener('pointerup', () => end(true));
    nav.addEventListener('pointercancel', () => end(false));
    nav.addEventListener('pointerleave', () => { if (!dragged) end(false); });
  }

  /** The new page settles softly: its picture fades over the last one's (css/cockpit.css) and its content glides up. */
  let timer = 0;
  function soften(app, from) {
    if (calm() || !app.animate) return;
    app.animate([{ transform: 'translateY(14px)' }, { transform: 'none' }], { duration: 420, easing: 'cubic-bezier(.2, .9, .3, 1)' });
    root.document.body.dataset.from = from;
    clearTimeout(timer);
    timer = setTimeout(() => { delete root.document.body.dataset.from; }, 480);
  }

  /** Fetch the other pages' pictures in peace and quiet, so that they are there when the menu is used. Not on a data saver. */
  function warm() {
    if ((root.navigator.connection || {}).saveData) return;
    const css = root.getComputedStyle(root.document.body), base = new URL('css/', root.document.baseURI);
    ['home', 'theory', 'stats', 'dark'].forEach(k => {
      const m = /url\("?([^")]+)"?\)/.exec(css.getPropertyValue('--pic-' + k));
      if (m) new Image().src = new URL(m[1], base).href;
    });
  }
  root.addEventListener('load', () => setTimeout(warm, 1500));

  root.DSNav = { attach, move, soften };
})(typeof window !== 'undefined' ? window : globalThis);
