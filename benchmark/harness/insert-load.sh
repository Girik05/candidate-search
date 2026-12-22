#!/usr/bin/env bash
# Continuous inserts into the FULLY INDEXED candidates table, until stopped
# (SIGTERM/SIGINT). Uses the same deterministic generator as the bulk loads,
# with email domain concurrent.example so the rows can be removed afterwards.
#
#   INSERT_BATCH=1000 INSERT_PAUSE=0.5 benchmark/harness/insert-load.sh
#
# Writes the running total of inserted rows to $BENCH_RUN_DIR/inserted.
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
RUN=${BENCH_RUN_DIR:-/tmp/candidate-search-bench}
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
export PGDATABASE=${BENCH_DB:-candidate_search_bench}
BATCH=${INSERT_BATCH:-1000}
PAUSE=${INSERT_PAUSE:-0.5}
mkdir -p "$RUN"

g=1; total=0
echo 0 > "$RUN/inserted"
trap 'echo "$total" > "$RUN/inserted"; exit 0' TERM INT
while true; do
  psql -v ON_ERROR_STOP=1 -q -v first="$g" -v last=$((g + BATCH - 1)) -v domain=concurrent.example \
       -f "$HERE/../data/generate-stage.sql"
  g=$((g + BATCH)); total=$((total + BATCH))
  echo "$total" > "$RUN/inserted"
  sleep "$PAUSE"
done
