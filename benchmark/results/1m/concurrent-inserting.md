**concurrent-inserting** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| unfiltered | 22.2 | 359.2 | 301.7 | 646.4 | 692.9 | 733.3 | 352.6 / 637.3 | 2.9 / 7.6 | 356.5 | 2.7 | 0 | 0 |
| education | 30.4 | 261.8 | 257.8 | 310.2 | 418.5 | 457.4 | 253.2 / 303.8 | 3.5 / 8.4 | 257.8 | 4 | 0 | 0 |
| age-location | 27.2 | 293.1 | 294.3 | 308.8 | 315 | 318.4 | 278.6 / 293.5 | 8.6 / 11.3 | 288 | 5.1 | 0 | 0 |
