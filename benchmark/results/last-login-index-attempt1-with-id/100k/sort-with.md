**sort-with** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 170 | 46.8 | 45.2 | 62.8 | 71.5 | 79.8 | 34.2 / 48.7 | 4.5 / 9.4 | 41.9 | 4.9 | 0 | 0 |
