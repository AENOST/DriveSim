/* packages/core checks.  Run:  node tests/core.js  */
'use strict';
const assert = require('assert');
const core = require('../packages/core/src/index.js');
const Bank = require('../packages/question-bank/src/index.js');
const items = Bank.load();
const { PROVLAGE, BLIXT, AREAS, assemble, overlap, score, secondsLeft, rating, srs, practice, readiness, rng, shuffle, roadmap } = core;
let n = 0;
const ok = (c, m) => { assert.ok(c, m); n++; };
const eq = (a, b, m) => { assert.deepStrictEqual(a, b, m); n++; };

// ---- blueprints
eq(core.check(PROVLAGE), [], 'PROVLAGE consistent');
eq(core.check(BLIXT), [], 'BLIXT consistent');
eq([PROVLAGE.total, PROVLAGE.pass, PROVLAGE.minutes], [65, 52, 50], 'official numbers');
eq([BLIXT.total, BLIXT.minutes, BLIXT.pass], [10, 8, 8], 'Blixtprov 10 q / 8 min / pass 8');
eq(core.scale(PROVLAGE, 12, 9, 'tmp').pass, 10, 'scaled pass mark rounds UP (9.6 → 10), never easier than the real ratio');
for (let t = 1; t <= 70; t++) {
  const w = core.apportion({ a: 14, b: 8, c: 18, d: 24, e: 6 }, t);
  eq(Object.values(w).reduce((s, x) => s + x, 0), t, `apportion sums to ${t}`);
}

// ---- rng
{
  const a = rng('x'), b = rng('x'), c = rng('y');
  const A = [a(), a(), a()], B = [b(), b(), b()], C = [c(), c(), c()];
  eq(A, B, 'same seed same stream'); ok(JSON.stringify(A) !== JSON.stringify(C), 'different seed differs');
  const r = rng(1); for (let i = 0; i < 1000; i++) { const v = r(); ok(v >= 0 && v < 1, 'in [0,1)'); }
  const arr = [1, 2, 3, 4, 5, 6, 7, 8]; const sh = shuffle(arr, rng(7));
  eq(sh.slice().sort(), arr, 'shuffle is a permutation'); eq(arr, [1, 2, 3, 4, 5, 6, 7, 8], 'shuffle does not mutate');
}

// ---- exam assembly on the real bank
const byId = new Map(items.map(q => [q.id, q]));
const e1 = assemble({ items, blueprint: PROVLAGE, seed: 'a' });
eq(assemble({ items, blueprint: PROVLAGE, seed: 'a' }), e1, 'deterministic per seed');
eq(e1.itemIds.length, 65, 'Provläge has 65 questions');
eq(new Set(e1.itemIds).size, 65, 'no duplicate items');
{
  const facts = e1.itemIds.flatMap(id => byId.get(id).fact_ids);
  eq(new Set(facts).size, facts.length, 'no two questions share a rule fact');
  // a bank that is large enough (>= 3x exam length) must not warn about overlap; a small one must
  eq(e1.warnings.filter(w => /overlap heavily/.test(w)).length, items.length < 195 ? 1 : 0, 'overlap warning matches bank size');
  const small = assemble({ items: items.filter((_, i) => i % 2 === 0), blueprint: PROVLAGE, seed: 'a' });
  ok(small.warnings.some(w => /overlap heavily/.test(w)), 'small bank is reported, not hidden');
  e1.itemIds.forEach(id => { const o = e1.optionOrder[id]; eq(o.slice().sort(), byId.get(id).options.map(x => x.id).sort(), 'option order is a permutation'); });
  ok(!JSON.stringify(e1).includes('"correct"'), 'assembled exam never contains the key');
}
{
  const seeds = ['s1', 's2', 's3', 's4', 's5', 's6'];
  const exams = seeds.map(s => assemble({ items, blueprint: PROVLAGE, seed: s }));
  ok(new Set(exams.map(e => e.itemIds.join())).size === seeds.length, 'different seeds ⇒ different exams');
  ok(exams.some(e => e.itemIds.join() !== exams[0].itemIds.join()), 'order varies');
  ok(overlap(exams[0], exams[0]) === 1, 'overlap(self)=1');
}
// Synthetic bigger bank: quotas must be met exactly when supply allows.
{
  const big = [];
  AREAS.forEach(a => { for (let i = 0; i < 60; i++) big.push({ id: `q.${a}.${i}`, area: a, topic: 'x', difficulty: (i % 3) + 1, fact_ids: [`rf.${a}.t.f${i}`], options: [{ id: 'a' }, { id: 'b' }, { id: 'c' }] }); });
  const e = assemble({ items: big, blueprint: PROVLAGE, seed: 1 });
  const cnt = {}; e.itemIds.forEach(id => { const a = id.split('.')[1]; cnt[a] = (cnt[a] || 0) + 1; });
  eq(cnt, PROVLAGE.areas, 'area quotas exact with enough supply'); eq(e.warnings, [], 'no warnings with a big bank');
  eq(e.shortfall, 0, 'no shortfall');
  // difficulty mix is approximately honoured (average over many seeds)
  const tot = { 1: 0, 2: 0, 3: 0 }; let N = 0;
  for (let s = 0; s < 40; s++) assemble({ items: big, blueprint: PROVLAGE, seed: s }).itemIds.forEach(id => { tot[(Number(id.split('.')[2]) % 3) + 1]++; N++; });
  ok(Math.abs(tot[2] / N - 0.5) < 0.06 && Math.abs(tot[1] / N - 0.25) < 0.06, `difficulty mix off: ${JSON.stringify(tot)}`);
  // exposure lowers the chance of repeats
  const seenIds = e.itemIds; const exposure = {}; seenIds.forEach(i => { exposure[i] = 3; });
  const avgNoExp = [], avgExp = [];
  for (let s = 100; s < 130; s++) {
    avgNoExp.push(overlap(e, assemble({ items: big, blueprint: PROVLAGE, seed: s })));
    avgExp.push(overlap(e, assemble({ items: big, blueprint: PROVLAGE, seed: s, exposure })));
  }
  const mean = a => a.reduce((x, y) => x + y, 0) / a.length;
  ok(mean(avgExp) < mean(avgNoExp), 'exposure weighting reduces overlap with the previous exam');
  // two items on the same fact are never both chosen
  const clash = big.slice(0, 120).map((q, i) => Object.assign({}, q, { fact_ids: [`rf.shared.${i % 40}`] }));
  const ec = assemble({ items: clash, blueprint: core.scale(PROVLAGE, 10, 8, 'tmp'), seed: 3 });
  const fx = ec.itemIds.map(id => clash.find(q => q.id === id).fact_ids[0]);
  eq(new Set(fx).size, fx.length, 'fact-level dedupe holds under heavy clashes');
}
// With the real bank every area can fill its quota (the bank was extended on purpose).
{
  const counts = {}; e1.itemIds.forEach(id => { const a = byId.get(id).area; counts[a] = (counts[a] || 0) + 1; });
  AREAS.forEach(a => ok(items.filter(q => q.area === a).length >= PROVLAGE.areas[a], `bank has enough items for the ${a} quota`));
  eq(counts, PROVLAGE.areas, 'real bank meets the area blueprint exactly');
  eq(e1.warnings.filter(w => /shortfall/i.test(w)), [], 'no quota-shortfall warnings with the real bank');
}
// Shortfall is redistributed when an area is too small (simulated by thinning one area).
{
  const thin = items.filter(q => q.area !== 'personliga' || q.id <= 'q.personliga.002');
  const et = assemble({ items: thin, blueprint: PROVLAGE, seed: 'thin' });
  const counts = {}; et.itemIds.forEach(id => { const a = thin.find(q => q.id === id).area; counts[a] = (counts[a] || 0) + 1; });
  eq(et.itemIds.length, 65, 'exam still has 65 questions after redistribution');
  ok(counts.personliga <= 2, 'thin area cannot exceed its supply');
  ok(counts.trafikregler > PROVLAGE.areas.trafikregler, 'shortfall pushed into the biggest area');
  ok(et.warnings.some(w => /shortfall/i.test(w)), 'shortfall is reported, not silent');
  ok(AREAS.every(a => counts[a] >= 1), 'every area still represented');
}
// Blixt
eq(assemble({ items, blueprint: BLIXT, seed: 'b' }).itemIds.length, 10, 'Blixtprov has 10 questions');

