/* Rule catalog checks.  Run:  node tests/catalog.js  */
'use strict';
const assert = require('assert');
const C = require('../packages/rule-catalog/src/index.js');

const cat = C.load();
const errs = C.validate(cat);
assert.strictEqual(errs.length, 0, 'Rule catalog errors:\n  ' + errs.join('\n  '));

const s = C.stats(cat);
assert.ok(s.total > 0, 'catalog is empty');
C.AREAS.forEach(a => assert.ok(s.byArea[a] > 0, `area ${a} has no facts`));

console.log(`✔ rule catalog OK – ${s.total} facts (` +
  C.AREAS.map(a => `${a} ${s.byArea[a]}`).join(', ') +
  `); ${s.high} high-confidence, ${s.approved} human-approved`);

// ---- links between game content and catalog facts
const fs = require('fs');
const path = require('path');
const D = require('../apps/web/js/data.js');
const links = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'packages', 'rule-catalog', 'data', 'links.json'), 'utf8'));
const factIds = new Set(cat.facts.map(f => f.id));
const check = (kind, items) => {
  const ids = new Set(items.map(i => i.id));
  for (const [id, fl] of Object.entries(links[kind])) {
    assert.ok(ids.has(id), `links.${kind}: unknown id ${id}`);
    assert.ok(Array.isArray(fl) && fl.length > 0, `links.${kind}.${id}: empty`);
    fl.forEach(fid => assert.ok(factIds.has(fid), `links.${kind}.${id}: unknown fact ${fid}`));
  }
  for (const id of Object.keys(links.unlinked[kind])) assert.ok(ids.has(id), `links.unlinked.${kind}: unknown id ${id}`);
  for (const i of items) {
    const linked = i.id in links[kind], un = i.id in links.unlinked[kind];
    assert.ok(linked || un, `${kind} ${i.id} is neither linked to a rule fact nor listed as unlinked`);
    assert.ok(!(linked && un), `${kind} ${i.id} is both linked and unlinked`);
  }
};
check('questions', D.QUESTIONS);
check('scenarios', D.SCENARIOS);
console.log(`✔ content links OK – ${Object.keys(links.questions).length}/${D.QUESTIONS.length} questions and ${Object.keys(links.scenarios).length}/${D.SCENARIOS.length} scenarios linked to verified facts`);
