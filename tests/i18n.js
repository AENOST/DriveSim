/* Language registry + completeness checks.  Run:  node tests/i18n.js  */
'use strict';
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const I = require('../apps/web/js/i18n.js');
const D = require('../apps/web/js/data.js');
let n = 0;
const ok = (c, m) => { assert.ok(c, m); n++; };
const eq = (a, b, m) => { assert.deepStrictEqual(a, b, m); n++; };

// ---- registry is well formed
const codes = I.LANGUAGES.map(l => l.code);
eq(new Set(codes).size, codes.length, 'language codes are unique');
I.LANGUAGES.forEach(l => {
  ok(/^[a-z]{2,3}(-[A-Za-z0-9]+)*$/.test(l.code), `${l.code}: bad BCP-47 code`);
  ok(l.name && l.english, `${l.code}: needs a native name and an English name`);
  ok(['ltr', 'rtl'].includes(l.dir), `${l.code}: dir must be ltr|rtl`);
  ok(['complete', 'draft', 'planned'].includes(l.status), `${l.code}: status must be complete|draft|planned`);
});
ok(I.isAvailable('sv') && I.isAvailable('en'), 'sv and en are available');
eq(I.find('ar').dir, 'rtl', 'Arabic is right-to-left');
ok(['uk', 'ar'].every(c => I.find(c)), 'Ukrainian and Arabic are registered (first planned additions)');
ok(!I.isAvailable('ar') && !I.isAvailable('uk') && !I.isAvailable('xx'), 'planned/unknown languages are not selectable');
eq(I.dirOf('ar'), 'rtl', 'dirOf ar'); eq(I.dirOf('sv'), 'ltr', 'dirOf sv'); eq(I.dirOf('zz'), 'ltr', 'dirOf unknown falls back to default direction');
ok(I.FALLBACK.every(c => I.isAvailable(c)) && I.isAvailable(I.DEFAULT), 'fallback chain and default are complete languages');

// ---- text lookup and fallback
const t = { sv: 'Hej', en: 'Hello' };
eq(I.pick(t, 'sv'), 'Hej', 'pick sv'); eq(I.pick(t, 'en'), 'Hello', 'pick en');
eq(I.pick(t, 'ar'), 'Hello', 'missing language falls back to English');
eq(I.pick({ sv: 'Hej' }, 'ar'), 'Hej', 'then to Swedish');
eq(I.pick({ sv: 'Hej', en: '' }, 'en'), 'Hej', 'empty string counts as missing');
eq(I.pick('plain', 'sv'), 'plain', 'strings pass through'); eq(I.pick(null, 'sv'), null, 'null passes through');
eq(I.pick(['a'], 'sv'), ['a'], 'arrays pass through'); eq(I.pick({}, 'sv'), '', 'empty object → empty string, never "undefined"');

// ---- startup language
eq(I.detect('en', ['sv-SE']), 'en', 'saved choice wins');
eq(I.detect('ar', ['sv-SE']), 'sv', 'saved but unavailable (planned) language is ignored');
eq(I.detect(undefined, ['en-GB', 'sv']), 'en', 'browser language en-GB → en');
eq(I.detect(undefined, ['de-DE', 'sv-SE']), 'sv', 'skips unsupported languages, takes the next');
eq(I.detect(undefined, ['ar-EG']), 'sv', 'planned browser language → default');
eq(I.detect(undefined, []), 'sv', 'no info → default'); eq(I.detect('<script>', undefined), 'sv', 'garbage saved value → default');