// ---- scoring
{
  const ids = e1.itemIds; const keys = {}; ids.forEach(i => { keys[i] = byId.get(i).correct; });
  const mk = k => { const a = {}; ids.forEach((i, ix) => { a[i] = ix < k ? keys[i] : (keys[i] === 'a' ? 'b' : 'a'); }); return a; };
  const areaOf = id => byId.get(id).area;
  const s52 = score({ blueprint: PROVLAGE, itemIds: ids, answers: mk(52), keys, areaOf });
  const s51 = score({ blueprint: PROVLAGE, itemIds: ids, answers: mk(51), keys, areaOf });
  ok(s52.pass && s52.correct === 52, '52/65 passes'); ok(!s51.pass && s51.correct === 51, '51/65 fails');
  eq(Object.values(s52.byArea).reduce((s, x) => s + x.total, 0), 65, 'area totals add up');
  const blank = score({ blueprint: PROVLAGE, itemIds: ids, answers: {}, keys, areaOf });
  eq([blank.correct, blank.unanswered, blank.pass], [0, 65, false], 'unanswered counts as wrong');
  eq(score({ blueprint: PROVLAGE, itemIds: ids, answers: mk(65), keys, areaOf }).percent, 100, '100 %');
  eq(secondsLeft(PROVLAGE, 0, 0), 3000, '50 min at start'); eq(secondsLeft(PROVLAGE, 0, 3000 * 1000), 0, 'zero at end');
  eq(secondsLeft(PROVLAGE, 0, 9e9), 0, 'never negative');
}

// ---- rating
{
  eq(rating.probCorrect(0, 0), 0.5, 'P=0.5 when θ=b');
  ok(rating.probCorrect(2, 0) > rating.probCorrect(1, 0), 'P rises with θ');
  ok(rating.probCorrect(0, 1) < rating.probCorrect(0, -1), 'P falls with difficulty');
  ok(rating.kFor(0) > rating.kFor(10) && rating.kFor(10) > rating.kFor(100), 'K decays with attempts');
  ok(Math.abs(rating.kFor(0) - rating.K_MAX) < 1e-9 && rating.kFor(1000) - rating.K_MIN < 1e-6, 'K bounds 0.8 → 0.15');
  ok(rating.update(0, 0, true, 0) > 0 && rating.update(0, 0, false, 0) < 0, 'right raises, wrong lowers');
  ok(rating.update(0, 1, true, 3) > rating.update(0, -1, true, 3), 'beating a hard item gains more');
  ok(rating.update(0, -1, false, 3) < rating.update(0, 1, false, 3), 'missing an easy item costs more');
  let th = 0; for (let i = 0; i < 500; i++) th = rating.update(th, 0, true, 50);
  ok(th <= 6, 'θ is clamped');
  // Convergence: a learner with true p=0.8 on a b=0 item ends near θ=ln(4)≈1.39
  const r = rng('conv'); let t2 = 0;
  for (let i = 0; i < 4000; i++) t2 = rating.update(t2, 0, r() < 0.8, 100);
  ok(Math.abs(t2 - Math.log(4)) < 0.45, `θ converges near ln 4 (got ${t2.toFixed(2)})`);
  const s0 = rating.emptyState(); const s1 = rating.applyAnswer(s0, items[0], true);
  eq(s0, { thetas: {}, attempts: {} }, 'applyAnswer does not mutate'); ok(s1.thetas[items[0].topic] > 0 && s1.attempts[items[0].topic] === 1, 'applyAnswer updates topic');
}

