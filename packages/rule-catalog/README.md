# Rule catalog

Single source of truth for Swedish traffic-rule facts (ADR-0007). Each **fact** is one atomic rule, written in our own words in Swedish and English, with a link to the primary source. Quiz questions, explanations and – later – the 3D game's scoring all point at fact IDs, so a rule is only ever written (and checked) once.

```
schema/rule-fact.schema.json   documented shape of a fact
data/taxonomy.json             the 5 official areas + our topics
data/facts/<area>.json         the facts
data/links.json                which existing questions/scenarios rest on which facts (+ flags)
src/index.js                   loader + validator (no dependencies)
src/report.js                  generates docs/review/rule-catalog-review.md
```

## A fact

```json
{
  "id": "rf.trafikregler.cirkulationsplats.vajningsplikt",
  "area": "trafikregler",
  "topic": "cirkulationsplats",
  "statement": { "sv": "…", "en": "…" },
  "source": { "type": "TrF", "ref": "3 kap. 22 §", "url": "https://lagen.nu/1998:1276" },
  "confidence": "high",
  "verified": { "date": "2026-12-02", "method": "Primary text read via lagen.nu (verbatim excerpts)" },
  "review": "pending"
}
```

- **confidence** – `high`: wording checked against the primary text. `medium`: from a summary or a secondary source, needs a closer look.
- **review** – `pending` until a human has opened the source and agreed. Only `approved` facts may be used in published questions.
- IDs are `rf.<area>.<topic>.<slug>`, ASCII only. Area and topic must exist in `taxonomy.json`.

## Checks

`npm test` validates ids, taxonomy membership, bilingual text, https sources, duplicate statements, and that every existing game question/scenario is either linked to a fact or listed as unlinked.

## Review workflow

1. `node packages/rule-catalog/src/report.js` → open `docs/review/rule-catalog-review.md`.
2. For each fact: open the source, compare, fix the wording if needed, set `"review": "approved"`.
3. Run `npm test`, commit.

## Adding a fact

Add it to the right `data/facts/<area>.json` with a primary source (law text on lagen.nu/riksdagen.se, or an authority page such as Transportstyrelsen/Trafikverket/Polisen). Prefer primary sources; mark anything weaker `medium` and say why in `notes`.
