'use strict';
/* Readiness = probability of passing a Provläge-style exam given the learner's current θ per topic.
 * Monte-Carlo: assemble `trials` exams from the bank, simulate each answer as Bernoulli(P), count passes. */
const { rng } = require('./rng.js');
const { assemble } = require('./exam.js');
const { probCorrect, itemB } = require('./rating.js');

function readiness({ items, blueprint, thetas, trials, seed }) {
  const N = trials || 1000;
  const next = rng(seed === undefined ? 'readiness' : seed);
  const byId = new Map(items.map(q => [q.id, q]));
  let passes = 0, sum = 0, sumSq = 0;
  for (let t = 0; t < N; t++) {
    const exam = assemble({ items, blueprint, seed: Math.floor(next() * 4294967296) });
    let score = 0;
    for (const id of exam.itemIds) {
      const q = byId.get(id);
      if (next() < probCorrect(thetas[q.topic] || 0, itemB(q))) score++;
    }
    sum += score; sumSq += score * score;
    if (score >= blueprint.pass) passes++;
  }
  const mean = sum / N;
  const p = passes / N;
  return {
    probability: p,
    expectedScore: mean,
    scoreSd: Math.sqrt(Math.max(0, sumSq / N - mean * mean)),
    standardError: Math.sqrt((p * (1 - p)) / N), // Monte-Carlo error only, NOT model uncertainty
    trials: N
  };
}

module.exports = { readiness };
