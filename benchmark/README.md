# Benchmark (Task 13)

Everything for the scalability benchmark lives here. Results, plans and
analysis: [RESULTS.md](RESULTS.md).

| Path | What |
|---|---|
| `data/setup-bench-db.sh` | creates `candidate_search_bench`, applies the EF migrations, loads `seed/seed.sql` |
| `data/generate-stage.sql` | one `INSERT … SELECT FROM generate_series` per stage; deterministic, hash-derived data |
| `data/load-stage.sh N` | grows the data set to N generated rows, with indexes dropped, rebuilt (each timed) and VACUUM (ANALYZE); `BENCH_RESULTS` redirects load-times.csv |
| `data/compare-indexed-load.sh N` | the same rows inserted into the fully indexed table, rolled back (for comparison) |
| `harness/api.sh start\|stop` | runs the API as benchmarked: `dotnet run -c Release`, Production, log level Warning, Server-Timing on |
| `harness/bench.mjs` | the load generator (Node, no dependencies): warm-up discarded, N requests at concurrency C, avg/p50/p95/p99/req/s/errors/timeouts plus server-side DB time |
| `harness/scenarios.mjs` | the search scenarios |
| `harness/run-search.sh STAGE` | every scenario → `results/STAGE/search-idle.{json,md}` |
| `harness/run-concurrent.sh STAGE` | idle baseline, then the same load while `insert-load.sh` inserts into the indexed table |
| `harness/insert-load.sh` | continuous batch inserts until stopped (rows removed afterwards) |
| `harness/scenario-env.sh` | computes the keyset cursor at page-5000 depth for the `keyset-deep` scenario |
| `analysis/explain.sql`, `explain.sh STAGE` | `EXPLAIN (ANALYZE, BUFFERS)` of every scenario's SQL → `results/STAGE/explain.txt` |
| `analysis/capture-sql.sh` | logs the SQL EF Core really generates → `results/ef-generated-sql.txt` |
| `analysis/environment.sh` | hardware, versions and PostgreSQL settings → `results/environment.txt` |
| `analysis/summarize.mjs`, `render-results.mjs` | build every table from the raw results; render `RESULTS.md` from `RESULTS.template.md` |
| `run-all.sh` | the whole benchmark from scratch: 100k → 1M → 10M (≈ 2 h) |
| `run-last-login-index.sh` | RESULTS.md §6: the `sort-last-login` scenario without → with `ix_candidates_tenant_last_login_sort`, at each stage in one session (≈ 45 min) |
| `analysis/explain-last-login.sql` | the sort scenario's COUNT and page query, for §6's plans |
| `analysis/insert-cost.sh out.json` | write cost of the current index set: 50 × 1,000-row batches via psql, then removed |
| `analysis/insert-cost-bulk.sh INDEX out.json` | write cost of ONE index, inside the database: 100k-row INSERT with/without it (DROP INDEX in a rolled-back transaction), 3 alternating rounds |

**Server-side timing.** With `Diagnostics:ServerTiming=true`, which only
`api.sh` sets, the search endpoint returns a W3C `Server-Timing` header:

- `db-count`: time spent awaiting the COUNT query (EF + Npgsql + PostgreSQL);
- `db-page`: time spent awaiting the page query;
- `app`: server time up to the start of the response.

The harness records all three per request, so end-to-end latency splits
into database time, app time, and Kestrel / transport / client time.

The benchmark uses its **own database** (`candidate_search_bench`), so
millions of rows never reach the dev/e2e database (`candidate_search`).

```bash
benchmark/data/setup-bench-db.sh --recreate   # empty bench DB + migrations + fixtures
benchmark/data/load-stage.sh 100000
benchmark/data/compare-indexed-load.sh 1000000 && benchmark/data/load-stage.sh 1000000
benchmark/data/load-stage.sh 10000000
```

Connection: the standard `PGHOST` / `PGPORT` / `PGUSER` / `PGPASSWORD`
variables, defaulting to `localhost` / `5432` / `postgres` / `postgres`.
`BENCH_DB` overrides the database name.
