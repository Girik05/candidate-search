**sort-with** — concurrency 8, 500 measured requests per scenario (50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | db COUNT avg / p95 | db page avg / p95 | app avg | e2e − app avg | errors | timeouts |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| sort-last-login | 2.7 | 2949.4 | 2340.1 | 5851.7 | 6651.3 | 7044.4 | 2942 / 5844.1 | 3.4 / 8.4 | 2946.7 | 2.7 | 0 | 0 |
