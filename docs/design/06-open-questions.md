# 06 – Open Questions & Assumptions

Items I could not settle from the information gathered. Each has a **default assumption** so work can proceed; change the assumption and the spec updates.

## Decisions (2026-12-02, Kirill)

| Q | Decision |
|---|---|
| Q1 | Placeholder area weights accepted as an *approximation*; refine if better data is found |
| Q2 / Q3 | Support image questions and flag/skip/navigate. The mock test must be **similar to** the real one, not identical |
| Q4 | **Open** – Kirill asked for a plain-language explanation; to be decided at Phase 2.3 (see chat; default: one LLM provider, small monthly budget cap) |
| Q5 | Premium first; ads only on mobile, non-personalised – **accepted** |
| Q17 | English docs kept. **New requirement:** in-app **language setting** (see §Language requirement below) |

## Language requirement (new, replaces the Q16/Q17 defaults)

- A **Settings → Language** screen switches the **entire app** (UI, questions, answers, explanations, feedback, sign names, notifications) to the chosen language.
- Languages: **Svenska** and **English** at launch; **العربية (Arabic)** and **Українська (Ukrainian)** are the first additions (Kirill's earlier choice). The picker is data-driven, so more languages need no code change.
- Arabic requires **RTL layout**; scene graphics must not contain embedded text.
- Swedish stays the authoritative language for legal terms; translations carry a `reviewed` flag and fall back to Swedish/English with a small notice if a string is missing.
- Choice is stored locally and in `profile.locale` (synced across web and mobile), defaulting to the device language.

| # | Question | Default assumption | Needed by |
|---|---|---|---|
| Q1 | What is the **exact area weighting** of the real test? (Trafikverket names the 5 areas but the weights I used in the blueprint are placeholders.) | Configurable blueprint; start with the placeholder weights, document as *approximation* | Phase 1.3 |
| Q2 | Does the real test include **image questions**? The Trafikverket page I read doesn't say. | Support images (`mcq_scene`, `mcq_sign`) at ~30 % of items; adjustable | Phase 1.2 |
| Q3 | Can the real candidate **go back/skip/mark** questions? | Allow flag + navigate (common in computer tests) – verify before claiming "identical" | Phase 1.4 |
| Q4 | **AI provider + budget** for batch generation? | One LLM provider, EU-compatible, budget cap ≈ 20–50 €/month; swap-able behind `tools/contentgen` interface | Phase 2.3 |
| Q5 | **Ads**: web, mobile only, or both? Personalised ads for minors are problematic. | Premium first; ads only on mobile, non-personalised by default | Phase 3.2 |
| Q6 | **Payments provider**: Stripe (web) + store billing (mobile) via own code or RevenueCat? | Stripe now; decide mobile at Phase 5 | Phase 3.1 |
| Q7 | **Age / GDPR**: how to handle under-18s (parental info, store age rating)? | Collect only birth *year*; child-friendly policy; no personalised ads; legal check before public launch | Phase 1.7 |
| Q8 | **Repo**: monorepo (assumed) vs separate Unity repo (Git LFS size, CI time). | Monorepo until Unity assets > ~1 GB, then split | Phase 4 |
| Q9 | **Unity ↔ web shared logic**: port TS logic to C# by hand + contract fixtures, or run shared logic server-side only? | Server-side authority + contract fixtures; duplicate only small pure functions | Phase 4 |
| Q10 | **Mobile shell for the theory test**: Unity UI, native (Flutter/RN), or WebView/PWA? | PWA first; Unity apps embed a web view or reimplement later (own ADR) | Phase 5 |
| Q11 | **Asset licensing** for 3D (purchased packs vs CC0 vs self-made) | CC0/CC-BY + a small purchased kit; `ASSETS.md` | Phase 4 |
| Q12 | **Review throughput**: who reviews items? Solo reviewing 1 500+ items is heavy. | Templates reduce volume; accept AI drafts only for high-value facts; consider a driving-instructor reviewer later | Phase 2 |
| Q13 | **Legal/IP position** on emulating the official exam's *format* and name usage | Use "inspired by", never "Trafikverket's exam"; disclaimer (exists) ; no official logos | before launch |
| Q14 | **Offline** requirement strength (premium-only vs everyone) | Web: best-effort PWA; mobile: yes | Phase 2.7 |
| Q15 | **Accessibility** commitments (dyslexia-friendly font, extra time?) | WCAG 2.1 AA; optional "extra time" practice mode clearly labelled non-official | Phase 3.4 |
| Q16 | **Languages**: which to add after sv/en and how to QA translations of legal text? | Arabic/Ukrainian later; machine-translate + native review; sv is the authoritative text | post-1.0 |
| Q17 | Document language: English (current) vs Swedish | English for CV; Swedish summary on request | now |

## Assumptions made throughout the spec

- Solo developer, ≥ 10 h/week.
- Supabase EU region; Postgres is the system of record.
- LLMs are used **only offline** for drafting; humans approve content.
- Official content is not copied; we model learning goals from public regulation and public Trafikverket information.
- The existing web game stays working throughout (no big-bang rewrite).
