# ADR-0001: Monorepo and incremental web stack

- **Status:** Proposed (pending review)
- **Date:** 2026-12-02
- **Deciders:** Kirill

## Context
We have a working no-build web app (vanilla JS, `file://`-friendly, 522 checks) and will add: shared logic, content, backend, tooling and later a Unity project.

## Decision
Use **one monorepo** (`apps/`, `packages/`, `content/`, `tools/`, `backend/`). Keep the current web app running unchanged; move it to `apps/web` and extract pure logic to `packages/core`. Introduce TypeScript + Vite **only** when the exam UI is built; learn modes keep working. Unity joins the monorepo (Git LFS) until assets/CI time justify a split.

## Consequences
+ One PR can change rule catalog, backend and clients atomically; shared tests and contracts.
+ Single CI, single issue tracker, simpler for a solo developer.
- Repo grows with Unity assets (mitigate with LFS, path-filtered CI; split later, see Q8).
- Tooling introduced gradually must not break the no-build workflow.

## Alternatives considered
Multi-repo (clean boundaries, but contract drift and overhead for one person); full framework rewrite now (React/Svelte) – rejected as premature, adds risk without user value.
