#!/usr/bin/env bash
# Measures what load-stage.sh avoids: inserting the next stage's rows into the
# FULLY INDEXED table. Same rows (deterministic generator), inside a
# transaction that is rolled back, then VACUUM removes the dead tuples — the
# data set is unchanged afterwards. Run it just before the real load:
#
#   benchmark/data/compare-indexed-load.sh 1000000   # then: load-stage.sh 1000000
#
# Appends a "indexed (rolled back)" line to benchmark/results/load-times.csv.
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
RESULTS="$HERE/../results"
TARGET=${1:?usage: compare-indexed-load.sh <target generated rows>}
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
export PGDATABASE=${BENCH_DB:-candidate_search_bench}
q() { psql -v ON_ERROR_STOP=1 -qtAc "$1"; }

[[ $(q "SELECT count(*) FROM bench.saved_indexes" 2>/dev/null || echo 0) == 0 ]] || { echo "indexes are dropped; run load-stage.sh first"; exit 1; }
CURRENT=$(q "SELECT count(*) FROM candidates WHERE email LIKE '%@bench.example'")
(( CURRENT < TARGET )) || { echo "already at $CURRENT rows"; exit 0; }
FIRST=$((CURRENT + 1)); ROWS=$((TARGET - CURRENT))
INDEXES=$(q "SELECT count(*) FROM pg_indexes WHERE schemaname = 'public' AND tablename = 'candidates'")
echo "indexed insert of rows $FIRST..$TARGET ($ROWS rows) into candidates with all $INDEXES indexes, then ROLLBACK"

t0=$(date +%s.%N)
psql -v ON_ERROR_STOP=1 -q -v first="$FIRST" -v last="$TARGET" <<SQL
BEGIN;
\i $HERE/generate-stage.sql
ROLLBACK;
SQL
S=$(awk -v a="$t0" -v b="$(date +%s.%N)" 'BEGIN { printf "%.2f", b - a }')
RPS=$(awk -v r="$ROWS" -v s="$S" 'BEGIN { printf "%d", r / s }')
echo "  indexed insert: $S s ($RPS rows/s)"
t0=$(date +%s.%N); q "VACUUM candidates"; echo "  VACUUM after rollback: $(awk -v a="$t0" -v b="$(date +%s.%N)" 'BEGIN { printf "%.2f", b - a }') s"

mkdir -p "$RESULTS"
[[ -f $RESULTS/load-times.csv ]] || echo "when,target,rows_inserted,mode,insert_s,insert_rows_per_s,index_build_s,vacuum_analyze_s,total_rows,sizes" > "$RESULTS/load-times.csv"
echo "$(date -u +%FT%TZ),$TARGET,$ROWS,indexed (rolled back),$S,$RPS,0,0,$CURRENT,\"rolled back - data unchanged\"" >> "$RESULTS/load-times.csv"
