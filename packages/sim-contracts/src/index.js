'use strict';
/* Contracts shared by the web side and the Unity/C# simulation (docs/design/02-3d-foundation.md).
 * The JSON Schemas in ../schema document the shape; this file enforces it plus the cross-references
 * (every rule/zone/lane exists, every referenced RuleFact exists in the catalog with confidence "high"). */
const fs = require('fs');
const path = require('path');

const FAMILIES = ['junction', 'roundabout', 'motorway', 'urban', 'rural', 'parking', 'conditions', 'special', 'vru', 'eco', 'risk'];
const SEVERITIES = ['minor', 'major', 'critical'];
const PREDICATES = ['max_speed', 'must_yield', 'min_following_time', 'must_stop', 'must_yield_pedestrian', 'must_stop_at_signal', 'keep_right'];
const SIGN_TYPES = ['b1', 'b2', 'c31', 'a30'];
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
    need(n.drive === undefined || n.drive === 'fixed' || n.drive === 'careful', `npc ${n.id}: drive must be fixed or careful`);
    need(n.follow_limits === undefined || (typeof n.follow_limits === 'boolean' && (!n.follow_limits || n.drive === 'careful')), `npc ${n.id}: follow_limits is a boolean and needs drive: careful`);
    if (n.stops !== undefined) {
      need(Array.isArray(n.stops) && n.drive === 'careful', `npc ${n.id}: only a careful NPC can stop at stops`);
      (Array.isArray(n.stops) ? n.stops : []).forEach(st => need(st && isPt(st.at) && isNum(st.wait_s) && st.wait_s > 0 && st.wait_s <= 60, `npc ${n.id}: a stop needs at and wait_s 0-60`));
    }
    need(n.length_m === undefined || (isNum(n.length_m) && n.length_m >= 3 && n.length_m <= 14), `npc ${n.id}: length_m must be 3-14`);
    // Denser traffic (2026-12-21): what it is (for the view only), coming back after it leaves, its own margin.
    need(n.kind === undefined || ['car', 'van', 'lorry', 'bus'].includes(n.kind), `npc ${n.id}: kind must be car, van, lorry or bus`);
    need(n.respawn_s === undefined || (isNum(n.respawn_s) && n.respawn_s >= 5 && n.respawn_s <= 600 && n.drive === 'careful'), `npc ${n.id}: respawn_s must be 5-600 and needs drive: careful`);
    need(n.vary_s === undefined || (isNum(n.vary_s) && n.vary_s >= 0 && n.vary_s <= 300 && n.respawn_s !== undefined), `npc ${n.id}: vary_s must be 0-300 and needs respawn_s`);
    need(n.start_s === undefined || (isNum(n.start_s) && n.start_s >= 0 && n.respawn_s !== undefined), `npc ${n.id}: start_s must not be negative and needs respawn_s`);
    need(n.follow_s === undefined || (isNum(n.follow_s) && n.follow_s >= 1 && n.follow_s <= 4 && n.drive === 'careful'), `npc ${n.id}: follow_s must be 1-4 and needs drive: careful`);
    need(n.accel === undefined || (isNum(n.accel) && n.accel >= 1 && n.accel <= 3.5 && n.drive === 'careful'), `npc ${n.id}: accel must be 1-3.5 and needs drive: careful`);
    // Free will (2026-12-22): other ways a respawning car may come back on - other NPCs' lanes that start where its own does.
    if (n.alt !== undefined) {
      const primary = new Set((t.npcs || []).map(q => q.lane)), own = lanes.get(n.lane);
      need(Array.isArray(n.alt) && n.respawn_s !== undefined && n.stops === undefined, `npc ${n.id}: alt is a list, needs respawn_s and no stops`);
      (Array.isArray(n.alt) ? n.alt : []).forEach(a => {
        const l = lanes.get(a);
        need(l && primary.has(a), `npc ${n.id}: alt ${a} is no NPC's lane`);
        need(l && own && Array.isArray(l.points) && Array.isArray(own.points) && Math.hypot(l.points[0][0] - own.points[0][0], l.points[0][1] - own.points[0][1]) <= 1, `npc ${n.id}: alt ${a} does not start where its lane does`);
      });
    }
    need(n.margin_kmh === undefined || (isNum(n.margin_kmh) && n.margin_kmh >= 0 && n.margin_kmh <= 10 && n.follow_limits === true), `npc ${n.id}: margin_kmh must be 0-10 and needs follow_limits`);
    // NPCs that turn (ADR-0014): where a careful NPC must let others go first.
    if (n.yield !== undefined) {
      need(Array.isArray(n.yield), `npc ${n.id}: yield must be a list`);
      need(n.drive === 'careful', `npc ${n.id}: only a careful NPC can yield`);
      (Array.isArray(n.yield) ? n.yield : []).forEach(y => {
        need(y && (y.to === 'ego' || lanes.has(y.to)), `npc ${n.id}: yields to unknown lane ${y && y.to}`);
        need(y && isPt(y.at), `npc ${n.id}: yield.at must be a point`);
        need(y && isNum(y.gap_s) && y.gap_s >= 1 && y.gap_s <= 15, `npc ${n.id}: yield gap_s must be 1-15`);
      });
    }
  });
  need(t.end && zones.has(t.end.zone) && isNum(t.end.timeout_s) && t.end.timeout_s > 0, 'end needs an existing zone and a timeout');

  need(Array.isArray(t.rules) && t.rules.length >= 1, 'at least one rule');
  const ruleIds = new Set();
  (t.rules || []).forEach(r => {
    // heading_deg (optional): which approach a must_yield / must_stop_at_signal rule belongs to.
    if (r.heading_deg !== undefined) {
      need(isNum(r.heading_deg), `rule ${r.id}: heading_deg must be a number`);
      need(r.type === 'must_yield' || r.type === 'must_stop_at_signal', `rule ${r.id}: heading_deg only applies to must_yield and must_stop_at_signal`);
      need(r.heading_tol_deg === undefined || (isNum(r.heading_tol_deg) && r.heading_tol_deg > 0 && r.heading_tol_deg <= 90), `rule ${r.id}: heading_tol_deg must be 1-90`);
    }
    need(typeof r.id === 'string' && !ruleIds.has(r.id), `rule id missing or duplicate: ${r.id}`); ruleIds.add(r.id);
    need(PREDICATES.includes(r.type), `rule ${r.id}: unknown predicate ${r.type}`);
    need(SEVERITIES.includes(r.severity), `rule ${r.id}: bad severity`);
    checkFact(r.fact, `rule ${r.id}`);
    if (r.type === 'max_speed') need(zones.has(r.zone) && isNum(r.kmh) && r.kmh > 0 && isNum(r.tolerance_kmh) && r.tolerance_kmh >= 0, `rule ${r.id}: max_speed needs zone, kmh, tolerance_kmh`);
    if (r.type === 'must_yield') need(zones.has(r.zone) && cps.has(r.conflict_point) && lanes.has(r.to_lane) && isNum(r.min_gap_s) && r.min_gap_s > 0, `rule ${r.id}: must_yield needs zone, conflict_point, to_lane, min_gap_s`);
    if (r.type === 'min_following_time') need(isNum(r.min_s) && r.min_s > 0, `rule ${r.id}: min_following_time needs min_s`);
    if (r.type === 'must_stop') need(zones.has(r.zone), `rule ${r.id}: must_stop needs an existing zone`);
    if (r.type === 'must_stop_at_signal') {
      need(zones.has(r.zone) && (m.signals || []).some(sg => sg.id === r.signal), `rule ${r.id}: must_stop_at_signal needs zone and an existing signal`);
      if (r.yellow_severity !== undefined) need(SEVERITIES.includes(r.yellow_severity), `rule ${r.id}: bad yellow_severity`);
    }
    if (r.type === 'keep_right') need((m.carriageways || []).some(cw => cw.centre_line && cw.centre_line !== 'none'), `rule ${r.id}: keep_right needs a carriageway with a centre line`);
    if (r.type === 'must_yield_pedestrian') {
      need(zones.has(r.zone) && zones.has(r.walk_zone), `rule ${r.id}: must_yield_pedestrian needs zone and walk_zone`);
      need((m.crossings || []).length > 0, `rule ${r.id}: a pedestrian rule needs a crossing drawn on the map`);
    }
  });

  // Pedestrians and crossings (ADR-0014). Mirrors TrackLoader: a timetable walker, and the zebra that makes the
  // pedestrian rule fair to judge - it has to be visible.
  // walk_loops (optional): a closed way along the pavement round a block. People on one never cross a road.
  const loopLen = new Map();
  (m.walk_loops || []).forEach(l => {
    need(typeof l.id === 'string' && !loopLen.has(l.id), `walk_loop id missing or duplicate: ${l.id}`);
    const okPts = Array.isArray(l.points) && l.points.length >= 3 && l.points.every(isPt);
    need(okPts, `walk_loop ${l.id}: needs at least three points`);
    const len = okPts ? l.points.reduce((s, q, i) => { const r = l.points[(i + 1) % l.points.length]; return s + Math.hypot(r[0] - q[0], r[1] - q[1]); }, 0) : 0;
    if (okPts) need(len >= 20, `walk_loop ${l.id}: shorter than 20 m`);
    loopLen.set(l.id, len);
  });
  const pedIds = new Set();
  (m.pedestrians || []).forEach(p => {
    need(typeof p.id === 'string' && !pedIds.has(p.id), `pedestrian id missing or duplicate: ${p.id}`); pedIds.add(p.id);
    if (p.loop !== undefined) {   // walks round a block instead of along a path
      need(loopLen.has(p.loop), `pedestrian ${p.id}: no such walk_loop`);
      need(p.path === undefined, `pedestrian ${p.id}: a loop or a path, not both`);
      need(isNum(p.speed_kmh) && p.speed_kmh > 0 && p.speed_kmh <= 15, `pedestrian ${p.id}: speed_kmh must be in (0, 15]`);
      need(p.vary === undefined || typeof p.vary === 'boolean', `pedestrian ${p.id}: vary is a boolean`);
      need(p.start_m === undefined || isNum(p.start_m), `pedestrian ${p.id}: start_m is a number of metres`);
      need(p.side_m === undefined || (isNum(p.side_m) && Math.abs(p.side_m) <= 0.5), `pedestrian ${p.id}: side_m must be within 0.5 m`);
      need(p.group === undefined || typeof p.group === 'string', `pedestrian ${p.id}: group is a name`);
      need(p.pause === undefined || (Array.isArray(p.pause) && p.pause.length === 2 && p.pause.every(isNum) && p.pause[0] >= 0 && p.pause[0] <= (loopLen.get(p.loop) || 0) && p.pause[1] >= 0),
        `pedestrian ${p.id}: pause is [metres along the loop, seconds]`);
      return;
    }
    const okPath = Array.isArray(p.path) && p.path.length === 2 && p.path.every(isPt);
    need(okPath, `pedestrian ${p.id}: path needs two points`);
    need(isNum(p.speed_kmh) && p.speed_kmh > 0 && p.speed_kmh <= 15, `pedestrian ${p.id}: speed_kmh must be in (0, 15]`);
    need(isNum(p.spawn_t) && p.spawn_t >= 0, `pedestrian ${p.id}: spawn_t must be >= 0`);
    need(p.vary === undefined || typeof p.vary === 'boolean', `pedestrian ${p.id}: vary is a boolean`);
    if (okPath && isNum(p.speed_kmh) && p.speed_kmh > 0) {
      const len = Math.hypot(p.path[1][0] - p.path[0][0], p.path[1][1] - p.path[0][1]);
      need(len >= 1, `pedestrian ${p.id}: path shorter than 1 m`);
      need(isNum(p.period_s) && p.period_s >= len / (p.speed_kmh / 3.6) + 1, `pedestrian ${p.id}: period_s must leave at least 1 s after the walk`);
    }
    // roam (optional): how far along the pavement they may wander from either kerb, one offset each way.
    if (p.roam !== undefined) need(Array.isArray(p.roam) && p.roam.length === 2 && p.roam.every(q => isPt(q) && Math.hypot(q[0], q[1]) <= 40) && p.vary === true && Array.isArray(p.strolls),
      `pedestrian ${p.id}: roam is two offsets within 40 m and needs vary and strolls`);
    // strolls (optional): per end, a point on the pavement they stroll to while waiting, so nobody stands at a zebra
    // for half a minute looking as if about to cross. Mirrors TrackLoader: two entries, each null or within 40 m.
    if (p.strolls !== undefined && p.strolls !== null) {
      const ok = Array.isArray(p.strolls) && p.strolls.length === 2 && p.strolls.every(q => q === null || isPt(q));
      need(ok, `pedestrian ${p.id}: strolls needs two entries, one per end (null for none)`);
      if (ok && okPath) p.strolls.forEach((q, k) => {
        if (q !== null) need(Math.hypot(q[0] - p.path[k][0], q[1] - p.path[k][1]) <= 40, `pedestrian ${p.id}: strolls[${k}] must be within 40 m of path[${k}]`);
      });
    }
  });
  // Traffic signals (VMF 3 kap.): a fixed cycle in the legal order. Mirrors TrackLoader's ranges.
  const sigIds = new Set();
  (m.signals || []).forEach(sg => {
    need(typeof sg.id === 'string' && !sigIds.has(sg.id), `signal id missing or duplicate: ${sg.id}`); sigIds.add(sg.id);
    need(isPt(sg.pos) && isNum(sg.facing_deg), `signal ${sg.id}: needs pos and facing_deg`);
    need(Array.isArray(sg.stop_line) && sg.stop_line.length === 2 && sg.stop_line.every(isPt), `signal ${sg.id}: stop_line needs two points`);
    const p = sg.phases || {};
    need(isNum(p.red_s) && p.red_s >= 5 && isNum(p.green_s) && p.green_s >= 5 && isNum(p.yellow_s) && p.yellow_s >= 3 && p.yellow_s <= 6
      && isNum(p.red_yellow_s) && p.red_yellow_s >= 1 && p.red_yellow_s <= 3 && (p.offset_s === undefined || isNum(p.offset_s)),
      `signal ${sg.id}: phases out of range (red, green >= 5 s; yellow 3-6 s; red+yellow 1-3 s)`);
  });
  // Carriageways (ADR-0014, two-way streets): the road surface as drawn, with the marking down the middle.
  const cwIds = new Set();
  (m.carriageways || []).forEach(cw => {
    need(typeof cw.id === 'string' && !cwIds.has(cw.id), `carriageway id missing or duplicate: ${cw.id}`); cwIds.add(cw.id);
    if (cw.ring !== undefined) {
      // a roundabout's ring road (driven counter-clockwise)
      need(cw.ring && isPt(cw.ring.center) && isNum(cw.ring.radius) && cw.ring.radius >= 6 && cw.ring.radius <= 40, `carriageway ${cw.id}: ring needs a center and a radius of 6-40 m`);
    } else need(Array.isArray(cw.points) && cw.points.length >= 2 && cw.points.every(isPt), `carriageway ${cw.id}: needs at least 2 points`);
    need(isNum(cw.width) && cw.width >= 5 && cw.width <= 12, `carriageway ${cw.id}: width must be 5-12 m`);
    need(['dashed', 'solid', 'none'].includes(cw.centre_line), `carriageway ${cw.id}: centre_line must be dashed, solid or none`);
    need(cw.rural === undefined || typeof cw.rural === 'boolean', `carriageway ${cw.id}: rural must be true or false`);
  });
  // Speed bumps: no rule is scored on them (the catalogue has no fact); they slow careful NPCs and shake the car.
  const bumpIds = new Set();
  (m.bumps || []).forEach(bp => {
    need(typeof bp.id === 'string' && !bumpIds.has(bp.id), `bump id missing or duplicate: ${bp.id}`); bumpIds.add(bp.id);
    need(isPt(bp.at) && isNum(bp.heading_deg), `bump ${bp.id}: needs at and heading_deg`);
    need(isNum(bp.width) && bp.width >= 2 && bp.width <= 12, `bump ${bp.id}: width must be 2-12 m`);
  });
  const xwIds = new Set();
  (m.crossings || []).forEach(x => {
    need(typeof x.id === 'string' && !xwIds.has(x.id), `crossing id missing or duplicate: ${x.id}`); xwIds.add(x.id);
    need(isPt(x.a) && isPt(x.b) && isNum(x.width) && x.width >= 2 && x.width <= 8, `crossing ${x.id}: needs a, b and width 2-8 m`);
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
    // A warning sign may carry a T2 distance plate: the real metres to what it warns of (mirrors TrackLoader).
    if (sg.distance_m !== undefined) {
      need(sg.type === 'a30', `sign ${sg.id}: only a warning sign carries a distance plate`);
      need(isNum(sg.distance_m) && sg.distance_m > 0, `sign ${sg.id}: distance_m must be > 0`);
    }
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

// ---- details (ADR-0014): decoration another lane - Kirill's friend's Gemini - can author for a track.
// Pure looks: nothing here can reach the simulation, the rules or the score, and the checks below keep it off the
// road, away from signs and free of text that could pass for a traffic sign. See docs/agents/briefs/unity-details.md.
const DETAIL_TYPES = ['bench', 'picnic_table', 'bin', 'bollard', 'planter', 'flowerbed', 'bike_rack', 'bus_shelter',
  'kiosk', 'fountain', 'flagpole', 'mailbox', 'tree', 'hedge', 'fence', 'shop_sign'];
const SEGMENT_TYPES = ['hedge', 'fence'];
// Footprint radius in metres at scale 1, used to keep a prop's whole footprint off the road.
const DETAIL_RADIUS = { bench: 1.0, picnic_table: 1.2, bin: 0.4, bollard: 0.2, planter: 0.7, flowerbed: 1.5, bike_rack: 1.2,
  bus_shelter: 2.0, kiosk: 1.8, fountain: 2.0, flagpole: 0.3, mailbox: 0.3, tree: 1.6, hedge: 0.5, fence: 0.15, shop_sign: 0.6 };
const ROAD_HALF_WIDTH = 3.5;      // TrackView.LaneWidth / 2: where the drawn road ends
const MAX_DETAILS = 800;
// Shop-sign text: plain words. Nothing that reads like a traffic sign or a speed.
const SIGN_TEXT_RE = /^[A-Za-zÅÄÖåäöÉéÜü0-9 &'.,!-]{1,24}$/;
const LOOKS_LIKE_TRAFFIC = /stop|stanna|km\/h|väj|vaj|förbud|forbud|parkering|enkelriktat|huvudled|^[0-9 ]+$/i;

function roadDistance(track, p) {
  let best = Infinity;
  const seg = (a, b) => {
    const abx = b[0] - a[0], aby = b[1] - a[1], L2 = abx * abx + aby * aby;
    const t = L2 > 1e-12 ? Math.max(0, Math.min(1, ((p[0] - a[0]) * abx + (p[1] - a[1]) * aby) / L2)) : 0;
    best = Math.min(best, Math.hypot(a[0] + abx * t - p[0], a[1] + aby * t - p[1]));
  };
  for (const l of (track.map && track.map.lanes) || []) {
    if (l.ring) best = Math.min(best, Math.abs(Math.hypot(p[0] - l.ring.center[0], p[1] - l.ring.center[1]) - l.ring.radius));
    else for (let i = 1; i < l.points.length; i++) seg(l.points[i - 1], l.points[i]);
  }
  return best;
}

/** @returns {string[]} problems. `tracksById` = Map track id → track. */
function validateDetails(d, tracksById) {
  const e = [];
  const need = (c, m) => { if (!c) e.push(m); };
  if (!d || typeof d !== 'object') return ['details must be an object'];
  need(d.schema === 'drivesim.details/1', 'schema must be drivesim.details/1');
  const track = tracksById && tracksById.get(d.track);
  need(!!track, `unknown track ${d.track}`);
  need(typeof d.author === 'string' && d.author.length > 0 && d.author.length <= 80, 'author: who made this, 1-80 characters');
  need(Array.isArray(d.props), 'props must be an array');
  const props = Array.isArray(d.props) ? d.props : [];
  need(props.length <= MAX_DETAILS, `at most ${MAX_DETAILS} props (keeps the town light on a phone)`);
  if (!track) return e;
  // Traffic signals count as signs here: they must stay in plain view too.
  const signs = [...((track.map && track.map.signs) || []), ...((track.map && track.map.signals) || [])];
  props.forEach((pr, i) => {
    const at = `prop ${i}${pr && pr.type ? ' (' + pr.type + ')' : ''}`;
    if (!pr || typeof pr !== 'object') { e.push(`${at}: must be an object`); return; }
    const allowed = new Set(['type', 'pos', 'to', 'facing_deg', 'scale', 'color', 'text', 'note']);
    Object.keys(pr).forEach(k => need(allowed.has(k), `${at}: unknown field ${k}`));
    need(DETAIL_TYPES.includes(pr.type), `${at}: unknown type (allowed: ${DETAIL_TYPES.join(', ')})`);
    need(isPt(pr.pos), `${at}: pos must be [x, y]`);
    const segment = SEGMENT_TYPES.includes(pr.type);
    need(segment ? isPt(pr.to) : pr.to === undefined, segment ? `${at}: a ${pr.type} needs to: [x, y]` : `${at}: only hedge and fence have to`);
    if (pr.facing_deg !== undefined) need(isNum(pr.facing_deg) && Math.abs(pr.facing_deg) <= 360, `${at}: facing_deg -360..360`);
    if (pr.scale !== undefined) need(isNum(pr.scale) && pr.scale >= 0.5 && pr.scale <= 2, `${at}: scale 0.5..2`);
    if (pr.color !== undefined) need(/^#[0-9a-fA-F]{6}$/.test(pr.color), `${at}: color must be #rrggbb`);
    if (pr.note !== undefined) need(typeof pr.note === 'string' && pr.note.length <= 120, `${at}: note up to 120 characters`);
    if (pr.type === 'shop_sign') {
      need(typeof pr.text === 'string' && SIGN_TEXT_RE.test(pr.text), `${at}: text 1-24 plain characters`);
      need(typeof pr.text !== 'string' || !LOOKS_LIKE_TRAFFIC.test(pr.text), `${at}: text must not read like a traffic sign or a speed`);
    } else need(pr.text === undefined, `${at}: only shop_sign has text`);
    if (!isPt(pr.pos) || (segment && !isPt(pr.to))) return;
    const r = (DETAIL_RADIUS[pr.type] || 1) * (pr.scale || 1);
    const pts = [pr.pos];
    if (segment) {
      const L = Math.hypot(pr.to[0] - pr.pos[0], pr.to[1] - pr.pos[1]);
      need(L >= 0.5 && L <= 60, `${at}: length 0.5-60 m`);
      const n = Math.max(1, Math.ceil(L / 0.5));
      for (let k = 1; k <= n; k++) pts.push([pr.pos[0] + (pr.to[0] - pr.pos[0]) * k / n, pr.pos[1] + (pr.to[1] - pr.pos[1]) * k / n]);
    }
    const onRoad = pts.some(p => roadDistance(track, p) < ROAD_HALF_WIDTH + 0.3 + r);
    need(!onRoad, `${at}: on or too close to the road (keep ${(ROAD_HALF_WIDTH + 0.3 + r).toFixed(1)} m from a lane centreline)`);
    const nearSign = signs.find(sg => pts.some(p => Math.hypot(p[0] - sg.pos[0], p[1] - sg.pos[1]) < 2.5 + r));
    need(!nearSign, `${at}: too close to sign ${nearSign && nearSign.id} - a traffic sign must stay in plain view`);
    // Only people who walk over a road need their way to the crossing kept clear; pavement strollers walk round.
    const peds = ((track.map && track.map.pedestrians) || []).filter(pd => Array.isArray(pd.path) && pd.path.length === 2 &&
      [0, 0.25, 0.5, 0.75, 1].some(f => roadDistance(track, [pd.path[0][0] + (pd.path[1][0] - pd.path[0][0]) * f, pd.path[0][1] + (pd.path[1][1] - pd.path[0][1]) * f]) < ROAD_HALF_WIDTH));
    const onWalk = peds.find(pd => pts.some(p => {
      const [a, b] = pd.path, abx = b[0] - a[0], aby = b[1] - a[1], L2 = abx * abx + aby * aby;
      const tt = Math.max(0, Math.min(1, ((p[0] - a[0]) * abx + (p[1] - a[1]) * aby) / L2));
      return Math.hypot(a[0] + abx * tt - p[0], a[1] + aby * tt - p[1]) < 1.5 + r;
    }));
    need(!onWalk, `${at}: in the way of pedestrian ${onWalk && onWalk.id} - people walk to the crossing there`);
    const ego = track.ego && track.ego.pos;
    if (ego) need(Math.hypot(pr.pos[0] - ego[0], pr.pos[1] - ego[1]) >= 6, `${at}: too close to where the learner's car starts`);
  });
  return e;
}

const DETAILS_DIR = path.join(__dirname, '..', 'details');
const loadDetails = () => (fs.existsSync(DETAILS_DIR) ? fs.readdirSync(DETAILS_DIR) : []).filter(f => f.endsWith('.json')).sort().map(f => ({ file: f, details: JSON.parse(fs.readFileSync(path.join(DETAILS_DIR, f), 'utf8')) }));

const TRACK_DIR = path.join(__dirname, '..', 'tracks');
const loadTracks = () => fs.readdirSync(TRACK_DIR).filter(f => f.endsWith('.json')).sort().map(f => ({ file: f, track: JSON.parse(fs.readFileSync(path.join(TRACK_DIR, f), 'utf8')) }));

/* ---- guided driving scenarios (ADR-0016): stops on the roadmap, opened by a passed level. */
const SCENARIO_FILE = path.join(__dirname, '..', 'scenarios', 'scenarios.json');
const loadScenarios = () => JSON.parse(fs.readFileSync(SCENARIO_FILE, 'utf8'));
const SCENARIO_STATUSES = ['ready', 'planned'];

/** Facts a track actually enforces: cited by a rule or a sign (a learning goal alone is not enforcement). */
function enforcedFacts(t) {
  const out = new Set();
  (t.rules || []).forEach(r => { if (r.fact) out.add(r.fact); });
  ((t.map && t.map.signs) || []).forEach(s => { if (s.fact) out.add(s.fact); });
  return out;
}

/** @param doc     scenarios.json
 *  @param facts   Map id -> RuleFact (catalog)
 *  @param tracks  Map file name -> track
 *  @param areas   the theory areas (packages/core blueprint AREAS)
 *  @returns {string[]} problems (empty = valid) */
function validateScenarios(doc, facts, tracks, areas) {
  const e = [];
  const need = (c, m) => { if (!c) e.push(m); };
  if (!doc || typeof doc !== 'object') return ['scenarios must be an object'];
  need(doc.schema === 'drivesim.scenarios/1', 'schema must be drivesim.scenarios/1');
  if (!Array.isArray(doc.scenarios)) return e.concat('scenarios must be an array');
  const ids = new Set();
  doc.scenarios.forEach((s, i) => {
    const w = `scenario ${s && s.id ? s.id : '#' + i}`;
    if (!s || typeof s !== 'object') { e.push(w + ': must be an object'); return; }
    need(areas.includes(s.area), `${w}: unknown area ${s.area}`);
    need(new RegExp('^sc\\.' + s.area + '\\.[a-z0-9-]+$').test(s.id || ''), `${w}: id must be sc.<area>.<name>`);
    need(!ids.has(s.id), `${w}: duplicate id`); ids.add(s.id);
    need(s.after === undefined || new RegExp('^rm\\.' + s.area + '\\.(l\\d{2}|exam)$').test(s.after), `${w}: after must be a roadmap level of its own area`);
    need(SCENARIO_STATUSES.includes(s.status), `${w}: status must be ready or planned`);
    ['title', 'goal'].forEach(k => need(s[k] && typeof s[k].sv === 'string' && s[k].sv.trim() && typeof s[k].en === 'string' && s[k].en.trim(), `${w}: ${k} needs sv and en`));
    need(Array.isArray(s.facts) && s.facts.length >= 1, `${w}: needs at least one fact`);
    (s.facts || []).forEach(id => {
      need(FACT_RE.test(id || ''), `${w}: bad fact id ${id}`);
      need((id || '').split('.')[1] === s.area, `${w}: fact ${id} is not from area ${s.area}`);
      const f = facts && facts.get(id);
      need(!!f, `${w}: unknown fact ${id}`);
      if (f) need(f.confidence === 'high', `${w}: fact ${id} is not high-confidence`);
    });
    // Teaching thresholds (K3) carry a note saying they are a teaching choice, never a legal limit.
    (s.thresholds || []).forEach((t, k) => need(t && typeof t.note === 'string' && t.note.trim().length >= 10, `${w}: threshold ${k} needs a note saying it is a teaching choice`));
    // How the drive looks and what it judges besides the track's rules (SimCore Scenarios.cs, Sight.cs).
    need(s.weather === undefined || ['clear', 'rain', 'fog'].includes(s.weather), `${w}: weather must be clear, rain or fog`);
    need(s.time === undefined || ['day', 'evening'].includes(s.time), `${w}: time must be day or evening`);
    if (s.sight !== undefined) {
      need(s.sight && isNum(s.sight.visibility_m) && s.sight.visibility_m > 0, `${w}: sight needs visibility_m above 0`);
      need(s.sight && (s.facts || []).includes(s.sight.fact), `${w}: the rule sight is judged by must be one of the scenario's facts`);
      need(s.sight && typeof s.sight.note === 'string' && s.sight.note.trim().length >= 10, `${w}: sight needs a note saying the distance is a teaching choice`);
    }
    const dc = s.dark_crossings;
    if (dc !== undefined) {
      need(dc && isNum(dc.seen_m) && dc.seen_m > 0 && Number.isInteger(dc.min) && dc.min >= 1, `${w}: dark_crossings needs seen_m above 0 and min of at least 1`);
      need(dc && (s.facts || []).includes(dc.fact) && (s.facts || []).includes(dc.source), `${w}: dark_crossings needs its rule and the source of its distance among the scenario's facts`);
      need(dc && typeof dc.note === 'string' && dc.note.trim().length >= 10, `${w}: dark_crossings needs a note`);
      need(s.time === 'evening', `${w}: dark_crossings only make sense in the evening`);
    }
    const im = s.impaired;
    if (im !== undefined) {
      need(im && isNum(im.delay_s) && im.delay_s > 0 && im.delay_s <= 2 && isNum(im.blur) && im.blur >= 0 && im.blur <= 1 && Number.isInteger(im.stops) && im.stops >= 2, `${w}: impaired needs 0 < delay_s <= 2, blur 0-1 and at least 2 stops`);
      need(im && typeof im.note === 'string' && im.note.trim().length >= 10, `${w}: impaired needs a note saying the delay and blur are a teaching choice`);
      need(s.min_decisions === undefined && s.pass === undefined && s.points === undefined, `${w}: an impaired drive has no route to pass and no points`);
    }
    if (s.fast_road !== undefined) need(s.fast_road && isNum(s.fast_road.kmh) && s.fast_road.kmh > 0 && isNum(s.fast_road.min_m) && s.fast_road.min_m > 0, `${w}: fast_road needs kmh and min_m above 0`);
    if (s.status === 'ready') {
      const t = tracks.get(s.track);
      need(!!t, `${w}: ready but its track ${s.track} does not exist`);
      if (!im) need(Number.isInteger(s.min_decisions) && Number.isInteger(s.max_decisions) && s.min_decisions >= 1 && s.max_decisions >= s.min_decisions, `${w}: needs 1 <= min_decisions <= max_decisions`);
      if (t) {
        need(!!(t.map && t.map.network), `${w}: its track has no road network to plan a lesson on`);
        if (s.start !== undefined) need(!!(s.start && isNum(s.start.at_m) && s.start.at_m >= 0 && t.map && t.map.network && t.map.network.roads.some(r => r.id === s.start.road)), `${w}: start must be a road of its track and at_m from 0`);
        const enforced = enforcedFacts(t);
        if (s.sight) enforced.add(s.sight.fact);
        if (dc) { enforced.add(dc.fact); enforced.add(dc.source); }
        // An impaired drive judges nothing: it states its facts on the end screen (ImpairedDrive.Compare).
        if (!im) (s.facts || []).forEach(id => need(enforced.has(id), `${w}: ready, but its track does not enforce ${id}`));
      }
    } else if (s.track !== undefined) {
      need(tracks.has(s.track), `${w}: its track ${s.track} does not exist`);
    }
  });
  return e;
}

module.exports = { SCENARIO_FILE, loadScenarios, validateScenarios, enforcedFacts, SIGN_TYPES, DETAIL_TYPES, validateDetails, loadDetails, DETAILS_DIR, roadDistance, validateTrack, validateRunReport, validateLesson, loadTracks, loadLessons, TRACK_DIR, LESSON_DIR, INSTRUCTIONS, FAMILIES, SEVERITIES, PREDICATES };
