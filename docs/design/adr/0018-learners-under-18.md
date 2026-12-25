# ADR-0018 — Learners under 18: who consents, and does chat reach them

- **Status:** Proposed. Kirill leans to a variant of B (§7, 21 Dec); two details are open. Answers D3 in
  `docs/agents/WORKPLAN.md`. No code until §7's questions are answered.
- **Date:** 2026-12-19
- **Not legal advice.** This sets out what the law says in plain terms and what the app can honestly do. The final
  wording of consent and privacy text belongs to D4 (a lawyer), not to an agent.

## 1. Why this exists

Most people learning for a Swedish licence are 16–17. Three features touch them:

1. **Practice and sync**: their own answers, stored under their own account.
2. **Sharing with a driving school** (ADR-0011): practice summary, and since 19 Dec, Provläge results.
3. **Chat with the school** (ADR-0012): a two-way, private conversation between a minor and an adult instructor.
   Built and tested; **held off the live site** until this is decided.

ADR-0011 left open whether a 16-year-old may consent alone. That question has a clear legal answer for (1) and (2).
For (3) the law answers the consent question but not the safeguarding question, and the safeguarding question decides it.

## 2. What the law says

- **GDPR art. 8:** when an online service is offered directly to a child and the legal basis is consent, the child
  must be 16, unless a member state sets a lower age (not below 13).
- **Sweden chose 13:** dataskyddslagen (2018:218) 2 kap. 4 §. A child living in Sweden who is at least 13 may consent
  alone. Under 13, a person with parental responsibility must give or approve the consent.
- **That is all art. 8 covers.** It says who may *consent to processing*. It says nothing about whether a service
  should put a minor in a private conversation with an adult. That is a design and safeguarding judgment, and per
  ADR-0012 a disclaimer does not move it off the operator.

So for practice, sync and sharing, a 16-year-old consenting alone is lawful, and it is what the app already does.

## 3. What the app does not know today

**Age.** Sign-up asks for an email and nothing else. Any rule in §4 needs at least a self-declared birth year. That is:

- new personal data (year only: never a full date, never a personnummer),
- not verifiable: a 12-year-old can type 2000, and the app must say so rather than call it age verification,
- still worth having, because it lets the app refuse what it should refuse for anyone who answers truthfully, and it
  is the "reasonable effort" the law expects at the under-13 line.

## 4. Options for chat

| | Under 13 | 13–17 | 18+ | What it costs |
|---|---|---|---|---|
| **A. Chat for everyone 13+** | no account | chat on | chat on | Simplest. A minor and an adult in a private thread, moderated by two people and an AI step that does not exist yet |
| **B. Guardian approves chat for under-18** | no account | chat only after a guardian confirms by email | chat on | The app cannot verify who owns the guardian address. A guardian link that can be faked suggests protection it does not give |
| **C. Chat for 18+ only at launch** | no account | no chat; practice, sync and sharing as today | chat on | Most learners get no chat. They already have their school's phone and SMS, so little is lost |

In all three, practice, sync, sharing and Provläge stay exactly as they are from 13, and the learner alone decides.

## 5. Recommendation: C now, revisit with D4

- **C** keeps the one genuinely risky combination (private adult–minor thread, thin moderation) off until moderation
  is real (D2's AI step and runbook) and a lawyer has read the terms (D4).
- **B** looks safer than it is. An unverifiable guardian check is the kind of claim this project refuses to make
  elsewhere ("self-reported", "not end-to-end encrypted").
- **A** is lawful but leans on moderation we have said is not yet in place.

What C needs, once chosen:

1. A birth-year question at sign-up, stored as `profile.birth_year smallint`, nullable for existing accounts
   (an account with no year is treated as under 18 for chat, never guessed).
2. Under 13: no account. Local practice without an account keeps working, as it does today.
3. `message_send` and `message_thread` refuse when the learner is under 18 or has no year. Enforced in SQL, like
   every other rule in ADR-0011/0012, and tested at 17, 18 and null.
4. The export (`account_export`) includes the birth year; deletion removes it.
5. The UI says what the year is for, and that it is not checked.

## 6. Questions this leaves for Kirill

- C, or another option?
- Is a birth year acceptable as new data, or should chat wait for something stronger (e.g. BankID via a school)?
- When moderation and D4 are in place, is A the target?

## 7. Kirill's direction (2026-12-21): guardian acknowledgement by email

Kirill's proposal: sign-up asks the learner's age. Under 18, the learner must state that a guardian has approved,
and must give a guardian's email address; the guardian receives a message and confirms they are aware.

This is option B, made concrete. What it does and does not give, said plainly:

- **It informs a parent** in the honest case, which is most cases. That is real value, and more than the law
  requires from 13 (§2).
- **It does not verify anything.** A learner can give a second address of their own. The app must say
  "a guardian has been told", never "guardian-verified" or "approved by a parent". Same rule as "self-reported".
- **It is new personal data about a third party** (the guardian's address). Exported and deleted with the account,
  used for nothing else, never shown to a school.
- **It needs an email sender.** Supabase sends only its own sign-in mails. A guardian mail needs an Edge Function
  plus a mail provider account and API key (for example Resend's free tier). That account is Kirill's to create; the
  key lives only in Supabase secrets, never in the repo.

Proposed shape, once the questions below are answered:

1. `profile.birth_year smallint` (nullable) and `private.guardian_ack(user_id, email, token_hash, sent_at,
   confirmed_at)`. The token is random, stored only as a hash, single-use, expires after 7 days.
2. Under 13: no account. 13-17: the gated features stay locked until `confirmed_at` is set.
   No year: treated as under 18 for the gate, never guessed.
3. The guardian page says what DriveSim stores, what a school can see, and that the learner can revoke and delete
   at any time. One button: "Jag är medveten". No account for the guardian.
4. The gate is enforced in SQL (`learner_link` / `message_send` refuse), tested at 12, 13, 17, 18 and null.

Open questions for Kirill:

- **What does the guardian gate lock?** (a) only chat, (b) school link and chat, (c) the whole account.
  Recommendation: (b). Practice and sync stay open from 13 as the law allows; anything involving an adult outside
  the family waits for the guardian.
- **Mail provider:** is a free Resend (or similar) account, created by Kirill, acceptable?

