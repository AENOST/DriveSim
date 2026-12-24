'use strict';
/* Guided driving scenarios (ADR-0016): passing a roadmap level opens the scenario placed after it. The level is
 * the scenario's `after`, or its area's chapter test when it names none.
 *
 * Everything here is derived, never stored: the state is worked out from two records every time, the same way the
 * roadmap derives its level states. The learner document's `levels` (theory, written by the web app) says which
 * levels were passed; the sim-progress document (driving, written by the 3D game, shaped like SimCore's
 * CourseProgress: {v:1, results:{id:{best, passed, attempts}}}) says which scenarios were driven to a pass.
 *
 * Rules, in order:
 *   planned   - the scenario is not ready (status !== 'ready'). It can never be started, whatever the records say.
 *   locked    - the level it comes after has no recorded pass. A recorded drive does not unlock it.
 *   completed - unlocked, and a graded drive of it was recorded as passed.
 *   available - unlocked, not yet passed.
 * `passed` merges with OR on both records, so a later failed retry can never lock anything again.
 *
 * SimCore's Scenarios.cs implements the same rules; both are tested against
 * packages/sim-contracts/fixtures/scenario-status.json. */
const { examId } = require('./roadmap.js');

const STATES = ['planned', 'locked', 'available', 'completed'];

/** The roadmap level that opens a scenario. */
const opensAfter = scenario => scenario.after || examId(scenario.area);

/** True only for a strict boolean `passed: true` on that level. Anything else (missing, "true", 1) is not a pass. */
function unlocked(scenario, levels) {
  if (!levels || typeof levels !== 'object' || Array.isArray(levels)) return false;
  const rec = levels[opensAfter(scenario)];
  return !!rec && typeof rec === 'object' && rec.passed === true;
}

/** A sim-progress document reduced to valid entries only, like CourseProgress.Parse: a malformed entry is dropped,
 * a malformed document is empty. Never invents a result. */
function normalise(doc) {
  const out = { v: 1, results: {} };
  if (!doc || typeof doc !== 'object' || !doc.results || typeof doc.results !== 'object' || Array.isArray(doc.results)) return out;
  Object.keys(doc.results).forEach(id => {
    const r = doc.results[id];
    if (!r || typeof r !== 'object') return;
    if (!Number.isFinite(r.best) || typeof r.passed !== 'boolean' || !Number.isFinite(r.attempts)) return;
    out.results[id] = { best: Math.max(0, Math.min(100, Math.trunc(r.best))), passed: r.passed, attempts: Math.max(0, Math.trunc(r.attempts)) };
  });
  return out;
}

/** @param scenario  {id, area, after?, status} from scenarios.json
 *  @param levels    learner.levels (theory)
 *  @param progress  sim-progress document (driving), or null
 *  @returns 'planned' | 'locked' | 'available' | 'completed' */
function status(scenario, levels, progress) {
  if (!scenario || scenario.status !== 'ready') return 'planned';
  if (!unlocked(scenario, levels)) return 'locked';
  const r = normalise(progress).results[scenario.id];
  return r && r.passed ? 'completed' : 'available';
}

/** Whether a drive of this scenario may start. Checked by the game itself, not only by whoever draws the button. */
function canStart(scenario, levels) {
  const s = status(scenario, levels, null);
  return s === 'available';
}

/** The scenarios of an area, in roadmap order. Empty when the area has no driving exercise. */
function forArea(list, area) {
  return (list || []).filter(s => s && s.area === area);
}

/** The one state that stands for a whole chapter, for a view with room for a single icon: something to drive now,
 * else something still locked, else all driven, else only planned ones. null when the area has none.
 * @returns {{scenario, state}|null} */
function chapterState(list, area, levels, progress) {
  const rows = forArea(list, area).map(scenario => ({ scenario, state: status(scenario, levels, progress) }));
  return ['available', 'locked', 'completed', 'planned'].map(s => rows.find(r => r.state === s)).find(Boolean) || null;
}

module.exports = { STATES, opensAfter, unlocked, normalise, status, canStart, forArea, chapterState };
