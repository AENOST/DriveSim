# DriveSim 🚦

An interactive game for learning **Swedish traffic rules** (*trafikregler*).
Swedish and English, no install, no build step.

## Play modes

| Mode | What you do |
|---|---|
| **Korsningsutmaningen** (Intersection Challenge) | Look at a junction from above. Who goes first? Then watch the correct order play out. |
| **Regelquiz** (Rule Quiz) | Quick questions: alcohol limit, winter tyres, parking distances, phone, crossings… |
| **Vägmärken** (Road Signs) | What does this sign mean? |

Points, streaks, levels and a "practise more on" list are saved in your browser (`localStorage`).

## Run it

Open `index.html` in a browser. That's it.

Or serve it locally:

```bash
python3 -m http.server 8000   # then open http://localhost:8000
```

## Put it online (GitHub Pages)

Repo → **Settings → Pages → Deploy from a branch → `main` / root**.
The game then lives at `https://<your-user>.github.io/DriveSim/`.

## Check the content

```bash
node tests/validate.js
```

Checks every junction (answer is a real car, passing order starts with the answer, arms exist),
re-derives the right-hand-rule chains, and makes sure every question and sign has Swedish **and** English text.

## Project layout

```
index.html        page shell
css/style.css     look and feel
js/data.js        ALL content: junctions, questions, signs, UI text (edit here to add rules)
js/board.js       SVG junction/road/sign drawing + animation
js/app.js         game flow, scoring, progress, language switch
tests/validate.js content sanity checks
```

### Adding a junction

Add an object to `SCENARIOS` in `js/data.js`:

```js
{ id: 'h7', topic: 'hogerregel', arms: 'NESW',
  cars: [{ id: 'YOU', from: 'S', dir: 'straight' }, { id: 'A', from: 'E', dir: 'left' }],
  answer: 'A', order: ['A', 'YOU'],
  exp: T('Svensk förklaring…', 'English explanation…'), src: 'Transportstyrelsen' }
```

`from` is the arm a car enters from (`N`, `E`, `S`, `W`), `dir` is `straight`, `left` or `right`.
Optional: `signs: { E: 'yield' }` (`yield` / `stop` / `main`), `lights: { S: 'green' }`, `zebra: ['S']`.
Then run `node tests/validate.js`.

## Sources

Rules are taken from official Swedish sources:
[Transportstyrelsen](https://www.transportstyrelsen.se), [Polisen](https://polisen.se),
[Trafikverket](https://www.trafikverket.se) and the *Trafikförordning (1998:1276)*.
Each answer shows its source in the game.

> **Disclaimer:** this is a practice game, not an official source.
> Rules change – always check current rules with Transportstyrelsen.
