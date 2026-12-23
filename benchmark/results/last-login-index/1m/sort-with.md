**sort-with** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 23.4 | 340.8 | 278.7 | 612 | 673.3 | 720 | 333.5 / 604.1 | 3.2 / 7.8 | 338.3 | 2.5 | 0 | 0 |
