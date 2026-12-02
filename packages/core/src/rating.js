'use strict';
/* Elo/1PL-style skill model (ADR-0005, simplified).  P(correct) = σ(θ − b).
 * θ per learner and topic; b = item difficulty (hand-set prior, later calibrated offline). */

const PRIOR_B = Object.freeze({ 1: -1, 2: 0, 3: 1 });
const K_MIN = 0.15, K_MAX = 0.8, K_TAU = 12; // K decays from 0.8 to 0.15 over roughly a dozen answers

const sigmoid = x => 1 / (1 + Math.exp(-x));
const probCorrect = (theta, b) => sigmoid(theta - b);
const itemB = item => PRIOR_B[item.difficulty] !== undefined ? PRIOR_B[item.difficulty] : 0;

/** Learning rate for a learner who has answered `attempts` questions in this topic. */
const kFor = attempts => K_MIN + (K_MAX - K_MIN) * Math.exp(-Math.max(0, attempts) / K_TAU);

/** θ ← θ + K·(outcome − P). Returns the new θ (clamped to ±6 to keep the maths well-behaved). */
function update(theta, b, correct, attempts) {
  const p = probCorrect(theta, b);
  const t = theta + kFor(attempts) * ((correct ? 1 : 0) - p);
  return Math.max(-6, Math.min(6, t));
}

/** Apply an answer to a state {thetas:{topic:θ}, attempts:{topic:n}} without mutating it. */
function applyAnswer(state, item, correct) {
  const th = state.thetas[item.topic] || 0;
  const n = state.attempts[item.topic] || 0;
  return {
    thetas: Object.assign({}, state.thetas, { [item.topic]: update(th, itemB(item), correct, n) }),
    attempts: Object.assign({}, state.attempts, { [item.topic]: n + 1 })
  };
}

const emptyState = () => ({ thetas: {}, attempts: {} });

module.exports = { PRIOR_B, K_MIN, K_MAX, sigmoid, probCorrect, itemB, kFor, update, applyAnswer, emptyState };
