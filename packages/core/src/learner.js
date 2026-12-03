'use strict';
/* Learner model: everything the adaptive modes know about one learner, as plain JSON (safe to store in
 * localStorage now and in Supabase later). Pure and immutable – every function returns a NEW learner.
 *   { v:1, thetas:{topic:θ}, attempts:{topic:n}, srs:{factId:{ease,interval,reps,due}}, seen:[itemId], answered:n }
 * Each answered question updates (1) the Elo/1PL skill θ of its topic (rating.js) and (2) the spaced-repetition
 * state of every rule fact the question covers (srs.js). */
const rating = require('./rating.js');
const srs = require('./srs.js');
const practice = require('./practice.js');
const { readiness } = require('./readiness.js');

/** Below this many answers the model has too little data to say anything about exam readiness. */
const MIN_ANSWERS_FOR_READINESS = 20;
/** A topic needs this many answers before it may be called a weak spot. */
const MIN_TOPIC_ANSWERS = 3;

const emptyLearner = () => ({ v: 1, thetas: {}, attempts: {}, srs: {}, seen: [], answered: 0 });

/** Accept whatever was stored (possibly corrupt or from an older version) and return a valid learner. */
function sanitize(raw) {
  const L = emptyLearner();
  if (!raw || typeof raw !== 'object') return L;
  const num = x => typeof x === 'number' && Number.isFinite(x);
  for (const [k, v] of Object.entries(raw.thetas || {})) if (num(v)) L.thetas[k] = Math.max(-6, Math.min(6, v));
  for (const [k, v] of Object.entries(raw.attempts || {})) if (num(v) && v >= 0) L.attempts[k] = Math.floor(v);
  for (const [k, v] of Object.entries(raw.srs || {})) {
    if (v && num(v.ease) && num(v.interval) && num(v.reps) && num(v.due)) L.srs[k] = { ease: v.ease, interval: v.interval, reps: v.reps, due: v.due };
  }
  if (Array.isArray(raw.seen)) L.seen = Array.from(new Set(raw.seen.filter(x => typeof x === 'string')));
  L.answered = num(raw.answered) && raw.answered >= 0 ? Math.floor(raw.answered) : 0;
  return L;
}

/** Record one answer. `item` is a bank item ({id, topic, difficulty, fact_ids}); `now` in ms. */
function record(learner, item, correct, now) {
  const r = rating.applyAnswer({ thetas: learner.thetas, attempts: learner.attempts }, item, !!correct);
  const nextSrs = Object.assign({}, learner.srs);
  for (const f of item.fact_ids) nextSrs[f] = srs.review(nextSrs[f] || srs.newState(now), !!correct, now);
  return {
    v: 1, thetas: r.thetas, attempts: r.attempts, srs: nextSrs,
    seen: learner.seen.includes(item.id) ? learner.seen : learner.seen.concat([item.id]),
    answered: learner.answered + 1
  };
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

/** Estimated chance of passing a Provläge-style exam, or null while there is too little data. */
function readinessOf(learner, { items, blueprint, trials, seed }) {
  if (learner.answered < MIN_ANSWERS_FOR_READINESS) return null;
  return readiness({ items, blueprint, thetas: learner.thetas, trials: trials || 300, seed });
}

module.exports = { MIN_ANSWERS_FOR_READINESS, MIN_TOPIC_ANSWERS, emptyLearner, sanitize, record, nextSession, weakTopics, dueCount, readinessOf };
