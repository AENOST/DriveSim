# DriveSim learner faults after #206 and #207

I tested `main` at `c6cbe3d` in Chromium 156.0.8078.79. **All 23 original sequences passed.** Of the 23 fixes, 19 held and four held only partly when I varied timing or used another tab. None of the original faults returned on the exact steps. I reproduced **14 faults** in the wider checks. The most serious can erase an exam or a level pass.

## How to repeat the checks

- Serve `apps/web` on loopback. Start with a fresh Playwright context, English, 390 × 844 and empty storage unless specified. Tabs share a context. File references are under `apps/web/js/`, with `core/` under `packages/core/src/`.
- Use the local config, learner-1 session, bank keys, `mock-1` draw and RPC handler from `tests/e2e/exam.py` for signed-in checks. Intercept requests locally. Hold a request **before** its handler unless stated otherwise. Drop means abort that request. Use the Playwright clock for deadlines. No live services or accounts were used.
- Exam means Theory → Practice test. For saved answers, choose the correct option unless specified. Wait for the page's saved indicator and check the mock's answers. For a perfect level, choose the bank's correct option for each visible stem. For slow sync, hold the startup learner GET until Home and the unread response arrive, then return a revision 1 document from an actual 8/8 level 1 run.
- I checked stored state as well as visible scores. The keys below are `drivesim.exam.v2` (exam), `drivesim.learner.v1` (learner) and `drivesim.v1` (profile). Timings and missing APIs are controlled browser conditions. I make no estimate of their frequency.

## Confirmed faults in order of learner impact

### 1. High · Finishing an older test removes a newer test

**Repeat.** Start an exam in A and save Q1. In B open the exam, choose Start a new test and save Q1 on the new session. Finish and confirm the old test in A. Reload B and reopen the exam.

**Observed.** The new session ID was on disk before A finished. Afterwards the key was gone. B offered only Start, although the mock still had B's answer. B should be able to resume the newer test.

**Cause and smallest fix.** `exam.js:28–30,199–200,237` writes the old overview over the shared key and later removes it unconditionally. Serialize changes to the exam key. Allow only an explicit successful replacement to change the session ID. Check ownership on every ordinary write and delete.

### 2. High · A stale Resume button discards an unsent answer

**Repeat.** Save correct Q1 in A. Open the exam intro in B and leave it there. In A go to Q2, drop `exam_answer` and choose the correct option. Verify Q2 in `unsent`. Resume in B, close A, restore requests, reload B, resume and finish.

**Observed.** Resume immediately emptied the queue. The mock never received a retry for Q2 and scored 1/65. B should recover the queued choice and score 2/65 while the test is still open.

**Cause and smallest fix.** `exam.js:137,166,319–322` renders the snapshot captured on entry, persisting it before flushing. Re-read the current record under the lock proposed in finding 1 at Resume, check the session and expiry, then render and flush that record. Refresh the offer if the session changed.

### 3. High · Closing a tab during the progress lock loses a pass

**Repeat.** Open three tabs. Answer all eight level 1 questions correctly in A, staying on the final feedback until eight answers are stored. Start weak spots in B and leave C on Theory. Keep C's main thread busy for 900 ms (a timed long task). About 35 ms into it, press 1 in B, then Enter in A within 50 ms to request the result. Check `navigator.locks.query()` for a held and a pending learner lock. Close A before the 200 ms wait ends. Reopen Home after C recovers.

**Observed.** Twice after closing A, storage had nine answers and no level. Reloading A in the same window also gave 90 XP and level 1 next. The completed run should give 140 XP and level 2. Closing on first-question feedback under the same contention also lost that roadmap answer twice.

**Cause and smallest fix.** #206 moved writes behind a Web Lock. `app.js:46–69` holds it while waiting for other tabs. `roadmap.js:257–264,273–280` shows feedback before the answer commits and queues the pass separately. A departing document can lose its queued work. Persist a small pending operation per tab before waiting and replay it once under the lock on startup. Include the final answer and level outcome together, and show when saving is still pending.

### 4. High · With BroadcastChannel unavailable, simultaneous practice loses answers

