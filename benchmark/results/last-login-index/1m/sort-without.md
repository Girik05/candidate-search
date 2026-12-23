**sort-without** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 5.5 | 1459.9 | 1205.1 | 2974.6 | 3667.1 | 4066.4 | 380.4 / 745.5 | 1075.4 / 2165.5 | 1457.2 | 2.8 | 0 | 0 |
