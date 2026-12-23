**sort-without** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 0.6 | 12918.8 | 11425.2 | 24939.6 | 27977.3 | 28491.5 | 3124.5 / 5990 | 9790.2 / 18999 | 12915.9 | 3 | 0 | 0 |
