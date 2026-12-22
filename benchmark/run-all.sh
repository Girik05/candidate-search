#!/usr/bin/env bash
# Reproduces benchmark/RESULTS.md from scratch:
#   empty benchmark database -> 100k -> 1M -> 10M generated rows, and at each stage
#   load (timed) -> API (Release) -> every search scenario -> search while
#   inserting -> EXPLAIN (ANALYZE, BUFFERS) of every scenario's SQL.
#
#   benchmark/run-all.sh                    # all stages (~1 hour on the reference laptop)
#   STAGES="100k 1m" benchmark/run-all.sh   # a subset
#
# Output: benchmark/results/ (environment.txt, load-times.csv, <stage>/...).
set -euo pipefail
B=$(cd "$(dirname "$0")" && pwd)
R="$B/results"
STAGES=${STAGES:-"100k 1m 10m"}
rows() { case $1 in 100k) echo 100000 ;; 1m) echo 1000000 ;; 10m) echo 10000000 ;; *) echo "unknown stage $1" >&2; exit 2 ;; esac; }

mkdir -p "$R"
"$B/analysis/environment.sh" > "$R/environment.txt"
"$B/data/setup-bench-db.sh" --recreate
rm -f "$R/load-times.csv"

for s in $STAGES; do
  n=$(rows "$s")
  mkdir -p "$R/$s"
  echo "##### stage $s ($n generated rows) — free on C: $(df -h /mnt/c | tail -1 | awk '{print $4}')" | tee "$R/$s/load.txt"
  if [[ $s == 1m ]]; then "$B/data/compare-indexed-load.sh" "$n" 2>&1 | tee -a "$R/$s/load.txt"; fi
  "$B/data/load-stage.sh" "$n" 2>&1 | tee -a "$R/$s/load.txt"
  echo "free on C: after load: $(df -h /mnt/c | tail -1 | awk '{print $4}')" | tee -a "$R/$s/load.txt"

  "$B/harness/api.sh" start
  "$B/harness/run-search.sh" "$s" 2>&1 | tee "$R/$s/search.log"
  "$B/harness/run-concurrent.sh" "$s" 2>&1 | tee "$R/$s/concurrent.log"
  "$B/harness/api.sh" stop
  "$B/analysis/explain.sh" "$s"
done

"$B/analysis/capture-sql.sh"
echo "##### done"
