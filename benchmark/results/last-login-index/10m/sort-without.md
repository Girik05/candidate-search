**sort-without** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 0.7 | 11471.1 | 7793.5 | 21790.3 | 22885 | 23738.3 | 2793.9 / 5246.8 | 8673.3 / 16616.8 | 11468.3 | 2.8 | 0 | 0 |
