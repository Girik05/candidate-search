**concurrent-inserting** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| unfiltered | 227.8 | 34.9 | 32.8 | 49.8 | 63.3 | 74 | 28.9 / 42.1 | 2.3 / 5.9 | 32 | 2.9 | 0 | 0 |
| education | 344.1 | 23.1 | 22.3 | 31.1 | 33.9 | 41.7 | 17.2 / 24.2 | 2.4 / 5.1 | 20.3 | 2.8 | 0 | 0 |
| age-location | 539.4 | 14.8 | 13.9 | 20.1 | 38.7 | 45.8 | 6.8 / 10.4 | 3.7 / 6.5 | 11.5 | 3.3 | 0 | 0 |
