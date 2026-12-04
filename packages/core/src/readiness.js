'use strict';
/* Readiness = probability of passing a Provläge-style exam given the learner's current θ per topic.
 *
 * Computed EXACTLY, with no sampling. The exam draws a fixed number of items per (area, difficulty) cell;
 * inside a cell every item has the same difficulty prior, so the only thing that varies is the topic. Using
 * the cell's mean P(correct) makes the score a Poisson-binomial, and its whole distribution falls out of a
 * short dynamic program over the 65 draws.
 *
 * It used to be a Monte-Carlo simulation. Two reasons it is not any more: the figure a driving school sees
 * has to be derived by the server from the learner's model state rather than typed in by the learner, and a
 * sampled figure would differ between the learner's screen and the school's. This version is deterministic,
 * so backend/supabase/migrations can compute the identical number in SQL - checked against this one by a
 * shared fixture in tests/core.js and backend/supabase/tests/60_summary.sql. */
const { probCorrect, itemB } = require('./rating.js');
const { apportion, PROVLAGE } = require('./blueprint.js');

/** Mean P(correct) per (area, difficulty) cell over the whole bank. */
function cellProbabilities(items, thetas) {
  const acc = new Map();
  for (const q of items) {
    const key = q.area + '|' + q.difficulty;
    const c = acc.get(key) || { sum: 0, n: 0 };
    c.sum += probCorrect((thetas && thetas[q.topic]) || 0, itemB(q));
    c.n++;
    acc.set(key, c);
  }
  const out = new Map();
  acc.forEach((c, k) => out.set(k, c.sum / c.n));
  return out;
}

/** How many items the blueprint draws from each (area, difficulty) cell. Fixed for a given blueprint. */
function drawPlan(blueprint) {
  const plan = [];
  const mix = blueprint.difficultyMix || PROVLAGE.difficultyMix;   // a blueprint without one draws like the real exam
  for (const area of Object.keys(blueprint.areas)) {
    const per = apportion(mix, blueprint.areas[area]);
    for (const d of Object.keys(per)) if (per[d] > 0) plan.push({ area, difficulty: Number(d), draws: per[d] });
  }
  return plan;
}

function readiness({ items, blueprint, thetas }) {
  const cells = cellProbabilities(items, thetas);
  let dist = [1];
  for (const cell of drawPlan(blueprint)) {
    // an area with no items of that difficulty cannot be drawn from; 0.5 is the only honest stand-in
    const p = cells.has(cell.area + '|' + cell.difficulty) ? cells.get(cell.area + '|' + cell.difficulty) : 0.5;
    for (let i = 0; i < cell.draws; i++) {
      const next = new Array(dist.length + 1).fill(0);
      for (let s = 0; s < dist.length; s++) { next[s] += dist[s] * (1 - p); next[s + 1] += dist[s] * p; }
      dist = next;
    }
  }
  let probability = 0, mean = 0, sumSq = 0;
  for (let s = 0; s < dist.length; s++) {
    mean += s * dist[s];
    sumSq += s * s * dist[s];
    if (s >= blueprint.pass) probability += dist[s];
  }
  return {
    probability,
    expectedScore: mean,
    scoreSd: Math.sqrt(Math.max(0, sumSq - mean * mean)),
    exact: true
  };
}

module.exports = { readiness, cellProbabilities, drawPlan };
