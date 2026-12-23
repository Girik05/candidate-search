### Data load

| target rows | rows inserted | mode | insert s | insert rows/s | index build s | VACUUM ANALYZE s | resulting size |
|---|---|---|---|---|---|---|---|
| 100,000 | 100,000 | deferred | 0.61 | 163,934 | 1.34 | 0.23 | 17 MB table, 16 MB indexes, 40 MB database |
| 1,000,000 | 900,000 | indexed (rolled back) | 24.64 | 36,525 | 0 | 0 | rolled back - data unchanged |
| 1,000,000 | 900,000 | deferred | 5.07 | 177,514 | 7.00 | 0.38 | 170 MB table, 169 MB indexes, 346 MB database |
| 10,000,000 | 9,000,000 | deferred | 49.46 | 181,965 | 72.51 | 3.84 | 1707 MB table, 1488 MB indexes, 3202 MB database |

### Search — 100k (concurrency 8, 500 measured requests per scenario, 50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | errors | timeouts | DB COUNT avg | DB page avg | DB share of app | app avg | outside app avg |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| unfiltered | 223.4 | 35.5 | 34.6 | 47.5 | 63.3 | 77.2 | 0 | 0 | 25.6 | 3.4 | 93% | 31.1 | 4.4 |
| education | 296.6 | 26.8 | 25.9 | 36.4 | 41.1 | 49.6 | 0 | 0 | 17 | 3.8 | 90% | 23.1 | 3.7 |
| age-location | 422.3 | 18.8 | 17.7 | 27.7 | 32.2 | 37.1 | 0 | 0 | 7.1 | 5.7 | 87% | 14.7 | 4.2 |
| deep-page | 42.1 | 189.1 | 180.7 | 255.7 | 294.5 | 338.7 | 0 | 0 | 33.3 | 152.8 | 99% | 187.1 | 2 |
| sort-last-login | 58.9 | 135.3 | 132.3 | 169.4 | 225 | 249.6 | 0 | 0 | 39.7 | 92.6 | 99% | 133.2 | 2.2 |
| keyset-first | 1265.2 | 6.3 | 6 | 9.3 | 11.7 | 13.4 | 0 | 0 | – | 1.4 | 70% | 2 | 4.3 |
| keyset-deep | 1127.7 | 7 | 6.9 | 10.6 | 12.6 | 14.5 | 0 | 0 | – | 1.6 | 70% | 2.3 | 4.7 |

### Search — 1m (concurrency 8, 500 measured requests per scenario, 50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | errors | timeouts | DB COUNT avg | DB page avg | DB share of app | app avg | outside app avg |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| unfiltered | 22.1 | 360.7 | 318.7 | 646.6 | 716 | 835.3 | 0 | 0 | 353.2 | 3.4 | 100% | 358.3 | 2.3 |
| education | 34.1 | 233.8 | 228.4 | 278.9 | 468.4 | 502.4 | 0 | 0 | 225.9 | 3.4 | 100% | 230.2 | 3.6 |
| age-location | 30.2 | 263.2 | 259 | 304.3 | 335.7 | 338.9 | 0 | 0 | 248.5 | 9.2 | 100% | 258.4 | 4.7 |
| deep-page | 11 | 727.3 | 711 | 880 | 970.3 | 1210.2 | 0 | 0 | 227.6 | 495.2 | 100% | 723.6 | 3.7 |
| sort-last-login | 6.2 | 1292 | 1095.9 | 2363.3 | 2465.7 | 2550.3 | 0 | 0 | 332 | 957.4 | 100% | 1290.4 | 1.7 |
| keyset-first | 1243.7 | 6.4 | 6.1 | 9.7 | 13 | 14.3 | 0 | 0 | – | 1.5 | 71% | 2.1 | 4.3 |
| keyset-deep | 1351.5 | 5.9 | 5.7 | 8.6 | 10 | 13.1 | 0 | 0 | – | 1.5 | 68% | 2.2 | 3.7 |

