#!/usr/bin/env bash
# Starts / stops the API exactly as it is benchmarked:
#   - `dotnet run -c Release` (never Debug)
#   - ASPNETCORE_ENVIRONMENT=Production, no launch profile
#   - logging at Warning: no per-request console logging, no SQL logging
#   - Database:EnableSensitiveDataLogging=false (it is Development-only anyway)
#   - Diagnostics:ServerTiming=true: the Server-Timing header the harness reads
#   - pointed at the benchmark database
#
#   benchmark/harness/api.sh start     # waits until it answers
#   benchmark/harness/api.sh stop
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
RUN=${BENCH_RUN_DIR:-/tmp/candidate-search-bench}
PORT=${BENCH_PORT:-5080}
mkdir -p "$RUN"
: "${PGHOST:=localhost}" "${PGPORT:=5432}" "${PGUSER:=postgres}" "${PGPASSWORD:=postgres}" "${BENCH_DB:=candidate_search_bench}"

case ${1:-} in
  start)
    if [[ -f $RUN/api.pid ]] && kill -0 "$(cat "$RUN/api.pid")" 2>/dev/null; then echo "already running"; exit 0; fi
    cd "$ROOT"
    env ASPNETCORE_ENVIRONMENT=Production \
        "ConnectionStrings__Postgres=Host=$PGHOST;Port=$PGPORT;Database=$BENCH_DB;Username=$PGUSER;Password=$PGPASSWORD" \
        "Jwt__SigningKey=$(openssl rand -base64 48)" \
        Logging__LogLevel__Default=Warning \
        Logging__LogLevel__Microsoft.AspNetCore=Warning \
        Database__EnableSensitiveDataLogging=false \
        Diagnostics__ServerTiming=true \
        ${BENCH_API_EXTRA_ENV:-} \
        setsid dotnet run -c Release --no-launch-profile --project src/CandidateSearch.Api --urls "http://localhost:$PORT" \
        > "$RUN/api.log" 2>&1 &
    echo $! > "$RUN/api.pid"
    for _ in $(seq 1 180); do
      [[ $(curl -s -o /dev/null -w '%{http_code}' "http://localhost:$PORT/api/candidates/me") == 401 ]] && { echo "API up on :$PORT (Release, Production, log level Warning), pid $(cat "$RUN/api.pid")"; exit 0; }
      sleep 1
    done
    echo "API did not start; see $RUN/api.log"; exit 1 ;;
  stop)
    [[ -f $RUN/api.pid ]] || { echo "not running"; exit 0; }
    PID=$(cat "$RUN/api.pid")
    kill -- "-$PID" 2>/dev/null || true      # the whole process group (dotnet run + the app)
    for _ in $(seq 1 30); do kill -0 "$PID" 2>/dev/null || break; sleep 0.5; done
    rm -f "$RUN/api.pid"; echo "API stopped" ;;
  *) echo "usage: api.sh start|stop"; exit 2 ;;
esac
