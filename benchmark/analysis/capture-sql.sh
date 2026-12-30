#!/usr/bin/env bash
# Captures the SQL EF Core actually generates for each scenario (proof that
# analysis/explain.sql explains the real statements). Starts the API with EF's
# command logging ON — this run is never used for timing — hits every scenario
# once, and extracts the statements (parameter values are not logged:
# sensitive-data logging stays off).
#
#   benchmark/analysis/capture-sql.sh   # -> benchmark/results/ef-generated-sql.txt
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
ROOT=$(cd "$HERE/../.." && pwd)
RUN=${BENCH_RUN_DIR:-/tmp/candidate-search-bench}
PORT=${BENCH_PORT:-5080}
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
export PGDATABASE=${BENCH_DB:-candidate_search_bench}

"$ROOT/benchmark/harness/api.sh" stop >/dev/null
BENCH_API_EXTRA_ENV="Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command=Information" \
  "$ROOT/benchmark/harness/api.sh" start
trap '"$ROOT/benchmark/harness/api.sh" stop >/dev/null' EXIT
source "$ROOT/benchmark/harness/scenario-env.sh"

TOKEN=$(curl -s -X POST "localhost:$PORT/api/auth/login" -H 'Content-Type: application/json' \
          -d '{"tenant":"alpha","email":"user@example.com","password":"Password@123"}' | sed -n 's/.*"token":"\([^"]*\)".*/\1/p')
OUT="$ROOT/benchmark/results/ef-generated-sql.txt"
mkdir -p "$(dirname "$OUT")"
: > "$OUT"
while IFS=$'\t' read -r name path; do
  before=$(wc -l < "$RUN/api.log")
  curl -s -o /dev/null "localhost:$PORT$path" -H "Authorization: Bearer $TOKEN"
  sleep 0.5
  {
    echo "=== $name  GET $path"
    tail -n +$((before + 1)) "$RUN/api.log" \
      | awk '/Executed DbCommand/ { p = 1; next } /^(info|warn|fail|dbug): / { p = 0 } p' \
      | sed 's/^      //'
    echo
  } >> "$OUT"
done < <(node -e "import('$ROOT/benchmark/harness/scenarios.mjs').then(m => { for (const s of m.SCENARIOS)
          console.log(s.name + '\t' + s.path.replace('\${KEYSET_DEEP_CURSOR}', process.env.KEYSET_DEEP_CURSOR)) })")
echo "wrote $OUT"