### Search — 10m (concurrency 8, 500 measured requests per scenario, 50 warm-up discarded)

| scenario | req/s | avg ms | p50 | p95 | p99 | max | errors | timeouts | DB COUNT avg | DB page avg | DB share of app | app avg | outside app avg |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| unfiltered | 2.7 | 2945.6 | 2675.1 | 5523.2 | 5720.2 | 6980.5 | 0 | 0 | 2938.5 | 3.5 | 100% | 2943.2 | 2.5 |
| education | 1.5 | 5314.6 | 3458.5 | 10112.2 | 11420.5 | 12375 | 0 | 0 | 5307.8 | 3.7 | 100% | 5312.6 | 2 |
| age-location | 1.2 | 6687.3 | 4587.3 | 12662.3 | 15280.1 | 17637.5 | 0 | 0 | 6666.3 | 16.4 | 100% | 6683.8 | 3.5 |
| deep-page | 1.8 | 4388.6 | 3586 | 7563.8 | 11378.7 | 15315.1 | 0 | 0 | 2898.2 | 1485.1 | 100% | 4384.9 | 3.7 |
| sort-last-login | 0.6 | 13549.3 | 11430.5 | 25814.6 | 29422.6 | 29812.5 | 0 | 11 | 3358.4 | 10186.1 | 100% | 13546.1 | 3.3 |
| keyset-first | 885.9 | 8.9 | 8.3 | 14.1 | 21.8 | 24.6 | 0 | 0 | – | 1.9 | 63% | 3 | 6 |
| keyset-deep | 1052.9 | 7.5 | 7.2 | 11.8 | 13.2 | 17.3 | 0 | 0 | – | 1.7 | 65% | 2.6 | 4.9 |

### Scaling across stages — p95 ms (avg ms)

| scenario | 100k | 1m | 10m |
|---|---|---|---|
| unfiltered | 47.5 (35.5) | 646.6 (360.7) | 5523.2 (2945.6) |
| education | 36.4 (26.8) | 278.9 (233.8) | 10112.2 (5314.6) |
| age-location | 27.7 (18.8) | 304.3 (263.2) | 12662.3 (6687.3) |
| deep-page | 255.7 (189.1) | 880 (727.3) | 7563.8 (4388.6) |
| sort-last-login | 169.4 (135.3) | 2363.3 (1292) | 25814.6 (13549.3) |
| keyset-first | 9.3 (6.3) | 9.7 (6.4) | 14.1 (8.9) |
| keyset-deep | 10.6 (7) | 8.6 (5.9) | 11.8 (7.5) |

### Scaling across stages — req/s

| scenario | 100k | 1m | 10m |
|---|---|---|---|
| unfiltered | 223.4 | 22.1 | 2.7 |
| education | 296.6 | 34.1 | 1.5 |
| age-location | 422.3 | 30.2 | 1.2 |
| deep-page | 42.1 | 11 | 1.8 |
| sort-last-login | 58.9 | 6.2 | 0.6 |
| keyset-first | 1265.2 | 1243.7 | 885.9 |
| keyset-deep | 1127.7 | 1351.5 | 1052.9 |

### Where the database time goes: COUNT vs page query (avg ms, share of DB time)

| stage | scenario | COUNT avg | page avg | COUNT share |
|---|---|---|---|---|
| 100k | unfiltered | 25.6 | 3.4 | 88% |
| 100k | education | 17 | 3.8 | 82% |
| 100k | age-location | 7.1 | 5.7 | 55% |
| 100k | deep-page | 33.3 | 152.8 | 18% |
| 100k | sort-last-login | 39.7 | 92.6 | 30% |
| 1m | unfiltered | 353.2 | 3.4 | 99% |
| 1m | education | 225.9 | 3.4 | 99% |
| 1m | age-location | 248.5 | 9.2 | 96% |
| 1m | deep-page | 227.6 | 495.2 | 31% |
| 1m | sort-last-login | 332 | 957.4 | 26% |
| 10m | unfiltered | 2938.5 | 3.5 | 100% |
| 10m | education | 5307.8 | 3.7 | 100% |
| 10m | age-location | 6666.3 | 16.4 | 100% |
| 10m | deep-page | 2898.2 | 1485.1 | 66% |
| 10m | sort-last-login | 3358.4 | 10186.1 | 25% |

