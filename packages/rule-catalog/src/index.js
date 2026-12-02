'use strict';
/* Rule catalog loader + validator (dependency-free, Node >= 18).
 * The JSON Schema in ../schema documents the shape; this file enforces it plus
 * cross-file rules (unique ids, taxonomy membership, duplicate statements). */
const fs = require('fs');
const path = require('path');

const DATA = path.join(__dirname, '..', 'data');
const AREAS = ['fordon', 'miljo', 'trafiksakerhet', 'trafikregler', 'personliga'];
const SOURCE_TYPES = ['TrF', 'VMF', 'TSFS', 'Lag', 'Transportstyrelsen', 'Trafikverket', 'Polisen', 'Energimyndigheten', 'Riksdagen', 'Annat'];
const ID_RE = /^rf\.(fordon|miljo|trafiksakerhet|trafikregler|personliga)\.[a-z0-9]+(-[a-z0-9]+)*\.[a-z0-9]+(-[a-z0-9]+)*$/;

function load() {
  const taxonomy = JSON.parse(fs.readFileSync(path.join(DATA, 'taxonomy.json'), 'utf8'));
  const facts = [];
  for (const area of AREAS) {
    const file = path.join(DATA, 'facts', area + '.json');
    if (fs.existsSync(file)) facts.push(...JSON.parse(fs.readFileSync(file, 'utf8')));
  }
  return { taxonomy, facts };
}

function validateSource(s, where, errs) {
  if (!s || typeof s !== 'object') return errs.push(`${where}: missing source`);
  if (!SOURCE_TYPES.includes(s.type)) errs.push(`${where}: bad source.type "${s.type}"`);
  if (typeof s.ref !== 'string' || s.ref.length < 3) errs.push(`${where}: source.ref too short`);
  if (typeof s.url !== 'string' || !/^https:\/\/\S+$/.test(s.url)) errs.push(`${where}: source.url must be https`);
}

function validate({ taxonomy, facts }) {
  const errs = [];
  const ids = new Set();
  const seenText = new Map();
  for (const f of facts) {
    const w = f.id || '(no id)';
    if (!ID_RE.test(f.id || '')) errs.push(`${w}: id must match rf.<area>.<topic>.<slug>`);
    if (ids.has(f.id)) errs.push(`${w}: duplicate id`);
    ids.add(f.id);
    if (!AREAS.includes(f.area)) errs.push(`${w}: bad area`);
    if (f.id && f.area && !f.id.startsWith(`rf.${f.area}.`)) errs.push(`${w}: id area segment differs from area`);
    if (!(taxonomy.topics[f.area] || {})[f.topic]) errs.push(`${w}: topic "${f.topic}" not in taxonomy for ${f.area}`);
    if (f.id && f.topic && f.id.split('.')[2] !== f.topic) errs.push(`${w}: id topic segment differs from topic`);
    for (const lang of ['sv', 'en']) {
      const t = f.statement && f.statement[lang];
      if (typeof t !== 'string' || t.length < 10 || t.length > 400) errs.push(`${w}: statement.${lang} missing or wrong length`);
      else {
        const key = lang + ':' + t.toLowerCase();
        if (seenText.has(key)) errs.push(`${w}: duplicate ${lang} statement of ${seenText.get(key)}`);
        seenText.set(key, w);
      }
    }
    validateSource(f.source, w, errs);
    (f.also || []).forEach((s, i) => validateSource(s, `${w}.also[${i}]`, errs));
    if (!['high', 'medium'].includes(f.confidence)) errs.push(`${w}: confidence must be high|medium`);
    if (!f.verified || !/^\d{4}-\d{2}-\d{2}$/.test(f.verified.date || '') || !f.verified.method) errs.push(`${w}: verified.{date,method} required`);
    if (!['pending', 'approved'].includes(f.review)) errs.push(`${w}: review must be pending|approved`);
    const allowed = new Set(['id', 'area', 'topic', 'statement', 'source', 'also', 'confidence', 'verified', 'review', 'notes']);
    Object.keys(f).forEach(k => { if (!allowed.has(k)) errs.push(`${w}: unknown field "${k}"`); });
  }
  return errs;
}

function stats({ facts }) {
  const byArea = {};
  AREAS.forEach(a => { byArea[a] = 0; });
  facts.forEach(f => { byArea[f.area] = (byArea[f.area] || 0) + 1; });
  return {
    total: facts.length,
    byArea,
    high: facts.filter(f => f.confidence === 'high').length,
    approved: facts.filter(f => f.review === 'approved').length
  };
}

module.exports = { AREAS, SOURCE_TYPES, load, validate, stats };
