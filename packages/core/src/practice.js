'use strict';
/* Svagpunktsträning (adaptive practice): pick the next `n` items.
 * Order of preference: (1) facts that are DUE for review, (2) topics/items with the lowest P(correct),
 * plus a 15 % exploration slice of unseen items. Deterministic per seed. */
const { rng, shuffle } = require('./rng.js');
const { probCorrect, itemB } = require('./rating.js');
const { isDue } = require('./srs.js');

function pick({ items, thetas, srs, now, n, seed, seenIds, explore }) {
  const next = rng(seed);
  const seen = new Set(seenIds || []);
  const exploreShare = explore === undefined ? 0.15 : explore;
  const used = new Set();
  const out = [];
  const usedFacts = new Set();
  const add = q => {
    if (out.length >= n || used.has(q.id) || q.fact_ids.some(f => usedFacts.has(f))) return false;
    used.add(q.id); q.fact_ids.forEach(f => usedFacts.add(f)); out.push(q); return true;
  };
  const p = q => probCorrect(thetas[q.topic] || 0, itemB(q));

  const nExplore = Math.min(Math.round(n * exploreShare), n);
  const nMain = n - nExplore;

  // 1) due facts first (most overdue first)
  const due = items
    .filter(q => q.fact_ids.some(f => srs[f] && isDue(srs[f], now)))
    .sort((a, b) => Math.min(...a.fact_ids.map(f => (srs[f] ? srs[f].due : Infinity))) - Math.min(...b.fact_ids.map(f => (srs[f] ? srs[f].due : Infinity))));
  for (const q of due) { if (out.length >= nMain) break; add(q); }

  // 2) weakest first: lowest P(correct); ties broken by seeded shuffle so sessions vary
  const rest = shuffle(items.filter(q => !used.has(q.id)), next).sort((a, b) => p(a) - p(b));
  for (const q of rest) { if (out.length >= nMain) break; add(q); }

  // 3) exploration: unseen items at random
  const unseen = shuffle(items.filter(q => !used.has(q.id) && !seen.has(q.id)), next);
  for (const q of unseen) { if (out.length >= n) break; add(q); }
  // top up if exploration found too few
  for (const q of rest) { if (out.length >= n) break; add(q); }
  return out.map(q => q.id);
}

module.exports = { pick };
