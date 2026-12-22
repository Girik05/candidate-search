**concurrent-baseline** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| unfiltered | 2.5 | 3162.6 | 2892.6 | 5900.8 | 6133.8 | 6366.2 | 3155 / 5892.5 | 3.6 / 9.1 | 3159.8 | 2.8 | 0 | 0 |
| education | 1.4 | 5907.6 | 3954.6 | 11234.6 | 12518.7 | 13390.4 | 5900.2 / 11222.9 | 4 / 9.5 | 5905.3 | 2.3 | 0 | 0 |
| age-location | 1 | 7669.7 | 6142.6 | 14624.6 | 16847.8 | 18107.6 | 7644.8 / 14594.8 | 19.2 / 34.2 | 7665.4 | 4.3 | 0 | 0 |
