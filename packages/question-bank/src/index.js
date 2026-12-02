'use strict';
/* Question bank loader + validator (dependency-free, Node >= 18).
 * Enforces the shape in ../schema plus cross-file rules against the rule catalog:
 * every item must cite existing facts, and (for now) only high-confidence ones. */
const fs = require('fs');
const path = require('path');

const DATA = path.join(__dirname, '..', 'data', 'questions');
const AREAS = ['fordon', 'miljo', 'trafiksakerhet', 'trafikregler', 'personliga'];
const LANGS = ['sv', 'en'];
const ID_RE = /^q\.(fordon|miljo|trafiksakerhet|trafikregler|personliga)\.\d{3}$/;
const OPT_IDS = ['a', 'b', 'c', 'd'];

function load() {
  const items = [];
  for (const area of AREAS) {
    const file = path.join(DATA, area + '.json');
    if (fs.existsSync(file)) items.push(...JSON.parse(fs.readFileSync(file, 'utf8')));
  }
  return items;
}

/** @param items question items  @param catalog result of rule-catalog load()  @param opts {requireHighConfidence} */
function validate(items, catalog, opts) {
  const o = Object.assign({ requireHighConfidence: true }, opts);
  const errs = [];
  const facts = new Map(catalog.facts.map(f => [f.id, f]));
  const ids = new Set();
  const stems = new Map();
  const allowed = new Set(['id', 'area', 'topic', 'type', 'difficulty', 'stem', 'options', 'correct', 'explanation', 'fact_ids', 'review']);
  const text = (t, w, min = 3) => {
    if (!t || typeof t !== 'object') return errs.push(`${w}: missing bilingual text`);
    for (const l of LANGS) if (typeof t[l] !== 'string' || t[l].trim().length < min) errs.push(`${w}.${l}: missing or too short`);
    Object.keys(t).forEach(k => { if (!LANGS.includes(k)) errs.push(`${w}: unsupported language key "${k}"`); });
  };
  for (const q of items) {
    const w = q.id || '(no id)';
    if (!ID_RE.test(q.id || '')) errs.push(`${w}: id must match q.<area>.NNN`);
    if (ids.has(q.id)) errs.push(`${w}: duplicate id`);
    ids.add(q.id);
    if (!AREAS.includes(q.area)) errs.push(`${w}: bad area`);
    if (q.id && q.area && q.id.split('.')[1] !== q.area) errs.push(`${w}: id area segment differs from area`);
    if (!(catalog.taxonomy.topics[q.area] || {})[q.topic]) errs.push(`${w}: topic "${q.topic}" not in taxonomy for ${q.area}`);
    if (q.type !== 'mcq_single') errs.push(`${w}: type must be mcq_single`);
    if (![1, 2, 3].includes(q.difficulty)) errs.push(`${w}: difficulty must be 1|2|3`);
    text(q.stem, `${w}.stem`);
    text(q.explanation, `${w}.explanation`);
    if (q.stem && typeof q.stem.sv === 'string') {
      const k = q.stem.sv.trim().toLowerCase();
      if (stems.has(k)) errs.push(`${w}: same Swedish stem as ${stems.get(k)}`);
      stems.set(k, w);
    }
    // options
    const opts2 = Array.isArray(q.options) ? q.options : [];
    if (opts2.length < 2 || opts2.length > 4) errs.push(`${w}: needs 2–4 options`);
    opts2.forEach((op, i) => {
      if (op.id !== OPT_IDS[i]) errs.push(`${w}: option ${i} must have id "${OPT_IDS[i]}"`);
      text(op.text, `${w}.options[${i}]`, 2); // "Nej" / "No" are valid answers
      Object.keys(op).forEach(k => { if (!['id', 'text'].includes(k)) errs.push(`${w}: unknown option field "${k}"`); });
    });
    for (const l of LANGS) {
      const t = opts2.map(op => op.text && typeof op.text[l] === 'string' ? op.text[l].trim().toLowerCase() : '');
      if (new Set(t).size !== t.length) errs.push(`${w}: duplicate option text (${l})`);
    }
    if (!opts2.some(op => op.id === q.correct)) errs.push(`${w}: correct "${q.correct}" is not one of the options`);
    // facts
    if (!Array.isArray(q.fact_ids) || q.fact_ids.length === 0) errs.push(`${w}: fact_ids required`);
    else {
      if (new Set(q.fact_ids).size !== q.fact_ids.length) errs.push(`${w}: duplicate fact_ids`);
      for (const fid of q.fact_ids) {
        const f = facts.get(fid);
        if (!f) errs.push(`${w}: unknown fact ${fid}`);
        else if (o.requireHighConfidence && f.confidence !== 'high') errs.push(`${w}: cites medium-confidence fact ${fid}`);
        else if (f.area !== q.area && q.fact_ids.length === 1) errs.push(`${w}: area differs from its only fact (${f.area})`);
      }
    }
    if (!['pending', 'approved'].includes(q.review)) errs.push(`${w}: review must be pending|approved`);
    if (q.review === 'approved' && (q.fact_ids || []).some(id => facts.has(id) && facts.get(id).review !== 'approved')) {
      errs.push(`${w}: approved, but a cited fact is not approved yet`);
    }
    Object.keys(q).forEach(k => { if (!allowed.has(k)) errs.push(`${w}: unknown field "${k}"`); });
  }
  return errs;
}

function stats(items, catalog) {
  const byArea = {}, byDiff = { 1: 0, 2: 0, 3: 0 }, correctPos = { a: 0, b: 0, c: 0, d: 0 };
  AREAS.forEach(a => { byArea[a] = 0; });
  const factsUsed = new Set();
  items.forEach(q => {
    byArea[q.area] = (byArea[q.area] || 0) + 1;
    byDiff[q.difficulty] = (byDiff[q.difficulty] || 0) + 1;
    correctPos[q.correct] = (correctPos[q.correct] || 0) + 1;
    (q.fact_ids || []).forEach(f => factsUsed.add(f));
  });
  return {
    total: items.length, byArea, byDiff, correctPos,
    factsUsed: factsUsed.size,
    factCoverage: catalog ? factsUsed.size / catalog.facts.filter(f => f.confidence === 'high').length : null,
    approved: items.filter(q => q.review === 'approved').length
  };
}

module.exports = { AREAS, load, validate, stats };