// ---- every selectable language has EVERY text in the app (this is what makes adding a language safe)
const trees = { UI: D.UI, TOPICS: D.TOPICS, RANKS: D.RANKS, SCENARIOS: D.SCENARIOS, QUESTIONS: D.QUESTIONS, SIGNS: D.SIGNS };
const all = Object.entries(trees).flatMap(([k, v]) => I.leaves(v, k));
ok(all.length > 150, `expected many localized texts, found ${all.length}`);
const coverage = {};
I.LANGUAGES.forEach(l => {
  const missing = all.filter(x => typeof x.text[l.code] !== 'string' || !x.text[l.code].trim());
  coverage[l.code] = Math.round(100 * (all.length - missing.length) / all.length);
  if (l.status === 'complete' && !I.needsPack(l.code)) {
    eq(missing.slice(0, 5).map(m => m.path), [], `${l.code} is marked complete but ${missing.length} text(s) are missing`);
  }
});
// ---- language packs: an outdated translation never shows, and a question is never in two languages at once
const P = require('../scripts/language-pack.js');
{
  const q = { id: 'q1', stem: { sv: 'Får du köra?', en: 'May you drive?' }, options: [{ text: { sv: 'Ja', en: 'Yes' } }, { text: { sv: 'Nej', en: 'No' } }] };
  const fresh = () => ({ data: { QUESTIONS: [JSON.parse(JSON.stringify(q))], SCENARIOS: [], SIGNS: [], UI: { a: { sv: 'Ja', en: 'Yes' } }, TOPICS: [], RANKS: [] }, bank: { items: [], areas: {}, topics: {}, driveScenarios: [] } });
  const pack = { [I.key(q.stem)]: 'Можна їхати?', [I.key(q.options[0].text)]: 'Так', [I.key(q.options[1].text)]: 'Ні' };
  let a = fresh();
  eq(I.install('uk', pack, I.groups(a.data, a.bank)), { total: 4, done: 4 }, 'a full pack covers every text');
  eq(I.pick(a.data.QUESTIONS[0].stem, 'uk'), 'Можна їхати?', 'the translation shows');
  eq(I.pick(a.data.QUESTIONS[0].stem, 'sv'), q.stem.sv, 'Swedish is untouched');
  a = fresh(); a.data.QUESTIONS[0].stem.sv = 'Måste du stanna?';
  eq(I.install('uk', pack, I.groups(a.data, a.bank)), { total: 4, done: 1 }, 'a reworded question drops its old translation');
  eq(I.pick(a.data.QUESTIONS[0].options[0].text, 'uk'), 'Yes', 'and its answers follow it back to English');
  eq(I.pick(a.data.UI.a, 'uk'), 'Так', 'the same word in a menu stays translated');
  ok(I.key({ sv: 'a', en: 'b' }) !== I.key({ sv: 'a', en: 'c' }), 'a changed English text is a new text too');
}
// ---- a translation is refused when its numbers, {placeholders} or markup differ from the source
const src = { sv: 'Högst 1,6 mm vid 50 km/h', en: 'At most 1.6 mm at 50 km/h' };
eq(P.problem(src, 'Не більше 1,6 мм за 50 км/год'), null, 'same numbers pass');
eq(P.problem(src, 'ما لا يزيد عن ١٫٦ مم عند ٥٠ كم/س'), null, 'Arabic digits count as the same numbers');
eq(P.problem(src, 'Не більше 1,6 мм за 60 км/год'), 'numbers', 'a changed number is refused');
eq(P.problem(src, 'Не більше 16 мм за 50 км/год'), 'numbers', 'a lost decimal is refused');
eq(P.problem({ sv: '{n} frågor', en: '{n} questions' }, 'питань'), 'placeholders', 'a lost placeholder is refused');
eq(P.problem({ sv: 'Hej', en: 'Hello' }, 'Привіт<img src=x onerror=alert(1)>'), 'markup', 'markup cannot come in with a translation');
eq(P.problem({ sv: 'Hej', en: 'Hello' }, ' '), 'empty', 'an empty text is refused');
// ---- every selectable language has its pack, and only 'draft' may have gaps
const everyKey = new Set(P.texts().map(I.key));
eq(everyKey.size, P.texts().length, 'no two different texts share a key');
I.LANGUAGES.filter(l => I.isAvailable(l.code) && I.needsPack(l.code)).forEach(l => {
  const c = P.coverage(l.code);
  ok(c.done > 0, `${l.code} is selectable but has no language pack`);
  if (l.status === 'complete') eq(c.done, c.total, `${l.code} is marked complete but ${c.total - c.done} text(s) are missing or out of date`);
  coverage[l.code] = Math.round(100 * c.done / c.total);
});
// drafts are offered, but never chosen for anyone
const ukr = I.find('uk'), was = ukr.status; ukr.status = 'draft';
eq(I.detect(undefined, ['uk-UA']), 'sv', 'a draft is not picked from the browser language');
eq(I.detect('uk', []), 'uk', 'a draft the learner chose is kept');
ukr.status = was;
// no stray language keys inside the data (typos like "se" or "eng")
all.forEach(x => Object.keys(x.text).forEach(k => ok(I.find(k), `${x.path}: unknown language key "${k}"`)));

