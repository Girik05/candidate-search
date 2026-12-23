# Task 13 — Scalability benchmark: results and analysis

**10,000,000 rows were reached** (10,000,016 candidates, 3.2 GB database).
Everything below was measured in one clean run, `benchmark/run-all.sh`,
on 2026-12-22. It started from an empty database, then 100k → 1M → 10M.
The tables in sections 1–4 are generated from the raw files in
`benchmark/results/` (`analysis/summarize.mjs`, rendered by
`analysis/render-results.mjs`); none is typed by hand. Figures in the prose
and in the plan table are quoted from those files and from
`results/<stage>/explain.txt`.

**One change was implemented afterwards and re-measured (§6, 2026-12-23):** an
index for `sortBy=lastLoginAt desc`. Every query plan behind this report is
reproduced verbatim in the [Appendix](#appendix-every-query-plan), so the
report stands without the benchmark database. That database has since been dropped.

## Headline

| at 10M rows, concurrency 8 | avg | p95 | req/s | where the time goes |
|---|---|---|---|---|
| unfiltered page 1 | 2.95 s | 5.52 s | 2.7 | **COUNT(\*) = 99.9%** of DB time |
| education IN (3 values) | 5.31 s | 10.1 s | 1.5 | COUNT = 99.9% |
| age 25–35 + location | 6.69 s | 12.7 s | 1.2 | COUNT = 99.8% |
| deep page 5000 (OFFSET 99,980) | 4.39 s | 7.56 s | 1.8 | COUNT 2.9 s + **OFFSET walk 1.49 s** |
| sortBy=lastLoginAt desc | 13.5 s | 25.8 s | 0.6 | top-N sort of the whole tenant; **11/500 timed out (30 s)** |
| ↳ **same, with the §6 index** (re-run) | **2.95 s** | **5.85 s** | **2.7** | page query 8,673 → 3.4 ms; only the COUNT is left; 0 timeouts |
| **keyset, first page** | **8.9 ms** | **14.1 ms** | **886** | 1.9 ms DB, no COUNT |
| **keyset, depth of page 5000** | **7.5 ms** | **11.8 ms** | **1,053** | 1.7 ms DB, no OFFSET |

- **Confirmed: COUNT(\*) dominates.** From 1M rows up it is 99–100% of
  the database time for every page-1 query. It grows linearly with the
  data: the unfiltered average goes 35.5 ms → 361 ms → 2.95 s across
  100k / 1M / 10M.
- **Confirmed: OFFSET degrades.** Page 5000's page query costs
  153 ms → 495 ms → 1,485 ms. Keyset at the same depth costs 1.5–1.9 ms
  at every size. At 10M, p95 is **641× lower** with keyset.
- **The functional index is used.** `lower(location) = lower(@l)` is
  served by `ix_candidates_tenant_location_lower` at every stage. The
  plain `(tenant_id, last_login_at)` index is **not** usable for the
  NULLS-LAST ordering, and that is the worst scenario.
- **Fixed afterwards and re-measured (§6):** an expression index matching
  that ordering cuts the sort's p95 at 10M **3.7×** (21.8 s → 5.85 s, same
  session), for **−21% insert throughput** at 10M (−13% at 1M, −6% at 100k).
- **Everything slow is bounded by PostgreSQL, not Kestrel.** For every
  slow scenario, server time is ≥ 99.5% database time, and time outside
  the app is 2–5 ms. Only keyset's latency is dominated by the
  HTTP/client path.

- **At 1M and 10M, searching while inserting costs +7% to +17% average latency, with
  zero errors or timeouts.** At 10M, throughput drops 7–12% while 1.24M
  rows go in at 947 rows/s. Read with the caveats in §3: the table grows
  12.4% during that run, and identical runs drift by about 7%.
- **Bulk loading with indexes deferred is 2.0× faster overall** at 1M
  (12.1 s against 24.6 s for identical rows), and 4.9× faster in the insert
  phase. The whole 10M stage, 9M inserts plus 7 index builds plus VACUUM
  ANALYZE, takes **2 min 6 s**.

## Test environment

| | |
|---|---|
| CPU | Intel Core i5-8350U @ 1.70 GHz: **4 cores / 8 threads, a laptop (U-series) part** |
| RAM | 15.8 GB host; **7.7 GiB visible to WSL** (default 50%, no `.wslconfig`) |
| Storage | 477 GB SATA SSD (Micron MTFDDAV512TBN); the WSL ext4 disk is a VHDX on `C:` (45 GB free at start) |
| OS | Windows 11 Pro + **WSL 2.7.10**, Ubuntu 26.04 LTS, kernel 6.18.33.2-microsoft-standard-WSL2 |
| PostgreSQL | 17.12 (PGDG), on the same machine |
| .NET | SDK 10.0.116; API run with **`dotnet run -c Release`**, `ASPNETCORE_ENVIRONMENT=Production` |
| Load generator | Node v26.15.1 (`harness/bench.mjs`), on the same machine |