**Repeat.** Remove `window.BroadcastChannel` before loading three tabs. Keep Web Locks enabled. Start weak spots in each. For each of ten questions send 1 to A, B and C in quick succession before waiting for feedback. Wait for Next in each, then press Enter in each. Compare the learner count and topic attempts across tabs.

**Observed.** All three rounds finished but all tabs had 28 answers and 28 topic attempts. A repeat gave 29 after one round per tab and 79 after three rounds each, instead of 30 and 90. With the channel available, three fresh runs each saved 30/30.

**Cause and smallest fix.** `app.js:28–44,63–69` skips the receipt wait when no peers are known. The likely race is that a lock transfers before the next reader sees the last localStorage write. `practice.js:30–37` then replaces the document. When the channel is unavailable, use a single writer for study sessions with a visible takeover action in the other tabs.

### 5. High · A sync spanning a new round undercounts progress even across different days

**Repeat.** Use the clock to pass level 1 yesterday and keep that learner document. In a fresh signed-in context today, hold the slow GET through a full ten-answer weak-spot round. Release yesterday's document, accept the upload, serve it on subsequent reads and reload Statistics.

**Observed.** Both the upload and browser kept daily counts of 8 and 10 and the pass, but `answered` was 10. Statistics said Synced, two days and 150 XP. Those disjoint days prove at least 18 answers and 230 XP.

**Cause and smallest fix.** `sync.js:257–267` uses `core/learner.js:167–171`, which takes separate maxima for the lifetime count and each day. `core/xp.js:30–35` calculates XP from the smaller lifetime count. Keep the larger lifetime count as a floor and also take at least the sum of retained daily counts. This preserves repeat-sync safety. It cannot distinguish overlapping activity on the same day.

### 6. High · A confirmed hand-in can still be edited from another tab

**Repeat.** Save correct Q1. Hold `exam_finish` and confirm Finish in A. In B open the exam, resume, go to Q2 and save the correct answer. Release Finish. I also repeated this by reloading the submitting page with the original operation held by the mock.

**Observed.** A showed 2/65. The mock received the second answer after Finish was requested. The confirmed set should stay frozen at one answer.

**Cause and smallest fix.** `exam.js:19,195–201,302–322` keeps the busy flag in one page. A normal hand-in persists with `timeUp` false. Persist a submitting state before the request, check it on resume and before edits in other tabs, and offer only an idempotent finish retry while the outcome is unknown.

### 7. High · A delayed start shows usable time after answers close

**Repeat.** At mock creation set `started_at` to the browser clock and `deadline` to 51 minutes later. Hold the successful start response for 75 simulated seconds. Release it and advance another 49 minutes 46 seconds. Set the mock session late at this point, 51:01 from creation. Choose the correct answer to Q1.

**Observed.** The test began at 50:00 and still showed 0:14 when the answer was rejected. It ended at 0/65 with one lost answer and 49:46 used. The visible 50 minutes should run from creation, preserving the extra minute for delivery.

**Cause and smallest fix.** `exam.js:49–50,71–73` starts the timer at receipt. The server contract in `backend/supabase/migrations/20261218000002_exam_session.sql:81–85,97` starts earlier. Use the returned start time with clock-offset correction where available and check expiry before showing Q1. This reproduces the first report's timing suspicion under a controlled delay.

### 8. Medium · A completed test reappears after storage fills

**Repeat.** Save Q1 normally. Make `Storage.prototype.setItem` throw `QuotaExceededError` while reads and removals still work. Advance, save correct Q2, hand in, see 2/65, then reload and reopen the exam.

**Observed.** The warning appeared, but the disk copy still pointed at Q1. The intro offered a running test with 49:56 left for a session already marked. It should remove that completed session even if saving history fails.

**Cause and smallest fix.** In #206's fallback, `app.js:80–89` skips disk operations once a key is in memory. The cleanup in `exam.js:28–30,237` only clears memory. On completion, try removing the disk copy too if it still belongs to the finished session. Guard the read and removal against denied access.

### 9. Medium · One server result counts twice in recent tests

**Repeat.** Save Q1 in A and resume the same exam in B. Finish in A and wait for the score. In B press Next, then finish and confirm. Inspect the profile's exams array.

