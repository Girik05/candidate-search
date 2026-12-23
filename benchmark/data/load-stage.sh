#!/usr/bin/env bash
# Grows the benchmark data set to N generated rows (staged, re-runnable):
#
#   benchmark/data/load-stage.sh 100000
#   benchmark/data/load-stage.sh 1000000
#   benchmark/data/load-stage.sh 10000000
#
# Only the missing rows are generated (rows c<g>@bench.example, g = current+1
# .. N), so stages build on each other and a re-run of a completed stage is a
# no-op. Data is deterministic (see generate-stage.sql).
#
# Default mode, "deferred indexes" — the fast way to bulk load:
#   1. save every secondary index definition exactly as pg_indexes reports it
#      (so the recreated indexes are identical, incl. the lower(location) one)
#   2. drop them, 3. bulk INSERT (timed), 4. recreate each index (each timed),
#   5. VACUUM (ANALYZE) (timed) — fresh planner statistics for the new row
#      count, AND the visibility map set. Plain ANALYZE is not enough: right
#      after a bulk load autovacuum is due, and it would run in the middle of
#      the measurements, flipping COUNT(*) from heap scans to index-only scans
#      part-way through. Vacuuming up front gives a settled, repeatable state.
# The primary key stays: ids are appended in order, so its b-tree is cheap.
# If a run dies after step 2, the saved definitions are restored on the next run.
#
# --keep-indexes loads straight into the fully indexed table instead (see also
# compare-indexed-load.sh, which measures that on identical rows and rolls back).
#
# Appends one line per run to benchmark/results/load-times.csv.
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
RESULTS=${BENCH_RESULTS:-$HERE/../results}   # BENCH_RESULTS: write load-times.csv elsewhere
TARGET=${1:?usage: load-stage.sh <target generated rows> [--keep-indexes]}
MODE=deferred; [[ ${2:-} == --keep-indexes ]] && MODE=indexed
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
export PGDATABASE=${BENCH_DB:-candidate_search_bench}
q()  { psql -v ON_ERROR_STOP=1 -qtAc "$1"; }
now() { date +%s.%N; }
secs() { awk -v a="$1" -v b="$2" 'BEGIN { printf "%.2f", b - a }'; }

q "CREATE SCHEMA IF NOT EXISTS bench;
   CREATE TABLE IF NOT EXISTS bench.saved_indexes (indexname text PRIMARY KEY, indexdef text NOT NULL);"

restore_indexes() {
  local name def t0
  while IFS='|' read -r name def; do
    [[ -z $name ]] && continue
    t0=$(now)
    psql -v ON_ERROR_STOP=1 -qc "$def"
    echo "    index $name: $(secs "$t0" "$(now)") s"
    q "DELETE FROM bench.saved_indexes WHERE indexname = '$name'"
  done < <(psql -qtA -F '|' -c "SELECT s.indexname, s.indexdef FROM bench.saved_indexes s
                                 WHERE NOT EXISTS (SELECT 1 FROM pg_indexes i
                                                   WHERE i.schemaname = 'public' AND i.indexname = s.indexname)
                                 ORDER BY s.indexname")
  q "DELETE FROM bench.saved_indexes"   # any left were already present
}

# A previous run that died mid-way may have left indexes dropped.
if [[ $(q "SELECT count(*) FROM bench.saved_indexes") != 0 ]]; then
  echo "restoring indexes left dropped by an interrupted run:"; restore_indexes
fi

CURRENT=$(q "SELECT count(*) FROM candidates WHERE email LIKE '%@bench.example'")
if (( CURRENT >= TARGET )); then
  echo "already $CURRENT generated rows (target $TARGET): nothing to load"; exit 0
fi
FIRST=$((CURRENT + 1)); ROWS=$((TARGET - CURRENT))
echo "stage $TARGET: generating rows $FIRST..$TARGET ($ROWS rows), mode=$MODE"

INDEX_S=0
if [[ $MODE == deferred ]]; then
  q "INSERT INTO bench.saved_indexes
     SELECT indexname, indexdef FROM pg_indexes
     WHERE schemaname = 'public' AND tablename = 'candidates' AND indexname <> 'PK_candidates'
     ON CONFLICT DO NOTHING"
  for name in $(q "SELECT indexname FROM bench.saved_indexes ORDER BY indexname"); do
    q "DROP INDEX IF EXISTS public.\"$name\""
  done
  echo "  dropped $(q "SELECT count(*) FROM bench.saved_indexes") secondary indexes"
fi

t0=$(now)
psql -v ON_ERROR_STOP=1 -q -v first="$FIRST" -v last="$TARGET" -f "$HERE/generate-stage.sql"
INSERT_S=$(secs "$t0" "$(now)")
echo "  insert: $INSERT_S s ($(awk -v r="$ROWS" -v s="$INSERT_S" 'BEGIN { printf "%d", r / s }') rows/s)"

if [[ $MODE == deferred ]]; then
  echo "  rebuilding indexes:"
  t0=$(now); restore_indexes; INDEX_S=$(secs "$t0" "$(now)")
  echo "  indexes total: $INDEX_S s"
fi

t0=$(now); q "VACUUM (ANALYZE) candidates"; ANALYZE_S=$(secs "$t0" "$(now)")
echo "  VACUUM (ANALYZE): $ANALYZE_S s"

TOTAL_ROWS=$(q "SELECT count(*) FROM candidates")
SIZES=$(q "SELECT pg_size_pretty(pg_table_size('candidates')) || ' table, '
            || pg_size_pretty(pg_indexes_size('candidates')) || ' indexes, '
            || pg_size_pretty(pg_database_size(current_database())) || ' database'")
echo "  candidates now: $TOTAL_ROWS rows; $SIZES"

mkdir -p "$RESULTS"
[[ -f $RESULTS/load-times.csv ]] || echo "when,target,rows_inserted,mode,insert_s,insert_rows_per_s,index_build_s,vacuum_analyze_s,total_rows,sizes" > "$RESULTS/load-times.csv"
echo "$(date -u +%FT%TZ),$TARGET,$ROWS,$MODE,$INSERT_S,$(awk -v r="$ROWS" -v s="$INSERT_S" 'BEGIN { printf "%d", r / s }'),$INDEX_S,$ANALYZE_S,$TOTAL_ROWS,\"$SIZES\"" >> "$RESULTS/load-times.csv"
