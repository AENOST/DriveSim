# 04 – Security & Privacy (Threat Model)

Method: STRIDE per component, then prioritised mitigations. Reference frameworks: OWASP ASVS (L1 target), OWASP Mobile Top 10, GDPR.

## 1. Assets

| Asset | Why it matters |
|---|---|
| Learner accounts & progress | Personal data; many users are 16–18 |
| Answer keys / unreleased content | Core IP; leaking undermines the product |
| Exam integrity (scores, timing) | Trust in readiness score; anti-cheat |
| Entitlements / payments | Revenue |
| Reviewer/admin access | Can publish content |
| Content pipeline secrets (LLM API key, service role key) | Cost/abuse, full DB access |

## 2. Trust boundaries & actors

`Anonymous visitor` · `Authenticated learner` · `Malicious learner (cheater/scraper)` · `Reviewer/admin` · `CI/CD` · `Third parties (Stripe, stores, LLM provider, ad networks)`.
Boundaries: Client ⇄ API; API ⇄ DB; Pipeline ⇄ LLM provider; Repo ⇄ CI.

## 3. Threats and mitigations

| ID | Threat (STRIDE) | Mitigation | Priority |
|---|---|---|---|
| T-1 | **Spoofing:** credential stuffing / account takeover | Supabase Auth rate limits, breached-password check, optional MFA, device/session list, email notifications on login from new device | High |
| T-2 | **Elevation:** RLS misconfig lets users read others' data | Deny-by-default policies, pgTAP tests per table/role, no `service_role` in clients, CI check that every table has RLS enabled | Critical |
| T-3 | **Info disclosure:** answer keys exposed via API/bundles | Keys only server-side; `item_public` view; exam responses carry no key; offline bundles encrypt keys (see T-7) | Critical |
| T-4 | **Tampering:** client forges score/ratings | Server computes score and updates `skill`; clients can't write those columns; responses validated against `manifest_hash` | Critical |
| T-5 | **Repudiation:** disputes about exam results or content decisions | Immutable `review_log`, attempt manifests, audit table for admin actions | Medium |
| T-6 | **DoS / cost abuse:** hammering exam start or (indirectly) LLM | No end-user LLM path; rate limits + quotas per user/IP; CDN for static; budget caps on pipeline API key | High |
| T-7 | **Tampering/cheat:** offline exam manipulation (clock changes, memory edit) | Timer from monotonic clock + server timestamps on sync; keys released post-submit; flag suspicious attempts (impossible speed, repeated resubmits) – accept residual risk (study aid, not high-stakes) | Medium |
| T-8 | **Scraping** the question bank | Per-user exposure caps, variant seeds, watermark-like per-user ordering, anomaly detection (many exams/day), ToS | Medium |
| T-9 | **Prompt injection / poisoned content** in AI pipeline | LLM only sees curated RuleFacts; outputs treated as untrusted data → schema + validators + human review; no tool access for the generating model | High |
| T-10 | **Supply chain:** malicious npm/NuGet/GitHub Action | Lockfiles, Dependabot, pinned Action SHAs, OSV scan, minimal deps, `npm ci --ignore-scripts` where possible | High |
| T-11 | **Secrets leakage** in repo/CI | gitleaks pre-commit + CI, secrets only in secret stores, rotate on exposure, separate keys per env | High |
| T-12 | **XSS / injection** in web client (content is data, includes SVG) | Strict CSP, no `innerHTML` with untrusted content, SVG built via DOM APIs (as today), sanitise any rich text, Trusted Types where feasible | High |
| T-13 | **Payment/entitlement fraud** | Server-side receipt/webhook verification, idempotent webhook handler, signature check, no client-granted entitlements | High |
| T-14 | **Mobile app tampering / reverse engineering** | No secrets in app; server authority; certificate pinning optional; jailbreak/root detection only informational; code obfuscation (IL2CPP) | Low–Med |
| T-15 | **Privacy breach / non-compliance** (minors, tracking) | See §4 | Critical |
| T-16 | **Admin/reviewer account compromise** | Mandatory MFA, least privilege role, separate reviewer project/claims, publish requires PR approval (2-person rule when team grows) | High |
| T-17 | **Forged or abusive learner-state writes** (modified client, oversized documents, writing another user's row) | Writes only through `put_learner` (SECURITY DEFINER, uses `auth.uid()` only), strict validation of every field and size, optimistic revision check, no write grants on the table; the data affects only the user's own practice (never exam results or entitlements). Residual: no per-user rate limit yet | Low–Med |
| T-18 | **Session token theft from `localStorage`** (XSS) | Strict CSP (no inline script, no third-party script), no `innerHTML` of untrusted data, short-lived access tokens + revocable refresh token, sign-out revokes server-side. Residual accepted for a practice tool | Medium |

## 4. Privacy & GDPR (summary; details in ADR-0008)

- **Data minimisation:** email (auth), pseudonymous learning data, coarse birth year (not date), no precise location, no contacts.
- **Lawful basis:** contract (providing the service) for core; **consent** for analytics/personalised ads; legitimate interest for security logs.
- **Minors:** Sweden's digital age of consent is 13, but our audience is 15–18 and includes minors → child-friendly privacy text (sv/en), no personalised ads for under-18 (or when unknown), no dark patterns, parental info where required by store rules.
- **Rights:** in-app export (`/me/export`) and deletion (`DELETE /me`) – cascade deletes verified by test. Retention: inactive accounts purged after 24 months (notice before).
- **Processors:** Supabase (EU region), Stripe, Sentry (EU), LLM provider (no user data sent), ad network (consent-gated). DPA list kept in `docs/privacy/processors.md`.
- **Store compliance:** Apple privacy nutrition labels, Google Data Safety, ATT only if tracking.
- **Transparency:** public privacy policy + cookie/consent banner with "decline non-essential" as equal-weight option.

## 5. Security testing plan

| Activity | When |
|---|---|
| RLS pgTAP suite | every PR touching migrations |
| Dependency/secret/SAST scans | every PR |
| Manual abuse-case tests (script: forge score, read key, IDOR) | each release |
| DAST baseline (OWASP ZAP) against staging | monthly / pre-release |
| Threat model review | each major feature (3D launch, payments) |
| Incident response runbook (`docs/security/incident-response.md`) | before public launch |

## 6. Logging & detection

- Auth events, exam start/submit, admin/reviewer actions, entitlement changes → append-only `audit_log` (no PII beyond user_id).
- Alerts: spike in failed logins, exam submissions faster than human, bulk exam starts, 5xx rate, webhook failures.
- Residual risks accepted and documented: offline cheating, determined scraping of *rendered* questions, jailbroken devices.
