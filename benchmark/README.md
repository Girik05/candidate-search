# Benchmark (Task 13)

Everything for the scalability benchmark lives here. Results, plans and
analysis: [RESULTS.md](RESULTS.md).

| Path | What |
|---|---|
| `data/setup-bench-db.sh` | creates `candidate_search_bench`, applies the EF migrations, loads `seed/seed.sql` |
| `data/generate-stage.sql` | one `INSERT … SELECT FROM generate_series` per stage; deterministic, hash-derived data |
| `data/load-stage.sh N` | grows the data set to N generated rows, with indexes dropped, rebuilt (each timed) and ANALYZE |
| `data/compare-indexed-load.sh N` | the same rows inserted into the fully indexed table, rolled back (for comparison) |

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
