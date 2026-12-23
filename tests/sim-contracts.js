/* 3D contracts: track + run-report shape, catalog links, and the fixtures the C# simulation must reproduce.
 * Run: node tests/sim-contracts.js */
'use strict';
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const S = require('../packages/sim-contracts/src/index.js');
const C = require('../packages/rule-catalog/src/index.js');
const { rng } = require('../packages/core/src/rng.js');

let n = 0;
const ok = (c, m) => { assert.ok(c, m); n++; };

const cat = C.load();
const list = Array.isArray(cat) ? cat : (cat.facts || Object.values(cat).flat());
const facts = new Map(list.map(f => [f.id, f]));

// ---- tracks
const tracks = S.loadTracks();
ok(tracks.length >= 1, 'at least one sample track');
const ids = new Set();
for (const { file, track } of tracks) {
  const errs = S.validateTrack(track, facts);
  ok(errs.length === 0, `${file}:\n  ` + errs.join('\n  '));
  ok(file === track.id + '.json', `${file} is named after its id`);
  ok(!ids.has(track.id), 'unique track ids'); ids.add(track.id);
}

// the validator really rejects broken tracks
const good = JSON.parse(JSON.stringify(tracks.find(x => x.track.id === 'track.roundabout.yield.001').track));   // the hand-made sample, not whichever sorts first
const bad = (mut, why) => { const t = JSON.parse(JSON.stringify(good)); mut(t); ok(S.validateTrack(t, facts).length > 0, 'rejects: ' + why); };
bad(t => { t.learning_goals = ['rf.trafikregler.nope.nope']; }, 'unknown fact');
bad(t => { t.rules[0].zone = 'nowhere'; }, 'rule with unknown zone');
bad(t => { t.rules[1].to_lane = 'nowhere'; }, 'must_yield with unknown lane');
bad(t => { t.rules[0].type = 'teleport'; }, 'unknown predicate');
bad(t => { t.rules[0].severity = 'fatal'; }, 'bad severity');
bad(t => { t.scoring.weights.eco = 0.5; }, 'weights not summing to 1');
bad(t => { t.npcs[0].lane = 'nowhere'; }, 'npc on unknown lane');
bad(t => { t.end.zone = 'nowhere'; }, 'end zone missing');
bad(t => { t.conditions.friction = 0; }, 'zero friction');
bad(t => { t.map.lanes.push({ id: 'approach', points: [[0, 0], [1, 1]], speed_limit_kmh: 30 }); }, 'duplicate lane');
bad(t => { t.pass.min_score = 101; }, 'min_score out of range');
const netTrack = tracks.find(x => x.track.id === 'track.roundabout.threeexits.001');   // hand-made: its first junction is a roundabout with numbered exits
ok(!!netTrack, 'at least one track has a junction with a real choice');
const badN = (mut, why) => { const t = JSON.parse(JSON.stringify(netTrack.track)); mut(t.map.network); ok(S.validateTrack(t, facts).length > 0, 'rejects network: ' + why); };
badN(n => { n.roads[1].lane = 'nowhere'; }, 'road on an unknown lane');
badN(n => { n.junctions[0].moves[0].to = 'nowhere'; }, 'move to an unknown road');
badN(n => { n.junctions[0].moves[0].zone = 'nowhere'; }, 'move proven by an unknown zone');
badN(n => { n.junctions[0].moves[1].exit = n.junctions[0].moves[0].exit; }, 'two moves announced the same way');
badN(n => { n.junctions[0].kind = 'junction'; }, 'numbered exits on a plain junction');
badN(n => { n.start_road = 'nowhere'; }, 'unknown start road');
const signTrack = tracks.find(x => x.track.id === 'track.town.block.001');   // hand-made: signs, crossings, people and a signal
ok(!!signTrack, 'at least one track has signs');
const badS = (mut, why) => { const t = JSON.parse(JSON.stringify(signTrack.track)); mut(t); ok(S.validateTrack(t, facts).length > 0, 'rejects: ' + why); };
badS(t => { t.map.signs[0].type = 'b99'; }, 'unknown sign type');
badS(t => { delete t.map.signs[0].fact; }, 'a sign with no source');
badS(t => { t.map.signs[0].fact = 'rf.trafikregler.nope.nope'; }, 'a sign citing an unknown fact');
badS(t => { t.map.signs[0].line = [[0, 0]]; }, 'a one-point line');
// pedestrian crossings
ok((signTrack.track.map.crossings || []).length >= 1 && (signTrack.track.map.pedestrians || []).length >= 1, 'the town has a crossing and someone walking over it');
badS(t => { t.rules.find(r => r.type === 'must_yield_pedestrian').walk_zone = 'nowhere'; }, 'a pedestrian rule with an unknown walk zone');
badS(t => { delete t.map.crossings; }, 'a pedestrian rule with no crossing drawn');
badS(t => { t.map.pedestrians[0].period_s = 2; }, 'a pedestrian period shorter than the walk');
badS(t => { t.map.pedestrians[0].speed_kmh = 40; }, 'a pedestrian at 40 km/h');
badS(t => { t.map.pedestrians[0].path = [[0, 0]]; }, 'a pedestrian path with one point');
badS(t => { t.map.crossings[0].width = 12; }, 'a 12 m wide crossing');
// traffic signals
ok((signTrack.track.map.signals || []).length >= 1, 'the town has a traffic signal');
badS(t => { t.map.signals[0].phases.yellow_s = 2; }, 'a yellow too short to stop for');
badS(t => { t.map.signals[0].phases.red_yellow_s = 5; }, 'red+yellow longer than 3 s');
badS(t => { t.map.signals[0].stop_line = [[0, 0]]; }, 'a signal without a stop line');
badS(t => { t.rules.find(r => r.type === 'must_stop_at_signal').signal = 'nope'; }, 'a signal rule pointing at no signal');
badS(t => { t.rules.find(r => r.type === 'must_stop_at_signal').yellow_severity = 'huge'; }, 'a bad yellow severity');
const c31 = t => t.map.signs.find(s => s.type === 'c31');
ok(!!c31(signTrack.track), 'the sign track has a speed-limit sign');
badS(t => { delete c31(t).rule; }, 'a c31 sign with no rule');
badS(t => { c31(t).rule = 'yield_a_right'; }, 'a c31 sign pointing at a non-speed rule');
badS(t => { c31(t).rule = 'nope'; }, 'a c31 sign pointing at a rule that does not exist');
badS(t => { t.rules.find(r => r.id === c31(t).rule).fact = 'rf.trafikregler.hastighetsgranser.tattbebyggt'; }, 'a c31 sign whose rule cites another fact');
badS(t => { t.map.signs.find(s => s.type === 'b1').rule = 'speed_e2'; }, 'a b1 sign naming a rule');
badS(t => { t.map.signs.find(s => s.type === 'b1').distance_m = 250; }, 'a distance plate under a b1 sign');
// the country road warns of each roundabout ahead with A30 and a T2 plate (Kirill, 2026-12-15)
{
  const hs = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'packages/sim-contracts/tracks/track.town.helastan.001.json'), 'utf8'));
  const a30 = hs.map.signs.filter(s => s.type === 'a30');
  ok(a30.length === 8 && a30.every(s => s.distance_m >= 150 && s.fact === 'rf.trafikregler.vagmarken.a30-cirkulationsplats'),
    'Hela stan: every country-road approach to a corner roundabout has an A30 with a distance plate (' + a30.length + ')');
}
badS(t => { const s = t.map.signs.find(x => x.type === 'b1'); s.type = 'a30'; delete s.line; s.distance_m = 0; s.fact = 'rf.trafikregler.vagmarken.a30-cirkulationsplats'; }, 'an a30 sign with a 0 m plate');
// two-way streets: carriageways and keep_right
const twoWay = tracks.find(x => x.track.id === 'track.town.storgatan.001');   // the generated town with roundabouts and bumps
ok(!!twoWay && twoWay.track.rules.some(r => r.type === 'keep_right'), 'a two-way town judges keeping right');
ok(twoWay.track.rules.filter(r => r.type === 'keep_right').every(r => r.fact === 'rf.trafikregler.korfalt.hoger'), 'keep_right cites TrF 3 kap. 7 §');
const badW = (mut, why) => { const t = JSON.parse(JSON.stringify(twoWay.track)); mut(t); ok(S.validateTrack(t, facts).length > 0, 'rejects: ' + why); };
badW(t => { t.map.carriageways[0].width = 3; }, 'a 3 m wide two-way street');
badW(t => { t.map.carriageways[0].centre_line = 'wavy'; }, 'an unknown centre line');
badW(t => { t.map.carriageways[0].points = [[0, 0]]; }, 'a one-point carriageway');
badW(t => { t.map.carriageways[1].id = t.map.carriageways[0].id; }, 'two carriageways with one id');
badW(t => { delete t.map.carriageways; }, 'keep_right with no road to keep right on');
badW(t => { t.map.carriageways.forEach(c => { c.centre_line = 'none'; }); }, 'keep_right on roads with no middle');
// NPCs that turn and yield
const turner = t => t.npcs.find(n => Array.isArray(n.yield));
ok(!!turner(twoWay.track), 'a two-way town has a car that turns left and yields');
badW(t => { turner(t).yield[0].to = 'nowhere'; }, 'an NPC yielding to an unknown lane');
badW(t => { turner(t).yield[0].gap_s = 0; }, 'an NPC yield gap of 0 s');
badW(t => { turner(t).yield[0].at = [1]; }, 'an NPC yield point that is not a point');
badW(t => { turner(t).drive = 'fixed'; }, 'a fixed-time NPC that is meant to yield');
const headed = t => t.rules.find(r => r.heading_deg !== undefined);
ok(!!headed(twoWay.track), 'the grid town gives junction rules a heading (which approach they belong to)');
badW(t => { headed(t).heading_tol_deg = 120; }, 'a 120° heading window');
badW(t => { const r = t.rules.find(q => q.type === 'max_speed'); r.heading_deg = 0; }, 'a heading on a speed limit');
// the bigger town: roundabouts (ring carriageways), speed bumps, a bus with stops
ok(twoWay.track.map.carriageways.some(c => c.ring) && (twoWay.track.map.bumps || []).length > 0, 'the town has roundabouts and speed bumps');
ok(twoWay.track.npcs.some(n => n.length_m > 6 && Array.isArray(n.stops) && n.stops.length > 0), 'a bus runs and stops at its stops');
badW(t => { t.map.carriageways.find(c => c.ring).ring.radius = 3; }, 'a roundabout with a 3 m ring');
badW(t => { t.map.bumps[0].width = 30; }, 'a 30 m wide speed bump');
badW(t => { t.map.bumps.push(Object.assign({}, t.map.bumps[0])); }, 'two bumps with one id');
badW(t => { t.npcs.find(n => n.stops).stops[0].wait_s = 0; }, 'a bus stop with no waiting');
badW(t => { t.npcs.find(n => n.stops).length_m = 40; }, 'a 40 m long vehicle');
badW(t => { const n = t.npcs.find(q => !q.stops); n.stops = [{ at: [0, 0], wait_s: 5 }]; n.drive = 'fixed'; delete n.yield; }, 'a fixed-time NPC with stops');
// denser traffic: vehicle kinds, respawning, per-driver margin under the limit
const hela = tracks.find(x => x.track.id === 'track.town.helastan.001');
ok(hela && ['van', 'lorry', 'bus'].every(k => hela.track.npcs.some(n => n.kind === k)), 'hela stan has vans, lorries and buses as well as cars');
ok(hela && hela.track.npcs.filter(n => n.respawn_s).length > 0.9 * hela.track.npcs.length, 'hela stan: nearly every road user comes back after leaving town');
badW(t => { t.npcs[0].kind = 'tank'; }, 'an NPC kind that is not car, van, lorry or bus');
badW(t => { const n = t.npcs.find(q => q.drive === 'careful'); n.respawn_s = 2; }, 'a respawn time under 5 s');
badW(t => { const n = t.npcs.find(q => q.drive === 'careful'); n.drive = 'fixed'; delete n.yield; delete n.stops; delete n.follow_limits; n.respawn_s = 30; }, 'a fixed-time NPC that respawns');
badW(t => { const n = t.npcs.find(q => q.drive === 'careful'); n.follow_limits = false; n.margin_kmh = 3; }, 'a margin under the limit without follow_limits');
ok(['storgatan', 'helastan'].every(k => { const tr = tracks.find(x => x.track.id === `track.town.${k}.001`).track; return tr.npcs.some(n => n.vary_s > 0) && tr.map.pedestrians.every(p => p.vary === true); }), 'the two towns vary from run to run: drivers and people');
badW(t => { const n = t.npcs.find(q => q.respawn_s); delete n.respawn_s; n.vary_s = 30; }, 'run-to-run variety on an NPC that never comes back');
badW(t => { const n = t.npcs.find(q => q.respawn_s); delete n.respawn_s; delete n.vary_s; delete n.alt; n.start_s = 50; }, 'a place to start on an NPC that never comes back');
badW(t => { const n = t.npcs.find(q => q.drive === 'careful'); n.follow_s = 0.5; }, 'a 0.5 s following gap');
badW(t => { t.map.pedestrians[0].vary = 'yes'; }, 'a pedestrian vary that is not a boolean');
ok(['storgatan', 'helastan'].every(k => tracks.find(x => x.track.id === `track.town.${k}.001`).track.npcs.some(n => (n.alt || []).length > 0)), 'the two towns: drivers choose another way when they come back');
ok(['rondell', 'rondelltre', 'kvarteret'].every(k => { const tr = tracks.find(x => x.track.id === `track.mini.${k}.001`).track; return tr.npcs.every(n => n.respawn_s && n.vary_s) && tr.npcs.some(n => (n.alt || []).length > 0) && tr.map.pedestrians.length > 0; }), 'the first three lessons: cars come back, on other ways, and people walk beside the road');
ok(['storgatan', 'helastan'].every(k => tracks.find(x => x.track.id === `track.town.${k}.001`).track.map.pedestrians.some(p => p.roam)), 'the two towns: people at zebras choose where they walk');
ok(['storgatan', 'helastan'].every(k => { const m = tracks.find(x => x.track.id === `track.town.${k}.001`).track.map; return m.walk_loops.length >= 10 && m.pedestrians.filter(p => p.loop).length >= 200; }), 'the two towns: people walk round the blocks');
badW(t => { t.map.pedestrians.find(q => q.loop).loop = 'nowhere'; }, 'a person on a loop that does not exist');
badW(t => { t.map.pedestrians.find(q => q.loop).side_m = 4; }, 'a person walking 4 m beside the loop, in the road');
badW(t => { const p = t.map.pedestrians.find(q => q.loop); p.pause = [1e6, 5]; }, 'a pause beyond the end of the loop');
badW(t => { t.map.walk_loops[0].points = [[0, 0], [1, 1]]; }, 'a loop of two points');
badW(t => { const p = t.map.pedestrians.find(q => q.roam); p.roam[1] = [60, 0]; }, 'a roam further than 40 m');
badW(t => { const p = t.map.pedestrians.find(q => q.roam); delete p.vary; }, 'a roam without per-run variety');
badW(t => { const n = t.npcs.find(q => q.alt); n.alt = ['nowhere']; }, 'an alternative way that is no lane');
badW(t => { const n = t.npcs.find(q => q.alt); const o = t.npcs.find(q => q.lane !== n.lane && !n.alt.includes(q.lane) && q.lane.startsWith('r_') && t.map.lanes.find(l => l.id === q.lane).points[0][0] !== t.map.lanes.find(l => l.id === n.lane).points[0][0]); n.alt = [o.lane]; }, 'an alternative way starting somewhere else');
badW(t => { const n = t.npcs.find(q => q.alt); delete n.respawn_s; delete n.vary_s; }, 'alternative ways on a car that never comes back');
badS(t => { t.rules.find(r => r.type === 'must_stop').zone = 'nowhere'; }, 'must_stop on an unknown zone');
const mediumId = list.find(f => f.confidence === 'medium');
if (mediumId) bad(t => { t.learning_goals = [mediumId.id]; }, 'medium-confidence fact');

