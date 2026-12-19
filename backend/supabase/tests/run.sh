#!/usr/bin/env bash
# Applies the test bootstrap + all migrations to a fresh database and runs the RLS tests.
# Needs a reachable Postgres 15+ (PGHOST/PGPORT/PGUSER/PGPASSWORD from the environment).
#   local:  PGHOST=/tmp PGPORT=54329 PGUSER=postgres bash backend/supabase/tests/run.sh
set -euo pipefail
cd "$(dirname "$0")/.."
DB="${DRIVESIM_TEST_DB:-drivesim_test}"
P="psql -v ON_ERROR_STOP=1 -X -q"
$P -d postgres -c "drop database if exists $DB" -c "create database $DB"
$P -d "$DB" -f tests/00_bootstrap.sql
for f in migrations/*.sql; do echo "migration: $f"; $P -d "$DB" -f "$f"; done
echo "seed: seed/bank.sql"; $P -d "$DB" -f seed/bank.sql >/dev/null
echo "seed: seed/keys.sql"; $P -d "$DB" -f seed/keys.sql >/dev/null
for t in tests/10_rls.sql tests/20_learner_sync.sql tests/30_display_name.sql tests/40_learner_days.sql tests/45_learner_levels.sql tests/50_driving_schools.sql tests/60_summary.sql tests/70_messages.sql tests/80_account.sql tests/85_sim_progress.sql tests/90_exam_session.sql tests/95_exam_sharing.sql tests/97_account_gdpr.sql; do $P -d "$DB" -f "$t" 2>&1 | sed -e 's/^psql:[^ ]* //' -e 's/^NOTICE:  //'; done
