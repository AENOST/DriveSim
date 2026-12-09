'use strict';
/* Contracts shared by the web side and the Unity/C# simulation (docs/design/02-3d-foundation.md).
 * The JSON Schemas in ../schema document the shape; this file enforces it plus the cross-references
 * (every rule/zone/lane exists, every referenced RuleFact exists in the catalog with confidence "high"). */
const fs = require('fs');
const path = require('path');

const FAMILIES = ['junction', 'roundabout', 'motorway', 'urban', 'rural', 'parking', 'conditions', 'special', 'vru', 'eco', 'risk'];
const SEVERITIES = ['minor', 'major', 'critical'];
const PREDICATES = ['max_speed', 'must_yield', 'min_following_time', 'must_stop'];
const SIGN_TYPES = ['b1', 'b2', 'c31'];
const FACT_RE = /^rf\.[a-z]+\.[a-z0-9-]+\.[a-z0-9-]+$/;

const isNum = x => typeof x === 'number' && Number.isFinite(x);
const isPt = p => Array.isArray(p) && p.length === 2 && p.every(isNum);

/** @returns {string[]} problems (empty = valid). `facts` = Map id → RuleFact from the catalog. */
function validateTrack(t, facts) {
  const e = [];
  const need = (c, m) => { if (!c) e.push(m); };
  if (!t || typeof t !== 'object') return ['track must be an object'];
  need(t.schema === 'drivesim.track/1', 'schema must be drivesim.track/1');
  need(/^track\.[a-z0-9]+(\.[a-z0-9]+)+$/.test(t.id || ''), 'bad track id');
  need(Number.isInteger(t.version) && t.version >= 1, 'version must be an integer >= 1');
  need(FAMILIES.includes(t.family), 'unknown family');
  need(t.title && typeof t.title.sv === 'string' && typeof t.title.en === 'string', 'title needs sv and en');
  const c = t.conditions || {};
  need(['day', 'dusk', 'night'].includes(c.time) && ['clear', 'rain', 'fog', 'snow'].includes(c.weather) && isNum(c.friction) && c.friction > 0 && c.friction <= 1, 'bad conditions');

  const checkFact = (id, where) => {
    need(FACT_RE.test(id || ''), `${where}: bad fact id`);
    if (facts) {
      const f = facts.get(id);
      need(!!f, `${where}: unknown fact ${id}`);
      if (f) need(f.confidence === 'high', `${where}: fact ${id} is not high-confidence`);
    }
  };
  need(Array.isArray(t.learning_goals) && t.learning_goals.length >= 1, 'learning_goals needs at least one fact');
  (t.learning_goals || []).forEach(id => checkFact(id, 'learning_goals'));

  const lanes = new Map(), zones = new Map(), cps = new Map();
  const m = t.map || {};
  (m.lanes || []).forEach(l => {
    need(typeof l.id === 'string' && !lanes.has(l.id), `lane id missing or duplicate: ${l.id}`); lanes.set(l.id, l);
    const poly = Array.isArray(l.points) && l.points.length >= 2 && l.points.every(isPt);
    const ring = l.ring && isPt(l.ring.center) && isNum(l.ring.radius) && l.ring.radius > 0 && typeof l.ring.ccw === 'boolean';
    need(!!poly !== !!ring, `lane ${l.id}: exactly one of points / ring`);
    need(isNum(l.speed_limit_kmh) && l.speed_limit_kmh > 0, `lane ${l.id}: speed_limit_kmh`);
  });
  need(lanes.size >= 1, 'map needs lanes');
  (m.zones || []).forEach(z => {
    need(typeof z.id === 'string' && !zones.has(z.id), `zone id missing or duplicate: ${z.id}`); zones.set(z.id, z);
    need((z.shape === 'rect' && isPt(z.min) && isPt(z.max) && z.min[0] < z.max[0] && z.min[1] < z.max[1]) || (z.shape === 'circle' && isPt(z.center) && isNum(z.radius) && z.radius > 0), `zone ${z.id}: bad geometry`);
  });
  (m.conflict_points || []).forEach(p => { need(typeof p.id === 'string' && isPt(p.pos), 'bad conflict point'); cps.set(p.id, p); });

  need(t.ego && isPt(t.ego.pos) && isNum(t.ego.heading_deg) && isNum(t.ego.speed_kmh) && t.ego.speed_kmh >= 0, 'bad ego');
  const npcIds = new Set();
  (t.npcs || []).forEach(n => {
    need(typeof n.id === 'string' && !npcIds.has(n.id), `npc id missing or duplicate: ${n.id}`); npcIds.add(n.id);
    need(lanes.has(n.lane), `npc ${n.id}: unknown lane ${n.lane}`);
    need(isNum(n.s0) && n.s0 >= 0 && isNum(n.speed_kmh) && n.speed_kmh >= 0 && isNum(n.spawn_t) && n.spawn_t >= 0, `npc ${n.id}: bad numbers`);
  });
  need(t.end && zones.has(t.end.zone) && isNum(t.end.timeout_s) && t.end.timeout_s > 0, 'end needs an existing zone and a timeout');

  need(Array.isArray(t.rules) && t.rules.length >= 1, 'at least one rule');
  const ruleIds = new Set();
  (t.rules || []).forEach(r => {
    need(typeof r.id === 'string' && !ruleIds.has(r.id), `rule id missing or duplicate: ${r.id}`); ruleIds.add(r.id);
    need(PREDICATES.includes(r.type), `rule ${r.id}: unknown predicate ${r.type}`);
    need(SEVERITIES.includes(r.severity), `rule ${r.id}: bad severity`);
    checkFact(r.fact, `rule ${r.id}`);
    if (r.type === 'max_speed') need(zones.has(r.zone) && isNum(r.kmh) && r.kmh > 0 && isNum(r.tolerance_kmh) && r.tolerance_kmh >= 0, `rule ${r.id}: max_speed needs zone, kmh, tolerance_kmh`);
    if (r.type === 'must_yield') need(zones.has(r.zone) && cps.has(r.conflict_point) && lanes.has(r.to_lane) && isNum(r.min_gap_s) && r.min_gap_s > 0, `rule ${r.id}: must_yield needs zone, conflict_point, to_lane, min_gap_s`);
    if (r.type === 'min_following_time') need(isNum(r.min_s) && r.min_s > 0, `rule ${r.id}: min_following_time needs min_s`);
    if (r.type === 'must_stop') need(zones.has(r.zone), `rule ${r.id}: must_stop needs an existing zone`);
  });

  // Signs (ADR-0014): content, not decoration - each must stand for a high-confidence rule fact.
  const signIds = new Set();
  (m.signs || []).forEach(sg => {
    need(typeof sg.id === 'string' && !signIds.has(sg.id), `sign id missing or duplicate: ${sg.id}`); signIds.add(sg.id);
    need(SIGN_TYPES.includes(sg.type), `sign ${sg.id}: unknown type ${sg.type}`);
    need(isPt(sg.pos) && isNum(sg.facing_deg), `sign ${sg.id}: needs pos and facing_deg`);
    if (sg.line !== undefined) need(Array.isArray(sg.line) && sg.line.length === 2 && sg.line.every(isPt), `sign ${sg.id}: line needs two points`);
    checkFact(sg.fact, `sign ${sg.id}`);
    // c31: the sign names the max_speed rule it puts in force, cited to the same fact (mirrors TrackLoader).
    if (sg.type === 'c31') {
      const r = (t.rules || []).find(x => x.id === sg.rule);
      need(!!r && r.type === 'max_speed', `sign ${sg.id}: rule ${sg.rule} is not a max_speed rule`);
      if (r) need(r.fact === sg.fact, `sign ${sg.id}: its rule cites ${r.fact}, not the sign's fact ${sg.fact}`);
    } else need(sg.rule === undefined, `sign ${sg.id}: only c31 signs name a rule`);
  });

  // Road network (ADR-0014): optional. Mirrors RoadNetwork.Build in SimCore.
  if (m.network !== undefined) {
    const net = m.network || {};
    const roads = new Map();
    (net.roads || []).forEach(r => {
      need(typeof r.id === 'string' && !roads.has(r.id), `road id missing or duplicate: ${r.id}`); roads.set(r.id, r);
      need(lanes.has(r.lane), `road ${r.id}: unknown lane ${r.lane}`);
      if (r.finish_zone !== undefined) need(zones.has(r.finish_zone), `road ${r.id}: unknown finish zone ${r.finish_zone}`);
    });
    need(roads.has(net.start_road), `start_road ${net.start_road} does not exist`);
    const jids = new Set();
    (net.junctions || []).forEach(j => {
      need(typeof j.id === 'string' && !jids.has(j.id), `junction id missing or duplicate: ${j.id}`); jids.add(j.id);
      need(['junction', 'roundabout'].includes(j.kind), `junction ${j.id}: kind must be junction or roundabout`);
      need(zones.has(j.at_zone), `junction ${j.id}: at_zone ${j.at_zone} must be an existing zone (distances are measured to it)`);
      need(Array.isArray(j.moves) && j.moves.length > 0, `junction ${j.id} has no moves`);
      const said = new Set();
      (j.moves || []).forEach(mv => {
        const what = `junction ${j.id} move ${mv.from}->${mv.to}`;
        need(['left', 'right', 'straight', 'exit'].includes(mv.turn), `${what}: bad turn`);
        if (mv.turn === 'exit') need(Number.isInteger(mv.exit) && mv.exit >= 1 && j.kind === 'roundabout', `${what}: numbered exits belong to roundabouts, from 1`);
        else need(j.kind !== 'roundabout', `${what}: a roundabout's moves are numbered exits`);
        need(roads.has(mv.from) && roads.has(mv.to), `${what}: unknown road`);
        need(zones.has(mv.zone), `${what}: unknown zone ${mv.zone}`);
        const key = `${mv.from}|${mv.turn}|${mv.exit || 0}`;
        need(!said.has(key), `junction ${j.id}: two moves from ${mv.from} would be announced the same way`); said.add(key);
      });
      (j.fail_zones || []).forEach(z => need(zones.has(z), `junction ${j.id}: unknown fail zone ${z}`));
    });
  }

  const w = (t.scoring && t.scoring.weights) || {};
  const keys = ['rules', 'risk', 'smooth', 'eco'];
  need(keys.every(k => isNum(w[k]) && w[k] >= 0) && Math.abs(keys.reduce((s, k) => s + (w[k] || 0), 0) - 1) < 1e-9 && Object.keys(w).length === 4, 'scoring.weights: rules, risk, smooth, eco, >= 0, sum 1');
  need(t.pass && Number.isInteger(t.pass.min_score) && t.pass.min_score >= 0 && t.pass.min_score <= 100 && typeof t.pass.no_critical_faults === 'boolean', 'bad pass criteria');
  return e;
}

