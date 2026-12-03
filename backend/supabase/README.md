# Backend (Supabase)

Database schema, row-level security and its tests. Design: [`docs/design/03-platform.md`](../../docs/design/03-platform.md), threat model: [`04-security-threat-model.md`](../../docs/design/04-security-threat-model.md).

```
migrations/   SQL migrations (applied in filename order; the Supabase CLI uses the same folder)
tests/        00_bootstrap.sql  test-only stand-in for Supabase's roles + auth schema
              10_rls.sql        53 assertions on RLS, grants, constraints and GDPR erasure
              20_learner_sync.sql  49 assertions on learner_state: RLS, put_learner validation, revisions, isolation, deletion
              run.sh            fresh DB → bootstrap → migrations → tests
```

## Security model in one paragraph

Every table has RLS enabled. Clients (`anon`, `authenticated`) get the minimum grants and can only **read their own rows**. Anything that decides a score, a rating, an entitlement or an answer key is written by `service_role` (Edge Functions) only – so a modified client cannot forge an exam result, edit its own skill rating or grant itself premium. Answer keys live in `item_key`, which clients can never read; they see questions through `item_public`. All user rows reference `auth.users ON DELETE CASCADE`, so deleting an account erases its data (GDPR Art. 17).

## Learner-state sync

`learner_state` + `put_learner()` / `delete_learner()` (migration `20261203000001`, [ADR-0010](../../docs/design/adr/0010-learner-state-sync.md)). The client can only *read* its own row; every write is validated by the function. To enable accounts in the web app, create a Supabase project, apply the migrations, put the project URL and **anon** key into `apps/web/js/config.js`, set the Site URL under Auth → URL configuration. Sign-in works with the default e-mail template (a sign-in link); a code needs custom SMTP and `{{ .Token }}` in the templates (details in the ADR).

## Run the tests locally

You need a Postgres 15+ you can create databases in:

```bash
export PGHOST=localhost PGPORT=5432 PGUSER=postgres PGPASSWORD=postgres
bash backend/supabase/tests/run.sh
```

The script drops and recreates `drivesim_test`. CI runs the same script against a `postgres:16` service container (job *Database migrations & RLS tests*).

## Adding a migration

Create `migrations/<timestamp>_<name>.sql`. Rules: enable RLS on every new table, grant only what clients need, and add a test to `tests/10_rls.sql` for each new rule. A test that checks *every* public table has RLS enabled will fail the build if you forget.
