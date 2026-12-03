# Adding a language

The language picker (Inställningar → Språk) is driven by one registry: `apps/web/js/i18n.js`.

1. **Register it** in `LANGUAGES` (code, native name, English name, `dir`: `ltr`/`rtl`) with `status: 'planned'`. It then appears in the picker as *Kommer snart*.
2. **Translate every text.** All texts live in `apps/web/js/data.js` as `{ sv, en, … }` objects (`T(sv, en)`); add the new code as a key to each one. Run `node tests/i18n.js` – it lists the coverage per language and which texts are missing.
3. **Switch it on:** set `status: 'complete'`. The test then *fails* unless every text exists in that language, so a half-translated language cannot ship by accident.
4. **Right-to-left (Arabic):** `dir: 'rtl'` flips the page automatically (`<html dir>`), arrows mirror, and the road board stays left-to-right on purpose (traffic geometry is not mirrored). Check it visually – see the checklist below.
5. The question bank (`packages/question-bank`) is separate: its validator currently accepts only `sv` and `en`; widen `LANGS` there when the first extra language's questions exist.

## RTL visual checklist
Run `python3 -m http.server 8123 --directory apps/web`, open the app and look at: header, mode cards, quiz choices (number badges), result screen, settings. Numerals, mixed Latin text (e.g. "B1", "km/h") and the "→/←" arrows are the usual problems.

## Quality rule for translated rule texts
Translations of traffic rules must be reviewed by a speaker before `complete`: a wrong word in a rule is a wrong rule. Machine translation is fine for a first draft only.
