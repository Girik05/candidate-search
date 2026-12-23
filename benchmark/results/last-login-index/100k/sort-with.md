**sort-with** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 173.9 | 45.8 | 42.8 | 71.8 | 90.9 | 112.2 | 33.1 / 50.4 | 4.7 / 10.2 | 40.8 | 5 | 0 | 0 |
