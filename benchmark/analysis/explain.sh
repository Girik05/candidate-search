#!/usr/bin/env bash
# EXPLAIN (ANALYZE, BUFFERS) of every scenario's SQL at the current stage.
#
#   benchmark/analysis/explain.sh 1m    # -> benchmark/results/1m/explain.txt
#
# Each statement is run once first (output discarded) so the plans shown are
# warm-cache, like the benchmark's measured requests after warm-up.
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
STAGE=${1:?usage: explain.sh <stage label>}
OUT="$HERE/../results/$STAGE"
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
export PGDATABASE=${BENCH_DB:-candidate_search_bench}
q() { psql -qtAc "$1"; }
mkdir -p "$OUT"

CALLER=$(q "SELECT id FROM candidates WHERE tenant_id = 1 AND email = 'user@example.com'")
TODAY=$(q "SELECT (now() AT TIME ZONE 'UTC')::date")
BORN_ON_OR_BEFORE=$(q "SELECT (DATE '$TODAY' - INTERVAL '25 years')::date")   # minAge 25, as the API computes it
BORN_AFTER=$(q "SELECT (DATE '$TODAY' - INTERVAL '36 years')::date")          # maxAge 35
CURSOR=$(psql -qtA -F'|' -c "SELECT created_at, id FROM candidates WHERE tenant_id = 1 AND id <> $CALLER
                             ORDER BY created_at DESC, id DESC OFFSET 99979 LIMIT 1")
[[ -n $CURSOR ]] || CURSOR=$(psql -qtA -F'|' -c "SELECT created_at, id FROM candidates WHERE tenant_id = 1 AND id <> $CALLER
                                                ORDER BY created_at, id LIMIT 1")
VARS=(-v caller="$CALLER" -v born_on_or_before="$BORN_ON_OR_BEFORE" -v born_after="$BORN_AFTER"
      -v cursor_ts="${CURSOR%%|*}" -v cursor_id="${CURSOR##*|}")

{
  echo "stage $STAGE — $(date -u +%FT%TZ)"
  echo "candidates: $(q "SELECT count(*) FROM candidates") rows; tenant 1 (searched): $(q "SELECT count(*) FROM candidates WHERE tenant_id = 1")"
  echo "sizes: $(q "SELECT pg_size_pretty(pg_table_size('candidates')) || ' table, ' || pg_size_pretty(pg_indexes_size('candidates')) || ' indexes'")"
  echo "settings: $(q "SELECT string_agg(name || '=' || setting || coalesce(unit, ''), ', ' ORDER BY name) FROM pg_settings
                       WHERE name IN ('shared_buffers','work_mem','effective_cache_size','max_parallel_workers_per_gather','jit','random_page_cost')")"
  echo "parameters: caller=$CALLER born_on_or_before=$BORN_ON_OR_BEFORE born_after=$BORN_AFTER cursor=($CURSOR)"
  echo
} > "$OUT/explain.txt"

psql -q "${VARS[@]}" -o /dev/null -f "$HERE/explain.sql"           # warm-up pass
psql -q "${VARS[@]}" -f "$HERE/explain.sql" >> "$OUT/explain.txt"
echo "wrote $OUT/explain.txt"
