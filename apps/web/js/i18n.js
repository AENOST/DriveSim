/* DriveSim – language registry and text lookup.
 * DATA-DRIVEN: to add a language, add one entry to LANGUAGES, supply its strings, and set status to
 * 'complete'. `tests/i18n.js` then verifies that EVERY text in the app exists in that language, so an
 * incomplete language can never be switched on by accident.  No other code needs to change.
 * Works as a plain <script> (window.I18N) and under Node (tests). */
(function (root) {
  'use strict';

  /* code: BCP-47 tag · name: written in the language itself · english: for developers
   * dir: reading direction ('rtl' flips layout; the road board always stays ltr)
   * status: 'complete' = selectable · 'planned' = shown as "coming soon", not selectable */
  const LANGUAGES = [
    { code: 'sv', name: 'Svenska', english: 'Swedish', dir: 'ltr', status: 'complete' },
    { code: 'en', name: 'English', english: 'English', dir: 'ltr', status: 'complete' },
    { code: 'uk', name: 'Українська', english: 'Ukrainian', dir: 'ltr', status: 'planned' },
    { code: 'ar', name: 'العربية', english: 'Arabic', dir: 'rtl', status: 'planned' }
  ];

  const DEFAULT = 'sv';
  /* If a text is missing in the chosen language, try these in order (never show nothing). */
  const FALLBACK = ['en', 'sv'];

  const find = code => LANGUAGES.find(l => l.code === code);
  const available = () => LANGUAGES.filter(l => l.status === 'complete');
  const isAvailable = code => !!find(code) && find(code).status === 'complete';
  const dirOf = code => (find(code) || find(DEFAULT)).dir;

  /** Look up a localized text object {sv, en, …}. Plain strings and other values pass through. */
  function pick(obj, lang) {
    if (!obj || typeof obj !== 'object' || Array.isArray(obj)) return obj;
    if (typeof obj[lang] === 'string' && obj[lang]) return obj[lang];
    for (const f of FALLBACK) if (typeof obj[f] === 'string' && obj[f]) return obj[f];
    return '';
  }

  /** Decide the starting language: a valid saved choice wins; else the browser's first available
   * language (so "sv-SE" → sv, "en-GB" → en); else the default. Unavailable/planned codes are ignored. */
  function detect(stored, browserLanguages) {
    if (isAvailable(stored)) return stored;
    for (const tag of browserLanguages || []) {
      const base = String(tag).toLowerCase().split('-')[0];
      if (isAvailable(base)) return base;
    }
    return DEFAULT;
  }

  /** Every localized leaf in a data tree: objects whose keys are all language codes and that have `sv`. */
  function leaves(node, path, out) {
    out = out || []; path = path || '';
    if (Array.isArray(node)) { node.forEach((v, i) => leaves(v, `${path}[${i}]`, out)); return out; }
    if (node && typeof node === 'object') {
      const keys = Object.keys(node);
      if (keys.length && typeof node.sv === 'string' && keys.every(k => !!find(k))) { out.push({ path, text: node }); return out; }
      keys.forEach(k => leaves(node[k], path ? `${path}.${k}` : k, out));
    }
    return out;
  }

  const api = { LANGUAGES, DEFAULT, FALLBACK, find, available, isAvailable, dirOf, pick, detect, leaves };
  if (typeof module !== 'undefined' && module.exports) module.exports = api; else root.I18N = api;
})(typeof window !== 'undefined' ? window : globalThis);
