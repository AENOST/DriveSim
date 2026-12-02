'use strict';
/* Scoring is done where the key lives (server / Edge Function; offline: after the key is released).
 * answers: itemId → optionId | null (null/missing = unanswered, counts as wrong). */

function score({ blueprint, itemIds, answers, keys, areaOf }) {
  let correct = 0, unanswered = 0;
  const byArea = {};
  const wrong = [];
  for (const id of itemIds) {
    const area = areaOf(id);
    byArea[area] = byArea[area] || { correct: 0, total: 0 };
    byArea[area].total++;
    const a = answers[id];
    if (a === null || a === undefined) { unanswered++; wrong.push(id); continue; }
    if (a === keys[id]) { correct++; byArea[area].correct++; } else wrong.push(id);
  }
  const total = itemIds.length;
  return { correct, total, unanswered, wrong, byArea, pass: correct >= blueprint.pass, passMark: blueprint.pass, percent: total ? Math.round((correct / total) * 1000) / 10 : 0 };
}

/** Remaining seconds from a monotonic clock reading (ms). Never negative. */
function secondsLeft(blueprint, startedAtMs, nowMs) {
  return Math.max(0, Math.ceil(blueprint.minutes * 60 - (nowMs - startedAtMs) / 1000));
}

module.exports = { score, secondsLeft };
