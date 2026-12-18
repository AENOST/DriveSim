#!/usr/bin/env node
// Tests for scripts/check-unity-assets.js (ADR-0015): builds small fake Unity trees in a temp folder and checks
// that the gate passes what it should and refuses what it should. A gate that never fails is no gate.
'use strict';
const fs = require('fs');
const os = require('os');
const path = require('path');
const { check } = require('../scripts/check-unity-assets.js');

let failed = 0, passed = 0;
function expect(name, cond) { if (cond) passed++; else { failed++; console.error('FAIL ' + name); } }

const HEADER = '| Path | Pack | Author | Licence | Source |\n|---|---|---|---|---|\n';
function tree(files, ledgerRows) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'unity-assets-'));
  fs.mkdirSync(path.join(root, 'apps/unity/Assets'), { recursive: true });
  if (ledgerRows !== null) fs.writeFileSync(path.join(root, 'apps/unity/ASSETS.md'), '# x\n\n' + HEADER + ledgerRows.join('\n') + '\n');
  for (const f of files) {
    const p = path.join(root, 'apps/unity/Assets', f);
    fs.mkdirSync(path.dirname(p), { recursive: true });
    fs.writeFileSync(p, 'x');
  }
  return root;
}
const row = (p, lic = 'CC0-1.0', src = 'https://example.org/pack') => `| ${p} | Pack | Someone | ${lic} | ${src} |`;
const has = (probs, text) => probs.some(p => p.includes(text));

// 1. Empty project, empty ledger: fine.
expect('empty passes', check(tree([], [])).length === 0);

// 2. No ledger at all: refused.
expect('missing ledger refused', has(check(tree([], null)), 'ASSETS.md is missing'));

// 3. A listed CC0 folder with metas: fine.
expect('listed folder passes', check(tree(
  ['ThirdParty/Trees/Birch.fbx', 'ThirdParty/Trees/Birch.fbx.meta', 'ThirdParty/Trees.meta'],
  [row('Trees/')])).length === 0);

// 4. Unlisted file under ThirdParty: refused.
expect('unlisted refused', has(check(tree(
  ['ThirdParty/Houses/Villa.fbx', 'ThirdParty/Houses/Villa.fbx.meta'], [])), 'is not listed'));

// 5. Missing .meta: refused.
expect('missing meta refused', has(check(tree(
  ['ThirdParty/Trees/Birch.fbx'], [row('Trees/')])), 'has no .meta'));

// 6. CC-BY and other licences: refused.
expect('CC-BY refused', has(check(tree(
  ['ThirdParty/Trees/Birch.fbx', 'ThirdParty/Trees/Birch.fbx.meta'], [row('Trees/', 'CC-BY-4.0')])), 'only CC0-1.0'));

// 7. Source not https: refused.
expect('http source refused', has(check(tree(
  ['ThirdParty/Trees/Birch.fbx', 'ThirdParty/Trees/Birch.fbx.meta'], [row('Trees/', 'CC0-1.0', 'http://x')])), 'https URL'));

// 8. Stale row: refused.
expect('stale row refused', has(check(tree([], [row('Gone/')])), 'does not exist'));

// 9. A model outside ThirdParty: refused.
expect('model outside ThirdParty refused', has(check(tree(['DriveSim/Car.fbx'], [])), 'belong under Assets/ThirdParty'));

// 10. Path escape: refused.
expect('path escape refused', has(check(tree([], [row('../secrets/')])), 'bad path'));

// 11. A single-file row covers only that file.
expect('file row is exact', has(check(tree(
  ['ThirdParty/Props/Bench.fbx', 'ThirdParty/Props/Bench.fbx.meta', 'ThirdParty/Props/Bin.fbx', 'ThirdParty/Props/Bin.fbx.meta'],
  [row('Props/Bench.fbx')])), 'Props/Bin.fbx is not listed'));

// 12. The real repo passes.
expect('repo passes', check(path.join(__dirname, '..')).length === 0);

console.log(`unity-assets: ${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
