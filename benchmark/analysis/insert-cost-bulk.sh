#!/usr/bin/env bash
# What ONE index costs inserts, measured inside the database, at the current stage:
# ROUNDS (3) rounds, each inserting the same ROWS (100,000) generated rows into
# the fully indexed table twice, alternating:
#   without:  BEGIN; DROP INDEX <index>; INSERT ...; ROLLBACK;   (DROP INDEX is
#             transactional: the rollback restores the index untouched)
#   with:     BEGIN; INSERT ...; ROLLBACK;
# Only the INSERT is timed (clock_timestamp() inside the transaction), so psql
# start-up and connection time, which dominate insert-cost.sh's small batches,
# are excluded. Each attempt is followed by VACUUM, so all start from the same state.
#
#   benchmark/analysis/insert-cost-bulk.sh ix_candidates_tenant_last_login_sort out.json
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
IDX=${1:?usage: insert-cost-bulk.sh <index name> <out.json>}
OUT=${2:?usage: insert-cost-bulk.sh <index name> <out.json>}
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
export PGDATABASE=${BENCH_DB:-candidate_search_bench}
ROUNDS=${ROUNDS:-3}
ROWS=${ROWS:-100000}
q() { psql -v ON_ERROR_STOP=1 -qtAc "$1"; }

attempt() {   # <without|with>  -> prints seconds spent in the INSERT
  local drop=""; [[ $1 == without ]] && drop="DROP INDEX public.$IDX;"
  psql -v ON_ERROR_STOP=1 -qtA -v first=1 -v last="$ROWS" -v domain=insert-bulk.example <<SQL | tail -1
BEGIN;
$drop
SELECT clock_timestamp() AS t0 \gset
\i $HERE/../data/generate-stage.sql
SELECT round(extract(epoch FROM clock_timestamp() - :'t0'::timestamptz)::numeric, 3);
ROLLBACK;
SQL
  q "VACUUM candidates"
}

[[ -n $(q "SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = '$IDX'") ]] || { echo "index $IDX not found" >&2; exit 1; }
TABLE_ROWS=$(q "SELECT count(*) FROM candidates")
INDEXES=$(q "SELECT count(*) FROM pg_indexes WHERE schemaname = 'public' AND tablename = 'candidates'")
W=(); I=()
for ((r = 1; r <= ROUNDS; r++)); do
  w=$(attempt without); i=$(attempt with)
  echo "  round $r: without $w s, with $i s"
  W+=("$w"); I+=("$i")
done
median() { printf '%s\n' "$@" | sort -n | awk '{ v[NR] = $1 } END { print (NR % 2) ? v[(NR + 1) / 2] : (v[NR / 2] + v[NR / 2 + 1]) / 2 }'; }
MW=$(median "${W[@]}"); MI=$(median "${I[@]}")
RW=$(awk -v r="$ROWS" -v s="$MW" 'BEGIN { printf "%d", r / s }'); RI=$(awk -v r="$ROWS" -v s="$MI" 'BEGIN { printf "%d", r / s }')
join() { local IFS=,; echo "$*"; }
printf '{"index": "%s", "tableRows": %s, "indexesWith": %s, "rows": %s, "rounds": %s, "withoutSeconds": [%s], "withSeconds": [%s], "medianWithoutSeconds": %s, "medianWithSeconds": %s, "rowsPerSecondWithout": %s, "rowsPerSecondWith": %s}\n' \
  "$IDX" "$TABLE_ROWS" "$INDEXES" "$ROWS" "$ROUNDS" "$(join "${W[@]}")" "$(join "${I[@]}")" "$MW" "$MI" "$RW" "$RI" > "$OUT"
echo "median: without $MW s ($RW rows/s), with $MI s ($RI rows/s)"
