'use strict';
/* The learning roadmap: a level map from the first, easiest questions to a per-area "chapter test",
 * covering the whole bank in order. Pure function of the bank (no learner data here) plus a second, pure
 * function of a learner's recorded level results (statuses()) — together they are everything the roadmap
 * screen needs to draw the map and decide what is playable.
 *
 * Shape: one chapter per official area (same order as the exam blueprint — AREAS in blueprint.js), each
 * chapter a run of short levels (5–8 items, easiest difficulty first within the chapter) plus one
 * chapter-test level at the end that samples across the whole area. The whole roadmap is ONE path:
 * level N+1 unlocks only once level N has been passed, levels and chapter tests alike. A chapter's levels
 * do not stand on their own — the path runs straight through every chapter in turn.
 *
 * Level/exam ids are stable and deterministic (`rm.<area>.lNN` / `rm.<area>.exam`) so a learner's recorded
 * best score always lines up with the same set of questions, on any device, after any bank update that
 * does not change that area's item count. */
const { AREAS, apportion } = require('./blueprint.js');

/** A level is "passed" at this percentage correct or better. */
const PASS_PERCENT = 80;
const MIN_LEVEL_SIZE = 5;
const MAX_LEVEL_SIZE = 8;
/** How many questions a chapter test draws, capped by how many the area actually has. */
const EXAM_SIZE = 15;
/** Same shape as PROVLAGE's difficultyMix (blueprint.js) — a chapter test should look like a mini exam. */
const EXAM_DIFFICULTY_MIX = { 1: 0.25, 2: 0.5, 3: 0.25 };

const levelId = (area, index) => `rm.${area}.l${String(index).padStart(2, '0')}`;
const examId = area => `rm.${area}.exam`;

/** Split a sorted array into runs of `lo`–`hi` items, as even as possible. A trailing run smaller than
 * `lo` (only possible when the pool does not divide evenly) is folded into the one before it rather than
 * shipped as a near-empty level — a slightly longer last level reads better than a two-question one. */
function chunk(items, lo, hi) {
  lo = lo === undefined ? MIN_LEVEL_SIZE : lo;
  hi = hi === undefined ? MAX_LEVEL_SIZE : hi;
  const n = items.length;
  if (n === 0) return [];
  const count = Math.max(1, Math.ceil(n / hi));
  const base = Math.floor(n / count), extra = n % count;
  const out = [];
  let i = 0;
  for (let c = 0; c < count; c++) {
    const size = base + (c < extra ? 1 : 0);
    out.push(items.slice(i, i + size));
    i += size;
  }
  if (out.length > 1 && out[out.length - 1].length < lo) {
    const last = out.pop();
    out[out.length - 1] = out[out.length - 1].concat(last);
  }
  return out;
}

/** A deterministic sample of one area for its chapter test: same difficulty mix as a real exam, same
 * items every time (sorted by id, not drawn by seed) so "redo the chapter test" means the same test. */
function sampleExam(items) {
  const n = Math.min(EXAM_SIZE, items.length);
  const byId = (a, b) => (a.id < b.id ? -1 : a.id > b.id ? 1 : 0);
  const byDiff = { 1: [], 2: [], 3: [] };
  items.forEach(q => { (byDiff[q.difficulty] || byDiff[2]).push(q); });
  Object.values(byDiff).forEach(arr => arr.sort(byId));
  const want = apportion(EXAM_DIFFICULTY_MIX, n);
  const out = [];
  [1, 2, 3].forEach(d => out.push(...byDiff[d].slice(0, Math.min(want[d], byDiff[d].length))));
  if (out.length < n) {
    const used = new Set(out.map(q => q.id));
    const rest = items.filter(q => !used.has(q.id)).sort(byId);
    out.push(...rest.slice(0, n - out.length));
  }
  return out.sort(byId);
}

/** Build the whole roadmap from the live bank. `items` should be the full, live question bank. */
function build(items) {
  const chapters = AREAS.filter(area => items.some(q => q.area === area)).map(area => {
    const pool = items.filter(q => q.area === area);
    const byDiffThenId = (a, b) => (a.difficulty - b.difficulty) || (a.id < b.id ? -1 : a.id > b.id ? 1 : 0);
    const sorted = pool.slice().sort(byDiffThenId);
    const levels = chunk(sorted).map((g, i) => ({ id: levelId(area, i), area, index: i, kind: 'level', itemIds: g.map(q => q.id) }));
    levels.push({ id: examId(area), area, index: levels.length, kind: 'exam', itemIds: sampleExam(pool).map(q => q.id) });
    return { area, levels };
  });
  return { chapters };
}

/** Every level across every chapter, in path order (one continuous route from the first chapter to the last). */
const flatten = roadmap => roadmap.chapters.reduce((out, c) => out.concat(c.levels), []);

/** correct/total as a 0–100 integer, the unit levels are scored and stored in. */
const percent = (correct, total) => (total ? Math.round((correct / total) * 100) : 0);
const isPass = pct => pct >= PASS_PERCENT;

/**
 * Status of every level for one learner, derived fresh from recorded results every time — nothing about
 * "unlocked" is stored on its own, so the map can never drift from what was actually passed.
 * @param {object} roadmap      from build()
 * @param {object} levelsState  learner.levels: {levelId: {best, passed, attempts}} (learner.js)
 * @returns {Array<{level, status:'locked'|'available'|'completed', best:(number|null), attempts:number}>}
 */
function statuses(roadmap, levelsState) {
  const L = levelsState || {};
  let open = true; // the first level in the path is always reachable
  return flatten(roadmap).map(level => {
    const rec = L[level.id];
    const passedHere = !!(rec && rec.passed);
    const status = !open ? 'locked' : passedHere ? 'completed' : 'available';
    open = open && passedHere; // the NEXT level only opens once this one has been passed
    return { level, status, best: rec ? rec.best : null, attempts: rec ? rec.attempts : 0 };
  });
}

/** Per-chapter rollup for the map screen (how far into each chapter the learner has gotten). */
function chapterSummaries(roadmap, levelsState) {
  const rows = new Map(statuses(roadmap, levelsState).map(r => [r.level.id, r]));
  return roadmap.chapters.map(c => {
    const levels = c.levels.map(l => rows.get(l.id));
    return { area: c.area, levels, total: levels.length, completed: levels.filter(r => r.status === 'completed').length };
  });
}

/** The next level the learner has not yet completed (where to send "Continue"), or null if everything is done. */
function nextUp(roadmap, levelsState) {
  const row = statuses(roadmap, levelsState).find(r => r.status !== 'completed');
  return row ? row.level : null;
}

module.exports = {
  PASS_PERCENT, MIN_LEVEL_SIZE, MAX_LEVEL_SIZE, EXAM_SIZE, EXAM_DIFFICULTY_MIX,
  levelId, examId, chunk, sampleExam, build, flatten, percent, isPass, statuses, chapterSummaries, nextUp
};