// ---- spaced repetition
{
  const now = 1e12; let s = srs.newState(now);
  ok(srs.isDue(s, now), 'new fact is due');
  s = srs.review(s, true, now); eq(s.interval, 1, '1st success → 1 day');
  s = srs.review(s, true, now); eq(s.interval, 3, '2nd success → 3 days');
  s = srs.review(s, true, now); ok(s.interval >= 7, '3rd success grows ≥ 7 days'); ok(!srs.isDue(s, now), 'not due after success');
  const w = srs.review(s, false, now); eq([w.interval, w.reps], [0, 0], 'miss resets'); ok(w.due - now === srs.RETRY_MS, 'miss returns within the session');
  ok(w.ease < s.ease && w.ease >= 1.3, 'miss lowers ease, floor 1.3');
  let e = srs.newState(now); for (let i = 0; i < 50; i++) e = srs.review(srs.review(e, true, now), false, now);
  ok(e.ease >= 1.3, 'ease never below floor');
  { let g = srs.newState(now); for (let i = 0; i < 40; i++) g = srs.review(g, true, now); ok(g.interval <= srs.MAX_INTERVAL_DAYS, 'interval is capped'); }
}

// ---- adaptive practice
{
  const now = 1e12;
  const weakTopic = 'dack', thetas = {}; items.forEach(q => { thetas[q.topic] = q.topic === weakTopic ? -3 : 2; });
  const picked = practice.pick({ items, thetas, srs: {}, now, n: 10, seed: 'p', explore: 0 });
  eq(picked.length, 10, 'picks n'); eq(new Set(picked).size, 10, 'no duplicates');
  ok(picked.filter(id => byId.get(id).topic === weakTopic).length >= 6, 'weak topic dominates');
  eq(practice.pick({ items, thetas, srs: {}, now, n: 10, seed: 'p', explore: 0 }), picked, 'deterministic per seed');
  // due facts come first
  const target = items.find(q => q.topic !== weakTopic);
  const due = {}; due[target.fact_ids[0]] = { ease: 2.5, interval: 0, reps: 0, due: now - 1000 };
  ok(practice.pick({ items, thetas, srs: due, now, n: 5, seed: 'd', explore: 0 }).includes(target.id), 'due fact is scheduled');
  const facts = picked.flatMap(id => byId.get(id).fact_ids); eq(new Set(facts).size, facts.length, 'no two on same fact');
  eq(practice.pick({ items, thetas, srs: {}, now, n: 500, seed: 'x' }).length <= items.length, true, 'n larger than bank is safe');
}

