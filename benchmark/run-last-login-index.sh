#!/usr/bin/env bash
# Before/after for ix_candidates_tenant_last_login_sort (migration
# LastLoginSortIndex), measured in ONE session per stage so run-to-run drift
# does not enter the comparison. From an empty benchmark database, at each
# stage 100k -> 1M -> 10M:
#
#   load the stage (deferred indexes, as run-all.sh; the new index is rebuilt
#     with the others and its build is timed)
#   WITHOUT the index (dropped):
#     insert cost (analysis/insert-cost.sh), the sort-last-login scenario,
#     EXPLAIN (ANALYZE, BUFFERS) of its COUNT and page query, and a check that
#     a plain (tenant_id, last_login_at DESC NULLS LAST, id) index is NOT used
#   CREATE INDEX (timed), VACUUM (ANALYZE) (timed)
#   WITH the index: insert cost, the sort-last-login scenario, EXPLAIN
#   the index's insert cost measured inside the database
#     (analysis/insert-cost-bulk.sh: 3 alternating rounds of 100k rows, rolled back)
#
# Only the sort-last-login scenario runs, with the load run-all.sh used
# (concurrency 8, 500 measured requests, 50 warm-up). ~45 min.
#
# A first version of the index also had id as its last key. Its run is kept in
# results/last-login-index-attempt1-with-id (RESULTS.md section 6 says why it was replaced).
#
#   benchmark/run-last-login-index.sh   # -> benchmark/results/last-login-index/
set -euo pipefail
B=$(cd "$(dirname "$0")" && pwd)
R="$B/results/last-login-index"
STAGES=${STAGES:-"100k 1m 10m"}
IDX=ix_candidates_tenant_last_login_sort
IDX_DEF="CREATE INDEX $IDX ON public.candidates (tenant_id, (last_login_at IS NULL), last_login_at DESC)"   # = migration LastLoginSortIndex
PLAIN_DEF="CREATE INDEX ix_check_plain_nulls_last ON public.candidates (tenant_id, last_login_at DESC NULLS LAST, id)"
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
export PGDATABASE=${BENCH_DB:-candidate_search_bench}
q() { psql -v ON_ERROR_STOP=1 -qtAc "$1"; }
now() { date +%s.%N; }
secs() { awk -v a="$1" -v b="$2" 'BEGIN { printf "%.2f", b - a }'; }
rows() { case $1 in 100k) echo 100000 ;; 1m) echo 1000000 ;; 10m) echo 10000000 ;; *) echo "unknown stage $1" >&2; exit 2 ;; esac; }

sort_run() {   # <stage> <label>
  "$B/harness/api.sh" start
  BENCH_SCENARIOS=sort-last-login BENCH_LABEL="$2" "$B/harness/run-search.sh" "last-login-index/$1"
  "$B/harness/api.sh" stop
}
explain_sort() {   # <stage> <heading>
  local caller; caller=$(q "SELECT id FROM candidates WHERE tenant_id = 1 AND email = 'user@example.com'")
  {
    echo "=================================================================== $2"
    echo "$(date -u +%FT%TZ); candidates: $(q "SELECT count(*) FROM candidates") rows; caller=$caller"
    echo "sort indexes present: $(q "SELECT coalesce(string_agg(indexname, ', ' ORDER BY indexname), 'none') FROM pg_indexes
                                     WHERE tablename = 'candidates' AND indexdef LIKE '%last_login_at%'")"
    psql -q -v caller="$caller" -o /dev/null -f "$B/analysis/explain-last-login.sql"   # warm-up pass
    psql -q -v caller="$caller" -f "$B/analysis/explain-last-login.sql"
  } >> "$R/$1/explain.txt"
}

mkdir -p "$R"
rm -f "$R/load-times.csv"
"$B/analysis/environment.sh" > "$R/environment.txt"
"$B/data/setup-bench-db.sh" --recreate
echo "stage,step,seconds,index_size" > "$R/index-steps.csv"

for s in $STAGES; do
  n=$(rows "$s")
  mkdir -p "$R/$s"; : > "$R/$s/explain.txt"
  echo "##### stage $s ($n generated rows)" | tee "$R/$s/load.txt"
  BENCH_RESULTS="$R" "$B/data/load-stage.sh" "$n" 2>&1 | tee -a "$R/$s/load.txt"

  echo "### without $IDX"
  q "DROP INDEX IF EXISTS public.$IDX"
  "$B/analysis/insert-cost.sh" "$R/$s/insert-cost-without.json"
  sort_run "$s" sort-without
  explain_sort "$s" "WITHOUT $IDX"

  caller=$(q "SELECT id FROM candidates WHERE tenant_id = 1 AND email = 'user@example.com'")
  {
    echo "=================================================================== CHECK: a plain (tenant_id, last_login_at DESC NULLS LAST, id) index instead (created in a transaction, rolled back)"
    psql -q -v ON_ERROR_STOP=1 -v caller="$caller" <<SQL
BEGIN;
$PLAIN_DEF;
ANALYZE candidates;
\i $B/analysis/explain-last-login.sql
ROLLBACK;
SQL
  } >> "$R/$s/explain.txt"

  echo "### create $IDX"
  t0=$(now); q "$IDX_DEF"; build=$(secs "$t0" "$(now)")
  t0=$(now); q "VACUUM (ANALYZE) candidates"; vac=$(secs "$t0" "$(now)")
  size=$(q "SELECT pg_size_pretty(pg_relation_size('public.$IDX'))")
  echo "  CREATE INDEX: $build s ($size); VACUUM (ANALYZE): $vac s"
  echo "$s,create_index,$build,$size" >> "$R/index-steps.csv"
  echo "$s,vacuum_analyze,$vac," >> "$R/index-steps.csv"

  echo "### with $IDX"
  "$B/analysis/insert-cost.sh" "$R/$s/insert-cost-with.json"
  sort_run "$s" sort-with
  explain_sort "$s" "WITH $IDX"
  "$B/analysis/insert-cost-bulk.sh" "$IDX" "$R/$s/insert-cost-bulk.json" 2>&1 | tee "$R/$s/insert-cost-bulk.txt"
done
echo "##### done"
