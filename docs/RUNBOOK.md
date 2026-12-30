# Operational runbook

How to set up, run, benchmark and troubleshoot Candidate Search, and the
state of the work. The six sections follow the brief. Section 5 lives in
the [README](../README.md#5-technical-decisions-and-trade-offs) so the
decisions have one home; it is linked from here.

- [1. Setup instructions](#1-setup-instructions)
- [2. Benchmarking](#2-benchmarking)
- [3. Data isolation verification](#3-data-isolation-verification)
- [4. Troubleshooting](#4-troubleshooting)
- [5. Technical decisions and trade-offs](#5-technical-decisions-and-trade-offs)
- [6. Incomplete work and future improvements](#6-incomplete-work-and-future-improvements)

---

## 1. Setup instructions

Written for a clean Windows machine with nothing installed. Everything runs
inside WSL2 Ubuntu; on a native Ubuntu machine, start at step 2.

Versions this was built and verified with:

| Tool | Version |
|---|---|
| Ubuntu (WSL2) | 26.04 LTS |
| .NET SDK | 10.0.116 (Ubuntu archive package `dotnet-sdk-10.0`) |
| dotnet-ef | 10.0.16 (pinned in `dotnet-tools.json`) |
| PostgreSQL | 17.12 (PGDG apt repository) |
| Node.js | v26.15.1 (official Linux build in `~/.local/node`) |

### 1.1 WSL and Ubuntu (Windows only)

In **PowerShell run as Administrator**:

```powershell
wsl --install -d Ubuntu
```

Reboot if asked, open "Ubuntu" from the Start menu and create your Linux
user. Every command from here on runs in the Ubuntu terminal.

**Keep the repository on the Linux filesystem** (`~/projects/...`), never
under `/mnt/c`. Why: [§4.2](#42-the-repository-under-mntc).

### 1.2 System packages

```bash
sudo apt-get update
sudo apt-get install -y git curl xz-utils jq dotnet-sdk-10.0
```

- `dotnet-sdk-10.0` comes from **Ubuntu's own archive**. Microsoft's apt
  feed has no .NET packages for Ubuntu 24.04 and later.
- `jq` is only used by the curl examples.

### 1.3 PostgreSQL 17

From the PostgreSQL project's apt repository (PGDG):

```bash
sudo apt-get install -y postgresql-common
sudo /usr/share/postgresql-common/pgdg/apt.postgresql.org.sh -y
sudo apt-get install -y postgresql-17
sudo -u postgres psql -c "ALTER USER postgres PASSWORD 'postgres';"
pg_isready -h localhost        # must print: localhost:5432 - accepting connections
```

If it isn't accepting connections: `sudo systemctl start postgresql`.

`postgres` / `postgres` on `localhost:5432` is what the committed
Development settings expect, so no configuration change is needed. These
are local-only credentials; see [1.6](#16-configuration-and-secrets).

`docker-compose.yml` starts an equivalent PostgreSQL 17 container
(`docker compose up -d`). It is kept for convenience, but Docker was not
used in this build; the path above is the verified one.

### 1.4 Node.js

**The Windows-npm-on-PATH trap.** WSL appends the Windows `PATH` to the
Linux one. On a machine with Node installed for Windows, `npm` inside WSL
can silently resolve to `/mnt/c/Program Files/nodejs/npm` ([§4.3](#43-windows-npm-on-the-wsl-path)).
Install the official Linux build into your home directory (no sudo),
verify its checksum, and put it **first** on `PATH`:

```bash
V=v26.15.1; F=node-$V-linux-x64.tar.xz
mkdir -p ~/.local && cd ~/.local
curl -fsSLO https://nodejs.org/dist/$V/$F
curl -fsSL https://nodejs.org/dist/$V/SHASUMS256.txt | grep " $F\$" | sha256sum -c -   # must print: OK
mkdir -p node && tar -xJf $F -C node --strip-components=1 && rm $F
echo 'export PATH="$HOME/.local/node/bin:$PATH"' >> ~/.profile && . ~/.profile
command -v node npm   # both must be ~/.local/node/bin/..., NOT /mnt/c/...
```

nvm, or `appendWindowsPath=false` in `/etc/wsl.conf`, also works. What
matters is that `command -v npm` points inside Linux.

### 1.5 Get the code

```bash
mkdir -p ~/projects && cd ~/projects
git clone https://github.com/Girik05/candidate-search.git
cd candidate-search
```

The repository is private: you need collaborator access, and git will ask
for GitHub credentials (a personal access token, or `gh auth login`).

### 1.6 Configuration and secrets

No secret is hardcoded in any `.cs` file.

| Setting | Where it comes from |
|---|---|
| `ConnectionStrings:Postgres` | `appsettings.Development.json` (local-only value) |
| `Jwt:SigningKey` | `appsettings.Development.json` (local-only value, ≥ 32 chars) |
| `Jwt:ExpiresInSeconds`, `Jwt:Issuer`, `Jwt:Audience` | `appsettings.json` |
| `Cors:Origins` | `appsettings.json` (`http://localhost:5173` only, no wildcard) |
| `VITE_API_BASE_URL` (frontend) | `frontend/.env`, copied from the committed `frontend/.env.example` |

Both `appsettings.json` values for the connection string and signing key
are empty. Outside Development they **must** come from the environment
(`ConnectionStrings__Postgres`, `Jwt__SigningKey`) or a secret store. For
local overrides use user-secrets, which live outside the repository:

```bash
cd src/CandidateSearch.Api
dotnet user-secrets set "Jwt:SigningKey" "<a random string of 32+ characters>"
dotnet user-secrets set "ConnectionStrings:Postgres" "<connection string>"
```

`.env` and `appsettings.Production.json` are git-ignored; only
`frontend/.env.example` is committed.

### 1.7 Database: migrations and seed data

From the repository root:

```bash
dotnet tool restore                                         # the pinned dotnet-ef 10.0.16
dotnet build src/CandidateSearch.Api                        # restores NuGet packages; dotnet ef needs this first
dotnet ef database update --project src/CandidateSearch.Api # creates candidate_search and applies all migrations
PGPASSWORD=postgres psql -h localhost -U postgres -d candidate_search -f seed/seed.sql
```

- **Build before `dotnet ef`.** On a fresh clone, `dotnet ef` fails with
  `NETSDK1004: Assets file ... project.assets.json not found` /
  `Unable to retrieve project metadata`. It reads the project's metadata
  before building, and that file only exists after a restore.
- The migrations are committed; this **applies** them. Never run
  `migrations add` for setup.
- Use the pinned tool. A global `dotnet-ef` 11 is a major version ahead of
  EF Core 10.
- `seed/seed.sql` is idempotent: it upserts on `(tenant_id, email)` and
  touches no other rows. It loads 16 candidates covering every search edge
  case: age boundaries at exactly 25 and 32 and one day either side,
  inclusive-day `created_at` boundaries, NULL `last_login_at` /
  `date_of_birth` / `education`, a lowercase-stored location, and a
  second tenant.
- Every seeded password is `Password@123`. Log in as `user@example.com`
  in organisation `alpha`. The tenant-2 row, `tenant2@x.com`, logs in to
  `beta`.
- The tenants themselves (`alpha` = 1, `beta` = 2) are created by the
  `AddTenants` migration, not the seed.

### 1.8 Run the backend

```bash
cd src/CandidateSearch.Api
dotnet run --urls http://localhost:5000
```

The launch profile sets `ASPNETCORE_ENVIRONMENT=Development`. `--urls`
pins the port the frontend's `.env.example` points at. Swagger is at
`http://localhost:5000/swagger`.

Smoke check, from a second terminal:

```bash
TOKEN=$(curl -s -X POST http://localhost:5000/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"tenant":"alpha","email":"user@example.com","password":"Password@123"}' | jq -r .token)
curl -s "http://localhost:5000/api/candidates/search?pageSize=3" \
  -H "Authorization: Bearer $TOKEN" | jq '{totalCount, names: [.items[].name]}'
```

Expect a `totalCount` of 14 on a freshly seeded database: the 16 rows,
minus the caller, minus the tenant-2 row. Every endpoint and the manual
checks for Tasks 1–10 are in [API.md](API.md).

### 1.9 Run the frontend

```bash
cd frontend
cp .env.example .env    # VITE_API_BASE_URL=http://localhost:5000
npm ci
npm run dev             # http://localhost:5173
```

Open `http://localhost:5173` and log in with organisation `alpha`,
`user@example.com` / `Password@123`. If Vite says 5173 is taken, free the port rather than
widening CORS.

Static checks: `npx tsc -b`, `npm run lint` (oxlint: no `any`, no non-null
assertions), `npm run build`.

### 1.10 Browser end-to-end tests (optional)

```bash
cd frontend
npx playwright install chromium      # Playwright's own Chromium, no sudo
sudo apt-get install -y libnss3      # the one system library WSL Ubuntu was missing
npm run e2e                          # 22 tests; report: npx playwright show-report
```

The suite builds the API, loads the seed into `candidate_search`, and
starts **its own** API (`:5055`) and Vite (`:5174`), so it never collides
with the dev servers. Details: [frontend/README.md](../frontend/README.md#end-to-end-tests).

### 1.11 API integration tests (optional)

```bash
dotnet test tests/CandidateSearch.Api.Tests     # 10 tests, ~25 s
```

These are the tenant isolation tests (Task 14): xUnit hosting the real API
in-process, against a real PostgreSQL database.
- Each run drops and recreates `candidate_search_test` and applies the
  migrations. Nothing else is touched.
- The server comes from `ConnectionStrings:Postgres` in
  `src/CandidateSearch.Api/appsettings.Development.json`, with the database
  name replaced. Set `TEST_PG_CONNECTION` (an Npgsql connection string) to
  use another.
- No user-secrets are needed: the tests run in a `Testing` environment
  with a signing key generated randomly for each run.

Captured output: [tenant-isolation.md](tenant-isolation.md).

---

## 2. Benchmarking

Everything is in [`benchmark/`](../benchmark/README.md); the results, every
query plan and the analysis are in
[benchmark/RESULTS.md](../benchmark/RESULTS.md).

**Prerequisites:** section 1 done through 1.7 (the API's .NET build, Node,
`psql`). Each script connects with the standard `PGHOST` / `PGPORT` /
`PGUSER` / `PGPASSWORD` variables, defaulting to `localhost` / `5432` /
`postgres` / `postgres`.

**A separate database.** The benchmark only ever touches
`candidate_search_bench` (override with `BENCH_DB`), so millions of rows
never reach the dev/e2e database.

**Before a 10M run:**

- **Disk:** about 4 GB free. The 10M database is 3.2 GB.
- **Time:** about 2 hours for `run-all.sh` on the reference laptop (4 cores, 7.7 GiB).
- **Load:** close other heavy programs. The API, PostgreSQL and the load
  generator share one machine.

### 2.1 Generate the datasets

```bash
benchmark/data/setup-bench-db.sh --recreate   # empty bench DB + migrations + the 16 seed fixtures
benchmark/data/load-stage.sh 100000           # grow to 100k generated rows
benchmark/data/load-stage.sh 1000000          # ... 1M
benchmark/data/load-stage.sh 10000000         # ... 10M
```

- Each stage only generates the missing rows, so stages build on each
  other and re-running a finished stage does nothing.
- The data is deterministic: values are hashed from the row number, not
  `random()`, so a rerun produces identical rows.
- Rows are split 75/25 across tenants 1 and 2. About 30% have a NULL
  `last_login_at`.
- `load-stage.sh` drops the secondary indexes, bulk-inserts, rebuilds each
  index (timed), then runs `VACUUM (ANALYZE)` ([§4.4](#44-planner-statistics-and-the-visibility-map-after-a-bulk-load)).
  It appends timings to `benchmark/results/load-times.csv`.
- `BENCH_RESULTS=/some/dir` writes `load-times.csv` elsewhere. Use it for
  ad-hoc loads, so committed results stay untouched.

### 2.2 Run the performance tests

All stages, from scratch:

```bash
benchmark/run-all.sh                          # writes benchmark/results/
STAGES="100k 1m" benchmark/run-all.sh         # a subset
```

Or one stage by hand:

```bash
benchmark/harness/api.sh start                # dotnet run -c Release, Production, log level Warning
benchmark/harness/run-search.sh 100k          # 7 scenarios -> results/100k/search-idle.{json,md}
benchmark/harness/run-concurrent.sh 100k      # idle baseline vs the same load while inserting
benchmark/harness/api.sh stop
benchmark/analysis/explain.sh 100k            # EXPLAIN (ANALYZE, BUFFERS) -> results/100k/explain.txt
```

The load shape is fixed in the harness: 50 warm-up requests discarded,
then 500 measured requests at concurrency 8, with a 30 s timeout.

The §6 before/after for the last-login index has its own script. It
recreates the database and takes about 45 minutes:

```bash
benchmark/run-last-login-index.sh             # -> benchmark/results/last-login-index/
```

### 2.3 Reproduce the numbers in RESULTS.md

Every table in RESULTS.md is generated from the raw files in
`benchmark/results/`, never typed by hand:

```bash
node benchmark/analysis/render-results.mjs    # RESULTS.template.md + results/ -> RESULTS.md
```

- **Edit `RESULTS.template.md`, never `RESULTS.md`.**
- Re-rendering from the committed results reproduces the committed
  RESULTS.md exactly.
- Re-running the benchmark on other hardware gives different absolute
  numbers. What should reproduce is the shape:
  - COUNT dominating page-1 queries from 1M up;
  - OFFSET cost growing with depth while keyset stays flat;
  - the last-login sort being the worst scenario until its index exists.
- The machine the numbers came from is recorded in
  `benchmark/results/environment.txt`, and also embedded in RESULTS.md's
  appendix.

### 2.4 Current state of the benchmark database

The 10M database was dropped after the run to reclaim disk. RESULTS.md
embeds every table and all 64 query plans, so the report stands without
the data.

`candidate_search_bench` currently holds the 100k two-tenant set
(tenant 1 = `alpha`, 2 = `beta`). To recreate it:

```bash
benchmark/data/setup-bench-db.sh --recreate
BENCH_RESULTS=/tmp/reseed benchmark/data/load-stage.sh 100000
```

The result is 100,016 rows: 74,969 in tenant 1 and 25,047 in tenant 2.

---

## 3. Data isolation verification

Task 14 is implemented. The reasoning is in README §3 and §5.13–§5.14.
This section covers where each rule is enforced and how to check it,
automatically and by hand.

### Automated tests

`dotnet test tests/CandidateSearch.Api.Tests` (§1.11) runs the 10
isolation tests, including the concurrent import into both tenants.
Output, and the negative control with the filter removed:
[tenant-isolation.md](tenant-isolation.md).

### Where each rule lives

| Rule | Enforced in |
|---|---|
| The tenant comes from the signed JWT `tenant_id` claim only, never from a header, query string, route or body (except the slug on register/login) | `Services/TenantContext.cs`, the only code that supplies a tenant to queries. It reads `HttpContext.User`, nothing else. |
| A validly signed token without a positive integer `tenant_id` is rejected with 401 | `Program.cs`, `JwtBearerEvents.OnTokenValidated` |
| Every query on `candidates` is scoped to the current tenant | `Data/AppDbContext.cs`, `HasQueryFilter("Tenant", c => c.TenantId == CurrentTenantId)`. With no tenant, the filter value is 0 and matches no row (fails closed). |
| No write can land in, or move a row to, another tenant | `AppDbContext.SaveChanges[Async]`, `EnforceTenantOnWrites` |
| Another tenant's id returns 404, identical to a missing id | `GET /api/candidates/{id}`, `CandidatesController.GetById` (the global filter makes it "not found") |
| Every candidate belongs to a real tenant | `fk_candidates_tenants`, from migration `AddTenants` |

Nothing calls `IgnoreQueryFilters`, `FromSql` or `ExecuteSql`:

```bash
grep -rn "IgnoreQueryFilters\|FromSql\|ExecuteSql" src/CandidateSearch.Api --include=*.cs | grep -v /Migrations/
# expect no output
```

### Check it by hand

With the API running on :5000 and the seed loaded (§1.7–1.8):

```bash
B=http://localhost:5000/api
tok() { curl -s -X POST $B/auth/login -H 'Content-Type: application/json' \
          -d "{\"tenant\":\"$1\",\"email\":\"$2\",\"password\":\"Password@123\"}" | jq -r .token; }
TA=$(tok alpha user@example.com); TB=$(tok beta tenant2@x.com)
BETA_ID=$(PGPASSWORD=postgres psql -h localhost -U postgres -d candidate_search -tAc \
          "SELECT id FROM candidates WHERE tenant_id = 2 ORDER BY id LIMIT 1")

curl -s "$B/candidates/search" -H "Authorization: Bearer $TA" | jq .totalCount     # 14: alpha only
curl -s -o /dev/null -w '%{http_code}\n' "$B/candidates/$BETA_ID" -H "Authorization: Bearer $TA"   # 404
curl -s -o /dev/null -w '%{http_code}\n' "$B/candidates/$BETA_ID" -H "Authorization: Bearer $TB"   # 200
curl -s "$B/candidates/search?tenantId=2" -H "Authorization: Bearer $TA" -H 'X-Tenant-Id: 2' \
  | jq .totalCount                                                                  # still 14
```

To see the predicate EF adds, start the API with SQL logging and run any
query:

```bash
env Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command=Information \
  dotnet run --project src/CandidateSearch.Api --urls http://localhost:5000
# every candidates query logs: WHERE c.tenant_id = @ef_filter__CurrentTenantId AND ...
```

### Known limits

- **Raw SQL bypasses the filter.** The API has none today. The grep above
  should be a CI check.
- **DbContext pooling.** `AddDbContext` (not pooled) is used. A pooled
  context would need the tenant reset per request; with this design, it is
  read through the scoped `ITenantContext` each time a query runs.
- **The database does not enforce isolation itself.** PostgreSQL row-level
  security would be a second layer behind the EF filter (README §6).
- **Benchmark scripts and the seed use `psql` directly**, as the database
  owner, so they are not subject to the filter. That is deliberate: they
  are admin tools.

---

## 4. Troubleshooting

Problems actually met while building this, from the git history and the
session notes, with what fixed them. Where a problem was caught before it
reached a commit, the entry says so.

### 4.1 CORS hid `x-token-expired` from the frontend

- **Symptom.** The 401 interceptor (`frontend/src/api/client.ts`) reads
  `x-token-expired` to choose between "Your session has expired" and "no
  longer valid". The API sets the header, and `curl` shows it.
  - But browsers hide every non-safelisted response header from
    cross-origin JavaScript unless the server lists it in
    `Access-Control-Expose-Headers`.
  - Without that, `response.headers.get('x-token-expired')` is `null`, so
    an expired session is reported as an invalid one.
- **When it came up.** It was caught by the browser checks run before the
  Task 12 commit: the API sent the header, but JavaScript on `:5173`
  always got `null`. The fix went into the same commit as the interceptor
  (`225b6d7`), so no committed version had the bug.
- **Fix.** `.WithExposedHeaders("x-token-expired")` on the CORS policy
  (`Program.cs`). The origin list is still explicit (`Cors:Origins`): the
  fix is to expose the one header, never to allow any origin.
- **Verified.** In the e2e expired-token test, the 401 response carries
  `access-control-expose-headers: x-token-expired`, and the page shows "Your
  session has expired. Please log in again."
- **Check by hand:** `curl -si -H "Origin: http://localhost:5173"
  http://localhost:5000/api/candidates/me | grep -i access-control` should
  list `Access-Control-Expose-Headers: x-token-expired`.

### 4.2 The repository under `/mnt/c`

- **Symptom.** The project first lived on the Windows drive
  (`/mnt/c/Users/.../Downloads/...`) and was used from WSL. That path goes
  through WSL's 9p file bridge. What was observed:
  - **Vite never saw edits made from Windows.** There was no HMR update,
    and it served stale code until restarted.
  - **Speed:** `npm ci` took about 50 s and `vite build` about 3 s.
  - **Permissions:** every file showed as mode 777, so git could not track
    the executable bit of the benchmark scripts.
  - It would also have distorted the Task 13 measurements.
- **Fix.** On 2026-12-22 the repository moved to `~/projects/candidate-search`,
  on WSL's own ext4 filesystem. Measured after the move:
  - an edit from Windows produced `hmr update /src/index.css`;
  - `npm ci` took 4 s and `vite build` 0.4 s;
  - the e2e suite ran in 49.5 s instead of 1.1 min;
  - file modes were normalised.
- **Related.** Editing files from Windows through `\\wsl.localhost\...`
  can still reset the executable bit. Restore it with
  `chmod +x benchmark/*.sh benchmark/*/*.sh` before committing.

### 4.3 Windows npm on the WSL `PATH`

- **Symptom.** In WSL, `command -v npm` returned
  `/mnt/c/Program Files/nodejs/npm`: Windows' npm 10.9.3, from the Windows
  Node v22.18.0 install. WSL appends the Windows `PATH`, so with no Linux
  Node present, the Windows one wins silently.
  - That npm installs **Windows** native binaries for packages such as
    esbuild and rollup into a Linux project.
- **When it came up.** Before any frontend dependency was installed, so
  no broken build was committed.
- **Fix.** The official Linux build, checksum-verified, installed into
  `~/.local/node` and first on `PATH` (§1.4).
- **Check:** `command -v node npm` must point inside `~/.local/node`, never
  `/mnt/c`.

### 4.4 Planner statistics and the visibility map after a bulk load

- **Symptom.** Right after a bulk load, the planner's statistics describe
  the old row count, and the visibility map is unset.
  - The first version of `load-stage.sh` ran plain `ANALYZE`. That fixes
    the statistics, but not the visibility map.
  - Autovacuum is due right after a large insert. It would have run in the
    middle of a measurement, and setting the visibility map flips
    `COUNT(*)` from heap scans to index-only scans part-way through a run.
- **When it came up.** Changed while writing the loader, **before the
  first measured run**. No published number was taken on unvacuumed data,
  and no flip was observed in the results.
- **Fix.** `load-stage.sh` ends with `VACUUM (ANALYZE)` (timed: 3.8 s at
  10M). The concurrent-insert runs delete their rows and `VACUUM ANALYZE`
  afterwards. Every measurement starts from the same settled state.
- **Manual equivalent:** after loading data by hand, run
  `VACUUM (ANALYZE) candidates;` before trusting any `EXPLAIN` or timing.

### 4.5 Case-sensitive filter matching

- **Symptom.** In the first version of search (Tasks 3–10), gender,
  location and education matched exactly, so `location=kochi` did not
  match `Kochi`. It was found in review after Tasks 3–10.
- **Fix** (`bb052c1`):
  - **education and gender:** canonical casing on write (registration,
    plus a migration that rewrote existing rows), validated against
    `CandidateVocabulary`, then exact-matched. The plain indexes and the
    single `IN` keep working.
  - **location:** `lower(location) = lower(@location)`, with a functional
    index `(tenant_id, lower(location))` created in raw SQL by the
    migration.
- **A second problem found while fixing it.** Written as
  `c.Location.ToLower() == location.ToLower()`, EF Core evaluates
  `location.ToLower()` in .NET, with .NET's culture rules, and sends the
  result as a parameter. Only one side is lowered by PostgreSQL.
  `lower()` is therefore mapped as an EF database function
  (`Data/PgFunctions.cs`), so PostgreSQL lowers both sides.

### 4.6 Other problems met along the way

| Problem (observed) | Cause | Fix |
|---|---|---|
| 401 bodies served as `application/json`, not `application/problem+json` | the plain `WriteAsJsonAsync` overload overwrites a pre-set `ContentType` | pass the content type to `WriteAsJsonAsync` (`3da47ae`) |
| A validly signed token without `tenant_id` gave **500** instead of 401 | the claim was read inside the LINQ lambda; EF wraps exceptions thrown there in `InvalidOperationException` | read claims into locals before building the query (`3da47ae`). The same rule applies to every query that uses `ICurrentUser` |
| `dotnet list package --vulnerable` flagged `Microsoft.Bcl.Cryptography` 10.0.2 (GHSA-jhxf-6qff-p2jg), pulled in transitively by JwtBearer | transitive dependency | direct reference floating on `10.*` (`0f8c04b`) |
| Intermittent e2e failure after a filter change | the test waited for the URL to change, which happens before React re-renders | wait for the search **response** (`d2a37e7`) |
| The first last-login sort index (also keyed on `id`) made the unfiltered COUNT 44% slower under load at 10M | the planner switched the COUNT to a parallel index-only scan of the new index | index without `id` (`0c8d131`). Attempt kept in `benchmark/results/last-login-index-attempt1-with-id/` |
| The new test project failed to build: `CS1705`, the API uses EF Core 10.0.16 but the test project references 10.0.15 | floating versions (`10.*`) resolve per project. The API floats EF via `EF.Design 10.*`; the test project got EF only transitively, at Npgsql's minimum (10.0.15). `--force-evaluate` did not help | a direct `Microsoft.EntityFrameworkCore.Relational 10.*` reference in the test project (Task 14 tests commit) |
| A grep documented as "expect no output" would have matched a code comment | the comment named `IgnoreQueryFilters` | reworded the comment (Task 14 filter commit) |

---

## 5. Technical decisions and trade-offs

In the README:
[§5 Technical decisions and trade-offs](../README.md#5-technical-decisions-and-trade-offs).

---

## 6. Incomplete work and future improvements

See the README:
[§6 Incomplete work and future improvements](../README.md#6-incomplete-work-and-future-improvements),
which holds the full list. The task status table is
[README §7](../README.md#7-task-status-table).
