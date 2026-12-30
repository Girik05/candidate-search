#!/usr/bin/env bash
# Creates the benchmark database (separate from the dev/e2e database, so 10M
# rows never reach the app you develop against), applies the real EF Core
# migrations, and loads seed/seed.sql (the 16 fixture rows, including the
# caller user@example.com / Password@123 the harness logs in as).
#
#   benchmark/data/setup-bench-db.sh            # idempotent
#   benchmark/data/setup-bench-db.sh --recreate # drop and start from empty
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
BENCH_DB=${BENCH_DB:-candidate_search_bench}

if [[ ${1:-} == --recreate ]]; then
  psql -d postgres -v ON_ERROR_STOP=1 -qc "DROP DATABASE IF EXISTS $BENCH_DB WITH (FORCE)"
fi
if ! psql -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$BENCH_DB'" | grep -q 1; then
  psql -d postgres -v ON_ERROR_STOP=1 -qc "CREATE DATABASE $BENCH_DB"
  echo "created database $BENCH_DB"
fi

cd "$ROOT"
dotnet tool restore >/dev/null
dotnet restore src/CandidateSearch.Api >/dev/null   # dotnet ef needs project.assets.json (fresh clone)
dotnet ef database update --project src/CandidateSearch.Api \
  --connection "Host=$PGHOST;Port=$PGPORT;Database=$BENCH_DB;Username=$PGUSER;Password=$PGPASSWORD" \
  2>&1 | grep -E "Applying|No migrations|Done|rror" || true

psql -d "$BENCH_DB" -v ON_ERROR_STOP=1 -q -o /dev/null -f seed/seed.sql
echo "$BENCH_DB ready: $(psql -d "$BENCH_DB" -tAc 'SELECT count(*) FROM candidates') rows (seed fixtures)"