// ---- run report
const report = { schema: 'drivesim.run-report/1', track_id: good.id, track_version: 1, sim_version: 1, seed: 1, ticks: 100, duration_s: 2, finished: true, score: 80, axes: { rules: 90, risk: 80, smooth: 70, eco: 60 }, faults: [{ t: 1, rule: 'yield_entry', fact: 'rf.trafikregler.cirkulationsplats.vajningsplikt', severity: 'critical' }, { t: 1.5, rule: 'collision', severity: 'critical' }], passed: false, state_hash: '0123abcd' };
ok(S.validateRunReport(report).length === 0, 'sample report is valid');
const badR = mut => { const r = JSON.parse(JSON.stringify(report)); mut(r); return S.validateRunReport(r).length > 0; };
ok(badR(r => { r.score = 101; }) && badR(r => { r.score = 80.5; }) && badR(r => { r.faults[0].severity = 'x'; }) && badR(r => { r.state_hash = 'XYZ'; }) && badR(r => { r.axes.eco = -1; }), 'invalid reports are rejected');

// ---- fixtures the C# side must reproduce
const rngFx = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'packages/sim-contracts/fixtures/rng.json'), 'utf8'));
for (const c of rngFx.cases) { const r = rng(c.seed); c.values.forEach(v => ok(r() === v, `rng fixture seed ${c.seed} is current`)); }
const stop = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'packages/sim-contracts/fixtures/stopping-distance.json'), 'utf8'));
for (const c of stop.cases) {
  const f = facts.get(c.fact);
  ok(f && f.confidence === 'high', `stopping fixture ${c.kmh} km/h is backed by a high-confidence fact`);
  ok(f.statement.en.includes(String(c.meters)) && f.statement.en.includes(String(c.kmh)), `fixture ${c.kmh} km/h / ${c.meters} m matches the catalog wording`);
}

