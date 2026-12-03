'use strict';
/* Spaced repetition per (learner, fact): simplified SM-2. Pure – time is passed in (ms).
 * State: { ease, interval (days), reps, due (ms) }.  Wrong ⇒ back soon; right ⇒ interval grows. */

const DAY = 86400000;
const MAX_INTERVAL_DAYS = 365; // a learner preparing for a test does not need longer gaps; also keeps stored values bounded
const RETRY_MS = 10 * 60 * 1000; // a missed fact comes back within the session
const newState = now => ({ ease: 2.5, interval: 0, reps: 0, due: now });

function review(state, correct, now) {
  if (!correct) {
    return { ease: Math.max(1.3, state.ease - 0.2), interval: 0, reps: 0, due: now + RETRY_MS };
  }
  const reps = state.reps + 1;
  const interval = Math.min(MAX_INTERVAL_DAYS, reps === 1 ? 1 : reps === 2 ? 3 : Math.round(state.interval * state.ease));
  return { ease: Math.min(3.0, state.ease + 0.05), interval, reps, due: now + interval * DAY };
}

const isDue = (state, now) => state.due <= now;

module.exports = { DAY, MAX_INTERVAL_DAYS, RETRY_MS, newState, review, isDue };
