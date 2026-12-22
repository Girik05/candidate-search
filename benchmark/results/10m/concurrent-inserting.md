**concurrent-inserting** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| unfiltered | 2.2 | 3660.9 | 2708.7 | 7164.1 | 7644 | 7876 | 3652.7 / 7148.2 | 3.7 / 9 | 3657.8 | 3.1 | 0 | 0 |
| education | 1.3 | 6301.1 | 4266.4 | 12290.2 | 12876.2 | 13274.8 | 6292.5 / 12284.7 | 4.2 / 9.7 | 6297.9 | 3.2 | 0 | 0 |
| age-location | 0.9 | 8975.6 | 6731.8 | 17288.9 | 18689.5 | 20264 | 8948.3 / 17255.6 | 22.4 / 42.1 | 8972.2 | 3.3 | 0 | 0 |