// ---- learner model (state behind Svagpunktsträning + Blixtprov)
{
  const { learner } = core;
  const now = 1e12;
  let L = learner.emptyLearner();
  const it = items.find(q => q.fact_ids.length >= 1);
  const L1 = learner.record(L, it, true, now);
  eq(L.answered, 0, 'record does not mutate its input'); eq(L1.answered, 1, 'answer counted');
  ok(L1.thetas[it.topic] > 0, 'a correct answer raises θ'); eq(L1.attempts[it.topic], 1, 'topic attempt counted');
  ok(it.fact_ids.every(f => L1.srs[f] && L1.srs[f].reps === 1), 'every covered fact gets an SRS review');
  const L2 = learner.record(L1, it, false, now);
  ok(L2.thetas[it.topic] < L1.thetas[it.topic], 'a wrong answer lowers θ'); eq(L2.seen.filter(x => x === it.id).length, 1, 'seen has no duplicates');
  ok(it.fact_ids.every(f => L2.srs[f].due - now === srs.RETRY_MS), 'a miss comes back within the session');
  eq(learner.dueCount(L2, now + srs.RETRY_MS), it.fact_ids.length, 'missed facts are due after the retry delay');
  eq(learner.dueCount(L2, now), 0, 'and not before');

  // weak topics: needs MIN_TOPIC_ANSWERS answers, weakest first
  let W = learner.emptyLearner();
  const byTopic = t => items.find(q => q.topic === t);
  const topics = Array.from(new Set(items.map(q => q.topic))).slice(0, 3);
  topics.forEach((t, k) => { for (let i = 0; i < 4; i++) W = learner.record(W, byTopic(t), k === 0 ? false : true, now); });
  const wk = learner.weakTopics(W, 3);
  eq(wk[0].topic, topics[0], 'the topic that was missed is the weakest'); eq(wk.length, 3, 'all three have enough answers');
  eq(learner.weakTopics(learner.record(learner.emptyLearner(), byTopic(topics[0]), false, now), 3), [], 'one answer is not enough to call a weak spot');

  // sessions: deterministic, no duplicates, steer towards the weak topic, schedule due facts
  const sess = learner.nextSession(W, items, { n: 10, seed: 's', now });
  eq(sess.length, 10, 'session has n items'); eq(new Set(sess).size, 10, 'no duplicates');
  eq(learner.nextSession(W, items, { n: 10, seed: 's', now }), sess, 'deterministic per seed');
  ok(sess.filter(id => byId.get(id).topic === topics[0]).length >= 3, 'weak topic is over-represented');
  const later = now + srs.RETRY_MS + 1;
  const dueTarget = items.find(q => q.topic === topics[0] && W.srs[q.fact_ids[0]]);
  ok(learner.nextSession(W, items, { n: 5, seed: 'd', now: later }).length === 5, 'session fills with due facts present');

  // readiness is withheld until there is enough data
  eq(learner.readinessOf(W, { items, blueprint: PROVLAGE }), null, 'no readiness estimate from 12 answers');
  let M = learner.emptyLearner();
  for (let i = 0; i < learner.MIN_ANSWERS_FOR_READINESS; i++) M = learner.record(M, items[i % items.length], true, now);
  const rd = learner.readinessOf(M, { items, blueprint: PROVLAGE });
  ok(rd && rd.probability >= 0 && rd.probability <= 1, 'readiness estimate once enough answers exist');

  // merge (two devices / guest data + account data)
  {
    const mk = (topic, wrong, n, t) => { let x = learner.emptyLearner(); const q0 = items.find(q => q.topic === topic); for (let i = 0; i < n; i++) x = learner.record(x, q0, !wrong, t + i); return x; };
    const [t1, t2] = Array.from(new Set(items.map(q => q.topic)));
    const phone = mk(t1, false, 6, now), laptop = mk(t2, true, 4, now + 5000);
    const m = learner.merge(phone, laptop);
    ok(m.attempts[t1] === 6 && m.attempts[t2] === 4, 'merge keeps topics from both devices');
    eq(learner.merge(phone, laptop), learner.merge(laptop, phone), 'merge is commutative');
    eq(learner.merge(phone, phone), learner.sanitize(phone), 'merge is idempotent');
    eq(learner.merge(phone, learner.emptyLearner()), learner.sanitize(phone), 'merging with an empty learner changes nothing');
    eq(learner.merge(learner.merge(phone, laptop), phone), m, 'merging the same data again is stable');
    // same topic on both: more answers wins
    const few = mk(t1, true, 3, now), many = mk(t1, false, 9, now);
    eq(learner.merge(few, many).attempts[t1], 9, 'per topic the side with more answers wins');
    eq(learner.merge(few, many).thetas[t1], many.thetas[t1], 'θ travels with its attempt count');
    // same fact: the later review wins, even if it was a miss
    const q0 = items.find(q => q.topic === t1), f0 = q0.fact_ids[0];
    const early = learner.record(learner.emptyLearner(), q0, true, now), late = learner.record(learner.emptyLearner(), q0, false, now + 60000);
    eq(learner.merge(early, late).srs[f0], late.srs[f0], 'the more recent review of a fact wins');
    eq(learner.merge(late, early).srs[f0], late.srs[f0], '… regardless of argument order');
    eq(learner.merge(early, late).last[f0], now + 60000, 'last-reviewed time is kept');
    // seen = union, answered = max
    eq(learner.merge(phone, laptop).seen, Array.from(new Set([...phone.seen, ...laptop.seen])).sort(), 'seen is the union');
    eq(learner.merge(phone, laptop).answered, Math.max(phone.answered, laptop.answered), 'answered is the larger count, not the sum');
    // two devices, same day, different questions: the day keeps the larger count, but no seen question goes uncounted
    const one = learner.record(learner.emptyLearner(), items[0], true, now), two = learner.record(learner.record(learner.emptyLearner(), items[1], true, now), items[2], true, now);
    eq(learner.merge(one, two).answered, 3, 'three different questions on two devices count as three');
    eq(learner.merge(learner.merge(one, two), two).answered, 3, '… and stay three when merged again');
    // result is always a valid learner
    eq(learner.sanitize(m), m, 'merge output is canonical');
    eq(learner.merge(null, phone), learner.sanitize(phone), 'garbage on one side is ignored');
    // older documents are upgraded on load
    const v1 = { v: 1, thetas: { a: 1 }, attempts: { a: 5 }, srs: {}, seen: [], answered: 5 };
    eq(learner.sanitize(v1).v, 4, 'v1 documents are upgraded'); eq(learner.sanitize(v1).last, {}, 'with an empty last map');
    const v2 = { v: 2, thetas: {}, attempts: {}, srs: {}, last: {}, seen: [], answered: 5 };
    eq(learner.sanitize(v2).days, {}, 'v2 documents gain an empty day history');
    const v3 = { v: 3, thetas: {}, attempts: {}, srs: {}, last: {}, seen: [], answered: 5, days: {} };
    eq(learner.sanitize(v3).levels, {}, 'v3 documents gain an empty level map');
  }

  // sanitize: corrupt storage never breaks the app
  eq(learner.sanitize(null), learner.emptyLearner(), 'null → empty learner');
  eq(learner.sanitize('garbage'), learner.emptyLearner(), 'string → empty learner');
  const dirty = learner.sanitize({ thetas: { a: 'x', b: 99, c: 1 }, attempts: { a: -3, b: 2.7 }, srs: { f1: { ease: 2.5 }, f2: { ease: 2.5, interval: 1, reps: 1, due: 5 } }, seen: ['q1', 'q1', 7], answered: -1 });
  eq(dirty.thetas, { b: 6, c: 1 }, 'θ: non-numbers dropped, clamped to ±6');
  eq(dirty.attempts, { b: 2 }, 'attempts: negatives dropped, floored');
  eq(Object.keys(dirty.srs), ['f2'], 'incomplete SRS states dropped');
  eq(learner.sanitize({ srs: { f: { ease: 99, interval: 99999, reps: 1, due: 1 } } }).srs.f.ease, 3, 'ease clamped to the server range');
  eq(learner.sanitize({ srs: { f: { ease: 99, interval: 99999, reps: 1, due: 1 } } }).srs.f.interval, 3650, 'interval clamped to the server range');
  eq(dirty.seen, ['q1'], 'seen deduplicated, non-strings dropped'); eq(dirty.answered, 0, 'negative answered → 0');
}

// ---- Blixtprov blueprint
{
  const b = assemble({ items, blueprint: BLIXT, seed: 'b1' });
  eq(b.itemIds.length, 10, 'Blixtprov has 10 questions'); eq(BLIXT.pass, 8, 'Blixtprov pass mark scales to 8/10');
  eq(new Set(b.itemIds.flatMap(id => byId.get(id).fact_ids)).size, b.itemIds.flatMap(id => byId.get(id).fact_ids).length, 'no shared facts in a Blixtprov');
}

