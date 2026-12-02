'use strict';
/* Seeded, deterministic randomness. Same seed ⇒ same exam (reproducible bugs, auditable attempts).
 * NOT cryptographic – never use for anything security-related (tokens, keys). */

/** FNV-1a 32-bit hash of a string → unsigned int, to turn text seeds into numbers. */
function hashSeed(str) {
  let h = 0x811c9dc5;
  for (let i = 0; i < str.length; i++) { h ^= str.charCodeAt(i); h = Math.imul(h, 0x01000193); }
  return h >>> 0;
}

/** mulberry32: small, fast PRNG with good distribution. Returns a function → float in [0,1). */
function rng(seed) {
  let a = (typeof seed === 'string' ? hashSeed(seed) : seed >>> 0) || 0x9e3779b9;
  return function next() {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** Fisher–Yates on a copy. */
function shuffle(arr, next) {
  const a = arr.slice();
  for (let i = a.length - 1; i > 0; i--) {
    const j = Math.floor(next() * (i + 1));
    const t = a[i]; a[i] = a[j]; a[j] = t;
  }
  return a;
}

/** Weighted sample without replacement (Efraimidis–Spirakis): returns items ordered by draw. Weights must be > 0. */
function weightedOrder(items, weightOf, next) {
  return items
    .map(it => ({ it, k: Math.pow(next() || 1e-12, 1 / Math.max(weightOf(it), 1e-9)) }))
    .sort((x, y) => y.k - x.k)
    .map(x => x.it);
}

module.exports = { hashSeed, rng, shuffle, weightedOrder };
