#!/usr/bin/env bash
# Records the machine and software the benchmark ran on, and the PostgreSQL
# settings exactly as they were (nothing is tuned by the benchmark).
#
#   benchmark/analysis/environment.sh > benchmark/results/environment.txt
export PGOPTIONS="-c client_min_messages=warning" PGHOST=${PGHOST:-localhost} PGPORT=${PGPORT:-5432} PGUSER=${PGUSER:-postgres} PGPASSWORD=${PGPASSWORD:-postgres}
echo "recorded: $(date -u +%FT%TZ)"
echo "--- CPU";  lscpu | grep -E "Model name|^CPU\(s\)|Thread\(s\) per core|Core\(s\) per socket|Socket\(s\)"
echo "--- memory (as WSL sees it)"; free -h | head -2
echo "--- WSL limits"; if [[ -f /mnt/c/Users/$USER/.wslconfig ]]; then cat "/mnt/c/Users/$USER/.wslconfig"; else echo "no .wslconfig found (WSL defaults: 50% of host RAM, all logical CPUs)"; fi
echo "--- storage"; df -h / | tail -1 | awk '{print "WSL ext4 virtual disk: " $2 " size, " $4 " available (a VHDX file on the Windows drive)"}'
df -h /mnt/c 2>/dev/null | tail -1 | awk '{print "Windows C: (holds the VHDX): " $2 " size, " $4 " free"}'
echo "--- OS";   lsb_release -ds; uname -r
(wsl.exe --version 2>/dev/null | iconv -f utf-16le -t utf-8 2>/dev/null | tr -d '\r' | head -2) || true
echo "--- software"
echo ".NET SDK $(dotnet --version); API run with: dotnet run -c Release (Production, log level Warning)"
echo "node $(node --version)"
psql -tAc "SELECT version()"
echo "--- PostgreSQL settings (as found; not tuned)"
psql -tA -F ' = ' -c "SELECT name, setting || coalesce(' ' || unit, '') FROM pg_settings
                      WHERE name IN ('shared_buffers','work_mem','maintenance_work_mem','effective_cache_size','max_connections',
                                     'max_parallel_workers_per_gather','max_parallel_workers','max_worker_processes',
                                     'random_page_cost','jit','synchronous_commit','max_wal_size','autovacuum')
                      ORDER BY name"
