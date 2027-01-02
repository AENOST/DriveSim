# Translation job

How one language is translated in this repo. A job names one or more language codes; do them one at a time, in the order given.

**Files.** Change only `packages/translations/<code>.json`, and only through the `add` command below. Do not run `build`, and leave
`apps/web/**`, the tests and every other file alone: Claude builds the packs afterwards. `npm test` therefore says that a pack is stale; that is expected.

**Steps, per language**
1. `node scripts/language-pack.js todo <code> > /tmp/<code>.todo.json` lists what is missing: `{ key: { sv, en } }`.
2. Translate it yourself, in parts of about 200 texts. Write each part to `/tmp/<code>.<n>.json` as `{ key: text }` and take it in with
   `node scripts/language-pack.js add <code> /tmp/<code>.<n>.json`. Fix what it refuses. Commit after every part, so nothing is lost.
   No translation service or library, and no script that fills in text: most of the older texts are Google Translate, and that is the problem.
3. `node scripts/language-pack.js show <code>` prints what is there. If the language had texts before the job, read them against the Swedish and
   replace, with `add`, every one that is wrong, unclear or not how a driving instructor would say it.
4. Done when `todo` prints `{}`. If you run out of room, stop after a finished part, and say in the PR how many are left.

**How to translate**
- The Swedish is the original and decides the meaning. The English helps where the Swedish is unclear.
- These are Swedish rules for someone taking the Swedish theory test. Keep the rule exactly: who gives way, must or may, *not*, at least or at most,
  before or after, left or right. Never adapt it to another country's rules.
- Use the words of driving-theory books in that language, and the same word each time. These are often confused:
  *korsning* (junction) and *övergångsställe* (pedestrian crossing); *stanna* (stop) and *parkera* (park); *körfält* (lane) and *körbana* (carriageway);
  *släp* (trailer) and *bogserad* (towed); *koppling* between vehicles and the clutch; *avställd* (temporarily off the road) and *avregistrerad*.
- Keep numbers, units, `{placeholders}`, sign letters and the names Transportstyrelsen, Trafikverket and DriveSim. No HTML.
- Answers to one question must stay clearly different, equally natural and about as long as each other, so that the right one does not stand out.
- Address the learner the same way throughout: the polite form where driving schools use it. Plain and short.
- Button and menu texts are short. Keep them short enough for a phone.

**Pull request.** Push the branch before opening it. Say per language: how many texts were translated, how many older ones were replaced, how many are left,
and which texts you are unsure of. It is an AI translation that no speaker has reviewed; say that too.