**Observed.** Next recreated the save. Two verified 1/65 entries with different times appeared for one session and one server result. History should have one entry. I compared the local scripts at `d952eac` (one entry), `0147353` (two) and `c6cbe3d` (two).

**Cause and smallest fix.** #206's `app.js:120–125` correctly reloads the latest history, but `exam.js:231–237` appends a row without an ID. Store the returned session ID and skip a duplicate ID inside the locked profile change. Leave older unkeyed rows alone.

### 10. Medium · A damaged answer map leaves a resumed exam unable to take answers

**Repeat.** Save Q1, flag it, advance to Q2 and reload. Before opening the exam, replace just `answers` in the saved exam with boolean `true`. Resume, go back to Q1, then forward and choose Q2.

**Observed.** Q1 had no selected choice. Q2 said “All answers saved” while the click threw “Cannot create property … on boolean 'true'”. Only Q1 reached the mock. A damaged record should disclose missing local choices and allow further answers. I did not see ordinary play create this damage.

**Cause and smallest fix.** `exam.js:39,101–106` accepts any truthy value as the answer map. Require an object of known item and option IDs, salvage valid entries, and warn when choices cannot be recovered. Check `unsent` and `flags` at the same boundary.

### 11. Medium · Continue in another tab sends a learner back to a completed level

**Repeat.** Leave B on fresh Home. Pass level 1 in A, wait for the result, bring B forward and press Continue.

**Observed.** B still showed 0/150 XP and level 1 next while its storage already showed the pass. Continue opened “100% · Completed” and Try again. B should show 130/150 XP and open level 2.

**Cause and smallest fix.** `app.js:41–43,720–725` acknowledges storage events but follows the old button ID. `roadmap.js:158,183,363–366` accepts a completed ID. Refresh an idle dashboard on relevant storage changes or return to visibility, and recompute the next level on Continue. Preserve active rounds.

### 12. Medium · Enter skips the question when used on a junction or source link

**Repeat.** Use the unlock fixture in `tests/e2e/situation.py` for `rm.trafikregler.l00`. Answer incorrectly until a junction is offered. Open it, Shift+Tab from its heading to a vehicle and press Enter. Separately, answer correctly in weak spots, Shift+Tab from Next to the source link and press Enter.

**Observed.** The parent question advanced in both cases. The junction feedback disappeared at all four sizes. In the separate link check, no tab opened. Enter should operate only the focused control. The junction failure also occurred before #206 and before #207.

**Cause and smallest fix.** `board.js:217` handles Enter and prevents its default, but the event bubbles. `roadmap.js:344–351` and `practice.js:230–237` skip only buttons. Ignore already handled events and targets inside links, buttons or the embedded situation before treating Enter as Next.

### 13. Low · Returning from Settings can take two Back presses

**Repeat.** Open Theory, open Settings and reload. Start Rule Quiz from the restored Theory page. Open Settings again and press its Back button once, then again.

**Observed.** The first press displayed the same Settings menu. The second returned to Q1. One press should return to Q1.

**Cause and smallest fix.** `app.js:300–315,782–784` paints the dashboard on reload even when the current history entry still says Settings. The gear pushes a second menu over it. Restore the marked Settings screen on boot, or clear its marker when intentionally restoring the dashboard.

### 14. Low · The exam overview can leave the countdown off screen

**Repeat.** At 360 × 700 with touch emulation and the first mock draw, start the exam, click Overview and click cell 65, letting Chromium scroll the cell into view.

**Observed.** Q65 retained a 126 px scroll offset. The timer spanned roughly −26 to +7 px relative to the viewport top, hiding the time until a manual scroll. The same jump left the timer visible at the three larger sizes. A question opened from the grid should show its timer and stem.

**Cause and smallest fix.** `exam.js:140–166,293,313` replaces the grid without resetting scroll or moving focus. On question navigation, scroll to the exam bar and focus the stem with scrolling suppressed. Keep the existing choice focus on edits.

## Recheck of the [first report](app-faults.md)

Numbers in the first column are the original report's numbers. References in the last column point to findings above. “Partly holds” means the exact replay passed but the protection failed under a related timing or tab change.

