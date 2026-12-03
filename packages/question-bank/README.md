# @drivesim/question-bank

The fixed, hand-written bank of teoriprov questions (ADR-0009). Swedish + English, every item written **from verified rule facts** in `packages/rule-catalog` and citing them via `fact_ids`.

```
schema/question.schema.json   documents the item shape
data/questions/<area>.json    the items (one file per official area)
src/index.js                  load · validate · stats (dependency-free)
src/report.js                 generates docs/review/question-bank-review.md
```

## Rules the validator enforces
- 2–4 options, ids `a…d` in order, exactly one `correct`, no duplicate option text.
- Every text exists in **both** `sv` and `en`; no other language keys (new languages are added by the i18n pipeline, not by hand here).
- Every item cites ≥ 1 existing fact; for now **only high-confidence facts** may be cited.
- An item cannot be `approved` before its facts are `approved`.
- Same Swedish stem may not appear twice.
- (`tests/questions.js`) correct answers are spread over positions, and the validator is itself tested against broken items.

## Status
All items are `review: pending` – nothing has been checked by a human yet. Use `docs/review/question-bank-review.md` (`node packages/question-bank/src/report.js`) and set `"review": "approved"` item by item.

Answer positions in `data/questions/*.json` were assigned by a deterministic generator; if you edit by hand, keep the spread (the test fails if one position holds > 50 % of the keys).

## Not in this package yet
Image/scene questions (need the scene engine), question translations beyond sv/en, difficulty calibration from real answer data, and the next target beyond the 300-item goal (314 now; ADR-0009).