/** @returns {string[]} problems for an uploaded RunReport. */
function validateRunReport(r) {
  const e = [];
  const need = (c, m) => { if (!c) e.push(m); };
  if (!r || typeof r !== 'object') return ['report must be an object'];
  need(r.schema === 'drivesim.run-report/1', 'schema');
  need(typeof r.track_id === 'string' && Number.isInteger(r.track_version) && r.track_version >= 1, 'track id/version');
  need(Number.isInteger(r.sim_version) && r.sim_version >= 1 && Number.isInteger(r.seed) && r.seed >= 0 && Number.isInteger(r.ticks) && r.ticks >= 0 && isNum(r.duration_s) && r.duration_s >= 0, 'sim fields');
  need(Number.isInteger(r.score) && r.score >= 0 && r.score <= 100, 'score must be an integer 0-100 (sim_run.score check)');
  const a = r.axes || {};
  need(['rules', 'risk', 'smooth', 'eco'].every(k => isNum(a[k]) && a[k] >= 0 && a[k] <= 100), 'axes 0-100');
  need(Array.isArray(r.faults) && r.faults.every(f => isNum(f.t) && typeof f.rule === 'string' && SEVERITIES.includes(f.severity) && (f.fact === undefined || FACT_RE.test(f.fact))), 'faults');
  need(typeof r.passed === 'boolean', 'passed');
  need(/^[0-9a-f]{8}$/.test(r.state_hash || ''), 'state_hash');
  return e;
}

