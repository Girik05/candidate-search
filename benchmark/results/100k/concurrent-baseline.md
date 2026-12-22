**concurrent-baseline** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| unfiltered | 248.3 | 32 | 30.8 | 42.8 | 51.6 | 55.7 | 25.9 / 35 | 2.3 / 5.3 | 29 | 3.1 | 0 | 0 |
| education | 350.8 | 22.7 | 21.9 | 30.7 | 34.5 | 42.5 | 15.9 / 22.3 | 2.7 / 6.2 | 19.5 | 3.2 | 0 | 0 |
| age-location | 507.7 | 15.6 | 14.1 | 25.2 | 40.4 | 57.8 | 6.6 / 10.7 | 4.8 / 9.1 | 12.1 | 3.5 | 0 | 0 |