// ---- readiness
{
  const thetasAt = v => { const t = {}; items.forEach(q => { t[q.topic] = v; }); return t; };
  const lo = readiness({ items, blueprint: PROVLAGE, thetas: thetasAt(-4) });
  const mid = readiness({ items, blueprint: PROVLAGE, thetas: thetasAt(1.5) });
  const hi = readiness({ items, blueprint: PROVLAGE, thetas: thetasAt(6) });
  ok(lo.probability < 0.01, `very weak learner ~0 (got ${lo.probability})`);
  ok(hi.probability > 0.5, `very strong learner likely passes (got ${hi.probability})`);
  ok(lo.expectedScore < mid.expectedScore && mid.expectedScore < hi.expectedScore, 'expected score rises with θ');
  ok(lo.probability <= mid.probability && mid.probability <= hi.probability, 'readiness monotone in θ');
  eq(readiness({ items, blueprint: PROVLAGE, thetas: thetasAt(1) }), readiness({ items, blueprint: PROVLAGE, thetas: thetasAt(1) }), 'deterministic');
  ok(readiness({ items, blueprint: PROVLAGE, thetas: thetasAt(1) }).exact === true, 'and exact, not sampled');
  // boundary: pass == total means "all correct"; a strong learner must still be able to reach it
  const allRight = readiness({ items, blueprint: { id: 'tmp', total: 10, pass: 10, minutes: 8, areas: BLIXT.areas }, thetas: thetasAt(6) });
  ok(allRight.probability > 0.5, `score == pass counts as a pass in readiness (got ${allRight.probability})`);
  ok(hi.scoreSd > 0 && hi.standardError === undefined && hi.trials === undefined,
     'no sampling error to report: the figure is exact, not simulated');
  // the whole point of dropping Monte-Carlo: the server computes the same number from the same thetas, so a
  // learner and their driving school cannot be shown different figures. These are the shared fixture values.
  const fx = [[0, 0.000000, 32.962], [1, 0.075533, 46.598], [2, 0.955247, 56.226]];
  fx.forEach(([t, p, e]) => {
    const r = readiness({ items, blueprint: PROVLAGE, thetas: thetasAt(t) });
    ok(Math.abs(r.probability - p) < 5e-6, `fixture theta=${t}: pass probability ${r.probability.toFixed(6)} ~ ${p}`);
    ok(Math.abs(r.expectedScore - e) < 5e-3, `fixture theta=${t}: expected score ${r.expectedScore.toFixed(3)} ~ ${e}`);
  });
}

// ---- display-name rules (mirrored by the CHECK constraint in backend/supabase/migrations/20261203000003)
{
  const { validateDisplayName: v, normalizeDisplayName: norm, RESERVED } = require('../packages/core/src/profile.js');
  const good = ['Kirill', 'Åsa', "Nina O'Brien", 'Jean-Luc', 'Ali 7', 'Нина', 'J.R. Tolkien', 'Ødegård', 'عمر', 'Li', 'Ann-Marie Öberg'];
  good.forEach(s => ok(v(s).ok, `accepts ${s}`));
  eq(v('  Kirill   K  ').value, 'Kirill K', 'trims and collapses whitespace');
  eq(v('Kirill	K').value, 'Kirill K', 'a tab counts as whitespace, not as a character');
  const bad = {
    '': 'empty', ' ': 'empty', 'K': 'too_short', [`${'a'.repeat(31)}`]: 'too_long',
    '123': 'no_letter', '...': 'no_letter', '7 7': 'no_letter',
    'me@example.com': 'charset', 'http://x.se': 'charset', '<script>': 'charset', 'a&b': 'charset', '🚗🚗': 'charset',
    'www.example.com.se': 'dots',
    'Admin': 'reserved', 'ADMIN': 'reserved', 'a d m i n': 'reserved', '-admin-': 'reserved', 'Admin7': 'reserved',
    'DriveSim': 'reserved', 'Trafikverket': 'reserved', 'administratör': 'reserved',
    'Kirill\u202eX': 'hidden', 'Kir\u200bill': 'hidden', 'Kirill\u00ad': 'hidden', 'Kirill\u0007': 'hidden', 'A\ufeffB': 'hidden'
  };
  Object.keys(bad).forEach(s => { const r = v(s); ok(!r.ok && r.error === bad[s], `rejects ${JSON.stringify(s)} as ${bad[s]} (got ${r.ok ? 'ok' : r.error})`); });
  ok(!v(null).ok && !v(undefined).ok && !v({}).ok && !v(['Kirill']).ok, 'non-strings are rejected, never thrown on');
  ok(norm(12) === '12' && !v(12).ok, 'normalize coerces for display, validate does not');
  ok(RESERVED.every(w => !v(w).ok), 'every reserved word is refused');
  ok(Array.from(v('Åsa Ödegård-Öberg').value).length <= 30, 'accented names are measured in code points');
  ok(v('a'.repeat(30)).ok && !v('a'.repeat(31)).ok, 'the length limit is exactly 30');
}