| Original | Verdict | What I observed in Chromium |
|---|---|---|
| 1 | partly holds | B waiting on weak Q1, A passing 8/8, then B answering gave nine answers, 140 XP and level 2 after reload. Concurrent writes still lost progress in findings 3–4. |
| 2 | holds | A perfect quiz in A followed by Swedish in B kept 170 XP, the 170 best and Swedish after reload. |
| 3 | partly holds | Releasing the pass during level 1 before Q1 gave eight answers, then nine with the pass intact. Releasing after a round undercounted answers in finding 5. |
| 4 | holds | Dropped Q2, expired, restored requests and reloaded at the warning. Finish recovered Q2 and produced one 2/65 result. |
| 5 | holds | Aborting replacement left Resume available on the same session at Q2 with Q1 selected and flagged. |
| 6 | holds | A throwing localStorage getter still allowed Home, Settings and a weak answer with a visible persistence warning. |
| 7 | holds | With every write refused, 8/8 showed a warning, the map kept 1/47 and I opened level 2 during the visit. |
| 8 | holds | Aborting only the generated exam bundle showed bilingual Reload. Retrying opened Home. |
| 9 | holds | Held the first round upload through the second. Upload counts were 0 at startup, 10 and 20. Statistics showed Synced and 200 XP. |
| 10 | holds | Object-shaped exam history with 50 XP allowed Home, Settings and practice. Home kept the XP. |
| 11 | holds | Removing only optionOrder restored Q2 with working choices and Q1 selected. Finding 10 concerns a different field. |
| 12 | partly holds | All 65 cells were disabled in A. Attempting Q2 and pressing 1 sent no answer and scored 1/65. Finding 6 bypassed this in a fresh page. |
| 13 | holds | A dropped edit from correct to incorrect followed by late refusal reported one earlier choice counted, 1/65 and 64 mistakes. |
| 14 | partly holds | The delayed GET redrew Home with 130/150 XP. Continue opened level 2. A pass arriving from another tab still failed in finding 11. |
| 15 | holds | The zero-best record with string pass flag showed 0 XP and opened level 1. |
| 16 | holds | A count of 20 alone left Statistics without a probability and practice at 0/20 evidence. |
| 17 | holds | Null topics with 50 XP kept the XP and allowed Theory and a practice question. |
| 18 | holds | Opened Settings during lightning Q1 feedback. It stayed open past 900 ms. Back showed Q2 and the gear reopened Settings. |
| 19 | holds | Dropped Finish at expiry. One call through three more ticks, then one successful retry on the online event. |
| 20 | holds | Two first-option rounds showed <1% on the practice result and in Statistics. |
| 21 | holds | After a failed replacement the alert switched English → Swedish → English with the intro. Resume still opened Q2. |
| 22 | holds | Selecting Statistics from `?view=theory` changed the URL to `?view=stats` and restored Statistics on reload. |
| 23 | holds | The English title read “DriveSim – Swedish traffic rules”, changed to Swedish and returned to English. |

## Other checks and limits

- **Focus and scrolling.** At 360 × 700, 390 × 844, 768 × 1024 and 1440 × 900 I started from a scrolled Theory page. The first and next headings and applicable Next buttons were focused and visible in junctions, signs, Rule Quiz, weak spots and roadmap. Lightning advanced to a focused Q2. Opening a situation, choosing its text button and closing returned focus to the offer. I found no new failure attributable to #207. Touch and screen sizes were emulated.
- **Settings and history.** Switching to Swedish on Q2 kept the round across those modes. On return, focus was on the body for unanswered questions. I could continue. Quiz feedback retained Next. Back and Forward revisited Settings and the round. Exam choices and flags survived the language change. A delayed start, a pending hand-in and a failed expiry behind Settings all returned to the expected question, result or retry.
- **Locks and sync.** A slow third tab did not permanently block study. Queued work completed when the pages stayed open. Releasing the first upload two answers into an unfinished second round left Statistics at 120 XP and “Not synced yet”, as expected.
- **Verification.** `npm test` and all 14 browser suites listed in `CLAUDE.md` passed. No physical devices or production timing were tested.

## Suspicions not reproduced

None outstanding.
