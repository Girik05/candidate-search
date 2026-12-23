**sort-without** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 47 | 169.7 | 165.8 | 235.5 | 269 | 297.1 | 49.7 / 75.8 | 113.7 / 159.6 | 166.1 | 3.6 | 0 | 0 |
