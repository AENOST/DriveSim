# DriveSim 🚦

**Lär dig svenska trafikregler – genom att spela.**
*Learn Swedish traffic rules – by playing.*

An interactive learning game for the Swedish rules of the road (*trafikregler*).
Swedish and English. No install, no build step, no accounts.

**▶ Play it:** <https://aenost.github.io/DriveSim/> *(live once GitHub Pages is switched on, see below)*

<p>
  <img src="docs/screenshots/home.png" alt="DriveSim start screen" width="32%">
  <img src="docs/screenshots/junction.png" alt="Intersection Challenge: three cars at a junction with the correct passing order" width="32%">
  <img src="docs/screenshots/quiz.png" alt="Rule Quiz with instant feedback" width="32%">
</p>

---

## What's in it

| Mode | What you do |
|---|---|
| 🚦 **Korsningsutmaningen** *(Intersection Challenge)* | Look at a junction from above. Who may go first? Then watch the correct order play out. 14 junctions. |
| ❓ **Regelquiz** *(Rule Quiz)* | Quick questions on alcohol limits, winter tyres, parking distances, phone use, crossings, emergency vehicles. 26 questions. |
| 🛑 **Vägmärken** *(Road Signs)* | What does this sign mean? 10 signs. |

**Topics covered:** högerregeln · väjningsplikt & STOP · huvudled · traffic lights · pedestrian & cycle crossings · roundabouts · speed · alcohol · tyres · stopping & parking · phone in the car · emergency vehicles · police signals.

**Game feel:** rounds of 8–10, instant feedback with the rule explained and its source, points and streaks, levels, and a "practise more on" list built from your mistakes. Progress is saved in your own browser (`localStorage`) and nothing leaves your device, unless you choose to sign in: optional e-mail-code accounts sync only your learning data (answers, level per topic, review schedule) to Supabase (off until the deployment is configured, see ADR-0010).

**Keyboard:** press `1`–`4` to answer, `Enter` for next.

---

## Run it

Open `apps/web/index.html` in a browser. That's it.

Or serve it locally:

```bash
python3 -m http.server 8000 --directory apps/web   # then open http://localhost:8000
```

## Put it online (GitHub Pages)

Repo → **Settings → Pages → Build and deployment → Deploy from a branch → `main` / `(root)` → Save.**
After about a minute the game is live at `https://<your-user>.github.io/DriveSim/` (the root `index.html` redirects to `apps/web/`).

---

## How it works

```
apps/web/index.html         page shell
apps/web/css/style.css      look and feel
apps/web/js/data.js         ALL content: junctions, questions, signs, UI text  ← edit here to add rules
apps/web/js/board.js        SVG junction / road / sign drawing + the animation
apps/web/js/app.js          game flow, scoring, progress, Swedish/English switch
tests/validate.js           content sanity checks
packages/rule-catalog/      sourced traffic-rule facts (single source of truth)
packages/question-bank/     teoriprov questions (sv/en) written from those facts
packages/core/              pure logic: exam assembly, scoring, skill model, spaced repetition
scripts/build-web.js        bundles the packages for the web app (run `npm run build:web` after changing them; `npm test` fails if stale)
docs/design/                architecture & design specification, ADRs
docs/review/                generated review checklists
docs/screenshots/           images used in this README
.github/                    CI (tests, secret scan, CodeQL) and Dependabot
backend/supabase/           database schema, row-level security and tests
```

Plain HTML, CSS and JavaScript. No framework, no dependencies.

### Check the content

```bash
node tests/validate.js   # or: npm test
```

Verifies that every junction has a real answer, the passing order starts with that answer, every road arm exists, the right-hand-rule chains add up, and every question and sign has both Swedish **and** English text.

### Add a junction

Add an object to `SCENARIOS` in `apps/web/js/data.js`:

```js
{ id: 'h7', topic: 'hogerregel', arms: 'NESW',
  cars: [{ id: 'YOU', from: 'S', dir: 'straight' }, { id: 'A', from: 'E', dir: 'left' }],
  answer: 'A', order: ['A', 'YOU'],
  exp: T('Svensk förklaring…', 'English explanation…'), src: 'Transportstyrelsen' }
```

- `from`: the arm a car enters from (`N`, `E`, `S`, `W`). You always start at the bottom (`S`).
- `dir`: `straight`, `left` or `right`.
- Optional: `signs: { E: 'yield' }` (`yield` / `stop` / `main`), `lights: { S: 'green' }`, `zebra: ['S']`.

Then run `node tests/validate.js`.

### Add a quiz question

Add to `QUESTIONS` in `apps/web/js/data.js`: a topic, the question, 3–4 options (each in `sv` and `en`), the index of the correct one, an explanation and a source. Answer order is shuffled in-game.

---

## Design & architecture

The next phase (realistic theory test + future 3D driving simulator) is specified before implementation:
see [`docs/design/`](docs/design/00-overview.md) – overview, theory-test system, 3D foundation, platform, threat model, roadmap, open questions and [ADRs](docs/design/adr/).

## Roadmap

- [ ] 🚗 **Driving mode**: steer a car with the keyboard, keep to speed limits, stop for crossings
- [ ] More junctions (more signs, cycle crossings, 2+1 roads, merging)
- [ ] ⏱ Timed mock theory test (*teoriprov*-style)
- [ ] More road signs (warning signs, mandatory signs)
- [ ] Installable on phone (PWA, works offline)

Ideas welcome. Open an issue.

---

## Sources

Rules are taken from official Swedish sources, and each answer in the game shows its source:
[Transportstyrelsen](https://www.transportstyrelsen.se) ·
[Polisen](https://polisen.se) ·
[Trafikverket](https://www.trafikverket.se) ·
*Trafikförordning (1998:1276)*.

> **Disclaimer:** this is a practice game, not an official source.
> Rules change. Always check current rules with Transportstyrelsen, and use an accredited driving school for your *körkort*.

*Originally started as an experiment with Claude Code in VS Code.*
