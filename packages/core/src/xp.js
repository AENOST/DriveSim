'use strict';
/* XP and levels — derived, never stored.
 *
 * XP is computed live from fields the learner document already holds and already syncs:
 *   - `answered`: every theory answer the learner has actually given (Svagpunktsträning, Blixtprov, roadmap);
 *   - `levels[*].passed`: roadmap levels the learner has actually cleared.
 * Both only ever grow (record() adds, merge() takes the max / OR), so XP can never go down across devices.
 * `days` is deliberately NOT used: it is trimmed to 90 keys, so anything built on it would shrink.
 *
 * `legacy` is the old `prog.xp` from the original junction/quiz/sign games (apps/web/js/app.js). It is real,
 * earned in this browser, and dropping it would cost people levels they already had — so it is added on top.
 * It is local only; the synced part is the learner-document part.
 *
 * Effort-based on purpose: the learner document does not record a correct-answer total, and inventing one
 * from thetas would be a model estimate dressed up as a count. */

const XP_PER_ANSWER = 10;
const XP_PER_LEVEL_PASSED = 50;
/** XP needed for each level: a flat 150, the same as before XP was derived (startpage.js, #96). #95 proposed a
 * rising curve (100, 150, 200, ...), but with it a learner with only old game XP would see their level DROP
 * (900 XP: level 7 before, level 5 after). A level that goes down without the learner doing anything is the
 * kind of number this app does not show, so the curve stays flat until someone decides otherwise. */
const XP_PER_LEVEL = 150;
const needFor = () => XP_PER_LEVEL;

function clampCount(x) { return typeof x === 'number' && isFinite(x) && x > 0 ? Math.floor(x) : 0; }

/** @returns {{fromAnswers:number, fromLevels:number, legacy:number, total:number}} */
function xpOf(learner, legacy) {
  const answered = clampCount(learner && learner.answered);
  const levels = (learner && learner.levels) || {};
  let passed = 0;
  for (const k of Object.keys(levels)) if (levels[k] && levels[k].passed) passed++;
  const fromAnswers = answered * XP_PER_ANSWER, fromLevels = passed * XP_PER_LEVEL_PASSED, old = clampCount(legacy);
  return { fromAnswers, fromLevels, legacy: old, total: fromAnswers + fromLevels + old };
}

/** @returns {{level:number, into:number, need:number, total:number}} level ≥ 1, `into` XP into it, `need` to finish it. */
function levelOf(total) {
  let left = clampCount(total), level = 1;
  while (left >= needFor(level)) { left -= needFor(level); level++; }
  return { level, into: left, need: needFor(level), total: clampCount(total) };
}

module.exports = { XP_PER_ANSWER, XP_PER_LEVEL_PASSED, XP_PER_LEVEL, needFor, xpOf, levelOf };