// ---- day history, streak and daily goal
{
  const { dailyProgress, DAILY_GOAL, prevDay } = require('../packages/core/src/progress.js');
  const learner = require('../packages/core/src/learner.js');
  const item = { id: 'q.fordon.001', topic: 't', difficulty: 2, fact_ids: ['rf.fordon.a.b'] };
  const at = (y, m, d, h) => new Date(y, m - 1, d, h === undefined ? 10 : h).getTime();

  // recording
  let l = learner.emptyLearner();
  l = learner.record(l, item, true, at(2026, 12, 4));
  l = learner.record(l, item, false, at(2026, 12, 4, 23));
  eq(l.days, { '2026-12-04': 2 }, 'both answers land on the same local day');
  eq(learner.dayKey(at(2026, 1, 5, 0)), '2026-01-05', 'dayKey is local midnight, not UTC');
  eq(learner.dayKey(at(2026, 12, 31, 23)), '2026-12-31', 'and late evening is still the same day');

  // bounded
  let big = learner.emptyLearner();
  for (let i = 0; i < learner.MAX_DAYS + 40; i++) big = learner.record(big, item, true, at(2026, 1, 1) + i * 86400000);
  eq(Object.keys(big.days).length, learner.MAX_DAYS, 'the day history is capped');
  ok(Object.keys(big.days).sort().slice(-1)[0] === learner.dayKey(at(2026, 1, 1) + (learner.MAX_DAYS + 39) * 86400000),
     'and keeps the most recent days, not the first ones');

  // merging two devices
  const phone = { days: { '2026-12-01': 3, '2026-12-02': 1 } };
  const laptop = { days: { '2026-12-02': 4, '2026-12-03': 2 } };
  eq(learner.merge(phone, laptop).days, { '2026-12-01': 3, '2026-12-02': 4, '2026-12-03': 2 }, 'days merge by the larger count');
  eq(learner.merge(phone, laptop).days, learner.merge(laptop, phone).days, 'and the merge is commutative');
  eq(learner.merge(phone, phone).days, learner.sanitize(phone).days, 'and idempotent, so a repeated sync cannot inflate a day');
  eq(learner.merge({ v: 2, days: undefined }, phone).days, learner.sanitize(phone).days, 'a v2 document contributes no days but loses none');

  // streak
  const now = at(2026, 12, 4);
  const S = d => dailyProgress({ days: d }, now);
  eq(S({ '2026-12-02': 5, '2026-12-03': 3, '2026-12-04': 6 }).streak, 3, 'three days in a row');
  eq(S({ '2026-12-02': 5, '2026-12-03': 3 }).streak, 2, 'nothing answered yet today keeps yesterday\'s streak alive');
  eq(S({ '2026-12-02': 5 }).streak, 0, 'but a whole day missed ends it');
  eq(S({ '2026-12-01': 9, '2026-12-04': 1 }).streak, 1, 'a gap does not count across it');
  eq(S({}).streak, 0, 'no history, no streak');
  eq(dailyProgress({}, now).goal, DAILY_GOAL, 'the goal has a default');
  eq(dailyProgress(null, now).streak, 0, 'a missing learner does not throw');
  eq(S({ '2026-11-30': 2, '2026-12-01': 2, '2026-12-02': 2, '2026-12-03': 2, '2026-12-04': 2 }).streak, 5, 'a streak crosses a month boundary');
  eq(prevDay('2027-01-01'), '2026-12-31', 'and a year boundary');
  eq(prevDay('2028-03-01'), '2028-02-29', 'and a leap day');

  // today and the goal
  const g = dailyProgress({ days: { '2026-12-04': 6 } }, now);
  eq(g.today, 6, 'today is counted'); ok(!g.goalMet && g.answeredToday, 'six of ten is started but not met');
  ok(dailyProgress({ days: { '2026-12-04': 10 } }, now).goalMet, 'ten of ten meets it');
  ok(dailyProgress({ days: { '2026-12-04': 99 } }, now).goalMet, 'and more than ten still counts as met');
  eq(dailyProgress({ days: { '2026-12-04': 3 } }, now, 3).goalMet, true, 'the goal can be set per call');
}

// ---- licence progress (the start page)
{
  const { areaBreakdown, weakestAreas, stageFor, STAGES } = require('../packages/core/src/progress.js');
  const empty = areaBreakdown({ thetas: {}, attempts: {} }, items);
  eq(empty.length, new Set(items.map(q => q.area)).size, 'one row per area in the bank');
  eq(empty.reduce((s, b) => s + b.items, 0), items.length, 'every question is counted exactly once');
  ok(empty.every(b => !b.enough && b.attempts === 0), 'with no answers no area claims to have enough data');
  ok(empty.every(b => b.p > 0 && b.p < 1), 'the prior gives a middling estimate, never 0 or 1');

  const area0 = items[0].area;
  const strong = { thetas: {}, attempts: {} };
  items.filter(q => q.area === area0).forEach(q => { strong.thetas[q.topic] = 4; strong.attempts[q.topic] = 10; });
  const b2 = areaBreakdown(strong, items);
  const mine = b2.find(b => b.area === area0);
  ok(mine.p > 0.9 && mine.enough, 'practising an area raises its estimate and unlocks it');
  ok(b2.filter(b => b.area !== area0).every(b => !b.enough), 'and leaves the other areas untouched');
  ok(weakestAreas(b2).every(b => b.enough), 'only areas with enough data are suggested for practice');
  eq(weakestAreas(b2).length, 1, 'with one area tried, only that one can be suggested');
  ok(weakestAreas(areaBreakdown({ thetas: {}, attempts: {} }, items)).length === 0, 'a new learner is given no weak areas');
  eq(areaBreakdown(null, items).length, empty.length, 'a missing learner does not throw');

  eq(stageFor(0).id, 'start', 'stage at 0'); eq(stageFor(1).id, 'ready', 'stage at 1');
  ok(STAGES.every((s, i) => i === 0 || s.from > STAGES[i - 1].from), 'stages are ordered and do not overlap');
  let prev = -1;
  for (let p = 0; p <= 1.0001; p += 0.01) { const s = stageFor(p); ok(s.index >= prev, 'stage never goes backwards as readiness rises'); prev = s.index; }
}

