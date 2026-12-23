**sort-without** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 5.7 | 1389.7 | 1215.3 | 2517.3 | 2946.2 | 3606.5 | 352.9 / 621.1 | 1033.2 / 1935.4 | 1387.2 | 2.5 | 0 | 0 |
