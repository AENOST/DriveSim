'use strict';
/* "How far am I from the licence?" – the numbers behind the start page.
 *
 * Per area: the expected share of that area's questions the learner would get right, from the same 1PL model
 * the practice picker uses (rating.js), averaged over every item in the area. An area the learner has barely
 * touched reports attempts 0, and the UI must say "not enough data" rather than show a confident bar: with no
 * answers every theta is still the 0 prior, so the number would describe the model, not the person. */
const { probCorrect, itemB } = require('./rating.js');

/** Stages on the way to the test. `from` is the pass probability at which the stage starts. */
const STAGES = [
  { id: 'start', from: 0 },
  { id: 'learning', from: 0.25 },
  { id: 'closing', from: 0.55 },
  { id: 'almost', from: 0.75 },
  { id: 'ready', from: 0.9 }
];

/** @returns {{id: string, index: number, count: number}} the stage for a pass probability. */
function stageFor(probability) {
  let i = 0;
  for (let k = 0; k < STAGES.length; k++) if (probability >= STAGES[k].from) i = k;
  return { id: STAGES[i].id, index: i, count: STAGES.length };
}

/**
 * Per-area breakdown over the whole bank.
 * @param {object} learner  {thetas, attempts} (core/learner.js)
 * @param {Array}  items    the question bank
 * @param {number} minAttempts  answers needed in an area before its estimate is shown (default 5)
 * @returns {Array<{area, p, attempts, items, enough}>} ordered by the area order in the bank
 */
function areaBreakdown(learner, items, minAttempts) {
  const need = minAttempts === undefined ? 5 : minAttempts;
  const thetas = (learner && learner.thetas) || {};
  const attempts = (learner && learner.attempts) || {};
  const topicsOf = new Map();                 // area -> Set(topic), to add up attempts per area
  const acc = new Map();                      // area -> {sum, n}
  const order = [];
  for (const q of items) {
    if (!acc.has(q.area)) { acc.set(q.area, { sum: 0, n: 0 }); topicsOf.set(q.area, new Set()); order.push(q.area); }
    const a = acc.get(q.area);
    a.sum += probCorrect(thetas[q.topic] || 0, itemB(q));
    a.n++;
    topicsOf.get(q.area).add(q.topic);
  }
  return order.map(area => {
    const a = acc.get(area);
    let tried = 0;
    topicsOf.get(area).forEach(topic => { tried += attempts[topic] || 0; });
    return { area, p: a.n ? a.sum / a.n : 0, attempts: tried, items: a.n, enough: tried >= need };
  });
}

/** The areas worth practising next: the weakest ones that have enough data, worst first. */
function weakestAreas(breakdown, limit) {
  return breakdown.filter(b => b.enough).sort((x, y) => x.p - y.p).slice(0, limit === undefined ? 3 : limit);
}

module.exports = { areaBreakdown, weakestAreas, stageFor, STAGES };
