/* Light / dark theme. Loaded from <head> WITHOUT defer so the right palette is set before the first paint:
 * the Content-Security-Policy forbids inline scripts, so this has to be its own file rather than a one-liner
 * in the page. Everything degrades: with JavaScript off, :root in style.css is the dark palette. */
(function (root) {
  'use strict';
  var KEY = 'drivesim.theme.v1';
  var MODES = ['system', 'light', 'dark'];
  var THEME_COLOR = { dark: '#005293', light: '#e9eff6' };
  var listeners = [];
  var mq = null;
  try { mq = root.matchMedia ? root.matchMedia('(prefers-color-scheme: light)') : null; } catch (e) { mq = null; }

  function read() {
    try { var v = localStorage.getItem(KEY); return MODES.indexOf(v) >= 0 ? v : 'system'; } catch (e) { return 'system'; }
  }
  /** What 'system' currently means. Without matchMedia (very old browsers) we keep the dark default. */
  function systemTheme() { return mq && mq.matches ? 'light' : 'dark'; }
  function resolve(mode) { return mode === 'system' ? systemTheme() : mode; }

  function paint(mode) {
    var theme = resolve(mode);
    var el = document.documentElement;
    el.setAttribute('data-theme', theme);
    var meta = document.querySelector('meta[name="theme-color"]');
    if (meta) meta.setAttribute('content', THEME_COLOR[theme]);
    for (var i = 0; i < listeners.length; i++) { try { listeners[i](mode, theme); } catch (e) { /* a listener must not break the theme */ } }
  }

  var current = read();
  paint(current);
  if (mq && mq.addEventListener) mq.addEventListener('change', function () { if (current === 'system') paint(current); });
  else if (mq && mq.addListener) mq.addListener(function () { if (current === 'system') paint(current); });   // Safari < 14

  root.DSTheme = {
    MODES: MODES,
    get: function () { return current; },
    resolved: function () { return resolve(current); },
    set: function (mode) {
      if (MODES.indexOf(mode) < 0) return current;
      current = mode;
      try { localStorage.setItem(KEY, mode); } catch (e) { /* private mode: the choice lasts for this visit only */ }
      paint(mode);
      return current;
    },
    onChange: function (fn) { if (typeof fn === 'function') listeners.push(fn); }
  };
})(typeof window !== 'undefined' ? window : globalThis);
