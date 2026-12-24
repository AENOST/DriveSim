#!/usr/bin/env node
/* Guided driving scenarios (ADR-0016): the contract file, the unlock rules and the Unity copy.
 * Run: node tests/scenarios.js */
'use strict';
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const S = require('../packages/sim-contracts/src/index.js');
const C = require('../packages/rule-catalog/src/index.js');
const { AREAS } = require('../packages/core/src/blueprint.js');
const roadmap = require('../packages/core/src/roadmap.js');
const sc = require('../packages/core/src/scenarios.js');

let n = 0;
const ok = (c, m) => { assert.ok(c, m); n++; };
const clone = x => JSON.parse(JSON.stringify(x));

const facts = new Map(C.load().facts.map(f => [f.id, f]));
const tracks = new Map(S.loadTracks().map(x => [x.file, x.track]));
const doc = S.loadScenarios();

// ---- the contract file
const errs = S.validateScenarios(doc, facts, tracks, AREAS);
ok(errs.length === 0, 'scenarios.json:\n  ' + errs.join('\n  '));
const ready = doc.scenarios.filter(s => s.status === 'ready');
ok(ready.length >= 1, 'at least one scenario is ready');
ok(!doc.scenarios.some(s => s.area === 'fordon'), 'fordon has no driving scenario (ADR-0016 K2)');

// the validator really refuses what it should
const bad = (mut, why) => { const d = clone(doc); mut(d); ok(S.validateScenarios(d, facts, tracks, AREAS).length > 0, 'rejects: ' + why); };
const R = d => d.scenarios.find(s => s.status === 'ready');
bad(d => { R(d).track = 'track.nope.001.json'; }, 'a ready scenario on a missing track');
bad(d => { R(d).facts.push('rf.trafikregler.motorvag.max-110'); }, 'a ready scenario citing a fact its track does not enforce');
bad(d => { R(d).facts.push('rf.miljo.sparsam-korning.accelerera'); }, 'a fact from another area');
bad(d => { R(d).facts.push('rf.trafikregler.nope.nope'); }, 'an unknown fact');
bad(d => { R(d).facts = []; }, 'no facts');
bad(d => { R(d).status = 'live'; }, 'an unknown status');
bad(d => { R(d).area = 'fordonen'; }, 'an unknown area');
bad(d => { R(d).id = 'sc.miljo.korsningar'; }, 'an id that does not name its area');
bad(d => { d.scenarios.push(clone(R(d))); }, 'a duplicate');
bad(d => { R(d).after = 'rm.miljo.l01'; }, 'a scenario placed in another area\'s chapter');
bad(d => { R(d).after = 'l07'; }, 'a place that is not a roadmap level id');
bad(d => { R(d).min_decisions = 0; }, 'min_decisions below 1');
bad(d => { R(d).max_decisions = 1; R(d).min_decisions = 3; }, 'max below min');
bad(d => { delete R(d).goal.en; }, 'a goal without English');
bad(d => { R(d).thresholds = [{ what: 'speed', value: 30, unit: 'km/h' }]; }, 'a teaching threshold without a note');
const F = d => d.scenarios.find(s => s.id === 'sc.trafikregler.dimma');
bad(d => { delete F(d).sight; }, 'a fog drive that judges nothing about the fog');
bad(d => { delete F(d).sight.note; }, 'a visibility without a note that it is a teaching choice');
bad(d => { F(d).sight.visibility_m = 0; }, 'no visibility');
const A = d => d.scenarios.find(s => s.id === 'sc.personliga.paverkad');
bad(d => { delete A(d).impaired.note; }, 'an impaired drive without a note that its numbers are a teaching choice');
bad(d => { A(d).points = 100; }, 'an impaired drive with points');
bad(d => { A(d).impaired.delay_s = 0; }, 'an impaired drive with no delay');
const K = d => d.scenarios.find(s => s.id === 'sc.trafiksakerhet.morker');
bad(d => { K(d).time = 'day'; }, 'a drive in the dark by day');
bad(d => { delete K(d).dark_crossings.source; }, 'a distance in the dark without its source');
bad(d => { F(d).weather = 'snow'; }, 'a weather the game does not have');
bad(d => { F(d).start.road = 'landsvag_nope'; }, 'a start on a road that is not there');
bad(d => { d.schema = 'drivesim.scenarios/2'; }, 'a wrong schema');
// a learning goal alone is not enforcement
const goalOnly = clone(tracks.get(R(doc).track));
goalOnly.rules = []; goalOnly.map.signs = [];
const tracks2 = new Map(tracks); tracks2.set(R(doc).track, goalOnly);
ok(S.validateScenarios(doc, facts, tracks2, AREAS).length > 0, 'rejects: a track that only lists the facts as learning goals');
const noNet = clone(tracks.get(R(doc).track)); delete noNet.map.network;
const tracks3 = new Map(tracks); tracks3.set(R(doc).track, noNet);
ok(S.validateScenarios(doc, facts, tracks3, AREAS).some(x => x.includes('no road network')), 'rejects: a ready scenario on a track with no road network');