// the Unity copies must not drift from the source of truth
const unityDir = path.join(__dirname, '..', 'apps/unity/Assets/StreamingAssets/tracks');
if (fs.existsSync(unityDir)) {
  const copies = fs.readdirSync(unityDir).filter(f => f.endsWith('.json')).sort();
  ok(copies.join() === tracks.map(t => t.file).join(), 'Unity has a copy of every track and no extras');
  for (const f of copies) ok(fs.readFileSync(path.join(unityDir, f), 'utf8') === fs.readFileSync(path.join(S.TRACK_DIR, f), 'utf8'), `${f}: the Unity copy matches the source`);
}

// ---- lessons (ADR-0014)
const byId = new Map(tracks.map(t => [t.track.id, t.track]));
const lessons = S.loadLessons();
ok(lessons.length >= 1, 'at least one lesson');
const lessonIds = new Set();
for (const { file, lesson } of lessons) {
  const errs = S.validateLesson(lesson, byId);
  ok(errs.length === 0, `${file}:\n  ` + errs.join('\n  '));
  ok(file === lesson.id + '.json', `${file} is named after its id`);
  ok(!lessonIds.has(lesson.id), 'unique lesson ids'); lessonIds.add(lesson.id);
}
const goodL = JSON.parse(JSON.stringify(lessons[0].lesson));
const badL = (mut, why) => { const l = JSON.parse(JSON.stringify(goodL)); mut(l); ok(S.validateLesson(l, byId).length > 0, 'rejects lesson: ' + why); };
badL(l => { l.track = 'track.nope.001'; }, 'unknown track');
badL(l => { l.steps[0].target_zone = 'nowhere'; }, 'step on an unknown zone');
badL(l => { l.steps[0].fail_zones = ['nowhere']; }, 'unknown fail zone');
badL(l => { l.steps[0].instruction = 'teleport'; }, 'unknown instruction');
badL(l => { l.steps[0].exit = 0; }, 'exit 0');
badL(l => { l.steps.pop(); }, 'no finish step');
badL(l => { l.steps[0].instruction = 'stop_here'; }, 'stop_here before the last step');
{ const l = JSON.parse(JSON.stringify(goodL)); l.steps[l.steps.length - 1].instruction = 'stop_here'; ok(S.validateLesson(l, byId).length === 0, 'accepts a lesson ending with stop_here'); }
badL(l => { l.pass.min_score = 101; }, 'pass mark over 100');
badL(l => { l.penalties.critical = 2.5; }, 'fractional penalty');
const lessonCopies = path.join(__dirname, '..', 'apps/unity/Assets/StreamingAssets/lessons');
if (fs.existsSync(lessonCopies)) {
  const copies = fs.readdirSync(lessonCopies).filter(f => f.endsWith('.json')).sort();
  ok(copies.join() === lessons.map(l => l.file).join(), 'Unity has a copy of every lesson and no extras');
  for (const f of copies) ok(fs.readFileSync(path.join(lessonCopies, f), 'utf8') === fs.readFileSync(path.join(S.LESSON_DIR, f), 'utf8'), `${f}: the Unity copy matches the source`);
}