**The load generator, the API and PostgreSQL all share these 4 cores.**
That is the single biggest caveat on every number here; see
[Limitations](#limitations).

### PostgreSQL settings: as found, nothing tuned

`shared_buffers` 128 MB · `work_mem` 4 MB · `maintenance_work_mem` 64 MB ·
`effective_cache_size` 4 GB · `max_connections` 100 ·
`max_parallel_workers_per_gather` 2 · `max_parallel_workers` 8 ·
`random_page_cost` 4 · `jit` on · `synchronous_commit` on ·
`max_wal_size` 1 GB · `autovacuum` on.

These are the PGDG package defaults. **No setting was changed for any
measurement**, server-wide or per session. Npgsql's connection pool is
also at its defaults (max 100). The settings that matter most for the
results below are `work_mem` 4 MB, which governs whether bitmap scans go
lossy (see the 10M plans), and `max_parallel_workers_per_gather` 2.

## Method: the five things that decide whether these numbers mean anything

1. **Release build.** `harness/api.sh` runs `dotnet run -c Release
   --no-launch-profile`. The process list during the runs shows
   `bin/Release/net10.0/CandidateSearch.Api`.
2. **Logging at Warning; sensitive-data logging off.** The settings are
   `Logging__LogLevel__Default=Warning` and
   `Database__EnableSensitiveDataLogging=false`. That flag is also
   Development-only, and these runs use Production. The API's console log
   was **0 lines** after a full scenario run: no per-request or SQL logging.
3. **Fresh planner statistics after every bulk load.** `load-stage.sh` ends
   with **`VACUUM (ANALYZE)`**, not just `ANALYZE`. Right after a bulk load
   autovacuum is due, and it would fire in the middle of a measurement. It
   sets the visibility map, which flips COUNT between heap scans and
   index-only scans. Vacuuming up front makes every measurement start from
   the same settled state. The concurrent-insert runs also delete their
   rows and `VACUUM ANALYZE` afterwards.
4. **Warm-up discarded.** Before each scenario's 500 measured requests, the
   harness sends 50 identical requests and throws their timings away.
   `explain.sh` runs every statement once before the `EXPLAIN ANALYZE` it
   keeps.
5. **Disk checked.** C: had 45 GB free at the start and 41 GB after the 10M
   load. The 10M database is 3.2 GB: a 1.7 GB table plus 1.5 GB of indexes.

**Load shape.** Each scenario runs 500 measured requests from 8 concurrent
workers, after 50 discarded warm-up requests, with a 30 s timeout. Each
scenario gets a fresh login. The p95 values therefore rest on 500 samples
per cell.

**Database time vs end-to-end.** The API, with `Diagnostics:ServerTiming=true`
(set only by `api.sh`; off by default), returns a W3C `Server-Timing`
header:

- `db-count`: time awaiting the COUNT;
- `db-page`: time awaiting the page query;
- `app`: server time up to the response start.

The harness records all three per request. "DB" here means time awaiting
EF Core + Npgsql + PostgreSQL. Pure PostgreSQL execution time comes from
the EXPLAIN ANALYZE plans. Comparing the two, single-query execution
against time under load, is one of the findings.

**The SQL explained is the SQL the API sends.** `analysis/capture-sql.sh`
logs EF Core's generated statements (`results/ef-generated-sql.txt`), and
`analysis/explain.sql` is those statements with the parameter values
written in. Npgsql sends unprepared parameterised statements, so
PostgreSQL plans each with the real values, the same custom plan the
literals produce.

## Reproduce, start to finish

Prerequisites are in the root README §1: .NET 10, PostgreSQL 17, Node 26,
and `dotnet tool restore`. Then:

```bash
cd ~/projects/candidate-search
benchmark/run-all.sh                      # ≈ 2 h on the machine above; writes benchmark/results/
node benchmark/analysis/summarize.mjs     # the tables in this file
```

Or step by step:

```bash
benchmark/analysis/environment.sh > benchmark/results/environment.txt
benchmark/data/setup-bench-db.sh --recreate          # candidate_search_bench: migrations + seed fixtures
benchmark/data/load-stage.sh 100000                  # load (timed), rebuild indexes (timed), VACUUM ANALYZE
benchmark/harness/api.sh start                       # dotnet run -c Release, Production, log level Warning
benchmark/harness/run-search.sh 100k                 # 7 scenarios -> results/100k/search-idle.{json,md}
benchmark/harness/run-concurrent.sh 100k             # idle baseline vs the same load while inserting
benchmark/harness/api.sh stop
benchmark/analysis/explain.sh 100k                   # results/100k/explain.txt
benchmark/data/compare-indexed-load.sh 1000000       # indexed-insert comparison (rolled back)
benchmark/data/load-stage.sh 1000000                 # ...then repeat api/run-search/run-concurrent/explain
benchmark/data/load-stage.sh 10000000                # ...and again
benchmark/analysis/capture-sql.sh                    # results/ef-generated-sql.txt
```

The §6 before/after has its own script. It recreates the database and runs
100k → 1M → 10M, in about 45 min:

```bash
benchmark/run-last-login-index.sh                    # -> benchmark/results/last-login-index/
node benchmark/analysis/render-results.mjs           # re-render this file
```

The benchmark uses its own database, `candidate_search_bench`, so the
dev/e2e database is never touched. The data is deterministic: values are
hashed from the row number, so a rerun regenerates identical rows.

## 1. Data generation

<!-- table: Data load -->

- **10M:** 9M rows inserted in 49.5 s (182k rows/s). All 7 secondary
  indexes rebuilt in 72.5 s; the slowest were `ix_candidates_tenant_created_at`
  (12.9 s) and the unique `ux_candidates_tenant_email` (12.3 s). Then
  `VACUUM (ANALYZE)` in 3.8 s. Generator throughput stays at 164–182k rows/s
  from 100k to 10M: loading an unindexed table does not slow down as it grows.
- **Indexed vs deferred, on identical rows** (1M stage, 900k rows): inserting
  into the table with all 8 indexes takes **24.64 s (36.5k rows/s)**. Dropping
  the 7 secondary indexes, inserting (5.07 s) and rebuilding them (7.00 s)
  takes **12.07 s**: 2.0× faster overall and 4.9× faster in the insert phase.
  The indexed run was inside a transaction that was rolled back (and then
  vacuumed), so both runs inserted the same rows into the same table.
- **Inserting into the indexed table while searching** achieved 1,565 /
  1,284 / 947 rows/s at 100k / 1M / 10M. The target was about 2,000 (1,000
  rows every 0.5 s). Index maintenance on 8 indexes, and competing with the
  search load for CPU, is why the rate falls as the table grows.

## 2. Search benchmark

**How to read these tables.**

- **DB COUNT / DB page:** the time spent awaiting each statement (Server-Timing).
- **DB share of app:** their sum divided by the server's own time.
- **outside app:** end-to-end minus server time, i.e. Kestrel, transport
  and the load generator.

All values are in milliseconds, computed over successful requests.

<!-- table: Search — -->

<!-- table: Scaling across stages -->

Across all 10,500 measured idle requests there were **0 errors**. **11
timeouts** (30 s) all came from `sort-last-login` at 10M. Its latency
statistics exclude those 11 requests, so its p95/p99 understate the real
tail.

## 3. Search while inserting

`run-concurrent.sh` runs the three filter scenarios twice, back to back,
with the same load:

1. **idle**;
2. **while `insert-load.sh` inserts a batch of 1,000 rows every 0.5 s** into
   the fully indexed table. Inserts start 5 s before the first measured
   request and stop after the last.

Afterwards the inserted rows are deleted and the table is VACUUM ANALYZEd.

<!-- table: Search while inserting -->

- **1M:** +11% to +14% average latency, +14% to +17% p95, −10% to −13%
  throughput, while 89,000 rows went in. Zero errors.
- **10M:** +7% to +17% average latency, +9% to +21% p95, −7% to −12%
  throughput, while **1,241,000 rows** went in. Zero errors, zero timeouts.
- **No blocking.** Under MVCC, inserts don't block these reads. The cost is
  CPU and I/O for index maintenance on the same 4 cores, plus more rows to
  count.

How far to trust these deltas:

- **The table grows during the 10M run, by 12.4%** (1.24M rows, about 75%
  of them in the searched tenant). The COUNT these scenarios are dominated
  by grows by roughly the same factor, so a large part of the 10M slowdown
  is "more rows", not contention.
- **Identical runs drift by about 7%.** `unfiltered` at 10M measured
  2,946 ms in the main run and 3,163 ms in the idle baseline a few minutes
  later. Differences under about 10% are not significant.
- **The 100k run is too short to mean anything.** It lasted 11.5 s, and its
  mixed signs (−5% to +9%) are noise.

## 4. Analysis

<!-- table: Where the database time goes -->

### Query plans: which indexes are used

Full plans, `EXPLAIN (ANALYZE, BUFFERS, SETTINGS)`, for every scenario at
every stage are in [`results/100k/explain.txt`](results/100k/explain.txt),
[`results/1m/explain.txt`](results/1m/explain.txt) and
[`results/10m/explain.txt`](results/10m/explain.txt). Summary, with warm
single-query execution time:

| statement | 100k | 1M | 10M |
|---|---|---|---|
| unfiltered COUNT | Seq Scan — 15.0 ms | Parallel Seq Scan — 96.7 ms | Parallel Seq Scan — **786 ms** |
| unfiltered page | Index Scan Backward `ix_…_created_at` — 0.10 ms | same — 0.11 ms | same — 0.08 ms |
| education COUNT | Bitmap Index Scan `ix_…_education` — 7.7 ms | Parallel Bitmap Heap via `ix_…_education` — 73.7 ms | **Parallel Seq Scan** (index abandoned) — 970 ms |
| education page | Index Scan Backward `ix_…_created_at` — 0.10 ms | same — 0.24 ms | same — 0.55 ms |
| age+location COUNT | Bitmap Index Scan **`ix_…_location_lower`** — 2.1 ms | same — 78.3 ms | same, **lossy bitmap** — 1,307 ms |
| age+location page | Index Scan Backward `ix_…_created_at` + filter — 0.94 ms | same — 2.5 ms | same — 6.6 ms |
| deep page (OFFSET 99,980) | Seq Scan + sort — 63.2 ms (past the end: 75k rows) | Index Scan Backward `ix_…_created_at`, **100,001 rows read** — 185 ms | same — 367 ms |
| sortBy=lastLoginAt page | Parallel Seq Scan + top-N heapsort — 21.8 ms | same — 202 ms | same — **1,825 ms** |
| keyset first page | Index Scan Backward `ix_…_created_at` — 0.07 ms | same — 0.19 ms | same — 0.39 ms |
| keyset at page-5000 depth | Index Scan Backward, `Index Cond: created_at <= cursor` — 0.03 ms | same — 0.11 ms | same — **0.09 ms** |

**Indexes from AppDbContext and the migration:**

- **`ix_candidates_tenant_created_at` does almost all the work.** It serves
  every default-sort page query, the OFFSET walk, and both keyset queries.
- **`ix_candidates_tenant_location_lower` is used at every stage.**
  `lower(location) = lower(@l)` matches the expression index exactly.
- **`ix_candidates_tenant_education` is used at 100k and 1M, and abandoned
  at 10M.** There, the three values match about 32% of the tenant, and the
  planner correctly prefers a parallel seq scan.
- **`ix_candidates_tenant_dob` is never chosen.** Age 25–35 is about 23% of
  rows; the location filter is far more selective.
- **`ix_candidates_tenant_last_login_at` is never used.** `ORDER BY
  last_login_at IS NULL, last_login_at DESC` cannot be satisfied by a plain
  `(tenant_id, last_login_at)` index (Finding 3). §6 adds the index that can.
- **`ix_candidates_tenant_location` (the plain one) is never used.** Search
  has used `lower(location)` since the case-insensitive change. It is pure
  write overhead: one of the 8 indexes every insert in §3 maintains.
- **`ux_candidates_tenant_email`** serves login and uniqueness only.
- **Sequential scans:** the unfiltered COUNT (all stages), the education
  COUNT (10M), the lastLoginAt sort (all stages), and the deep page at
  100k (past the end of the data).

### Finding 1 — COUNT(\*) dominates page-1 queries: confirmed

At 1M and 10M, COUNT is **96–100%** of database time for `unfiltered`,
`education` and `age-location`. The page query alongside it costs 3–16 ms.

- **Why:** the unfiltered COUNT has to visit all 7.5M rows of the tenant
  (75% of the table). No index makes that cheaper than a parallel seq scan:
  even an index-only scan reads 7.5M entries.
- **How it scales:** the unfiltered average goes 35.5 ms → 361 ms →
  2,946 ms, and throughput 223 → 22 → 2.7 req/s. That is linear in rows, as
  an O(N) operation should be.
- **What would fix it** (not implemented): see §7.

### Finding 2 — OFFSET degrades with depth: confirmed

Page 5000 makes PostgreSQL produce and discard 99,980 rows:
`Index Scan Backward … rows=100001` in every plan from 1M up.

- **Its page query costs** 153 ms → 495 ms → 1,485 ms under load. At 10M it
  costs 3× the 1M time *at the same depth*, because those 100k index
  entries now point into a 1.7 GB heap with less locality.
- **Keyset at the same depth** jumps straight there with
  `Index Cond: created_at <= cursor` and reads 22 rows.

<!-- table: OFFSET vs keyset -->

### Finding 3 — sortBy=lastLoginAt is the worst scenario at every size

The NULLS-LAST ordering (`ORDER BY last_login_at IS NULL, last_login_at DESC, id`)
was chosen in Task 10 so that never-logged-in candidates don't fill the
first page.

- **No index can supply that order**, so every request reads the whole
  tenant and top-N-sorts it: 7.5M rows, 1,825 ms alone at 10M.
- **Under load at 10M:** 13.5 s average, p95 25.8 s, **11 timeouts**.
- **The fix**, an expression index matching the ORDER BY, was implemented
  and measured afterwards (§6). With it, this scenario costs what
  `unfiltered` costs.

### Finding 4 — at 10M, selective filters count *slower* than no filter

`age-location` (about 1.2% of the tenant matches: 86k of 7.5M rows) averages 6.7 s against 2.9 s for
`unfiltered`. The plan shows why.

- The bitmap built from `ix_…_location_lower` (367k matching rows) does not
  fit in `work_mem` = 4 MB, so it goes **lossy**.
- That gives `Heap Blocks: exact=16190 lossy=45103` and
  `Rows Removed by Index Recheck: 1,923,213` per worker.
- Lossy pages are rechecked row by row, so a 1.2% filter ends up scanning
  most of the heap with extra work per row.
- Raising `work_mem` would very likely fix it. It was **not** tuned; see §7.

### Finding 5 — bounded by PostgreSQL, and CPU-saturated under load

Kestrel is not the bottleneck.

- **Slow scenarios:** server time is ≥ 99.5% database time, and
  end-to-end minus server time is 2–5 ms.
- **The divergence is between a query alone and the same query under
  load**, at 10M:

| statement | alone (EXPLAIN ANALYZE) | under load (Server-Timing avg) | ratio |
|---|---|---|---|
| unfiltered COUNT | 786 ms | 2,939 ms | 3.7× |
| education COUNT | 970 ms | 5,308 ms | 5.5× |
| age+location COUNT | 1,307 ms | 6,666 ms | 5.1× |
| deep page (OFFSET walk) | 367 ms | 1,485 ms | 4.0× |
| lastLoginAt page | 1,825 ms | 10,186 ms | 5.6× |

Each COUNT is a parallel plan with 3 processes. Eight concurrent requests
mean about 24 busy Postgres processes on 8 hardware threads, plus the API
and the load generator. Checking it with `unfiltered` at 10M: 2.7 req/s ×
786 ms × 3 processes ≈ 6.4 CPU-seconds per second, i.e. the machine is full.

**This is a CPU-bound measurement.** The ratios between scenarios and
between OFFSET and keyset are the transferable result. The absolute
latencies are this laptop's.

**Keyset is the opposite case.** Server time is 2–3 ms, of which 1.4–1.9 ms
is database, while 4–6 ms is spent outside the app. Its ~1,000 req/s is
limited by the HTTP stack and the Node load generator sharing the CPU, not
by PostgreSQL.

## 5. Keyset pagination: the alternative endpoint

Added because of Findings 1 and 2, **alongside** the existing OFFSET search,
which is unchanged. The brief's response shape needs
`page / pageSize / totalCount`, and keyset pagination cannot provide
`totalCount` cheaply.

```
GET /api/candidates/search/keyset?<same filters>&pageSize=20[&after=<nextCursor>]
-> { "pageSize": 20, "items": [ ... ], "nextCursor": "djE6NjM5MDA4..." | null }
```

- **One SQL statement, no COUNT, no OFFSET.** EF Core emits
  `WHERE … AND (c.created_at, c.id) < (@afterCreatedAt, @afterId)
  ORDER BY c.created_at DESC, c.id DESC LIMIT 21`
  (Npgsql's row-value comparison, `EF.Functions.LessThan` on tuples).
- **Same filters and validation as the OFFSET endpoint**, through a shared
  `CandidateFilterQuery` base class.
- **The cursor is opaque:** base64url of `v1:<created_at ticks>:<id>`. A bad
  cursor is a 400.
- **Verified:** five keyset pages equal SQL's `ORDER BY created_at DESC,
  id DESC LIMIT 100`, with no gaps or duplicates.
- **Trade-offs:** no total count, no jump-to-page, and only the default
  sort. In return, pages are stable when new rows arrive, which they are
  not with OFFSET.

## 6. Implemented afterwards: an index for the last-login sort, re-measured

```sql
-- migration 20261223171948_LastLoginSortIndex
CREATE INDEX ix_candidates_tenant_last_login_sort
    ON candidates (tenant_id, (last_login_at IS NULL), last_login_at DESC);
```

**How it was measured.** `benchmark/run-last-login-index.sh` ran on
2026-12-23, again from an empty database, 100k → 1M → 10M, on the same machine
with the same untuned settings.

- **Only the `sort-last-login` scenario was re-run**, with the same load as
  above: 8 concurrent, 500 measured requests, 50 warm-up.
- **At each stage it ran twice in one session**, first without the index,
  then with it. So the day-to-day drift between this run and the original one
  does not enter the comparison.
- **The original run's numbers** are in the last column of the table, as a
  cross-check.

### Why this recommendation, and not the other two

- **The index changes no behaviour:** same rows, same order, same API. It is
  code in the repository, an EF migration with a `Down`, so it is reviewed,
  shipped and rolled back like code. It can also be measured cleanly,
  before and after, on identical data.
- **`work_mem` is server configuration, not application code.** The right
  value depends on the production host's RAM and connection count. It is
  allotted per sort or hash node, per process, so 100 connections times
  parallel workers multiply it. A value tuned on this laptop, which shares
  7.7 GiB with the load generator, would not transfer. The brief also asked
  for the settings to be reported as found.
- **Capped or estimated counts change the API contract.** `totalCount` would
  become approximate, or "10,000+". That changes the frontend's pagination:
  the page count and the last-page button. That is a product decision to agree
  with the owner of the brief, not a performance tweak to slip in.

Both remain recommendations (§7).

### Getting the definition right: two details, both checked with EXPLAIN

EF Core generates `ORDER BY c.last_login_at IS NULL, c.last_login_at DESC, c.id`.

1. **The `IS NULL` expression must be in the index.** A plain
   `(tenant_id, last_login_at DESC NULLS LAST, id)` index puts rows in the
   same order. But PostgreSQL does not recognise it as satisfying the
   `IS NULL` sort key. With that index in place, the page query is still a
   Parallel Seq Scan plus a top-N sort: 1,908 ms at 10M. This is the `CHECK`
   block of each stage's plans in the Appendix.
2. **`id` must not be in it.** Attempt 1 indexed the exact ORDER BY,
   `(tenant_id, (last_login_at IS NULL), last_login_at DESC, id)`.
   - **It made the sort fast, but it changed the COUNT plan.** That index
     holds both columns of the COUNT's `WHERE tenant_id = 1 AND id <> @caller`.
     So the planner moved the COUNT from a Parallel Seq Scan to a Parallel
     Index Only Scan of the new index. This COUNT is the statement every
     unfiltered search runs.
   - **The index-only scan is slower:** 866 ms against 589 ms, warm, at 10M.
     Under load the sort scenario's COUNT went from 3,125 ms to 4,503 ms
     (+44%), so the scenario only reached 4.5 s average.
   - **The plain NULLS-LAST check index above does the same** (an index-only
     scan, 927 ms).

   Without `id`, the COUNT keeps its seq scan. The tie-break on `id` is then
   an Incremental Sort over the presorted keys, which sorts 20 rows in
   0.13 ms. That is how `ix_candidates_tenant_created_at` already serves the
   default sort. The index is also smaller: 231 MB against 387 MB at 10M.
   Attempt 1's full run is kept, and its tables are at the end of this
   section.

### Search: without → with the index

<!-- table: Last-login index — sortBy -->

- **At 10M, the page query under load drops from 8,673 ms to 3.4 ms.** The
  scenario goes from 11.5 s to 2.95 s average, from 21.8 s to 5.85 s at p95
  (3.7×), and from 0.7 to 2.7 req/s. At 1M, p95 improves 4.9×.
- **Now only the COUNT is left.** With the index this scenario costs what
  `unfiltered` costs: 2,942 ms of COUNT plus 3.4 ms of page, against
  `unfiltered`'s 2,946 ms average, 5,523 ms p95 and 2.7 req/s in the original
  run. The index removed the sort. Only a capped or estimated count would
  remove the rest (Finding 1).
- **The COUNT did not get worse.** Under load it went from 2,794 ms to
  2,942 ms (+5%), which is within the ~7% drift. The plans show the same
  Parallel Seq Scan with and without the index.
- **Timeouts:** the original run had 11 at 10M. This session's run without
  the index had none: it was somewhat faster, 11.5 s average against
  13.5 s. With the index, the slowest request took 7.0 s.

**The 10M page query, single execution, warm** (full plans in the Appendix):

```text
WITHOUT the index — 1,838 ms
 Limit  (actual time=1828.611..1837.752 rows=20 loops=1)
   ->  Gather Merge  (actual time=1825.116..1834.253 rows=20 loops=1)
         ->  Sort  ... Sort Key: ((last_login_at IS NULL)), last_login_at DESC, id
               Sort Method: top-N heapsort
               ->  Parallel Seq Scan on candidates c  (actual time=4.995..807.914 rows=2500392 loops=3)

WITH the index — 0.128 ms
 Limit  (actual time=0.106..0.108 rows=20 loops=1)
   ->  Incremental Sort  (actual time=0.105..0.107 rows=20 loops=1)
         Sort Key: ((last_login_at IS NULL)), last_login_at DESC, id
         Presorted Key: ((last_login_at IS NULL)), last_login_at
         ->  Index Scan using ix_candidates_tenant_last_login_sort on candidates c  (actual time=0.016..0.058 rows=21 loops=1)
               Index Cond: (tenant_id = 1)

COUNT, both times — Parallel Seq Scan on candidates c: 698 ms without, 802 ms with (single runs; the same plan)
```

### What it costs writes

<!-- table: Last-login index — what -->

- **The in-database insert rate drops 6% at 100k, 13% at 1M and 21% at
  10M** (6,731 → 5,309 rows/s, median). This is the INSERT alone: 100k rows
  into the fully indexed table, three alternating rounds, rolled back.
  - Round 1 without the index (31.6 s) is a cold-cache outlier. The median
    ignores it, and rounds 2–3 alone tell the same story: 13.6 and 14.9 s
    without, 18.8 and 17.9 s with.
- **Why so much for one index out of nine:** its key is effectively random,
  since `last_login_at` is spread over years. Each insert therefore lands on
  a random leaf page of a 231 MB b-tree, while `shared_buffers` is 128 MB.
  It is the fourth random-key index, with `created_at`, `date_of_birth` and
  the old `last_login_at`. At 100k and 1M the indexes mostly fit in memory,
  so the cost is small.
- **The batched test agrees on direction only.** It inserts 50 batches of
  1,000 rows through psql, so it includes connection start-up, and the run
  with the index always comes second. It shows −50% at 10M, but swings
  ±20% at 100k and 1M, where the index costs little.
- **Bulk loads:** the index adds 10.2 s to the 84 s deferred index rebuild at
  10M (12%). Building it on the already-loaded 10M table takes 11.9 s.
- **Not taken: a way to win back the write cost.** The plain
  `ix_candidates_tenant_last_login_at` was never used before, and it is not
  used now. Dropping it would recover roughly one random-key index's write
  cost. That is outside this change; it is listed in §7.

**Verdict.** A search screen reads far more than it writes. Trading about 20%
of insert throughput at 10M on this hardware for 3.7× better p95, and no
timeouts, on a user-facing sort is a good trade. If writes dominate, drop the
unused plain index to compensate.

### Attempt 1, kept for comparison: index also keyed on `id` (replaced)

Same script and same load, run before the final definition. Note the
**DB COUNT** column at 10M: 3,125 → 4,503 ms. That is the regression
described above. The script did not yet include the in-database insert test.
That test was run once by hand at 10M after the script, with the same
`insert-cost-bulk.sh`, hence the dashes at 100k and 1M.

<!-- table: Attempt 1 -->

## 7. What would fix the remaining bottlenecks (recommendations, not implemented)

1. **COUNT.** It is now the whole cost of every page-1 query, the
   last-login sort included (§6).
   - **Options:** an estimated total for unfiltered searches
     (`pg_class.reltuples`); a count up to a cap
     (`SELECT count(*) FROM (SELECT 1 … LIMIT 10001) s` → "10,000+");
     or `totalCount` only on page 1, or cached briefly.
   - **Not done because** each one changes what `totalCount` means. That is
     an API-contract and product decision (§6).
2. ~~lastLoginAt sort index~~: **implemented and measured in §6.**
3. **Lossy bitmaps.** Raise `work_mem` (e.g. 16–32 MB, or per role for the
   API) and re-measure Finding 4 before and after.
   - **Not done because** it is host configuration, and a value tuned on
     this laptop would not transfer (§6).
4. **Drop the unused plain indexes:**
   - **`ix_candidates_tenant_location`:** never used since search switched
     to `lower(location)`.
   - **`ix_candidates_tenant_last_login_at`:** never used, now that §6
     provides the sort index.

   Each costs every insert and serves no query. Dropping the second would
   roughly offset §6's write cost.
5. **Keyset for browsing.** Offer the keyset endpoint for "load more" /
   infinite scroll, and cap OFFSET depth (e.g. `page <= 500`) on the paged
   endpoint.
6. **Measure on separate machines.** Run PostgreSQL, the API and the load
   generator on separate hosts before reading anything into the absolute
   numbers.

## Limitations and assumptions

- **One shared, thermally limited CPU.** The load generator, API and
  database all ran on a 4-core laptop CPU (U-series, which throttles under
  sustained load). The numbers are CPU-bound (Finding 5). Treat the ratios
  as the result, not the absolute milliseconds.
- **Memory-resident data.** The 10M database (3.2 GB) fits in the WSL VM's
  7.7 GiB, so after warm-up the "shared read" buffers in the plans are
  OS page-cache hits, not disk reads. A larger-than-RAM data set, or a cold
  cache, would be slower, especially for the bitmap and OFFSET scans.
- **One concurrency level (8), one run per cell.** This is not a saturation
  curve, and there are no repetitions or confidence intervals. Identical
  runs a few minutes apart differed by about 7%.
- **Timeouts are excluded from the latency statistics.** 11
  `sort-last-login` requests at 10M are counted as timeouts, so that
  scenario's p95/p99 understate the true tail.
- **The concurrent-insert test is approximate:**
  - the target insert rate (about 2,000/s) was not reached (947–1,565/s achieved);
  - the table grows 12.4% during the 10M run;
  - the 100k run is too short to be meaningful.
- **"DB time" is not pure PostgreSQL time.** Server-Timing's `db-count` /
  `db-page` are time awaiting EF Core + Npgsql + PostgreSQL, including
  materialisation and the local socket. Pure execution time is in the plans.
- **The data is synthetic.** Distributions are realistic but deterministic.
  Real skew (e.g. one dominant education level) would change plans; see the
  education index being abandoned at 10M.
- **The 100k deep page is past the end** of the tenant's 75k rows. Both
  OFFSET and keyset return an empty page there.
- **Keyset breaks ties with `id DESC`, OFFSET with `id ASC`.** The work is
  the same. The order differs only between rows with identical `created_at`,
  which are rare with second-resolution timestamps over 5 years.
- **§6's before/after is one session per stage, in a fixed order.** The run
  with the index always comes second, so it gets whatever warm-up the first
  left behind. Both runs discard 50 warm-up requests, and the data is
  memory-resident. The 10M speed-up (3.7×) is far beyond the ~7% drift. The
  write-cost figures are noisier, which is why the in-database test
  alternates three rounds and reports the median.
- **The new index serves the descending sort only.** `sortBy=lastLoginAt`
  ascending (`IS NULL, last_login_at, id`) still sorts the whole tenant. It
  was not measured here.

## Files

- `results/environment.txt`: the hardware, versions and settings, as recorded at the start of the run.
- `results/load-times.csv`: every load, including the indexed comparison.
- `results/<stage>/search-idle.{json,md}`: the 7 scenarios. The JSON includes every request's sample.
- `results/<stage>/concurrent-*.{json,md}`: the baseline, the run while inserting, and the insert rate.
- `results/<stage>/explain.txt`: the plans.
- `results/<stage>/*.log`, `load.txt`: the console output of the run.
- `results/ef-generated-sql.txt`: the SQL EF Core generates, as explained.
- `results/SUMMARY.md`: all generated tables.
- `results/last-login-index/`: §6. Per stage it has `sort-without` and
  `sort-with.{json,md}`, `insert-cost-{without,with}.json`,
  `insert-cost-bulk.{json,txt}`, `explain.txt` and `load.txt`. Next to the
  stages are `index-steps.csv`, `load-times.csv` and `environment.txt`.
- `results/last-login-index-attempt1-with-id/`: the replaced first attempt,
  laid out the same way, plus `10m/count-plan.txt` (the COUNT regression) and
  `10m/variant-check.txt` (the final definition, checked first in a
  rolled-back transaction).

## Appendix: every query plan

Verbatim copies of the raw plan files, embedded by `render-results.mjs`, so
this report can be defended without the benchmark database. JIT detail lines
are included as PostgreSQL printed them.

### Environment as recorded

<!-- file: results/environment.txt -->

### The SQL EF Core sends (what the plans below explain)

<!-- file: results/ef-generated-sql.txt -->

### Sections 1–5: every scenario at every stage

<!-- file: results/100k/explain.txt -->

<!-- file: results/1m/explain.txt -->

<!-- file: results/10m/explain.txt -->

### Section 6: the last-login sort, without and with the index

<!-- file: results/last-login-index/100k/explain.txt -->

<!-- file: results/last-login-index/1m/explain.txt -->

<!-- file: results/last-login-index/10m/explain.txt -->

### Section 6, attempt 1 (index also keyed on `id`)

At this point the script explained the page query only. The COUNT plans
were captured by hand at 10M (`count-plan.txt`).

<!-- file: results/last-login-index-attempt1-with-id/100k/explain.txt -->

<!-- file: results/last-login-index-attempt1-with-id/1m/explain.txt -->

<!-- file: results/last-login-index-attempt1-with-id/10m/explain.txt -->

<!-- file: results/last-login-index-attempt1-with-id/10m/count-plan.txt -->

<!-- file: results/last-login-index-attempt1-with-id/10m/variant-check.txt -->
