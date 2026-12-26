'use strict';
/* Learner model: everything the adaptive modes know about one learner, as plain JSON (safe to store in
 * localStorage now and in Supabase later). Pure and immutable – every function returns a NEW learner.
 *   { v:4, thetas:{topic:θ}, attempts:{topic:n}, srs:{factId:{ease,interval,reps,due}}, last:{factId:ms},
 *     seen:[itemId], answered:n, days:{"YYYY-MM-DD":answersThatDay}, levels:{levelId:{best,passed,attempts}} }
 * `last` = when each fact was last reviewed (ms); it lets merge() decide which of two devices saw a fact most recently.
 * `days` drives the streak and the daily goal. Dates are LOCAL to the device that answered: a learner's "today"
 * is the one on their own clock, not UTC. Kept to the most recent MAX_DAYS so the document stays bounded.
 * `levels` is the roadmap's (roadmap.js) record of what has been played: per level id, the best score ever
 * reached (0–100), whether it has ever been passed, and how many times it has been attempted. The roadmap's
 * level-unlock logic is a pure function of this map (roadmap.js statuses()) — nothing about "unlocked" is
 * stored here, only what was actually answered.
 * v1 (no `last`), v2 (no `days`) and v3 (no `levels`) documents are upgraded on load.
 * Each answered question updates (1) the Elo/1PL skill θ of its topic (rating.js) and (2) the spaced-repetition
 * state of every rule fact the question covers (srs.js), whichever mode it was answered in — Svagpunktsträning,
 * Blixtprov, Provläge or a roadmap level all feed the same model. */
const { isPass } = require('./roadmap.js');
const rating = require('./rating.js');
const srs = require('./srs.js');
const practice = require('./practice.js');
const { readiness } = require('./readiness.js');

/** Below this many answers the model has too little data to say anything about exam readiness. */
const MIN_ANSWERS_FOR_READINESS = 20;
/** A topic needs this many answers before it may be called a weak spot. */
const MIN_TOPIC_ANSWERS = 3;
/** How much day history to keep. Long enough for a streak worth having, short enough to stay small. */
const MAX_DAYS = 90;
const DAY_RE = /^\d{4}-\d{2}-\d{2}$/;
const LEVEL_ID_RE = /^rm\.[a-z]+\.(l\d{2}|exam)$/;