// ---- details (decoration another lane may author; ADR-0014, docs/agents/briefs/unity-details.md)
const allDetails = S.loadDetails();
ok(allDetails.length >= 1, 'at least one details file (the starter example)');
for (const { file, details } of allDetails) {
  const errs = S.validateDetails(details, byId);
  ok(errs.length === 0, `${file}:\n  ` + errs.join('\n  '));
  ok(file === details.track.replace(/^track\./, '') + '.json', `${file} is named after its track (track. prefix dropped)`);
}
{
  const good = JSON.parse(JSON.stringify(allDetails[0].details));
  ok(S.validateDetails(good, byId).length === 0, 'details: the starter set is valid');
  const badD = (mut, why) => { const d = JSON.parse(JSON.stringify(good)); mut(d); ok(S.validateDetails(d, byId).length > 0, 'rejects details: ' + why); };
  const t = byId.get(good.track);
  badD(d => { d.schema = 'drivesim.details/2'; }, 'wrong schema');
  badD(d => { d.track = 'track.nope.001'; }, 'unknown track');
  badD(d => { d.author = ''; }, 'no author');
  badD(d => { d.props.push({ type: 'bench', pos: [-60, 0] }); }, 'a bench in the middle of the road');
  badD(d => { d.props.push({ type: 'bench', pos: [-60, 4.0] }); }, 'a bench whose footprint reaches the road');
  badD(d => { d.props.push({ type: 'hedge', pos: [-60, 8], to: [-60, -8] }); }, 'a hedge across the road');
  {
    // A small prop just off the road but beside a sign must fail for the sign, not for the road.
    const sg = t.map.signs.find(s => s.type === 'c31');
    const d = JSON.parse(JSON.stringify(good)); d.props.push({ type: 'bollard', pos: [sg.pos[0] + 1, sg.pos[1] - 0.5] });
    const errs = S.validateDetails(d, byId);
    ok(errs.some(m => /sign/.test(m)) && !errs.some(m => /road/.test(m)), 'rejects details: a bollard in front of a traffic sign, for the sign');
  }
  badD(d => { d.props.push({ type: 'ufo', pos: [-120, -40] }); }, 'an unknown type');
  badD(d => { d.props.push({ type: 'bench', pos: [-120, -40], speed_kmh: 30 }); }, 'an unknown field (nothing may smuggle in sim data)');
  badD(d => { d.props.push({ type: 'shop_sign', pos: [-120, -40], text: 'STOP' }); }, 'a shop sign saying STOP');
  badD(d => { d.props.push({ type: 'shop_sign', pos: [-120, -40], text: '30' }); }, 'a shop sign that is just a number');
  badD(d => { d.props.push({ type: 'shop_sign', pos: [-120, -40], text: 'Max 50 km/h' }); }, 'a shop sign with a speed');
  badD(d => { d.props.push({ type: 'shop_sign', pos: [-120, -40], text: '<b>Hej</b>' }); }, 'a shop sign with markup');
  badD(d => { d.props.push({ type: 'bench', pos: [-120, -40], text: 'Hej' }); }, 'text on something that is not a shop sign');
  badD(d => { d.props.push({ type: 'tree', pos: [-120, -40], scale: 5 }); }, 'a giant tree');
  {
    const sg = t.map.signals[0];
    const d = JSON.parse(JSON.stringify(good)); d.props.push({ type: 'bollard', pos: [sg.pos[0] + 1, sg.pos[1] - 1] });
    ok(S.validateDetails(d, byId).some(m => /sign/.test(m)), 'rejects details: a bollard in front of a traffic signal');
  }
  badD(d => { const pd = t.map.pedestrians[0]; d.props.push({ type: 'bin', pos: [pd.path[0][0] + 0.3, pd.path[0][1] - 0.5] }); }, 'a bin where people walk to the crossing');
  badD(d => { d.props.push({ type: 'bin', pos: [-120, -40], color: 'red' }); }, 'a colour that is not #rrggbb');
  badD(d => { d.props.push({ type: 'bench', pos: t.ego.pos.map((v, i) => v + (i ? 4.5 : 0)) }); }, 'a prop where the learner starts');
  badD(d => { for (let i = 0; i < 801; i++) d.props.push({ type: 'bin', pos: [-120 - (i % 20), -40 - Math.floor(i / 20)] }); }, 'more than 800 props');
}
const detailCopies = path.join(__dirname, '..', 'apps/unity/Assets/StreamingAssets/details');
if (fs.existsSync(detailCopies)) {
  const copies = fs.readdirSync(detailCopies).filter(f => f.endsWith('.json')).sort();
  ok(copies.join() === allDetails.map(d => d.file).join(), 'Unity has a copy of every details file and no extras');
  for (const f of copies) ok(fs.readFileSync(path.join(detailCopies, f), 'utf8') === fs.readFileSync(path.join(S.DETAILS_DIR, f), 'utf8'), `${f}: the Unity details copy matches the source`);
}