// ---- learning roadmap (chapters & levels)
{
  const rm = roadmap.build(items);
  eq(rm.chapters.map(c => c.area), AREAS.filter(a => items.some(q => q.area === a)), 'one chapter per area, in blueprint order');

  rm.chapters.forEach(c => {
    const regular = c.levels.slice(0, -1), exam = c.levels[c.levels.length - 1];
    eq(exam.kind, 'exam', 'the last level of every chapter is its chapter test');
    ok(regular.every(l => l.kind === 'level'), 'every other level is a regular level');
    regular.forEach(l => ok(l.itemIds.length >= roadmap.MIN_LEVEL_SIZE && l.itemIds.length <= roadmap.MAX_LEVEL_SIZE + roadmap.MIN_LEVEL_SIZE - 1,
      `${l.id} has a sane number of questions (got ${l.itemIds.length})`));
    ok(exam.itemIds.length > 0 && exam.itemIds.length <= roadmap.EXAM_SIZE, 'the chapter test is capped at EXAM_SIZE');
    eq(new Set(exam.itemIds).size, exam.itemIds.length, 'no duplicate items in a chapter test');
    // regular levels run easiest-first: a level's hardest item is never easier than the next level's easiest
    for (let i = 1; i < regular.length; i++) {
      const prevMax = Math.max(...regular[i - 1].itemIds.map(id => byId.get(id).difficulty));
      const curMin = Math.min(...regular[i].itemIds.map(id => byId.get(id).difficulty));
      ok(curMin >= prevMax || prevMax - curMin <= 1, `${regular[i].id} is not easier than the level before it`);
    }
  });
  eq(roadmap.build(items), rm, 'the roadmap is a pure, deterministic function of the bank');
  const allLevelIds = roadmap.flatten(rm).map(l => l.id);
  eq(new Set(allLevelIds).size, allLevelIds.length, 'every level id is unique across the whole roadmap');
  // every item in the bank is covered by exactly its area's regular levels (the chapter test only samples)
  rm.chapters.forEach(c => {
    const covered = c.levels.slice(0, -1).flatMap(l => l.itemIds);
    eq(covered.slice().sort(), items.filter(q => q.area === c.area).map(q => q.id).sort(), `${c.area}'s regular levels cover every item in the area exactly once`);
  });

  // chunk(): the building block behind level sizes
  for (let n2 = 1; n2 <= 40; n2++) {
    const parts = roadmap.chunk(Array.from({ length: n2 }, (_, i) => i));
    eq(parts.flat(), Array.from({ length: n2 }, (_, i) => i), `chunk(${n2}) keeps every item, in order`);
    ok(parts.every(p => p.length >= Math.min(n2, 2)), `chunk(${n2}) has no near-empty run`);
  }

  // percent / pass
  eq(roadmap.percent(0, 0), 0, 'percent of an empty level is 0, not NaN');
  eq(roadmap.percent(4, 5), 80, '4/5 is 80%');
  ok(roadmap.isPass(80) && !roadmap.isPass(79), 'the pass line is exactly PASS_PERCENT');

  // statuses(): a learner with no progress at all
  const fresh = roadmap.statuses(rm, {});
  eq(fresh[0].status, 'available', 'the very first level is always open');
  ok(fresh.slice(1).every(r => r.status === 'locked'), 'everything after it is locked until the first is passed');
  eq(roadmap.nextUp(rm, {}), fresh[0].level, 'nextUp points at the first level for a brand new learner');

  // passing a level opens exactly the next one, nothing more
  const first = fresh[0].level.id, second = fresh[1].level.id;
  const afterOne = roadmap.statuses(rm, { [first]: { best: 90, passed: true, attempts: 1 } });
  eq(afterOne[0].status, 'completed', 'a passed level shows as completed');
  eq(afterOne[0].best, 90, 'its best score is the real recorded score, never fabricated');
  eq(afterOne[1].status, 'available', 'passing level 1 opens level 2');
  ok(afterOne.slice(2).every(r => r.status === 'locked'), 'but nothing further opens yet');

  // a failed attempt keeps the level available (replayable) and does not advance the path
  const afterFail = roadmap.statuses(rm, { [first]: { best: 40, passed: false, attempts: 2 } });
  eq(afterFail[0].status, 'available', 'a level under the pass mark stays available, not completed');
  eq(afterFail[0].best, 40, 'the real best score is kept even on a fail');
  eq(afterFail[1].status, 'locked', 'and the next level stays locked');

  // a pass can never be taken away by a later, worse retry (recordLevel below); statuses() itself only
  // reads what is given it, so this is really a learner.js guarantee — checked there.
  eq(roadmap.chapterSummaries(rm, { [first]: { best: 100, passed: true, attempts: 1 } })[0].completed, 1,
    'chapterSummaries counts completed levels per chapter');

  // deterministic sampling: same bank in, same chapter test out, regardless of item order
  const shuffledItems = shuffle(items, rng('shuffle-for-roadmap-test'));
  eq(roadmap.build(shuffledItems), rm, 'item order in the bank does not change the roadmap');
}

// ---- learner.js: recording and merging roadmap-level progress
{
  const Lv = core.learner;
  let l = Lv.emptyLearner();
  eq(l.levels, {}, 'a fresh learner has no level history');
  l = Lv.recordLevel(l, 'rm.fordon.l00', 40, false);
  eq(l.levels['rm.fordon.l00'], { best: 40, passed: false, attempts: 1 }, 'first attempt is recorded as-is');
  l = Lv.recordLevel(l, 'rm.fordon.l00', 90, true);
  eq(l.levels['rm.fordon.l00'], { best: 90, passed: true, attempts: 2 }, 'a better, passing retry raises the best score and sets passed');
  l = Lv.recordLevel(l, 'rm.fordon.l00', 50, false);
  eq(l.levels['rm.fordon.l00'], { best: 90, passed: true, attempts: 3 }, 'a worse retry cannot undo a pass or lower the best score');

  // sanitize clamps / drops bad level entries, same spirit as thetas/srs above
  const dirtyLevels = Lv.sanitize({ levels: {
    'rm.fordon.l00': { best: 150, passed: true, attempts: 2 },     // best out of range, clamped to 100
    'rm.fordon.l01': { best: -5, passed: false, attempts: 1 },     // best out of range, clamped to 0
    'not-a-level-id': { best: 50, passed: true, attempts: 1 },     // bad id, dropped
    'rm.fordon.exam': { best: 'x', passed: true, attempts: 1 }     // non-numeric best, dropped
  } }).levels;
  eq(dirtyLevels, { 'rm.fordon.l00': { best: 100, passed: true, attempts: 2 }, 'rm.fordon.l01': { best: 0, passed: false, attempts: 1 } },
    'well-formed entries survive sanitize, with best clamped to 0–100');

  // merge: best and passed only ever grow (same reasoning as days/srs above)
  const phoneL = { levels: { 'rm.fordon.l00': { best: 60, passed: false, attempts: 2 } } };
  const laptopL = { levels: { 'rm.fordon.l00': { best: 90, passed: true, attempts: 1 }, 'rm.fordon.l01': { best: 70, passed: false, attempts: 1 } } };
  const mergedL = Lv.merge(phoneL, laptopL);
  eq(mergedL.levels['rm.fordon.l00'], { best: 90, passed: true, attempts: 2 }, 'merge keeps the higher best, the pass, and the higher attempt count');
  eq(mergedL.levels['rm.fordon.l01'], { best: 70, passed: false, attempts: 1 }, 'a level only one side has played comes through untouched');
  eq(Lv.merge(phoneL, laptopL), Lv.merge(laptopL, phoneL), 'merging levels is commutative');
  eq(Lv.merge(mergedL, phoneL).levels, mergedL.levels, 'merging levels is idempotent');
}

