'use strict';
/* Exam assembly: pure function of (bank, blueprint, seed, exposure).
 * Guarantees: area quotas (shortfalls redistributed and reported), never two items on the same rule fact,
 * deterministic per seed, shuffled question and option order. The answer key is NOT part of the result. */
const { rng, shuffle, weightedOrder } = require('./rng.js');
const { AREAS } = require('./blueprint.js');

/**
 * @param {object} p
 * @param {Array}  p.items       question items (see packages/question-bank); only `live` ones should be passed
 * @param {object} p.blueprint   e.g. PROVLAGE
 * @param {string|number} p.seed
 * @param {Object<string,number>} [p.exposure]  itemId → times seen recently (lowers its weight)
 * @returns {{blueprint:string, seed:(string|number), itemIds:string[], optionOrder:Object<string,string[]>, warnings:string[], shortfall:number}}
 */
function assemble({ items, blueprint, seed, exposure }) {
  const next = rng(seed);
  const warnings = [];
  const seen = exposure || {};
  const mix = blueprint.difficultyMix || { 1: 1 / 3, 2: 1 / 3, 3: 1 / 3 };

  const pools = {};
  AREAS.forEach(a => { pools[a] = items.filter(q => q.area === a); });

  // Weight: match the difficulty mix, and prefer items the learner has not seen lately.
  const poolDiffShare = {};
  AREAS.forEach(a => {
    const n = pools[a].length || 1;
    poolDiffShare[a] = { 1: 0, 2: 0, 3: 0 };
    pools[a].forEach(q => { poolDiffShare[a][q.difficulty] += 1 / n; });
  });
  const weightOf = q => {
    const share = poolDiffShare[q.area][q.difficulty] || 1;
    return ((mix[q.difficulty] || 0.1) / share) / (1 + 2 * (seen[q.id] || 0));
  };

  const usedFacts = new Set();
  const chosen = [];
  const take = (q) => { chosen.push(q); q.fact_ids.forEach(f => usedFacts.add(f)); };
  const free = q => !q.fact_ids.some(f => usedFacts.has(f));

  // Pass 1: fill each area up to its quota.
  const ordered = {};
  AREAS.forEach(a => { ordered[a] = weightedOrder(pools[a], weightOf, next); });
  const taken = {};
  AREAS.forEach(a => {
    taken[a] = 0;
    for (const q of ordered[a]) {
      if (taken[a] >= (blueprint.areas[a] || 0)) break;
      if (free(q)) { take(q); taken[a]++; }
    }
  });

  // Pass 2: redistribute any shortfall to areas that still have eligible items (largest spare pool first).
  let shortfall = blueprint.total - chosen.length;
  const initialShortfall = shortfall;
  if (shortfall > 0) {
    const chosenIds = new Set(chosen.map(q => q.id));
    const spare = AREAS
      .map(a => ({ a, rest: ordered[a].filter(q => !chosenIds.has(q.id)) }))
      .sort((x, y) => y.rest.length - x.rest.length);
    let progress = true;
    while (shortfall > 0 && progress) {
      progress = false;
      for (const s of spare) {
        if (shortfall <= 0) break;
        const idx = s.rest.findIndex(free);
        if (idx >= 0) { take(s.rest[idx]); s.rest.splice(idx, 1); shortfall--; progress = true; }
      }
    }
  }
  if (initialShortfall > 0) {
    warnings.push(`Quota shortfall of ${initialShortfall} redistributed across areas` +
      (shortfall > 0 ? `; ${shortfall} question(s) could not be filled (bank too small)` : ''));
  }
  const small = Math.round(items.length / Math.max(blueprint.total, 1) * 100) / 100;
  if (items.length < blueprint.total * 3) {
    warnings.push(`Bank holds ${items.length} items (${small}× the exam length); two exams will overlap heavily (ADR-0009)`);
  }

  const order = shuffle(chosen, next);
  const optionOrder = {};
  order.forEach(q => { optionOrder[q.id] = shuffle(q.options.map(o => o.id), next); });
  return { blueprint: blueprint.id, seed, itemIds: order.map(q => q.id), optionOrder, warnings, shortfall };
}

/** Jaccard overlap between two exams' item sets (the metric from design §5.4). */
function overlap(a, b) {
  const A = new Set(a.itemIds), B = new Set(b.itemIds);
  let inter = 0;
  A.forEach(x => { if (B.has(x)) inter++; });
  return inter / (A.size + B.size - inter || 1);
}

module.exports = { assemble, overlap };
