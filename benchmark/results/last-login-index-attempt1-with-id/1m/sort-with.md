**sort-with** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 25.3 | 315.2 | 283 | 520.6 | 595.9 | 676.9 | 307.5 / 512.1 | 3.5 / 8 | 312.8 | 2.4 | 0 | 0 |
