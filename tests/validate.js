/* Content sanity checks for DriveSim.  Run:  node tests/validate.js  */
'use strict';
const assert = require('assert');
const D = require('../apps/web/js/data.js');

let n = 0;
const ok = (cond, msg) => { assert.ok(cond, msg); n++; };
const hasText = o => o && typeof o.sv === 'string' && o.sv.length > 3 && typeof o.en === 'string' && o.en.length > 3;

// ---- scenarios
const ids = new Set();
D.SCENARIOS.forEach(s => {
  ok(!ids.has(s.id), `duplicate scenario id ${s.id}`); ids.add(s.id);
  const actors = [...(s.cars || []).map(c => c.id), ...(s.peds || []).map(p => p.id)];
  ok(new Set(actors).size === actors.length, `${s.id}: duplicate actor ids`);
  ok(actors.includes('YOU') || s.id.startsWith('ped'), `${s.id}: needs a YOU car`);
  ok(actors.includes(s.answer), `${s.id}: answer ${s.answer} is not an actor`);
  ok(s.order[0] === s.answer, `${s.id}: the answer must be first in the passing order`);
  s.order.forEach(id => ok(actors.includes(id), `${s.id}: order lists unknown actor ${id}`));
  ok(new Set(s.order).size === s.order.length, `${s.id}: duplicate in order`);
  ok(actors.length >= 2, `${s.id}: needs at least 2 actors`);
  ok(hasText(s.exp), `${s.id}: explanation needs sv + en`);
  ok(s.src && D.TOPICS[s.topic], `${s.id}: source/topic missing`);
  (s.cars || []).forEach(c => {
    if (s.type !== 'round') {
      ok(s.arms.includes(c.from), `${s.id}: car ${c.id} enters from arm ${c.from} that does not exist`);
      ok(['straight', 'left', 'right'].includes(c.dir), `${s.id}: bad dir for ${c.id}`);
    } else ok(typeof c.path === 'string', `${s.id}: roundabout car needs a path`);
  });
  if (s.signs) Object.values(s.signs).forEach(k => ok(['yield', 'stop', 'main'].includes(k), `${s.id}: unknown sign ${k}`));
  if (s.lights) Object.values(s.lights).forEach(k => ok(['green', 'red'].includes(k), `${s.id}: unknown light ${k}`));
});

// ---- right-hand-rule scenarios with no signs/lights: independent re-check of the chain
// A car yields to the car on its right if both enter the junction (all straight here);
// heading-based "right" arm: S->E, E->N, N->W, W->S.
const RIGHT_OF = { S: 'E', E: 'N', N: 'W', W: 'S' };
D.SCENARIOS.filter(s => !s.signs && !s.lights && !s.zebra && !s.police && s.type !== 'round' && s.cars.every(c => !c.kind)
  && s.cars.every(c => c.dir === 'straight' || s.id === 'h6')).forEach(s => {
  if (s.id === 'h6') return;               // contains a left turn – covered by hand-checked rule text
  const arms = s.cars.map(c => c.from);
  // first mover = car with nobody on its right
  const firsts = s.cars.filter(c => !arms.includes(RIGHT_OF[c.from]));
  ok(firsts.length === 1 && firsts[0].id === s.answer, `${s.id}: right-hand-rule check disagrees (got ${firsts.map(c => c.id)})`);
});

// ---- quiz
const qids = new Set();
D.QUESTIONS.forEach(q => {
  ok(!qids.has(q.id), `duplicate question id ${q.id}`); qids.add(q.id);
  ok(hasText(q.q) && hasText(q.exp), `${q.id}: needs sv + en text`);
  ok(q.opts.length >= 3 && q.opts.length <= 4, `${q.id}: 3–4 options`);
  q.opts.forEach(o => ok(hasText(o) || (o.sv && o.en), `${q.id}: option needs sv + en`));
  ok(new Set(q.opts.map(o => o.sv)).size === q.opts.length, `${q.id}: duplicate options`);
  ok(Number.isInteger(q.correct) && q.correct >= 0 && q.correct < q.opts.length, `${q.id}: bad correct index`);
  ok(D.TOPICS[q.topic] && q.src, `${q.id}: topic/source missing`);
});

// ---- signs
const KNOWN = ['yield', 'stop', 'main', 'speed50', 'nostop', 'noparking', 'noentry', 'novehicles', 'roundabout', 'crossing'];
D.SIGNS.forEach(s => {
  ok(KNOWN.includes(s.id), `sign ${s.id} has no drawing`);
  ok(hasText(s.meaning) && hasText(s.exp), `${s.id}: needs sv + en`);
});
ok(new Set(D.SIGNS.map(s => s.meaning.sv)).size === D.SIGNS.length, 'sign meanings must be unique');

console.log(`✔ ${n} checks passed – ${D.SCENARIOS.length} junctions, ${D.QUESTIONS.length} questions, ${D.SIGNS.length} signs`);