### OFFSET vs keyset pagination

| stage | position | OFFSET avg | OFFSET p95 | OFFSET req/s | OFFSET DB ms | keyset avg | keyset p95 | keyset req/s | keyset DB ms | p95 ratio |
|---|---|---|---|---|---|---|---|---|---|---|
| 100k | first page | 35.5 | 47.5 | 223.4 | 29 | 6.3 | 9.3 | 1265.2 | 1.4 | 5× |
| 100k | depth of page 5000 | 189.1 | 255.7 | 42.1 | 186.1 | 7 | 10.6 | 1127.7 | 1.6 | 24× |
| 1m | first page | 360.7 | 646.6 | 22.1 | 356.6 | 6.4 | 9.7 | 1243.7 | 1.5 | 67× |
| 1m | depth of page 5000 | 727.3 | 880 | 11 | 722.8 | 5.9 | 8.6 | 1351.5 | 1.5 | 102× |
| 10m | first page | 2945.6 | 5523.2 | 2.7 | 2942 | 8.9 | 14.1 | 885.9 | 1.9 | 392× |
| 10m | depth of page 5000 | 4388.6 | 7563.8 | 1.8 | 4383.3 | 7.5 | 11.8 | 1052.9 | 1.7 | 641× |

### Search while inserting vs idle baseline (same scenarios and load, run back to back)

| stage | scenario | avg ms | Δ | p95 ms | Δ | req/s | Δ | errors+timeouts | inserted meanwhile |
|---|---|---|---|---|---|---|---|---|---|
| 100k | unfiltered | 32 → 34.9 | +9% | 42.8 → 49.8 | +16% | 248.3 → 227.8 | -8% | 0 | 18,000 rows, 1565 rows/s |
| 100k | education | 22.7 → 23.1 | +2% | 30.7 → 31.1 | +1% | 350.8 → 344.1 | -2% | 0 | 18,000 rows, 1565 rows/s |
| 100k | age-location | 15.6 → 14.8 | -5% | 25.2 → 20.1 | -20% | 507.7 → 539.4 | +6% | 0 | 18,000 rows, 1565 rows/s |
| 1m | unfiltered | 324 → 359.2 | +11% | 551.1 → 646.4 | +17% | 24.6 → 22.2 | -10% | 0 | 89,000 rows, 1284 rows/s |
| 1m | education | 231.4 → 261.8 | +13% | 265.9 → 310.2 | +17% | 34.5 → 30.4 | -12% | 0 | 89,000 rows, 1284 rows/s |
| 1m | age-location | 256.2 → 293.1 | +14% | 269.8 → 308.8 | +14% | 31.1 → 27.2 | -13% | 0 | 89,000 rows, 1284 rows/s |
| 10m | unfiltered | 3162.6 → 3660.9 | +16% | 5900.8 → 7164.1 | +21% | 2.5 → 2.2 | -12% | 0 | 1,241,000 rows, 947 rows/s |
| 10m | education | 5907.6 → 6301.1 | +7% | 11234.6 → 12290.2 | +9% | 1.4 → 1.3 | -7% | 0 | 1,241,000 rows, 947 rows/s |
| 10m | age-location | 7669.7 → 8975.6 | +17% | 14624.6 → 17288.9 | +18% | 1 → 0.9 | -10% | 0 | 1,241,000 rows, 947 rows/s |

### Last-login index — sortBy=lastLoginAt desc, without → with the index (same session; concurrency 8, 500 measured requests, 50 warm-up)