// ---- voice clips (made on Kirill's machine by scripts/generate-voice.js): none stale, none orphaned
const phrases = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'packages/sim-contracts/voice/phrases.json'), 'utf8')).languages;
const voiceDir = path.join(__dirname, '..', 'apps/unity/Assets/DriveSim/Voice/Resources/voice');
let clips = 0;
if (fs.existsSync(voiceDir)) {
  for (const lang of fs.readdirSync(voiceDir).filter(d => fs.statSync(path.join(voiceDir, d)).isDirectory())) {
    ok(!!phrases[lang], `voice: ${lang} is a language the instructor speaks`);
    const dir = path.join(voiceDir, lang);
    const mf = path.join(dir, 'manifest.json');
    const manifest = fs.existsSync(mf) ? JSON.parse(fs.readFileSync(mf, 'utf8')) : { clips: {} };
    for (const f of fs.readdirSync(dir).filter(f => f.endsWith('.mp3'))) {
      const k = f.slice(0, -4); clips++;
      ok(phrases[lang] && k in phrases[lang], `voice: ${lang}/${f} belongs to a line that exists`);
      ok(phrases[lang] && manifest.clips[k] === phrases[lang][k], `voice: ${lang}/${f} still says what the line says (rerun scripts/generate-voice.js)`);
      // Unity gives every asset a .meta with its id. Without one committed, each machine invents its own id
      // and the clip shows up as a new untracked file everywhere (64 of them on 2026-12-15).
      ok(fs.existsSync(path.join(dir, f + '.meta')), `voice: ${lang}/${f} has its Unity .meta committed (open the project in Unity once and commit the .meta)`);
    }
  }
}

console.log(`✔ sim contracts OK – ${tracks.length} track(s), ${lessons.length} lesson(s), ${clips} voice clip(s), run-report shape, rng + stopping fixtures (${n} assertions)`);
