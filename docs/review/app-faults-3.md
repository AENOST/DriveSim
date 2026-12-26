# DriveSim round and exam recovery after #211 and #212

I reproduced **12 faults** on `main` at `d8acc28`. The worst outcomes were a wrong exam score, a lost exam choice and a lost level pass. All seven ordinary rounds matched their uninterrupted controls. The failures depended on timing, another copy of a round, unavailable storage or invalid saved data.

## How to repeat the checks

- Serve `apps/web` on loopback. Use Chromium 156.0.8078.79, English, 390 × 844, touch and reduced motion. Start each case at `/?view=theory` in a fresh context. Tabs in a case share that context. Use the bank key for correct answers. File references are relative to `apps/web/js/` unless stated otherwise.
- I used empty local config for offline checks. For signed-in checks I used the local config override, learner-1 session, `mock-1` draw, bank keys and RPC handler from `tests/e2e/exam.py`, with the revisioned learner mock from `tests/e2e/sync.py` for sync. No live service or account was contacted. I compared selected failures with `f279915` (#211) and `cd1f555` (before #211).
- The profile, learner and exam keys in localStorage are `drivesim.v1`, `drivesim.learner.v1` and `drivesim.exam.v2`. The tab copy is `sessionStorage['drivesim.round.v1']`. For damaged or obsolete copies, use a one-shot Playwright init script on reload to parse this key, alter only its `round` field as specified and write it back before startup. No bank or app file needs editing.
- To hold a lock, run `void navigator.locks.request(key, () => new Promise(r => window.release = r))` in a spare tab. Check `await navigator.locks.query()` for the pending request before proceeding. Call `release()` in the holder when indicated. For discards, switch away, verify the page is hidden, detach the debugger from that tab and use Urgent Discard in `chrome://discards`. I checked `document.wasDiscarded` after reactivation. These are controlled conditions. They do not measure frequency on phones.

## Confirmed faults in order of learner impact

### 1. High · An older exam answer wins after the newer one says saved

**Repeat.** Start a practice exam in A and resume it in B. Hold A's first `exam_answer` before the mock handler. Pick a (wrong) for Q1, `q.trafikregler.038`, in A. Pick b (correct) in B. Wait for b at the mock and “All answers saved” in B. Let A's request reach the handler, wait for its acknowledgement, reload B, resume and finish.

**Observed.** The mock changed back to a. B still showed b and “All answers saved” after reload. The result was 0/65 with no warning about the lost correction. The last confirmed edit should give 1/65.

**Origin and smallest fix.** The overwrite predates #211. Before #211 the reload showed a. Since #211 the browser keeps b even when the mock has a. In `exam.js:157–185,192–197,338–339`, the send queue belongs to one page. Comparing acknowledgements protects the local queue only. Serialize sends across tabs per session and re-read the queue after taking the send lock. For requests that survive page teardown, reject older edit revisions at the scoring service.

### 2. High · Discarding a hidden tab loses an exam choice waiting for the lock

**Repeat.** Start an exam. Hold the exam lock in a spare tab. Pick b on Q1, check “Saving answers …” and one pending lock request, then hide and discard the exam tab. Release the lock, reactivate the tab and resume the exam.

**Observed.** Q1 came back blank with “All answers saved”. Both `answers` and `unsent` were empty. The mock received no choice. With an ordinary reload under the same lock, b reached the mock and scored 1/65. Discard should preserve the same choice for retry.

**Origin and smallest fix.** Introduced in #211 and still present after #212. The same discard before #211 kept b locally and at the mock. `exam.js:77–91,192–196` waits to persist the edit. The #211 waiting set and its #212 replacement at `app.js:75–97` flush on pagehide, which a discard can skip. Journal each choice synchronously under its own session and edit ID, then consume it under the exam lock before resume or submission. Retire it only after the exam record contains it.

### 3. High · Two reloads can erase a pass even while the result says 8/8

**Repeat.** Start weak spots in A. In B answer the first seven questions of level 1 correctly and advance to Q8. Wait for seven stored answers. Hold the learner lock in C. Answer Q1 correctly in A and Q8 correctly in B. Verify two pending requests. Schedule both reloads for the same wall-clock instant T, about 550 ms ahead.

To repeat the overlap reliably, wrap `Storage.prototype.setItem` in each departing page. Only for the learner key, wait synchronously just before calling the original setter until T + 175 ms in B and T + 350 ms in A. Leave reads, values and pending keys untouched. Release C after both writes. Open B's result and reload again.

**Observed.** Both tabs restored feedback. B said “Level passed!” and 8/8. The learner had eight answers, 80 XP, no pass and no pending keys. It should have nine answers, 140 XP and one pass. Both writes contained eight answers. Without the setter delay I also saw seven answers after four pairs of simultaneous first-question reloads, with none left to recover.

**Origin and smallest fix.** #212. With one answer per tab, #211 left two pending keys and recovered both after release. #212 recovered only one under controlled overlap. `app.js:75–93` runs queued changes outside the lock. Both copies of `practice.js:44–63,72–78` read the same old learner and delete their own journals. The last document wins. Skip the unlocked flush for journalled learner writes. Let `recover()` consume them under the lock. Keep the final answer and pass together as in `roadmap.js:261–265`.

### 4. High · A same-day sync keeps 11 different questions but credits eight

**Repeat.** Save the learner from a perfect level 1 run as mock revision 1. In a fresh signed-in context on the same day, hold the startup learner GET. Answer three weak-spot questions outside those eight IDs, advancing to Q4. Reload while the GET is held. Serve revision 1 to the new GET, retain the upload and reload again.

**Observed.** Q4 returned. The upload and browser contained 11 distinct seen IDs and the pass, yet `answered` and today's count were 8. XP was 130 instead of 160. The sync timestamp was set. Putting the level on the previous day gave the expected 8 + 3 and 160 XP.

**Origin and smallest fix.** Predates #211. I also got 11 seen and eight credited on `cd1f555`. `packages/core/src/learner.js:167–172` unions seen IDs but takes the larger count per day. #211's sum of retained days cannot separate same-day work. Use distinct seen IDs as another lifetime floor. For accurate daily totals, merge uniquely identified answer events since the last shared revision and count each once. Simply adding both days would recount shared work.

### 5. High · Two copies of the final feedback can award the same quiz twice

**Repeat.** Answer all ten quiz questions correctly. Stay on final feedback at 170 points. Navigate the tab to the local `/js/config.js` and go Back. Verify `pageshow.persisted` is true. From that page run `window.open(location.href)` with an opener so Chromium copies sessionStorage. Finish in the copy, then finish in the original.

**Observed.** No new answers were given. Topic attempts stayed at ten, best stayed at 170 and XP went from 170 to 340. Only one 170-point award was earned.

**Origin and smallest fix.** #212. The cached document survives alongside a restorable copy. Removing the key in one tab cannot consume the other tab's copy. `app.js:418–447,518,772–780` has no shared completion ID. Assign a round ID at start, preserve it across restores and record its receipt in the same locked profile write as the XP award. Ignore repeated finishes for that ID.

### 6. High · A full tab store can roll back a credited answer

**Repeat.** Start weak spots. On unanswered Q1 navigate to local `/js/config.js` and go Back via the back/forward cache. Verify the tab key contains Q1. Fill the remaining sessionStorage with an unrelated string, increasing its length to the largest accepted value. Leave localStorage writable. Choose the first option, wait for feedback, reload and choose the first option again.

**Observed.** The first answer had earned 10 XP. Reload showed the identical Q1 unanswered. Repeating the choice gave two answers, two for the day, 20 XP and just one seen item. The saved feedback should return with one credit.

**Origin and smallest fix.** #212. The larger write fails at `app.js:423–428` and leaves the older key readable at `app.js:431–438`. `practice.js:72–78` assigns a new ID on every attempt. Invalidate the stale copy on failure and use a durable fallback for the latest round. Key credits by round ID and question position so replay is harmless.

### 7. Medium · Discard restores quiz feedback without recording the attempt

**Repeat.** Start a quiz, hold the profile lock elsewhere and choose the first option. Verify feedback and one pending request. Hide and discard the quiz tab, release the lock and reactivate it.

**Observed.** The answered Q1 returned with feedback, but the profile was absent. The attempt should have been recorded once. In the unlocked control, hiding, showing and discarding at Q2 preserved Q1's attempt.

**Origin and smallest fix.** The pending write could already disappear before #212. #212 restores the answered screen over that loss. `app.js:75–97,418–428,681–689` saves the round on hide but only flushes the pending topic update on pagehide. Persist a pending topic increment before showing feedback and replay it once under the profile lock using the round and position.

### 8. Medium · With no writable tab storage the round disappears silently

**Repeat.** Fill sessionStorage before the first quiz answer with no old tab key. Separately, start level 1 and make access to sessionStorage throw `SecurityError` for the departing document. In each case answer Q1, wait for feedback and reload.

**Observed.** Both returned to Theory without a warning. The quiz topic attempt and the roadmap answer survived in localStorage. Neither round could continue. The learner should be able to resume when other storage works, or know recovery is unavailable before relying on it.

**Origin and smallest fix.** Round loss predates #212. Its new save path silently catches both failures at `app.js:423–425,433`. Probe at round start, warn while the page is visible and offer recovery from a per-round localStorage fallback with explicit selection when tab identity is unavailable.

### 9. Medium · A truncated level awards a real pass for one answer

**Repeat.** Start level 1. On reload before answering, truncate `round.itemIds` to its first element. Answer that one question correctly, view the result and reload.

**Observed.** The app showed “Level passed!” and 1/1. The stored level had one attempt, 100% and a pass. XP remained 60 after reload. A shortened copy should never satisfy an eight-question level.

**Origin and smallest fix.** #212. `roadmap.js:375–382` checks IDs individually. `roadmap.js:262–265,291–294` uses the restored length as the denominator. Require a permutation of the current level's complete item list before installing the session. Reject mismatches without awarding a pass.

### 10. Medium · Missing answers can become extra credit or an incorrect review

**Repeat.** Answer weak-spot Q1 and reload with `round.answers = {}`. Select the same option again. In a separate round answer Q1 and Q2, stay on Q2 feedback and delete only `round.answers[round.itemIds[0]]` on reload. Finish the round. Also try deleting the entire `answers` property on level 1 feedback.

**Observed.** The first case gave 20 XP for the repeated Q1. In the second case the review labelled Q1 unanswered although all ten attempts were counted. The level case threw on the missing map at startup and again on another reload. Recovery should reject inconsistent state before rendering or accepting another answer.

**Origin and smallest fix.** #212. `practice.js:293–298` and `roadmap.js:376–382` validate only entries that exist and substitute an empty object during validation. Rendering reads the original map at `practice.js:144` and `roadmap.js:228`. Require a real map with answers for all earlier positions and none beyond the current one. Use the receipt from finding 6 to distinguish a lost current answer from an untouched question.

### 11. Medium · An obsolete sign option breaks feedback on every reload

**Repeat.** Answer the first sign. Simulate a removed distractor by replacing the first non-target ID in `round.items[0].opts` with `"gone"` on reload. Keep every target ID valid. Reload a second time without injecting anything. Separately, set an answered quiz item's `order` to `{}`.

**Observed.** The sign screen stopped partway through its options with an undefined `meaning`, no feedback and no Next. The same error returned on the second load. The quiz threw at `_order.forEach`. A stale option should never strand the learner on an unfinishable question.

**Origin and smallest fix.** #212. `app.js:440–447` installs the round after checking only target IDs. `app.js:611–618,654–662` trusts the saved option lists, and the next hide saves the broken state again. Validate existing sign options, quiz permutations and the chosen value before assigning the run. Regenerate safe unanswered options or discard the incompatible copy with an explanation.

### 12. Medium · A damaged short test runs without a deadline

**Repeat.** Start the short timed test and remove `round.startedAt` on reload. Advance the browser clock one hour, wait through a timer tick and answer Q1.

**Observed.** The timer read `NaN:NaN`. The app accepted the answer and credited 10 XP. A test without a valid start time should refuse to resume as timed practice.

**Origin and smallest fix.** #212. `practice.js:293–298` accepts the missing timestamp. The comparisons at `practice.js:88,242–258` never expire a non-number. Require a finite, plausible start time before restoring the session.

## Checks with no additional fault

I compared perfect runs in fresh contexts with and without reloads, using fixed draws. For the chapter test I seeded only the eight prerequisite passes as in the roadmap fixtures. The 600 XP includes their 400 XP. Counts below are for the round itself.

| Round | Stored attempts | Points / best streak | Total XP | Best or pass |
| --- | ---: | ---: | ---: | --- |
| Junctions | 10 | 170 / 10 | 170 | 170 |
| Quiz | 10 | 170 / 10 | 170 | 170 |
| Signs | 8 | 130 / 8 | 130 | 130 |
| Weak spots | 10 | — | 100 | 10 |
| Short timed test | 10 | — | 100 | 10 |
| Level 1 | 8 | — | 130 | 100%, one pass |
| First chapter test | 15 | — | 600 | 100%, one pass |

- In all seven modes I reloaded on the first question, immediately after answering, before and after the last answer, on the result, in Settings and after switching English to Swedish. The same choices and feedback returned, Settings returned to the round, and completed rounds stayed closed with scores intact. The first three modes counted topic attempts. The other four increased the day count by their answer count. Short-test auto-advance and ordinary expiry worked.
- On wrong answers in weak spots, a roadmap level and a chapter test, the unscored junction closed on reload. The original answer, explanation and offer remained and I could reopen it. I treated that as a successful recovery of the scored round. The other modes do not offer that exercise under an individual answer.
- Hiding and showing without a reload, an ordinary back/forward cache return and an unlocked hide followed by discard preserved quiz position. Separate signs and roadmap tabs kept their own answers on reload at 360 × 700 with touch and 1440 × 900 with a mouse.
- Signing in by mock code and signing out during level 1 preserved feedback across reloads. Reload during the delayed sync retained the weak-spot position. Different-day totals survived repeated sync.
- The exam retained a saved choice and flag before hand-in. After the mock marked a submission but its response was withheld, reloading and retrying gave one history row. Reloading after the result left no resume offer. Advancing past the deadline while away from the test gave a finish-only route for that session and the saved score. A weak-spot round in another tab survived independently.
- Malformed JSON and an absent question ID returned to Theory without a rendering error. I modelled changed questions with obsolete references in saved data. I did not deploy a different bank.
- `npm test` and all 15 documented browser suites passed, with one rerun. The first exam run missed its 600 ms queue assertion. The isolated rerun passed, and a separate check saw all 65 answers at the mock and “All answers saved”.

## Unproven and limits

- A question that keeps its ID but changes the meaning of an option may produce inconsistent feedback. I did not reproduce that with two bank versions.
- I verified copied sessionStorage using a same-origin opener. I did not exercise the browser's native Duplicate menu command or a physical phone. I used Chromium's actual back/forward cache and tab discard, with controlled lock and network delays.
