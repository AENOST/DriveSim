/* DriveSim – language registry and text lookup.
 * Swedish and English live next to each other in the data. Every other language is a language pack, js/lang/<code>.js,
 * loaded when it is chosen and written by scripts/language-pack.js. See docs/adding-a-language.md.
 * Works as a plain <script> (window.I18N) and under Node (tests). */
(function (root) {
  'use strict';

  /* code: BCP-47 tag · name: written in the language itself · english: for developers
   * dir: reading direction ('rtl' flips layout; the road board always stays ltr)
   * status: 'complete' = selectable, every text exists and a speaker has read them
   *         'draft'    = selectable, marked as machine-translated in the picker, never chosen from the browser language
   *         'planned'  = shown as "coming soon", not selectable */
  const LANGUAGES = [
    { code: 'sv', name: 'Svenska', english: 'Swedish', dir: 'ltr', status: 'complete' },
    { code: 'en', name: 'English', english: 'English', dir: 'ltr', status: 'complete' },
    { code: 'uk', name: 'Українська', english: 'Ukrainian', dir: 'ltr', status: 'draft' },
    { code: 'pl', name: 'Polski', english: 'Polish', dir: 'ltr', status: 'draft' },
    { code: 'ar', name: 'العربية', english: 'Arabic', dir: 'rtl', status: 'draft' },
    { code: 'sq', name: 'Shqip', english: 'Albanian', dir: 'ltr', status: 'draft' },
    { code: 'bs', name: 'Bosanski', english: 'Bosnian', dir: 'ltr', status: 'draft' },
    { code: 'hr', name: 'Hrvatski', english: 'Croatian', dir: 'ltr', status: 'draft' },
    { code: 'sr', name: 'Српски', english: 'Serbian', dir: 'ltr', status: 'draft' },
    { code: 'fi', name: 'Suomi', english: 'Finnish', dir: 'ltr', status: 'draft' },
    { code: 'fr', name: 'Français', english: 'French', dir: 'ltr', status: 'draft' },
    { code: 'fa', name: 'فارسی', english: 'Persian', dir: 'rtl', status: 'draft' },
    { code: 'ru', name: 'Русский', english: 'Russian', dir: 'ltr', status: 'draft' },
    { code: 'so', name: 'Soomaali', english: 'Somali', dir: 'ltr', status: 'draft' },
    { code: 'ckb', name: 'کوردیی سۆرانی', english: 'Central Kurdish', dir: 'rtl', status: 'draft' },
    { code: 'es', name: 'Español', english: 'Spanish', dir: 'ltr', status: 'draft' },
    { code: 'es-CO', name: 'Español (Colombia)', english: 'Spanish (Colombia)', dir: 'ltr', status: 'draft' },
    { code: 'th', name: 'ไทย', english: 'Thai', dir: 'ltr', status: 'draft' },
    { code: 'ti', name: 'ትግርኛ', english: 'Tigrinya', dir: 'ltr', status: 'draft' },
    { code: 'tr', name: 'Türkçe', english: 'Turkish', dir: 'ltr', status: 'draft' },
    { code: 'de', name: 'Deutsch', english: 'German', dir: 'ltr', status: 'draft' },
    { code: 'prs', name: 'دری', english: 'Dari', dir: 'rtl', status: 'draft' },
    { code: 'hi', name: 'हिन्दी', english: 'Hindi', dir: 'ltr', status: 'draft' },
    { code: 'lt', name: 'Lietuvių', english: 'Lithuanian', dir: 'ltr', status: 'planned' },
    { code: 'lv', name: 'Latviešu', english: 'Latvian', dir: 'ltr', status: 'planned' },
    { code: 'et', name: 'Eesti', english: 'Estonian', dir: 'ltr', status: 'planned' },
    { code: 'da', name: 'Dansk', english: 'Danish', dir: 'ltr', status: 'planned' },
    { code: 'nb', name: 'Norsk', english: 'Norwegian', dir: 'ltr', status: 'planned' },
    { code: 'is', name: 'Íslenska', english: 'Icelandic', dir: 'ltr', status: 'planned' },
    { code: 'nl', name: 'Nederlands', english: 'Dutch', dir: 'ltr', status: 'planned' },
    { code: 'lb', name: 'Lëtzebuergesch', english: 'Luxembourgish', dir: 'ltr', status: 'planned' },
    { code: 'it', name: 'Italiano', english: 'Italian', dir: 'ltr', status: 'planned' },
    { code: 'pt', name: 'Português', english: 'Portuguese', dir: 'ltr', status: 'planned' },
    { code: 'ca', name: 'Català', english: 'Catalan', dir: 'ltr', status: 'planned' },
    { code: 'ro', name: 'Română', english: 'Romanian', dir: 'ltr', status: 'planned' },
    { code: 'bg', name: 'Български', english: 'Bulgarian', dir: 'ltr', status: 'planned' },
    { code: 'mk', name: 'Македонски', english: 'Macedonian', dir: 'ltr', status: 'planned' },
    { code: 'el', name: 'Ελληνικά', english: 'Greek', dir: 'ltr', status: 'planned' },
    { code: 'hu', name: 'Magyar', english: 'Hungarian', dir: 'ltr', status: 'planned' },
    { code: 'cs', name: 'Čeština', english: 'Czech', dir: 'ltr', status: 'planned' },
    { code: 'sk', name: 'Slovenčina', english: 'Slovak', dir: 'ltr', status: 'planned' },
    { code: 'sl', name: 'Slovenščina', english: 'Slovenian', dir: 'ltr', status: 'planned' },
    { code: 'be', name: 'Беларуская', english: 'Belarusian', dir: 'ltr', status: 'planned' },
    { code: 'ga', name: 'Gaeilge', english: 'Irish', dir: 'ltr', status: 'planned' },
    { code: 'mt', name: 'Malti', english: 'Maltese', dir: 'ltr', status: 'planned' }
  ];

  const DEFAULT = 'sv';
  /* If a text is missing in the chosen language, try these in order (never show nothing). */
  const FALLBACK = ['en', 'sv'];

  const find = code => LANGUAGES.find(l => l.code === code);
  const isAvailable = code => !!find(code) && find(code).status !== 'planned';
  const available = () => LANGUAGES.filter(l => isAvailable(l.code));
  const isDraft = code => !!find(code) && find(code).status === 'draft';
  const needsPack = code => code !== 'sv' && code !== 'en';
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
      if (isAvailable(base) && !isDraft(base)) return base;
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

  /* ---------- language packs ---------- */
  /** The key of a text in a pack: a 53-bit hash (cyrb53) of its Swedish AND English. Reword either and the key changes,
   * so an old translation stops matching by itself and can never explain a rule the question no longer asks about. */
  function key(text) {
    const s = text.sv + '\n' + text.en;
    let a = 0xdeadbeef, b = 0x41c6ce57;
    for (let i = 0; i < s.length; i++) {
      const c = s.charCodeAt(i);
      a = Math.imul(a ^ c, 2654435761); b = Math.imul(b ^ c, 1597334677);
    }
    a = Math.imul(a ^ (a >>> 16), 2246822507) ^ Math.imul(b ^ (b >>> 13), 3266489909);
    b = Math.imul(b ^ (b >>> 16), 2246822507) ^ Math.imul(a ^ (a >>> 13), 3266489909);
    return (4294967296 * (2097151 & b) + (a >>> 0)).toString(36);
  }

  /** Every text in the app, in groups that are translated together or not at all. A question is one group: with one
   * answer missing, the whole question stays in English rather than mixing two languages. Labels stand alone. */
  function groups(data, bank) {
    const whole = [].concat(bank.items, data.QUESTIONS, data.SCENARIOS, data.SIGNS).map(x => leaves(x, x.id || ''));
    const single = leaves([data.UI, data.TOPICS, data.RANKS, bank.areas, bank.topics, bank.driveScenarios]).map(x => [x]);
    return whole.concat(single).filter(g => g.length);
  }

  /** Put a pack's translations into the texts. Returns how many texts it covers. */
  function install(code, pack, list) {
    let total = 0, done = 0;
    list.forEach(g => {
      total += g.length;
      const tr = g.map(x => pack[key(x.text)]);
      if (!tr.every(s => typeof s === 'string' && s.trim())) return;
      g.forEach((x, i) => { x.text[code] = tr[i]; });
      done += g.length;
    });
    return { total, done };
  }

  const api = { LANGUAGES, DEFAULT, FALLBACK, find, available, isAvailable, isDraft, needsPack, dirOf, pick, detect, leaves, key, groups, install };
  if (typeof module !== 'undefined' && module.exports) module.exports = api; else root.I18N = api;
})(typeof window !== 'undefined' ? window : globalThis);
