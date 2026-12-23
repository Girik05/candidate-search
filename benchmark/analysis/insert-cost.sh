#!/usr/bin/env bash
# Write cost of the table's CURRENT index set, measured in isolation:
# INSERT_BATCHES (50) batches of INSERT_BATCH (1000) generated rows are inserted
# back to back into the fully indexed table, each batch its own psql call and
# transaction (the statement insert-load.sh runs), with no pause and no search
# load. Run it with and without an index to see what that index costs writes.
#
#   benchmark/analysis/insert-cost.sh results/last-login-index/1m/insert-cost-with.json
#
# The rows (email domain insert-cost.example, the same rows on every run) are
# deleted afterwards and the table VACUUM ANALYZEd, so the data set is unchanged.
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
OUT=${1:?usage: insert-cost.sh <out.json>}
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
export PGDATABASE=${BENCH_DB:-candidate_search_bench}
BATCH=${INSERT_BATCH:-1000}
BATCHES=${INSERT_BATCHES:-50}
q() { psql -v ON_ERROR_STOP=1 -qtAc "$1"; }
ms() { awk -v a="$1" -v b="$2" 'BEGIN { printf "%.1f", (b - a) * 1000 }'; }

INDEXES=$(q "SELECT count(*) FROM pg_indexes WHERE schemaname = 'public' AND tablename = 'candidates'")
TABLE_ROWS=$(q "SELECT count(*) FROM candidates")
TIMES=$(mktemp)
T0=$(date +%s.%N)
for ((i = 0; i < BATCHES; i++)); do
  g=$((i * BATCH + 1)); t0=$(date +%s.%N)
  psql -v ON_ERROR_STOP=1 -q -v first="$g" -v last=$((g + BATCH - 1)) -v domain=insert-cost.example \
       -f "$HERE/../data/generate-stage.sql"
  ms "$t0" "$(date +%s.%N)" >> "$TIMES"; echo >> "$TIMES"
done
T1=$(date +%s.%N)

ROWS=$((BATCH * BATCHES))
SECS=$(awk -v a="$T0" -v b="$T1" 'BEGIN { printf "%.2f", b - a }')
RPS=$(awk -v r="$ROWS" -v s="$SECS" 'BEGIN { printf "%d", r / s }')
read -r P50 P95 MAX < <(sort -n "$TIMES" | awk '{ v[NR] = $1 } END {
  i50 = int(NR * 0.50 + 0.999); i95 = int(NR * 0.95 + 0.999); print v[i50], v[i95], v[NR] }')
rm -f "$TIMES"
printf '{"indexes": %s, "tableRows": %s, "batches": %s, "batch": %s, "rows": %s, "seconds": %s, "rowsPerSecond": %s, "batchMsP50": %s, "batchMsP95": %s, "batchMsMax": %s}\n' \
  "$INDEXES" "$TABLE_ROWS" "$BATCHES" "$BATCH" "$ROWS" "$SECS" "$RPS" "$P50" "$P95" "$MAX" > "$OUT"
echo "insert cost ($INDEXES indexes, $TABLE_ROWS rows): $ROWS rows in $SECS s = $RPS rows/s; batch of $BATCH p50 $P50 ms, p95 $P95 ms"

psql -v ON_ERROR_STOP=1 -qc "DELETE FROM candidates WHERE email LIKE '%@insert-cost.example'"
psql -v ON_ERROR_STOP=1 -qc "VACUUM ANALYZE candidates"