const INSTRUCTIONS = ['follow_road', 'turn_left', 'turn_right', 'roundabout_exit', 'finish', 'straight', 'stop_here'];

/** Driving lesson (ADR-0014). Mirrors LessonLoader in SimCore: every zone a step names must exist on the
 *  track the lesson runs on, and the last step must be finish or stop_here. @returns {string[]} problems. */
function validateLesson(l, tracksById) {
  const e = [];
  const need = (c, m) => { if (!c) e.push(m); };
  if (!l || typeof l !== 'object') return ['lesson must be an object'];
  need(l.schema === 'drivesim.lesson/1', 'schema must be drivesim.lesson/1');
  need(/^lesson\.[a-z0-9]+(\.[a-z0-9]+)+$/.test(l.id || ''), 'bad lesson id');
  need(Number.isInteger(l.version) && l.version >= 1, 'version must be an integer >= 1');
  need(['area', 'general'].includes(l.kind), 'kind must be area or general');
  need(l.title && typeof l.title.sv === 'string' && typeof l.title.en === 'string', 'title needs sv and en');
  const track = tracksById && tracksById.get(l.track);
  need(!!track, `unknown track ${l.track}`);
  const zones = new Set(((track && track.map && track.map.zones) || []).map(z => z.id));
  const steps = Array.isArray(l.steps) ? l.steps : [];
  need(steps.length >= 1, 'a lesson needs at least one step');
  const ids = new Set();
  steps.forEach(s => {
    need(typeof s.id === 'string' && !ids.has(s.id), `step id missing or duplicate: ${s.id}`); ids.add(s.id);
    need(INSTRUCTIONS.includes(s.instruction), `step ${s.id}: unknown instruction ${s.instruction}`);
    if (s.instruction === 'roundabout_exit') need(Number.isInteger(s.exit) && s.exit >= 1, `step ${s.id}: exit must be an integer >= 1`);
    need(isNum(s.announce_m) && s.announce_m >= 0, `step ${s.id}: announce_m`);
    if (track) need(zones.has(s.target_zone), `step ${s.id}: unknown zone ${s.target_zone}`);
    if (track && s.announce_zone !== undefined) need(zones.has(s.announce_zone), `step ${s.id}: unknown announce zone ${s.announce_zone}`);
    (s.fail_zones || []).forEach(z => { if (track) need(zones.has(z), `step ${s.id}: unknown fail zone ${z}`); });
  });
  need(steps.length > 0 && ['finish', 'stop_here'].includes(steps[steps.length - 1].instruction), 'the last step must be finish or stop_here');
  steps.slice(0, -1).forEach(st => need(st.instruction !== 'stop_here', `step ${st.id}: stop_here ends the lesson, so it can only be the last step`));
  const p = l.penalties || {};
  need(['missed_step', 'minor', 'major', 'critical'].every(k => Number.isInteger(p[k]) && p[k] >= 0 && p[k] <= 100), 'penalties: whole numbers 0-100');
  need(l.pass && Number.isInteger(l.pass.min_score) && l.pass.min_score >= 0 && l.pass.min_score <= 100 && typeof l.pass.fail_on_critical === 'boolean', 'bad pass criteria');
  return e;
}

const LESSON_DIR = path.join(__dirname, '..', 'lessons');
const loadLessons = () => (fs.existsSync(LESSON_DIR) ? fs.readdirSync(LESSON_DIR) : []).filter(f => f.endsWith('.json')).sort().map(f => ({ file: f, lesson: JSON.parse(fs.readFileSync(path.join(LESSON_DIR, f), 'utf8')) }));

const TRACK_DIR = path.join(__dirname, '..', 'tracks');
const loadTracks = () => fs.readdirSync(TRACK_DIR).filter(f => f.endsWith('.json')).sort().map(f => ({ file: f, track: JSON.parse(fs.readFileSync(path.join(TRACK_DIR, f), 'utf8')) }));

module.exports = { SIGN_TYPES, validateTrack, validateRunReport, validateLesson, loadTracks, loadLessons, TRACK_DIR, LESSON_DIR, INSTRUCTIONS, FAMILIES, SEVERITIES, PREDICATES };
