#!/usr/bin/env node
/* Generates the instructor's voice clips (ADR-0014) from packages/sim-contracts/voice/phrases.json with Azure AI
 * Speech, one MP3 per line, into apps/unity/Assets/DriveSim/Voice/Resources/voice/<lang>/<key>.mp3.
 *
 * MP3, not Ogg: Azure's Ogg output is Opus, which Unity cannot decode at runtime. Unity imports the MP3s as
 * ordinary AudioClips and recompresses them for each platform when it builds.
 *
 * The key stays on YOUR machine. It is read from the environment and never written anywhere:
 *   PowerShell:  $env:AZURE_SPEECH_KEY = "..."; $env:AZURE_SPEECH_REGION = "swedencentral"
 *   then:        node scripts/generate-voice.js
 *
 * Options:  --lang sv|en|all (default all)   --voice-sv NAME   --voice-en NAME   --force (redo existing clips)
 *           --list (show the available voices for sv-SE and en-GB and stop)
 *
 * Re-running is cheap: a clip is only made again when its line changed. Each language folder gets a
 * manifest.json of key -> the exact text the clip says, and npm test fails if a clip is out of date.
 * No dependencies; needs Node 18+ for fetch. */
'use strict';
const fs = require('fs');
const path = require('path');

const ROOT = path.join(__dirname, '..');
const PHRASES = path.join(ROOT, 'packages/sim-contracts/voice/phrases.json');
const OUT = path.join(ROOT, 'apps/unity/Assets/DriveSim/Voice/Resources/voice');
const LOCALES = { sv: 'sv-SE', en: 'en-GB' };
const DEFAULT_VOICES = { sv: 'sv-SE-SofieNeural', en: 'en-GB-SoniaNeural' };

const arg = (name, dflt) => { const i = process.argv.indexOf(name); return i > 0 ? process.argv[i + 1] : dflt; };
const flag = name => process.argv.includes(name);

const key = process.env.AZURE_SPEECH_KEY, region = process.env.AZURE_SPEECH_REGION;
if (!key || !region) {
  console.error('Set AZURE_SPEECH_KEY and AZURE_SPEECH_REGION first (see the top of this file).');
  process.exit(1);
}
// AZURE_SPEECH_BASE only exists so the flow can be tested against a local stand-in; leave it unset.
const base = process.env.AZURE_SPEECH_BASE || `https://${region}.tts.speech.microsoft.com`;
const headers = { 'Ocp-Apim-Subscription-Key': key, 'User-Agent': 'DriveSim-voice-generator' };

const escapeXml = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&apos;');
const sleep = ms => new Promise(r => setTimeout(r, ms));

async function voices() {
  const r = await fetch(`${base}/cognitiveservices/voices/list`, { headers });
  if (!r.ok) throw new Error(`voice list: HTTP ${r.status} ${await r.text()}`);
  return r.json();
}

async function synth(text, voice, locale) {
  const ssml = `<speak version='1.0' xml:lang='${locale}'><voice name='${voice}'>${escapeXml(text)}</voice></speak>`;
  for (let attempt = 1; ; attempt++) {
    const r = await fetch(`${base}/cognitiveservices/v1`, {
      method: 'POST',
      headers: { ...headers, 'Content-Type': 'application/ssml+xml', 'X-Microsoft-OutputFormat': 'audio-24khz-48kbitrate-mono-mp3' },
      body: ssml,
    });
    if (r.ok) return Buffer.from(await r.arrayBuffer());
    if (r.status === 429 && attempt < 6) { await sleep(1000 * attempt * attempt); continue; }   // the free tier rate-limits
    throw new Error(`HTTP ${r.status}: ${await r.text()}`);
  }
}

(async () => {
  const all = await voices();
  if (flag('--list')) {
    for (const loc of Object.values(LOCALES)) console.log(loc + ': ' + all.filter(v => v.Locale === loc).map(v => `${v.ShortName} (${v.Gender})`).join(', '));
    return;
  }
  const phrases = JSON.parse(fs.readFileSync(PHRASES, 'utf8')).languages;
  const want = arg('--lang', 'all');
  const langs = want === 'all' ? Object.keys(LOCALES) : [want];
  let made = 0, kept = 0;
  for (const lang of langs) {
    if (!LOCALES[lang] || !phrases[lang]) throw new Error(`unknown language ${lang}`);
    const voice = arg('--voice-' + lang, DEFAULT_VOICES[lang]);
    if (!all.some(v => v.ShortName === voice)) {
      throw new Error(`voice ${voice} is not offered in ${region}. Run with --list to see the ones that are.`);
    }
    const dir = path.join(OUT, lang);
    fs.mkdirSync(dir, { recursive: true });
    const manifestPath = path.join(dir, 'manifest.json');
    const manifest = fs.existsSync(manifestPath) ? JSON.parse(fs.readFileSync(manifestPath, 'utf8')) : { voice, clips: {} };
    if (manifest.voice !== voice) manifest.clips = {};   // a different voice redoes everything, or the set would be mixed
    manifest.voice = voice;
    for (const [k, text] of Object.entries(phrases[lang])) {
      const file = path.join(dir, k + '.mp3');
      if (!flag('--force') && fs.existsSync(file) && manifest.clips[k] === text) { kept++; continue; }
      fs.writeFileSync(file, await synth(text, voice, LOCALES[lang]));
      manifest.clips[k] = text;
      fs.writeFileSync(manifestPath, JSON.stringify(manifest, null, 2) + '\n');   // after every clip, so a stopped run resumes
      made++;
      process.stdout.write(`\r${lang}: ${made} made, ${kept} unchanged`);
    }
    // A clip whose line no longer exists would never play; take it out rather than ship dead weight.
    for (const f of fs.readdirSync(dir)) {
      const k = f.replace(/\.mp3(\.meta)?$/, '');
      if (f.endsWith('.mp3') && !(k in phrases[lang])) {
        fs.unlinkSync(path.join(dir, f));
        if (fs.existsSync(path.join(dir, f + '.meta'))) fs.unlinkSync(path.join(dir, f + '.meta'));
        delete manifest.clips[k];
      }
    }
    fs.writeFileSync(manifestPath, JSON.stringify(manifest, null, 2) + '\n');
    console.log(`\n${lang}: done with ${voice}`);
  }
  console.log(`${made} clips made, ${kept} already up to date. Commit apps/unity/Assets/DriveSim/Voice, .meta files included.`);
})().catch(e => { console.error('\n' + e.message); process.exit(1); });