| stage | avg ms | p95 ms | req/s | timeouts | DB page avg | DB COUNT avg | p95 speed-up | original Task 13 run: avg / p95 / req/s |
|---|---|---|---|---|---|---|---|---|
| 100k | 141.7 → **45.8** | 176.2 → **71.8** | 56.2 → **173.9** | 0 → 0 | 96.3 → **4.7** | 40.5 → 33.1 | 2.5× | 135.3 / 169.4 / 58.9 |
| 1m | 1459.9 → **340.8** | 2974.6 → **612** | 5.5 → **23.4** | 0 → 0 | 1075.4 → **3.2** | 380.4 → 333.5 | 4.9× | 1292 / 2363.3 / 6.2 |
| 10m | 11471.1 → **2949.4** | 21790.3 → **5851.7** | 0.7 → **2.7** | 0 → 0 | 8673.3 → **3.4** | 2793.9 → 2942 | 3.7× | 13549.3 / 25814.6 / 0.6 |

### Last-login index — what it costs writes

| stage | in-DB insert rows/s, median of 3 (100k rows, rolled back) | Δ | rounds s (without / with) | batched insert rows/s (50 × 1,000 via psql) | Δ | CREATE INDEX on the loaded table s | index size | its share of the deferred rebuild |
|---|---|---|---|---|---|---|---|---|
| 100k | 42,105 → **39,729** | -6% | 2.64, 2.249, 2.375 / 2.627, 2.517, 2.358 | 10,706 → 10,917 | +2% | 0.12 | 2384 kB | 0.16 s of 1.88 s |
| 1m | 34,831 → **30,238** | -13% | 2.992, 2.871, 2.542 / 3.272, 3.838, 3.307 | 7,961 → 9,596 | +21% | 1.00 | 23 MB | 0.84 s of 11.73 s |
| 10m | 6,731 → **5,309** | -21% | 31.625, 13.553, 14.856 / 19.592, 18.834, 17.945 | 4,424 → 2,200 | -50% | 11.90 | 231 MB | 10.19 s of 83.95 s |

### Attempt 1 (index also keyed on id, replaced) — sortBy=lastLoginAt desc, without → with the index (same session; concurrency 8, 500 measured requests, 50 warm-up)

| stage | avg ms | p95 ms | req/s | timeouts | DB page avg | DB COUNT avg | p95 speed-up | original Task 13 run: avg / p95 / req/s |
|---|---|---|---|---|---|---|---|---|
| 100k | 169.7 → **46.8** | 235.5 → **62.8** | 47 → **170** | 0 → 0 | 113.7 → **4.5** | 49.7 → 34.2 | 3.8× | 135.3 / 169.4 / 58.9 |
| 1m | 1389.7 → **315.2** | 2517.3 → **520.6** | 5.7 → **25.3** | 0 → 0 | 1033.2 → **3.5** | 352.9 → 307.5 | 4.8× | 1292 / 2363.3 / 6.2 |
| 10m | 12918.8 → **4511** | 24939.6 → **6980.2** | 0.6 → **1.8** | 0 → 0 | 9790.2 → **3.3** | 3124.5 → 4503.2 | 3.6× | 13549.3 / 25814.6 / 0.6 |

### Attempt 1 (index also keyed on id, replaced) — what it costs writes

| stage | in-DB insert rows/s, median of 3 (100k rows, rolled back) | Δ | rounds s (without / with) | batched insert rows/s (50 × 1,000 via psql) | Δ | CREATE INDEX on the loaded table s | index size | its share of the deferred rebuild |
|---|---|---|---|---|---|---|---|---|
| 100k | – | – | – | 9,960 → 9,057 | -9% | 0.20 | 3984 kB | 0.15 s of 1.67 s |
| 1m | – | – | – | 9,140 → 9,689 | +6% | 1.30 | 39 MB | 1.18 s of 8.96 s |
| 10m | 5,079 → **3,656** | -28% | 33.975, 17.551, 19.686 / 18.004, 29.33, 27.352 | 4,022 → 1,937 | -52% | 17.78 | 387 MB | 12.55 s of 84.49 s |

