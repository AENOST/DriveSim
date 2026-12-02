/* Question bank checks.  Run:  node tests/questions.js  */
'use strict';
const assert = require('assert');
const Catalog = require('../packages/rule-catalog/src/index.js');
const Bank = require('../packages/question-bank/src/index.js');

const cat = Catalog.load();
const items = Bank.load();
const errs = Bank.validate(items, cat);
assert.strictEqual(errs.length, 0, 'Question bank errors:\n  ' + errs.join('\n  '));

const s = Bank.stats(items, cat);
assert.ok(s.total >= 50, `expected at least 50 questions, got ${s.total}`);
Bank.AREAS.forEach(a => assert.ok(s.byArea[a] >= 3, `area ${a} has too few questions (${s.byArea[a]})`));

// Answer keys must not cluster in one position (exam-taking heuristics must not work).
for (const [pos, n] of Object.entries(s.correctPos)) {
  assert.ok(n / s.total <= 0.5, `correct answer is option "${pos}" in ${n}/${s.total} items – shuffle positions`);
}
assert.ok(s.correctPos.a > 0 && s.correctPos.b > 0 && s.correctPos.c > 0, 'correct answers should appear in a, b and c');

// Nothing is human-approved yet unless a reviewer says so – make that visible, not silent.
console.log(`✔ question bank OK – ${s.total} items (` + Bank.AREAS.map(a => `${a} ${s.byArea[a]}`).join(', ') +
  `); difficulty ${s.byDiff[1]}/${s.byDiff[2]}/${s.byDiff[3]}; correct a/b/c/d = ${s.correctPos.a}/${s.correctPos.b}/${s.correctPos.c}/${s.correctPos.d}; ` +
  `${s.factsUsed} facts used (${Math.round(s.factCoverage * 100)}% of high-confidence); ${s.approved} human-approved`);

// ---- the validator itself must catch broken items (negative tests)
const clone = o => JSON.parse(JSON.stringify(o));
const base = clone(items[0]);
const expectError = (name, mutate, re) => {
  const q = clone(base); mutate(q);
  const e = Bank.validate([q], cat);
  assert.ok(e.some(m => re.test(m)), `validator missed: ${name} (got: ${e.join(' | ') || 'no errors'})`);
};
expectError('correct not among options', q => { q.correct = 'd'; }, /not one of the options/);
expectError('duplicate option text', q => { q.options[1].text = clone(q.options[0].text); }, /duplicate option text/);
expectError('missing English', q => { q.stem.en = ''; }, /stem\.en/);
expectError('unknown fact', q => { q.fact_ids = ['rf.fordon.dack.finns-inte']; }, /unknown fact/);
expectError('no facts', q => { q.fact_ids = []; }, /fact_ids required/);
expectError('unknown field', q => { q.extra = 1; }, /unknown field/);
expectError('too few options', q => { q.options = q.options.slice(0, 1); }, /needs 2–4 options/);
expectError('unsupported language', q => { q.stem.de = 'Hallo'; }, /unsupported language/);
expectError('approved before fact', q => { q.review = 'approved'; }, /fact is not approved/);
const medium = cat.facts.find(f => f.confidence === 'medium');
expectError('medium-confidence fact', q => { q.fact_ids = [medium.id]; q.area = medium.area; q.topic = medium.topic; q.id = `q.${medium.area}.999`; }, /medium-confidence/);
assert.ok(Bank.validate([clone(base), clone(base)], cat).some(m => /duplicate id/.test(m)), 'validator missed duplicate ids');
console.log('✔ question validator rejects 11 kinds of broken items');