// ---- from a theory question to a junction situation (situations.match)
{
  const M = core.situations.match;
  const sc = [{ id: 'a', facts: ['f1'] }, { id: 'b', facts: ['f1', 'f2'] }, { id: 'c', facts: ['f3'] }, { id: 'd' }];
  eq(M(['f1', 'f2'], sc).map(s => s.id), ['b', 'a'], 'most facts in common first, then the scenarios\' own order');
  eq(M(['f3'], sc).map(s => s.id), ['c'], 'only a shared fact makes a match');
  eq(M(['f9'], sc), [], 'no shared fact: nothing offered');
  eq(M([], sc), [], 'a question without facts gets nothing');
  eq(M(['f1'], sc, 1).map(s => s.id), ['a'], 'the limit is kept');
  eq(M(['f1', 'f2'], sc.slice().reverse()).map(s => s.id), ['b', 'a'], 'ties keep the given order; more facts still win');

  // The real content: every junction scenario names at least one fact, each one in the catalog, and the bank items
  // that get a situation are exactly those sharing such a fact.
  const D = {}; new Function('window', 'module', require('fs').readFileSync(require('path').join(__dirname, '../apps/web/js/data.js'), 'utf8'))(D, undefined);
  const catalog = new Set(require('../packages/rule-catalog/src/index.js').load().facts.map(f => f.id));
  const links = require('../packages/rule-catalog/data/links.json').scenarios;   // the one source of scenario facts
  const scen = D.DS.SCENARIOS.map(s => Object.assign({}, s, { facts: links[s.id] || [] }));
  ok(scen.every(s => s.facts.length >= 1), 'every junction scenario names the rule facts it shows (links.json)');
  ok(D.DS.SCENARIOS.every(s => s.facts === undefined), 'scenario facts live only in links.json, not also in data.js');
  const unknown = [].concat(...scen.map(s => s.facts)).filter(f => !catalog.has(f));
  eq(unknown, [], 'every fact a scenario names is in the rule catalog');
  const shown = new Set([].concat(...scen.map(s => s.facts)));
  const withSituation = items.filter(q => M(q.fact_ids, scen).length);
  eq(withSituation.map(q => q.id), items.filter(q => q.fact_ids.some(f => shown.has(f))).map(q => q.id), 'a question gets a situation exactly when it shares a fact with one');
  ok(withSituation.length >= 10, `questions with a junction situation: ${withSituation.length} of ${items.length}`);
  ok(!M(byId.get('q.fordon.001').fact_ids, scen).length, 'a question about tyres is never answered with a junction');
}

// ---- XP and levels: derived from the learner document, never stored, never shrinking
{
  const X = core.xp, L = core.learner;
  eq(X.xpOf(L.emptyLearner()).total, 0, 'a new learner has 0 XP');
  eq(X.levelOf(0), { level: 1, into: 0, need: 150, total: 0 }, 'and is level 1 of 150');
  eq(X.levelOf(149).level, 1, '149 XP is still level 1');
  eq(X.levelOf(150), { level: 2, into: 0, need: 150, total: 150 }, '150 XP reaches level 2');
  eq(X.levelOf(4 * 150 + 60), { level: 5, into: 60, need: 150, total: 660 }, 'a flat 150 per level, as before');
  // The level shown before XP was derived was floor(legacy / 150) + 1. Adding theory answers on top can only
  // keep it or raise it - never lower it.
  for (const legacy of [0, 149, 150, 900, 4321]) {
    ok(X.levelOf(X.xpOf(L.emptyLearner(), legacy).total).level === Math.floor(legacy / 150) + 1, `old game XP ${legacy} keeps the level it had`);
  }
  let lr = L.emptyLearner();
  const q = items[0];
  for (let i = 0; i < 7; i++) lr = L.record(lr, q, i % 2 === 0, 1e12 + i);
  eq(X.xpOf(lr).fromAnswers, 70, 'every recorded answer is worth 10 XP, right or wrong');
  lr = L.recordLevel(lr, 'rm.fordon.l01', 90, true);
  lr = L.recordLevel(lr, 'rm.fordon.l02', 40, false);
  eq(X.xpOf(lr).fromLevels, 50, 'only passed roadmap levels give the level bonus');
  eq(X.xpOf(lr, 35).total, 70 + 50 + 35, 'old game XP from this browser is added on top');
  eq(X.xpOf(lr, -5).legacy, 0, 'a negative or junk legacy value counts as nothing');
  eq(X.xpOf(lr, 'x').legacy, 0, 'non-numeric legacy counts as nothing');
  const merged = L.merge(lr, L.emptyLearner());
  ok(X.xpOf(merged).total >= X.xpOf(lr).total, 'merging with another device never lowers XP');
  const trimmed = Object.assign({}, lr, { days: {} });
  eq(X.xpOf(trimmed).total, X.xpOf(lr).total, 'XP does not depend on the 90-day window');
  eq(X.xpOf({ answered: NaN, levels: null }).total, 0, 'a malformed document gives 0, not NaN');
}

console.log(`✔ core OK – ${n} assertions (exam assembly, scoring, rating, spaced repetition, practice picker, readiness, display names, licence progress, streak and daily goal, learning roadmap, question-to-situation, XP and levels)`);
