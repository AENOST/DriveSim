'use strict';
/* Exam blueprints are DATA: how many questions per official area, pass mark, time.
 * Facts verified from Trafikverket: 65 counted questions, pass 52, 50 minutes, five areas.
 * The per-area split is a PLACEHOLDER (design Open Question Q1) – tune it when official info is found.
 * No hidden pilot questions in v1 (ADR-0009). */

const AREAS = ['fordon', 'miljo', 'trafiksakerhet', 'trafikregler', 'personliga'];

const PROVLAGE = Object.freeze({
  id: 'bp.provlage.v1', total: 65, pass: 52, minutes: 50,
  areas: Object.freeze({ fordon: 13, miljo: 7, trafiksakerhet: 17, trafikregler: 22, personliga: 6 }),
  difficultyMix: Object.freeze({ 1: 0.25, 2: 0.5, 3: 0.25 })
});

/** Largest-remainder rounding so the parts always sum to `total`. */
function apportion(weights, total) {
  const keys = Object.keys(weights);
  const sum = keys.reduce((s, k) => s + weights[k], 0);
  const raw = keys.map(k => ({ k, v: (weights[k] / sum) * total }));
  const out = {};
  let used = 0;
  raw.forEach(r => { out[r.k] = Math.floor(r.v); used += out[r.k]; });
  raw.sort((a, b) => (b.v - Math.floor(b.v)) - (a.v - Math.floor(a.v)));
  for (let i = 0; used < total; i++, used++) out[raw[i % raw.length].k]++;
  return out;
}

/** Derive a shorter blueprint with the same area proportions and a proportional pass mark (rounded up). */
function scale(bp, total, minutes, id) {
  return Object.freeze({
    id, total, minutes,
    pass: Math.ceil((bp.pass / bp.total) * total),
    areas: Object.freeze(apportion(bp.areas, total)),
    difficultyMix: bp.difficultyMix
  });
}

const BLIXT = scale(PROVLAGE, 10, 8, 'bp.blixt.v1');

/** Check a blueprint is internally consistent. Returns a list of problems (empty = fine). */
function check(bp) {
  const errs = [];
  const sum = AREAS.reduce((s, a) => s + (bp.areas[a] || 0), 0);
  if (sum !== bp.total) errs.push(`${bp.id}: areas sum to ${sum}, total is ${bp.total}`);
  if (bp.pass > bp.total || bp.pass < 1) errs.push(`${bp.id}: pass mark out of range`);
  if (!(bp.minutes > 0)) errs.push(`${bp.id}: minutes must be > 0`);
  AREAS.forEach(a => { if (!Number.isInteger(bp.areas[a]) || bp.areas[a] < 0) errs.push(`${bp.id}: bad quota for ${a}`); });
  return errs;
}

module.exports = { AREAS, PROVLAGE, BLIXT, apportion, scale, check };
