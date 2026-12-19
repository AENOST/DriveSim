# ADR-0017: Where the answer keys live

- **Status:** Accepted 2026-12-19: **option A (keep the keys in the browser) for now.** Kirill chose it after reading
  §1. Option C stays the plan for when the bank is large enough (§5); B is not pursued.
- **Date:** 2026-12-19
- **Deciders:** Kirill
- **Follows:** ADR-0013 ("What this does not fix"). Since 19 Dec Provläge is drawn and scored on the server, so its
  score can no longer be fabricated. But every key still ships to every browser.

## 1. The problem

`apps/web/js/generated/exam-bundle.js` carries all 314 items with their `correct` field. Practice
(Svagpunktsträning, Blixtprov, the junction quiz), the roadmap levels and the explanations all read it in the
browser, which is what makes instant right/wrong feedback work offline and signed out. The cost: anyone who
opens devtools can read the key to any item. That includes the items in their own running Provläge, so they
can score 65/65 without knowing a rule. The server scores honestly; it just scores answers that may have been
looked up.

Kirill asked (19 Dec) to remove the keys from the browser. Before building, three facts that decide what that
buys:

1. **Practice would need the network.** Each answer would be checked by a server call. Offline practice ends.
2. **Practice would also need sign-in.** A check function anyone can call without an account is a key oracle:
   sign out, ask, get the key. So the function must require an account, refuse items in the caller's own
   running Provläge, and be rate-limited.
3. **A second account still gets round it.** A short script with another account can ask for every key, and
   314 items × at most 4 options is a few hundred calls, well under any rate limit that does not also annoy
   real learners. So the bar moves from "open devtools" to "write a script", no further.

## 2. Where keys are used in the browser today

| Place | Uses the key for |
|---|---|
| `practice.js` | marking each answer, the feedback, the review, the learner model update (`L.record`) |
| `roadmap.js` | the same, for roadmap levels and chapter tests (whose pass unlocks scenarios, ADR-0016) |
| `app.js` | the junction quiz (`q.correct`) |
| `exam.js` | nothing since 19 Dec; review keys come from `exam_finish` |

## 3. The options

**A. Keep the keys in the browser (status quo).**
Practice stays offline and accountless. Provläge's *score* cannot be forged, but its *answers* can be looked up.
Honest wording in the app and docs: "server-marked", never "proctored" or "secure".

**B. Keys on the server only.**
`check_answer(item, option)` returns right/wrong and the key after each answer. It requires sign-in, refuses items
in the caller's running Provläge session, and is rate-limited. The bundle ships no `correct` field. Practice,
roadmap and quiz become online-only and signed-in-only, and the learner model gets its correctness from the
server. Several PRs of work. Defeated by a second account plus a script (§1.3).

**C. A separate Provläge-only pool (recommended).**
Some items are marked `exam_only` in the bank. Their keys exist only in `private.answer_key`; the bundle carries
their text but no `correct` field, and practice and roadmap never draw them. `exam_start` draws from that pool
(per area and difficulty). Practice stays offline and accountless; Provläge cannot be looked up in the browser,
and a second account does not help, because nothing ever reveals an exam-only key outside a finished session's
review.

- **Cost:** content. The pool must fill every Provläge cell with room to vary: at least the 65 the blueprint
  draws, and in practice two to three times that, so the same learner does not see the same exam twice. With 314
  items today that would gut practice, so C waits for the bank to grow (Track C, the dad lane, target 800–1000).
- **Leak to watch:** the review after `exam_finish` shows the keys of that session's items, so exam-only items
  slowly become known to those who sat them. That is normal for any exam bank and is why the pool has to be large
  and refreshed.

## 4. Recommendation

**C, with A until the bank is big enough**, because it is the only option that actually stops looking up
Provläge answers, and it does so without taking offline practice away from anyone. B costs every learner offline
and accountless practice and still falls to a second account.

What can be done now under A, whatever is chosen: nothing in the app calls Provläge "secure" or "proctored", and
the teacher view's "rättade av servern" wording (PR for the school view) is exactly true. The score is the
server's; the answers are the learner's, looked up or not.

## 5. If C is chosen, the work

1. Bank: an `exam_only` flag, a validator rule that exam-only items cite facts like any other, and a target pool
   size per cell (content work, dad lane).
2. Build: `build-web.js` strips `correct` from exam-only items; practice/roadmap filters exclude them; a test
   fails if any exam-only key reaches the bundle.
3. Server: `exam_start` draws from exam-only items per cell; `seed/keys.sql` unchanged.
4. Switch-over only when every cell has enough exam-only items. A CI check reports how far off each cell is.

## 6. Decision (2026-12-19)

Kirill: keep the keys where they are. Offline, accountless practice is worth more than raising the bar from
"open devtools" to "write a script". What that commits us to:

- The app and docs say Provläge is **marked by the server**, never "secure", "proctored" or "cheat-proof".
- A learner who looks up answers fools only themselves; a school sees a server-computed score of answers the
  learner gave, which is exactly what "rättade av servern" says.
- Revisit with option C when the bank reaches the size §3 C needs (the dad lane's 800-1000 target).