// exam.js uses E('key') / D.UI.ex.* – make sure each referenced key exists
const examSrc = fs.readFileSync(path.join(__dirname, '..', 'apps', 'web', 'js', 'exam.js'), 'utf8');
const exKeys = new Set(Array.from(examSrc.matchAll(/\bE\('([A-Za-z]+)'\)/g)).map(m => m[1]));
ok(exKeys.size > 25, 'found E() keys in exam.js');
exKeys.forEach(k => ok(D.UI.ex[k] !== undefined, `exam.js uses E('${k}') but D.UI.ex.${k} does not exist`));
Object.keys(require('../packages/rule-catalog/data/taxonomy.json').areas).forEach(a => ok(D.UI.ex.areas[a], `no UI label for area ${a}`));

// practice.js uses P('key') -> D.UI.pr.key
const prSrc = fs.readFileSync(path.join(__dirname, '..', 'apps', 'web', 'js', 'practice.js'), 'utf8');
const prKeys = new Set(Array.from(prSrc.matchAll(/\bP\('([A-Za-z]+)'\)/g)).map(m => m[1]));
Array.from(prSrc.matchAll(/D\.UI\.pr\[kind === 'weak' \? '(\w+)' : '(\w+)'\]/g)).forEach(m => { prKeys.add(m[1]); prKeys.add(m[2]); });
ok(prKeys.size > 20, 'found P() keys in practice.js');
prKeys.forEach(k => ok(D.UI.pr[k] !== undefined, `practice.js uses P('${k}') but D.UI.pr.${k} does not exist`));
Object.keys(D.UI.modes).forEach(k => ok(D.UI.modes[k].icon && D.UI.modes[k].name && D.UI.modes[k].desc, `mode ${k} is incomplete`));

// account.js uses ac('key') -> D.UI.acct.key, and error codes -> D.UI.acct.err.<code>
const acSrc = fs.readFileSync(path.join(__dirname, '..', 'apps', 'web', 'js', 'account.js'), 'utf8');
const acKeys = new Set(Array.from(acSrc.matchAll(/\bac\('([A-Za-z]+)'\)/g)).map(m => m[1]));
ok(acKeys.size > 10, 'found ac() keys in account.js');
acKeys.forEach(k => ok(D.UI.acct[k] !== undefined, `account.js uses ac('${k}') but D.UI.acct.${k} does not exist`));
['bad_email', 'invalid_code', 'rate_limit', 'network', 'signed_out', 'conflict', 'not_configured', 'server'].forEach(k => ok(D.UI.acct.err[k], `no text for sync error "${k}"`));
// every error code the sync client can return has a user-facing text
const syncSrc = fs.readFileSync(path.join(__dirname, '..', 'apps', 'web', 'js', 'sync.js'), 'utf8');
Array.from(syncSrc.matchAll(/error: '([a-z_]+)'/g)).map(m => m[1]).concat(['auth', 'bad_request']).forEach(c => ok(D.UI.acct.err[c] || c === 'auth' || c === 'bad_request', `sync.js can return "${c}" but D.UI.acct.err.${c} is missing`));

// ---- app code only references UI strings that exist (catches typos before a user sees a blank label)
const appSrc = fs.readFileSync(path.join(__dirname, '..', 'apps', 'web', 'js', 'app.js'), 'utf8');
const used = new Set(Array.from(appSrc.matchAll(/\bui\('([A-Za-z]+)'\)/g)).map(m => m[1]));
ok(used.size > 10, 'found ui() keys in app.js');
used.forEach(k => ok(D.UI[k] !== undefined, `app.js uses ui('${k}') but D.UI.${k} does not exist`));

console.log(`✔ i18n OK – ${n} assertions; ${all.length} texts; coverage ` + I.LANGUAGES.map(l => `${l.code} ${coverage[l.code]}%${l.status === 'planned' ? ' (planned)' : ''}`).join(', '));
