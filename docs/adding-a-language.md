# Adding a language

The language picker (Inställningar → Språk) is driven by one registry: `apps/web/js/i18n.js`.

Swedish and English live next to each other in the data. Every other language is a **language pack**: translations in
`packages/translations/<code>.json`, built into `apps/web/js/lang/<code>.js`, downloaded only by people who choose it.

1. **Register it** in `LANGUAGES` (code, native name, English name, `dir`: `ltr`/`rtl`) with `status: 'planned'`. It then appears in the picker as *Kommer snart*.
2. **List what to translate:** `node scripts/language-pack.js todo <code>` prints every text that has no usable translation yet, as `{ key: { sv, en } }`. Write the translations to a file as `{ key: text }` and take them in with `node scripts/language-pack.js add <code> <file>`. `show <code>` prints what is there.
3. **Build:** `node scripts/language-pack.js build && node scripts/build-web.js`. It prints how much is covered and lists the translations it refused because a number or a `{placeholder}` differs from the source, or because they contain markup. If the number is right anyway, add `"numbersChecked": true`.
   **Switch it on** with a status: `draft` is selectable, labelled *Maskinöversatt, inte granskad* and never picked from the browser language. `complete` needs every text, and a speaker who has read them; the test fails if a text is missing.

   **When a Swedish or English text changes**, its old translation stops matching by itself and the text shows in English until it is translated again (`todo` lists it). A question is all in one language: if one of its texts is missing, the whole question is in English.
4. **Right-to-left (Arabic):** `dir: 'rtl'` flips the page automatically (`<html dir>`), arrows mirror, and the road board stays left-to-right on purpose (traffic geometry is not mirrored). Check it visually – see the checklist below.
5. The question bank (`packages/question-bank`) and its validator stay Swedish and English. Translations never go in there, so they cannot change the bank's checksum or the database.

## RTL visual checklist
Run `python3 -m http.server 8123 --directory apps/web`, open the app and look at: header, mode cards, quiz choices (number badges), result screen, settings. Numerals, mixed Latin text (e.g. "B1", "km/h") and the "→/←" arrows are the usual problems.

## Quality rule for translated rule texts
Translations of traffic rules must be reviewed by a speaker before `complete`: a wrong word in a rule is a wrong rule. Machine translation is fine for a `draft` only.
