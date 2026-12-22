**concurrent-baseline** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| unfiltered | 24.6 | 324 | 280.4 | 551.1 | 600.5 | 625.7 | 318.1 / 546.3 | 2.7 / 6.8 | 321.7 | 2.3 | 0 | 0 |
| education | 34.5 | 231.4 | 229.8 | 265.9 | 290.9 | 397.2 | 223.4 / 260.1 | 3.2 / 7.6 | 227.7 | 3.7 | 0 | 0 |
| age-location | 31.1 | 256.2 | 261.4 | 269.8 | 273.7 | 275.7 | 242.1 / 256.4 | 8.6 / 11.4 | 251.6 | 4.6 | 0 | 0 |
