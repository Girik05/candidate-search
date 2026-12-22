#!/usr/bin/env bash
# Search performance WHILE records are being inserted, against an idle
# baseline taken immediately before with the same scenarios and load:
#
#   benchmark/harness/run-concurrent.sh 1m
#     -> results/1m/concurrent-baseline.{json,md}   (no inserts)
#        results/1m/concurrent-inserting.{json,md}  (insert-load.sh running)
#        results/1m/concurrent-inserts.json         (rows inserted, achieved rate)
#
# Afterwards the inserted rows are deleted and the table is VACUUM ANALYZEd,
# so the stage's data set is unchanged.
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
STAGE=${1:?usage: run-concurrent.sh <stage label>}
OUT="$HERE/../results/$STAGE"
RUN=${BENCH_RUN_DIR:-/tmp/candidate-search-bench}
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
export PGDATABASE=${BENCH_DB:-candidate_search_bench}
SCENARIOS=$(node -e "import('$HERE/scenarios.mjs').then(m => console.log(m.CONCURRENT_SCENARIOS.join(',')))")
bench() {
  node "$HERE/bench.mjs" --base "http://localhost:${BENCH_PORT:-5080}" --label "$1" --out "$OUT" --scenarios "$SCENARIOS" \
    --concurrency "${BENCH_CONCURRENCY:-8}" --requests "${BENCH_REQUESTS:-500}" --warmup "${BENCH_WARMUP:-50}"
}

echo "### baseline (no inserts)"
bench concurrent-baseline

echo "### same load while inserting (batch ${INSERT_BATCH:-1000} rows every ${INSERT_PAUSE:-0.5}s, fully indexed table)"
"$HERE/insert-load.sh" & INSERTER=$!
sleep 5                                   # inserts are running before the first measured request
T0=$(date +%s.%N)
bench concurrent-inserting
kill -TERM "$INSERTER"; wait "$INSERTER" || true
T1=$(date +%s.%N)
ROWS=$(cat "$RUN/inserted")
SECS=$(awk -v a="$T0" -v b="$T1" 'BEGIN { printf "%.1f", b - a + 5 }')
RATE=$(awk -v r="$ROWS" -v s="$SECS" 'BEGIN { printf "%d", r / s }')
echo "inserted $ROWS rows in ${SECS}s while searching ($RATE rows/s achieved)"
printf '{"rowsInserted": %s, "seconds": %s, "rowsPerSecond": %s, "batch": %s, "pauseSeconds": %s}\n' \
  "$ROWS" "$SECS" "$RATE" "${INSERT_BATCH:-1000}" "${INSERT_PAUSE:-0.5}" > "$OUT/concurrent-inserts.json"

echo "### cleanup: delete the inserted rows, VACUUM ANALYZE"
psql -v ON_ERROR_STOP=1 -qc "DELETE FROM candidates WHERE email LIKE '%@concurrent.example'"
psql -v ON_ERROR_STOP=1 -qc "VACUUM ANALYZE candidates"
echo "done; candidates: $(psql -tAc 'SELECT count(*) FROM candidates') rows"
