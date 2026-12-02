# Backend (Supabase)

Database schema, row-level security and its tests. Design: [`docs/design/03-platform.md`](../../docs/design/03-platform.md), threat model: [`04-security-threat-model.md`](../../docs/design/04-security-threat-model.md).

```
migrations/   SQL migrations (applied in filename order; the Supabase CLI uses the same folder)
tests/        00_bootstrap.sql  test-only stand-in for Supabase's roles + auth schema
              10_rls.sql        53 assertions on RLS, grants, constraints and GDPR erasure
              run.sh            fresh DB → bootstrap → migrations → tests
```

## Security model in one paragraph

Every table has RLS enabled. Clients (`anon`, `authenticated`) get the minimum grants and can only **read their own rows**. Anything that decides a score, a rating, an entitlement or an answer key is written by `service_role` (Edge Functions) only – so a modified client cannot forge an exam result, edit its own skill rating or grant itself premium. Answer keys live in `item_key`, which clients can never read; they see questions through `item_public`. All user rows reference `auth.users ON DELETE CASCADE`, so deleting an account erases its data (GDPR Art. 17).

## Run the tests locally

You need a Postgres 15+ you can create databases in:

```bash
export PGHOST=localhost PGPORT=5432 PGUSER=postgres PGPASSWORD=postgres
bash backend/supabase/tests/run.sh
```

The script drops and recreates `drivesim_test`. CI runs the same script against a `postgres:16` service container (job *Database migrations & RLS tests*).

## Adding a migration

Create `migrations/<timestamp>_<name>.sql`. Rules: enable RLS on every new table, grant only what clients need, and add a test to `tests/10_rls.sql` for each new rule. A test that checks *every* public table has RLS enabled will fail the build if you forget.
