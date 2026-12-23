#!/usr/bin/env bash
# Runs every search scenario against the running benchmark API (api.sh start).
#
#   benchmark/harness/run-search.sh 1m        # -> benchmark/results/1m/search-idle.{json,md}
#
# BENCH_CONCURRENCY (8), BENCH_REQUESTS (500), BENCH_WARMUP (50) override the load;
# BENCH_SCENARIOS (all) picks scenarios, BENCH_LABEL (search-idle) names the output.
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
STAGE=${1:?usage: run-search.sh <stage label, e.g. 100k|1m|10m>}
OUT="$HERE/../results/$STAGE"
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
export PGDATABASE=${BENCH_DB:-candidate_search_bench}

# Scenarios that need a value from the data (e.g. a keyset cursor) get it here.
if [[ -x $HERE/scenario-env.sh ]]; then source "$HERE/scenario-env.sh"; fi

node "$HERE/bench.mjs" --base "http://localhost:${BENCH_PORT:-5080}" --label "${BENCH_LABEL:-search-idle}" --out "$OUT" \
  --concurrency "${BENCH_CONCURRENCY:-8}" --requests "${BENCH_REQUESTS:-500}" --warmup "${BENCH_WARMUP:-50}" \
  ${BENCH_SCENARIOS:+--scenarios "$BENCH_SCENARIOS"}
