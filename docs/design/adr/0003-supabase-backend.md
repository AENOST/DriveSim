# ADR-0003: Managed backend: Supabase

- **Status:** Proposed (pending review)
- **Date:** 2026-12-02
- **Deciders:** Kirill

## Context
Need auth, relational data (skills, attempts, schedules), sync between web and mobile, server-side authority for scoring, and low ops burden for one developer.

## Decision
Use **Supabase** (EU region): Auth, Postgres with Row-Level Security, Edge Functions (Deno/TS), Storage, scheduled jobs. Business logic lives in `packages/core` so it can move to another host. Secrets and `service_role` stay server-side.

## Consequences
+ Fast to build, SQL + RLS is a solid CV topic, open-source / self-hostable (limits lock-in).
+ Same API for web and Unity (REST).
- Edge Function cold starts / limits; RLS mistakes are dangerous (mitigated by pgTAP tests, T-2).
- Vendor dependency for auth (export path documented).

## Alternatives considered
Firebase (NoSQL, harder relational/analytics, more lock-in); custom Node/Go service + managed Postgres (more control, more ops); local-only (no sync, no entitlements).