/** The local calendar day of a timestamp, as YYYY-MM-DD. Local, not UTC: at 00:30 in Sweden it is already today. */
function dayKey(now) {
  const d = new Date(now);
  const p = n => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`;
}

/** Keep only the most recent MAX_DAYS entries, so the document cannot grow without bound. */
function trimDays(days) {
  const keys = Object.keys(days).sort();
  const keep = keys.slice(-MAX_DAYS);
  const out = {};
  for (const k of keep) out[k] = days[k];
  return out;
}

const emptyLearner = () => ({ v: 4, thetas: {}, attempts: {}, srs: {}, last: {}, seen: [], answered: 0, days: {}, levels: {} });

/** Accept whatever was stored (possibly corrupt or from an older version) and return a valid learner. */
function sanitize(raw) {
  const L = emptyLearner();
  if (!raw || typeof raw !== 'object') return L;
  const num = x => typeof x === 'number' && Number.isFinite(x);
  for (const [k, v] of Object.entries(raw.thetas || {})) if (num(v)) L.thetas[k] = Math.max(-6, Math.min(6, v));
  for (const [k, v] of Object.entries(raw.attempts || {})) if (num(v) && v >= 0 && num(L.thetas[k])) L.attempts[k] = Math.min(1e6, Math.floor(v));
  for (const [k, v] of Object.entries(raw.srs || {})) {
    // clamped to the ranges the server accepts (backend validate_learner_state), so local data can never make a sync fail
    if (v && num(v.ease) && num(v.interval) && num(v.reps) && num(v.due)) L.srs[k] = {
      ease: Math.max(1.3, Math.min(3, v.ease)), interval: Math.max(0, Math.min(3650, v.interval)),
      reps: Math.max(0, Math.min(10000, Math.floor(v.reps))), due: Math.max(0, Math.min(4e12, v.due)) };
  }
  for (const [k, v] of Object.entries(raw.last || {})) if (num(v) && v >= 0 && L.srs[k]) L.last[k] = Math.min(4e12, v);
  if (Array.isArray(raw.seen)) L.seen = Array.from(new Set(raw.seen.filter(x => typeof x === 'string'))).slice(0, 5000);
  L.answered = num(raw.answered) && raw.answered >= 0 ? Math.min(1e7, Math.floor(raw.answered)) : 0;
  const days = {};
  for (const [k, v] of Object.entries(raw.days || {})) {
    if (DAY_RE.test(k) && num(v) && v > 0) days[k] = Math.min(1e5, Math.floor(v));
  }
  L.days = trimDays(days);
  const levels = {};
  for (const [k, v] of Object.entries(raw.levels || {})) {
    if (v && LEVEL_ID_RE.test(k) && num(v.best) && num(v.attempts) && v.attempts >= 1) {
      levels[k] = { best: Math.max(0, Math.min(100, Math.round(v.best))), passed: v.passed === true && isPass(v.best), attempts: Math.min(1e5, Math.floor(v.attempts)) };
    }
  }
  L.levels = levels;
  return L;
}

/** Record one answer. `item` is a bank item ({id, topic, difficulty, fact_ids}); `now` in ms. */
function record(learner, item, correct, now) {
  const r = rating.applyAnswer({ thetas: learner.thetas, attempts: learner.attempts }, item, !!correct);
  const nextSrs = Object.assign({}, learner.srs);
  for (const f of item.fact_ids) nextSrs[f] = srs.review(nextSrs[f] || srs.newState(now), !!correct, now);
  const key = dayKey(now);
  const days = Object.assign({}, learner.days, { [key]: ((learner.days || {})[key] || 0) + 1 });
  return {
    v: 4, thetas: r.thetas, attempts: r.attempts, srs: nextSrs,
    last: Object.assign({}, learner.last, ...item.fact_ids.map(f => ({ [f]: now }))),
    seen: learner.seen.includes(item.id) ? learner.seen : learner.seen.concat([item.id]),
    answered: learner.answered + 1,
    days: trimDays(days),
    levels: learner.levels || {}
  };
}

/** Record one roadmap level attempt (roadmap.js): `percent` is 0–100, `passed` whether it cleared
 * PASS_PERCENT. The best score and pass flag only ever improve — a worse retry cannot undo a pass, and a
 * level stays completed once it has been. `attempts` is a genuine count of real attempts, never a guess. */
function recordLevel(learner, levelId, percent, passed) {
  const prev = (learner.levels || {})[levelId];
  const next = {
    best: Math.max(prev ? prev.best : 0, Math.round(percent)),
    passed: !!(prev && prev.passed) || !!passed,
    attempts: (prev ? prev.attempts : 0) + 1
  };
  return Object.assign({}, learner, { levels: Object.assign({}, learner.levels, { [levelId]: next }) });
}

/** Item ids for a Svagpunktsträning session: due facts first, then the weakest topics, plus a little exploration. */
function nextSession(learner, items, { n, seed, now }) {
  return practice.pick({ items, thetas: learner.thetas, srs: learner.srs, now, n, seed, seenIds: learner.seen });
}

/** Topics with enough answers, weakest first: [{topic, p, attempts}] where p = P(correct) on a medium item. */
function weakTopics(learner, limit) {
  return Object.keys(learner.attempts)
    .filter(t => learner.attempts[t] >= MIN_TOPIC_ANSWERS)
    .map(t => ({ topic: t, p: rating.probCorrect(learner.thetas[t] || 0, 0), attempts: learner.attempts[t] }))
    .sort((a, b) => a.p - b.p)
    .slice(0, limit === undefined ? 3 : limit);
}

/** How many facts are due for review right now. */
const dueCount = (learner, now) => Object.values(learner.srs).filter(s => srs.isDue(s, now)).length;

// A legacy total alone cannot supply a rating. Count each bank topic only once.
function readinessCount(learner, items) {
  let n = 0;
  for (const t of new Set(items.map(item => item.topic))) {
    const attempts = (learner.attempts || {})[t];
    if (Number.isFinite((learner.thetas || {})[t]) && Number.isInteger(attempts) && attempts > 0) n += attempts;
  }
  return Math.min(n, learner.answered || 0);
}
/** Estimated chance of passing a Provläge-style exam, or null while there is too little data. */
function readinessOf(learner, { items, blueprint }) {
  if (readinessCount(learner, items) < MIN_ANSWERS_FOR_READINESS) return null;
  return readiness({ items, blueprint, thetas: learner.thetas });
}

/** Merge two learner documents (this device + the server's, or two devices). Commutative, associative-enough and idempotent:
 *  merge(a, b) equals merge(b, a), and merge(a, a) equals a.
 *  - Skill θ is NOT additively mergeable, so per topic the side with MORE answers wins (θ and its attempt count together);
 *    on a tie the lower θ wins (the cautious choice). The other side's evidence for that topic is dropped – a known limit.
 *  - Spaced-repetition state per fact: the side that reviewed the fact LATER wins (ties: more reps, then earlier due).
 *  - Seen items: union.  Answered: keep both lifetime totals as floors, and count at least the retained days.
 *  - Day counts: the larger count per day. Summing would double-count a day synced twice; max keeps merge
 *    idempotent, which matters more here than an exact tally. */
function merge(a, b) {
  a = sanitize(a); b = sanitize(b);
  const out = emptyLearner();
  for (const t of new Set([...Object.keys(a.attempts), ...Object.keys(b.attempts), ...Object.keys(a.thetas), ...Object.keys(b.thetas)])) {
    const na = a.attempts[t] || 0, nb = b.attempts[t] || 0;
    const ta = a.thetas[t] === undefined ? 0 : a.thetas[t], tb = b.thetas[t] === undefined ? 0 : b.thetas[t];
    const pickA = na !== nb ? na > nb : ta <= tb;
    out.thetas[t] = pickA ? ta : tb; out.attempts[t] = pickA ? na : nb;
  }
  for (const f of new Set([...Object.keys(a.srs), ...Object.keys(b.srs)])) {
    const sa = a.srs[f], sb = b.srs[f];
    if (!sa || !sb) { const side = sa ? a : b; out.srs[f] = side.srs[f]; out.last[f] = side.last[f] || 0; continue; }
    const la = a.last[f] || 0, lb = b.last[f] || 0;
    const pickA = la !== lb ? la > lb : sa.reps !== sb.reps ? sa.reps > sb.reps : sa.due <= sb.due;
    out.srs[f] = pickA ? sa : sb; out.last[f] = pickA ? la : lb;
  }
  out.seen = Array.from(new Set([...a.seen, ...b.seen])).sort();
  const days = {};
  for (const k of new Set([...Object.keys(a.days), ...Object.keys(b.days)])) days[k] = Math.max(a.days[k] || 0, b.days[k] || 0);
  out.days = trimDays(days);
  const retained = Object.values(out.days).reduce((sum, n) => sum + n, 0);
  // Every seen question was answered at least once, so two devices used on the same day count at least that many.
  out.answered = Math.max(a.answered, b.answered, retained, out.seen.length);
  // Levels: the best score and the pass flag only ever grow (same reasoning as days above — max keeps a
  // repeated sync idempotent), so merging twice, or in either order, can never cost a learner a pass.
  const levels = {};
  for (const k of new Set([...Object.keys(a.levels), ...Object.keys(b.levels)])) {
    const la = a.levels[k], lb = b.levels[k];
    levels[k] = {
      best: Math.max(la ? la.best : 0, lb ? lb.best : 0),
      passed: !!(la && la.passed) || !!(lb && lb.passed),
      attempts: Math.max(la ? la.attempts : 0, lb ? lb.attempts : 0)
    };
  }
  out.levels = levels;
  return out;
}

module.exports = { MIN_ANSWERS_FOR_READINESS, MIN_TOPIC_ANSWERS, MAX_DAYS, dayKey, emptyLearner, sanitize, merge, record, recordLevel, nextSession, weakTopics, dueCount, readinessCount, readinessOf };