// ---- the place on the roadmap: a real level, and by then the learner has been asked about every fact the drive uses
// (where the bank has a question on it), so a drive never comes before its theory. Level contents move when the bank
// grows: if this fails, move 'after'.
{
  const B = require('../packages/question-bank/src/index.js');
  const list = B.load();
  ok(Array.isArray(list) && list.length > 300, 'the bank loads');
  const route = roadmap.flatten(roadmap.build(list));
  const levelOf = new Map();
  route.forEach((l, i) => { if (l.kind === 'level') l.itemIds.forEach(id => levelOf.set(id, i)); });
  doc.scenarios.forEach(s => {
    const at = route.findIndex(l => l.id === sc.opensAfter(s));
    ok(at >= 0, `${s.id}: ${sc.opensAfter(s)} is a level on the roadmap`);
    const late = list.filter(q => q.fact_ids.some(f => s.facts.includes(f)) && levelOf.get(q.id) > at).map(q => q.id);
    ok(late.length === 0, `${s.id}: comes before the theory it uses (${late.join(', ')})`);
  });
}

// ---- the unlock rules, against the fixture the C# side also runs
const fx = JSON.parse(fs.readFileSync(path.join(__dirname, '../packages/sim-contracts/fixtures/scenario-status.json'), 'utf8'));
const byId = new Map(fx.scenarios.map(s => [s.id, s]));
for (const c of fx.cases) {
  const got = sc.status(byId.get(c.scenario), c.levels, c.progress);
  ok(got === c.expect, `fixture "${c.name}": expected ${c.expect}, got ${got}`);
}
ok(fx.cases.length >= 15, 'the fixture covers the cases ADR-0016 names');
ok(new Set(fx.cases.map(c => c.expect)).size === 4, 'the fixture reaches all four states');

// the unlock key is the roadmap's own chapter-test id, for every area
AREAS.forEach(a => ok(sc.unlocked({ area: a }, { [roadmap.examId(a)]: { best: 80, passed: true, attempts: 1 } }), `unlocked by ${roadmap.examId(a)}`));

// canStart: only an unlocked, ready scenario
const korsningar = doc.scenarios.find(s => s.id === 'sc.trafikregler.korsningar');
const passedTR = { 'rm.trafikregler.exam': { best: 85, passed: true, attempts: 1 } };
ok(!sc.canStart(korsningar, {}), 'canStart: refuses a locked scenario');
ok(sc.canStart(korsningar, passedTR), 'canStart: allows an unlocked one');
ok(!sc.canStart(doc.scenarios.find(s => s.status === 'planned'), { 'rm.miljo.exam': { passed: true }, 'rm.trafiksakerhet.exam': { passed: true } }), 'canStart: never a planned one');

// forArea
ok(sc.forArea(doc.scenarios, 'trafikregler').includes(korsningar), 'forArea finds the area scenarios');
ok(sc.forArea(doc.scenarios, 'fordon').length === 0, 'forArea: fordon has none');
ok(sc.chapterState(doc.scenarios, 'fordon', {}, null) === null, 'chapterState: null where there is no drive');
ok(sc.chapterState(doc.scenarios, 'miljo', {}, null).state === 'planned', 'chapterState: only planned ones');
ok(sc.chapterState(doc.scenarios, 'trafikregler', passedTR, null).scenario === korsningar, 'chapterState: something to drive wins over a planned one');

// normalise never invents a result
ok(JSON.stringify(sc.normalise(null)) === '{"v":1,"results":{}}', 'normalise: null is empty');
ok(JSON.stringify(sc.normalise({ results: { a: { best: 140, passed: true, attempts: 2.7 } } })) === '{"v":1,"results":{"a":{"best":100,"passed":true,"attempts":2}}}', 'normalise: clamps best, truncates attempts');

// ---- Unity keeps a byte-identical copy
const copy = path.join(__dirname, '../apps/unity/Assets/StreamingAssets/scenarios/scenarios.json');
ok(fs.existsSync(copy) && fs.readFileSync(copy, 'utf8') === fs.readFileSync(S.SCENARIO_FILE, 'utf8'), 'Unity has an identical copy of scenarios.json');
ok(fs.existsSync(copy + '.meta') && fs.existsSync(path.dirname(copy) + '.meta'), 'the Unity copy and its folder have .meta files');

console.log(`✔ scenarios: ${n} checks`);
