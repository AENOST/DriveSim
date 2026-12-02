# ADR-0008: Freemium with privacy by design

- **Status:** Proposed (pending review)
- **Date:** 2026-12-02
- **Deciders:** Kirill

## Context
Free app with premium and/or ads; many users are minors (16–18); stores and GDPR impose requirements; a late retrofit is costly.

## Decision
Design in from the start: data minimisation (birth *year* only, pseudonymous learning data), EU hosting, consent-gated analytics/ads with equal-weight decline, **no personalised ads for under-18/unknown age**, export + deletion endpoints, retention policy, child-friendly policy text. Entitlements stored server-side; web via Stripe, mobile via store billing; all gating server-verified.

## Consequences
+ Lower legal risk, store-review friendly, trust story for CV (GDPR/security).
- Less ad revenue (non-personalised); extra work before launch (consent UI, DSAR flows).

## Alternatives considered
Ads-only with third-party SDKs by default (privacy/minor risk), paid-only (limits reach), client-side entitlement flags (fraud).
