#!/usr/bin/env node
/*
 * Checks that every third-party 3D asset in the Unity project is CC0 and listed in apps/unity/ASSETS.md
 * (ADR-0015). The repo is public, so a model with the wrong licence would be redistributed to anyone who clones
 * it; this gate stops that before merge.
 *
 * Fails when:
 *   - a model file (fbx, obj, glb, gltf, dae, blend, 3ds, max) anywhere under apps/unity/Assets is not covered by a row
 *   - any file under apps/unity/Assets/ThirdParty is not covered, or has no .meta next to it
 *   - a row's licence is not CC0-1.0, or its source is not an https URL
 *   - a row points at a path that does not exist
 *
 * Run: node scripts/check-unity-assets.js            (exits 1 on any problem)
 *      node scripts/check-unity-assets.js --check    (same; accepted so it reads like the other gates in npm test)
 *      ROOT=/some/dir node scripts/check-unity-assets.js   (check another tree; used by tests/unity-assets.js)
 */
'use strict';
const fs = require('fs');
const path = require('path');

const MODEL_EXT = new Set(['.fbx', '.obj', '.glb', '.gltf', '.dae', '.blend', '.3ds', '.max']);
const LICENCE = 'CC0-1.0';

function walk(dir, out) {
  if (!fs.existsSync(dir)) return out;
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) walk(p, out); else out.push(p);
  }
  return out;
}

function parseLedger(text) {
  const rows = [];
  const lines = text.split(/\r?\n/);
  let inTable = false;
  lines.forEach((line, i) => {
    const t = line.trim();
    if (!t.startsWith('|')) { inTable = false; return; }
    const cells = t.replace(/^\|/, '').replace(/\|$/, '').split('|').map(c => c.trim());
    if (!inTable) { inTable = cells[0].toLowerCase() === 'path'; return; }   // header row
    if (cells.every(c => /^:?-+:?$/.test(c))) return;                        // separator row
    rows.push({ line: i + 1, path: cells[0].replace(/^`|`$/g, ''), pack: cells[1], author: cells[2], licence: cells[3], source: cells[4] });
  });
  return rows;
}

function check(root) {
  const unity = path.join(root, 'apps/unity');
  const assets = path.join(unity, 'Assets');
  const third = path.join(assets, 'ThirdParty');
  const ledgerPath = path.join(unity, 'ASSETS.md');
  const problems = [];

  if (!fs.existsSync(ledgerPath)) return ['apps/unity/ASSETS.md is missing'];
  const rows = parseLedger(fs.readFileSync(ledgerPath, 'utf8'));

  for (const r of rows) {
    const where = `ASSETS.md line ${r.line}`;
    if (!r.path || r.path.includes('..') || path.isAbsolute(r.path)) { problems.push(`${where}: bad path "${r.path}"`); continue; }
    if (r.licence !== LICENCE) problems.push(`${where}: licence is "${r.licence}", only ${LICENCE} is allowed (ADR-0015)`);
    if (!/^https:\/\/\S+$/.test(r.source || '')) problems.push(`${where}: source must be an https URL`);
    if (!r.pack) problems.push(`${where}: pack is empty`);
    if (!r.author) problems.push(`${where}: author is empty`);
    if (!fs.existsSync(path.join(third, r.path))) problems.push(`${where}: ThirdParty/${r.path} does not exist`);
  }

  const covered = rel => rows.some(r => r.path.endsWith('/') ? rel.startsWith(r.path) : rel === r.path);

  for (const f of walk(third, [])) {
    if (f.endsWith('.meta')) continue;
    const rel = path.relative(third, f).split(path.sep).join('/');
    if (!covered(rel)) problems.push(`ThirdParty/${rel} is not listed in apps/unity/ASSETS.md`);
    if (!fs.existsSync(f + '.meta')) problems.push(`ThirdParty/${rel} has no .meta (open the project in Unity and commit it)`);
  }

  for (const f of walk(assets, [])) {
    if (!MODEL_EXT.has(path.extname(f).toLowerCase())) continue;
    if (f.startsWith(third + path.sep)) continue;   // already checked above
    problems.push(`${path.relative(root, f).split(path.sep).join('/')}: 3D models belong under Assets/ThirdParty/ with a row in ASSETS.md`);
  }

  return problems;
}

if (require.main === module) {
  const root = process.env.ROOT ? path.resolve(process.env.ROOT) : path.join(__dirname, '..');
  const problems = check(root);
  if (problems.length) {
    console.error('Unity assets: ' + problems.length + ' problem(s)\n  - ' + problems.join('\n  - '));
    process.exit(1);
  }
  console.log('Unity assets: ledger OK (CC0 only, every third-party file listed)');
}

module.exports = { check, parseLedger };
