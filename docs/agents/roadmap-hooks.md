# Roadmap hooks — for restyling the level map and the start-page strip

The roadmap ("Din väg genom provet") has two views: the **map** (`apps/web/js/roadmap.js`, `map()`) and a
**strip on the start page** (`homeStrip()`), shown once the learner has played at least one level.

Core landed the structure, the hooks and a baseline look. **The look is the Visual lane's to replace.**
This page is what you can change freely, what you must keep, and why.

## What you can change freely

- Every **class name** (`rm-route`, `rm-step`, `rm-node`, `rm-home`, …). Nothing in JS or the tests
  selects on them.
- The whole **baseline CSS block** at the end of `apps/web/css/style.css`, headed
  `learning roadmap: the map and the start-page strip`. Rewrite it, move it, delete it.
- Layout. A winding road, a vertical timeline, a horizontal scroller: all fine. The route is an
  ordered list of chapters, each an ordered list of steps. You can wrap that in other elements as long
  as the hooks below stay on the elements they describe.

The quickest change is the `--rm-*` custom properties at the top of that block: node size, gap, road
thickness, and the four state colours (`--rm-done`, `--rm-open`, `--rm-current`, `--rm-locked`).

## The frozen hooks (do not rename; `tests/e2e/roadmap.py` drives the app through them)

| Hook | On | Meaning |
|---|---|---|
| `data-rmmap` | map `<section>` | the map screen |
| `data-rmroute` | `<ol>` | the route: chapters in path order (map), or chapter stops (strip) |
| `data-rmchapter="<area>"` | chapter `<li>` | one exam area, e.g. `fordon`, `miljo` |
| `data-rmchapter-state` | chapter `<li>` | `done` (every level passed), `active` (something open), `locked` |
| `data-rmstep` | level `<li>` | one level on the map |
| `data-rmstatus` | level `<li>` | `completed`, `available`, `locked` |
| `data-rmkind` | level `<li>` | `level` or `exam` (the chapter test, always last in its chapter) |
| `data-rmcurrent` | level `<li>`, strip chapter `<li>` | the next level to play (present on exactly one) |
| `data-rmlevel="<id>"` | level `<button>` | opens that level; `disabled` when locked |
| `data-rmbest` | `<small>` | the learner's best score on that level |
| `data-rmsummary` | `<p>` | "N av M nivåer klara" |
| `data-rmhome` | strip `<section>` | the start-page strip |
| `data-rmhome` on Home | `.rm-home--dashboard` | one bend of the map (the same `data-rmmap` markup, at most 8 stops) and a bar with all five chapters |
| `data-rmreward` | map stop `<li>`, last in its chapter | `locked`, or `open` once the chapter test is passed; `data-rmrewardopen="<area>"` opens its page (`data-rmrewardpage`) |
| `#fuel[data-fuel]` | header | litres left today (`fuel.js`); `data-rmfuelempty` is the page an empty tank leads to |
| `data-rmgo="<id>"` | `<button>` | "Fortsätt": straight into that level (app.js routes it) |
| `data-rm="…"` | buttons | `menu`, `map`, `start`, `retry`, `next`, `continue` |
| `data-mode="roadmap"` | buttons | opens the map (the mode card, "Visa kartan") |
| `data-rmdrive` | Home strip chapter `<span>`; map stop `<li>`; drive screen `<section>` | a guided driving exercise (ADR-0016). On Home one icon stands for the chapter's drives: `none` (the area has none), `planned` (coming), `locked` (the level it comes after is not passed), `available` (unlocked), `completed` (driven to a pass; needs driving data from the 3D game, so it does not appear yet) |
| `data-rmdriveopen="<id>"` | `<button>` | opens the drive's own screen (`data-rmdriveintro`), to read about it |
| `data-rmdriveoffer="<id>"` | result screen `<p>` | shown after passing a level that has a drive right after it |
| `data-rmdrive-id` | same `<span>` / `<li>` | the scenario id, e.g. `sc.trafikregler.korsningar`; absent when the state is `none` |

Needing one changed is legitimate: open an issue labelled `core` and wait, as `COLLABORATION.md` says.

## Rules that are not about looks (please keep them)

These come from `CLAUDE.md` §4. The tests check most of them.

1. **No number without data.** `data-rmbest` exists only on levels that were actually played. Never
   draw a percentage, bar or star on a level that has no `data-rmbest`. An unplayed level has no score,
   not 0%.
2. **Locked must not be told by colour alone.** The baseline uses dashes plus a lock icon (`.rm-lock`) as well as colour.
   Keep at least one non-colour cue. The button is also `disabled`, and its `aria-label` carries the
   status.
3. **A score below the pass mark must not look like a pass.** A failed attempt keeps
   `data-rmstatus="available"`; style its best score differently from a passed one (the baseline uses
   `--rm-best-short` vs `--rm-best-pass`).
4. **The current level must be findable.** It has `aria-current="step"` and "du är här / you are here"
   in its label. Any visual marker is extra, not a replacement.
5. **Motion stays optional.** The pulse on the current level is switched off by the existing
   `prefers-reduced-motion` rule; anything you add should be too.
6. **Both themes.** Text on a passed node uses `--rm-done-ink` (dark on dark theme, white on light) for
   contrast of at least 4.5:1. Check both if you change `--rm-done`.

## Known rough edges in the baseline

- On the map, each chapter's vertical road runs to the bottom of that chapter's list. It doesn't stop
  exactly at the last row when the levels wrap.
- In the dark theme, "open" (`--accentink`, gold) and "current" (`--yellow`) are close in hue. The
  current level is still distinct by its thicker ring and pulse.
- Trafikregler is 19 stops long, so it wraps into two or more rows on narrow screens.

## The driving exercises (added 2026-12-18, on the map since 2026-12-24, ADR-0016)

On the map a drive is a `<li class="rm-step rm-drive" data-rmkind="drive">` right after the level that opens it. It has
no `data-rmstep`, because it is not a level and is not counted. `data-rmstatus` is there only to borrow the open or locked look of
a level: a planned drive looks locked. **The styling is open**: a look of its own for `data-rmkind="drive"` is the Visual lane's.

Each chapter on the Home strip carries `data-rmdrive` with a real state, derived from the learner's recorded
chapter test (`packages/core/src/scenarios.js`). The steering-wheel icon can now be styled per state. Two rules:

- **`available` is not "playable here".** The exercises run in the 3D app, which has no web launch yet. Do not add
  a play button or link to it; the label already says it is played in the 3D app.
- **No state by colour alone.** The state is in `aria-label` and `title`; keep a non-colour cue (an icon or a
  lock) for `locked`, as for levels.
