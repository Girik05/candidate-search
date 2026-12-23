**sort-with** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 1.8 | 4511 | 3474.1 | 6980.2 | 7584 | 8858.7 | 4503.2 / 6970.2 | 3.3 / 8.3 | 4507.6 | 3.4 | 0 | 0 |
