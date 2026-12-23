**sort-without** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 56.2 | 141.7 | 141 | 176.2 | 201.8 | 226.7 | 40.5 / 58.7 | 96.3 / 124.4 | 138.9 | 2.8 | 0 | 0 |
