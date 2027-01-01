# DriveSim course expansion

Planning snapshot of AENOST/DriveSim main at 9a0715a. No live changes. Start with [the production prompt](CLAUDE.md.txt), [64 briefs](LESSONS.md) and [a sample lesson](PILOT.md).

Read [the 23-language handoff](LANGUAGES.md) alongside the prompt. The pilot demonstrates the source pair. All additional translations require separate coverage and review.

## What to build first

A learner opens a named topic, makes a prediction, gets a short explanation, practises with feedback and returns later to solve a changed situation. Keep the existing level path available throughout. Give each lesson a stable identity independent of its position. Offer a direct link from a missed question to the relevant explanation and a return to the interrupted session after scoring. Never leak coaching into an active exam.

The bank contains 314 items across 46 topic labels. The team workplan reports no human review. Parking has 21 candidates while fatigue has one. Prioritize a useful explanation and a second example for each weak topic.

| Area | Bank today | Briefs | First pilot | What the pilot tests |
|---|---:|---:|---|---|
| fordon | 57 | 10 | 01 | Separating date from road conditions |
| miljo | 27 | 8 | 08 | Comparing consumption fairly |
| trafiksakerhet | 63 | 13 | 01 | Explaining a sequence visually |
| trafikregler | 138 | 23 | 01 | Recognising an exception from a diagram |
| personliga | 29 | 10 | 01 | Building from a single candidate |

## Release sequence and exit criteria

1. **Editorial pilot.** Run the prompt once per pilot. Content owner verifies Swedish facts and English equivalence, then a second reader solves each item without the key. Resolve disagreements and log sources before release. If an item needs new evidence, keep it in drafts. Review related legacy items too.
2. **Free topic library.** Core adds a versioned manifest mapping brief ID to localized copy, explicit question IDs, revision, review state and related lessons. Visual adds entry, explanation, practice, feedback and resume views. Keep draft data out of generated assets. Start with the five pilots, open to guests. Test keyboard, narrow screens, language switch, refresh, empty progress and return to the map. A completed lesson must never grant exam credit.
3. **Coverage.** Finish thin pools first, then remaining briefs in area order. Plan eight original items per brief in batches of four lessons. Five for practice, two for later recall and one for transfer. That would add 512 items for a gross total of 826 before deduplication and retirement. Count only distinct reviewed items towards the 800–1,000 ambition. Never pad a topic to hit quota. Keep a ledger of ID, author, source date, reviewer, revision and disposition. Recheck time-sensitive claims before each release.
4. **Map migration.** Core snapshots each current level and chapter test with ordered item IDs before changing the live bank. The current builder sorts by difficulty and ID, then repartitions by count. Reusing an rm.* key can silently attach an old score to new questions. Freeze v1 membership, give changed sets new versioned IDs, retain earned access and history, and label changed material for review. Test fresh, halfway, chapter-passed, finished and offline-then-synced accounts. Compare local and remote results after two syncs. Roll back by selecting the old manifest without deleting newer attempts. Keep the current 80% unlock and exam blueprint unchanged unless separately decided.
5. **Evaluate.** Ask pilot learners to explain the changed scene without seeing the options. Track first tries, repeats, delayed transfer and exits per lesson revision only where permitted. Show denominators and missing data. Investigate ambiguous wording and translation differences before blaming difficulty. Expand when reviewers agree on keys and learners can find the next lesson and resume without help.

## Optional paid expansion

Keep all 64 core explanations, corrections, essential examples, chapter tests and the existing exam route free. Test demand with one optional pack after the course works. Consider a one-time purchase first. No price, subscription or access restriction is approved.

| Pack | Build from | Extra value |
|---|---|---|
| Winter route | fordon-01, trafiksakerhet-02, 07, 08 | Replay one route at dawn, in rain and after dark with a visibility debrief |
| City junctions | trafikregler-01, 03, 04, 15, 17 | Switch viewpoints and reconstruct conflicts in five illustrated scenes |
| Family trip | fordon-03, trafiksakerhet-04, 12, personliga-01 | Plan a loaded trip, change passengers and revise the return plan |

Keep packs outside the linear unlock chain. Preview one complete exercise. If access lapses, preserve history, free next steps and purchased rights. Distinguish prerequisites from purchase status. Never derive access from XP or a local flag. The public repo and static bundle expose shipped data. Before charging, agree on a separate private content store, authenticated server entitlement checks, purchase restoration, refund handling, offline behaviour and review of minors, privacy and school access. Test deep links, expired sessions, refunds and guest-to-account migration. Revisit ADR-0017 before promising protected keys. No billing work belongs in the lesson drafts.
