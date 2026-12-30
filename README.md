# Candidate Search

A candidate search API with a React client:

- **Backend:** ASP.NET Core 10 Web API, PostgreSQL 17, EF Core, JWT,
  BCrypt (`src/`).
- **Frontend:** React, TypeScript, Vite (`frontend/`).
- **Benchmark:** a scalability benchmark at 100k / 1M / 10M rows
  (`benchmark/`).

| Document | What it holds |
|---|---|
| this README | overview, technical decisions (§5), open work (§6), task status (§7), AI usage disclosure (§8) |
| [docs/RUNBOOK.md](docs/RUNBOOK.md) | setup from a clean machine, benchmarking, isolation verification, troubleshooting (§1–4 in full) |
| [docs/tenant-isolation.md](docs/tenant-isolation.md) | Task 14 evidence: integration test output, concurrent imports, negative control |
| [docs/API.md](docs/API.md) | every endpoint, the search contract, and the manual curl checks |
| [benchmark/RESULTS.md](benchmark/RESULTS.md) | benchmark numbers, all query plans, bottleneck analysis |
| [frontend/README.md](frontend/README.md) | frontend structure, API handling, e2e suite |

## At a glance

**Status.** All of Tasks 1–7 and 9–15 are complete; the brief has no Task 8.
Per-task detail and commits: [§7](#7-task-status-table). Bonus items: done
— Swagger, tests, debounced search with URL state sync; not done —
docker-compose for both containers, refresh tokens
([§7](#7-task-status-table)).

**Time actually spent: about 11 hours, over three sessions.** From the git
history (UTC):

| Session | Commits | Commit span | Work |
|---|---|---|---|
| 22 Dec | `aa3e975` … `644de19` (21) | 13:31–19:42 | Tasks 1–13. The session started about 25 minutes before the first commit; it includes an unattended benchmark run of about 2 hours |
| 23 Dec | `0c8d131` (1) | 18:27 | last-login index experiment, about 2.5 hours, including two unattended 45-minute benchmark runs |
| 30 Dec (31 Dec IST) | `75cc95c` to the latest | from 19:28 | documentation and fresh-clone verification (about 1.5 hours, mostly before the first commit), Task 14 (19:46–20:16), then this submission pass |

About 8 of the 11 hours were active work. The rest was waiting on
unattended benchmark runs. Breakdown: [§8](#8-ai-usage-disclosure).

**What I'd do next with more time**, in order (full list in
[§6](#6-incomplete-work-and-future-improvements)):

1. **Backend tests beyond tenancy.** The age boundaries, date-range edges,
   validation 400s and registration rules are verified by hand today, with
   no repeatable test.
2. **PostgreSQL row-level security** behind the EF query filter, so
   isolation holds even for raw SQL.
3. **The count cost at 10M rows.** Capped or estimated `totalCount`, and
   `work_mem` tuning: COUNT is most of every page-1 query's time.
4. **The remaining sort indexes:** ascending last-login and the age sorts.
5. **docker-compose with the API service, and refresh tokens:** the two
   bonus items not done.

**Assumptions made where the brief was ambiguous.** Each is explained where
linked.

- **Registration** needs only email and password (plus the tenant slug
  since Task 14). The profile fields are optional, and a null field never
  matches a filter ([§5.12](#512-smaller-decisions)).
- **Age** is computed from `date_of_birth` against today's **UTC** date,
  never stored. `minAge` and `maxAge` are both inclusive
  ([§5.2](#52-date_of_birth-is-stored-never-a-computed-age-column),
  [§5.11](#511-utc-dates-and-what-a-user-in-ist-sees-after-midnight)).
- **Date ranges** are inclusive whole days, in UTC. A NULL `last_login_at`
  never matches a last-login range ([API.md](docs/API.md)).
- **The caller is excluded** from their own search results, in SQL.
- **Location** matching is case-insensitive and exact (not a substring).
  **Education** is a comma-separated multi-select, and gender and
  education accept any casing ([RUNBOOK §4.5](docs/RUNBOOK.md#45-case-sensitive-filter-matching)).
- **Sorting** is by `createdAt` (default, newest first), `lastLoginAt` or
  `age`. Ascending age means youngest first. NULLs sort last both ways
  ([§5.9](#59-nulls-last-on-the-last-login-sort)).
- **`pageSize`** is 1–100. Above 100 is a 400, not silently clamped.
- **Duplicate registration** returns 409, even though that reveals the
  email exists ([§5.6](#56-409-conflict-on-duplicate-registration-vs-the-login-timing-leak-protection)).
- **The JWT is kept in `localStorage`**, as the brief says
  ([§5.7](#57-the-jwt-in-localstorage-per-the-brief-vs-httponly-cookies)).
- **Email is unique per tenant**, not globally
  ([§5.4](#54-email-is-unique-per-tenant-not-globally)).
- **The brief has no Task 8.** Nothing was assumed about it.

## 1. Setup instructions

Full instructions for a clean machine are in
[RUNBOOK §1](docs/RUNBOOK.md#1-setup-instructions). In short, inside WSL2
Ubuntu, with .NET SDK 10, PostgreSQL 17 (`postgres`/`postgres` on
`localhost`) and Node 26 installed:

```bash
git clone https://github.com/Girik05/candidate-search.git && cd candidate-search
dotnet tool restore
dotnet build src/CandidateSearch.Api            # restore first: dotnet ef needs it on a fresh clone
dotnet ef database update --project src/CandidateSearch.Api
PGPASSWORD=postgres psql -h localhost -U postgres -d candidate_search -f seed/seed.sql
(cd src/CandidateSearch.Api && dotnet run --urls http://localhost:5000)    # API (keeps running)
# in a second terminal:
cd frontend && cp .env.example .env && npm ci && npm run dev              # http://localhost:5173
```

Log in with organisation `alpha`, `user@example.com` / `Password@123`.

**Configuration.** Nothing is hardcoded in source code.
- **PostgreSQL connection string:** `ConnectionStrings:Postgres`.
  - For local development it is in
    `src/CandidateSearch.Api/appsettings.Development.json`:
    `Host=localhost;Port=5432;Database=candidate_search;Username=postgres;Password=postgres`.
    That is a local-only value.
  - `appsettings.json` leaves it empty. Elsewhere, set
    `ConnectionStrings__Postgres` in the environment, or use
    `dotnet user-secrets`.
- **JWT signing key:** `Jwt:SigningKey`, configured the same way.
- **Frontend API URL:** `VITE_API_BASE_URL` in `frontend/.env`, copied
  from the committed `frontend/.env.example`.
- **Details:** [RUNBOOK §1.6](docs/RUNBOOK.md#16-configuration-and-secrets).

**Migrations** run with `dotnet ef database update`. **Seed data** is
`seed/seed.sql`: 16 rows, idempotent, every password `Password@123`
([RUNBOOK §1.7](docs/RUNBOOK.md#17-database-migrations-and-seed-data)).
API reference and Swagger (`/swagger`, Development only):
[docs/API.md](docs/API.md).

- **Keep the repository on the Linux filesystem**, not under `/mnt/c`.
- **Make sure `npm` is the Linux one**, not Windows' npm leaking in through
  the WSL `PATH`.

[RUNBOOK §4.2–4.3](docs/RUNBOOK.md#4-troubleshooting) explains both.

## 2. Benchmarking

[RUNBOOK §2](docs/RUNBOOK.md#2-benchmarking) covers generating the
datasets, running the tests and re-rendering the report.

```bash
benchmark/run-all.sh                          # 100k -> 1M -> 10M, ≈ 2 h, own database
node benchmark/analysis/render-results.mjs    # RESULTS.md from the raw results
```

Headline findings ([RESULTS.md](benchmark/RESULTS.md)):

- **COUNT dominates.** `COUNT(*)` is 96–100% of database time on page-1
  queries from 1M rows up.
- **Keyset beats OFFSET at depth.** At page-5000 depth on 10M rows, keyset
  pagination is 641× faster at p95 than OFFSET.
- **The last-login sort needed its own index.** The index added afterwards
  improved that scenario's p95 3.7× at 10M, for about 21% lower insert
  throughput.

## 3. Data isolation verification

Task 14 (multi-tenancy) is implemented. Enforcement points and manual checks:
[RUNBOOK §3](docs/RUNBOOK.md#3-data-isolation-verification). Why a shared
table rather than schema- or database-per-tenant: §5.14.

### The isolation argument

**1. The tenant comes from the signed JWT `tenant_id` claim only, never
from a header, query string, route value or request body.** This is the
core of it. Every one of those is attacker-controlled: anyone can send
`X-Tenant-Id: 2` or `?tenantId=2`. The claim is not: it was written by the
server at login, after the password check, and changing it breaks the
HMAC signature (401).

- The single source of the tenant for queries is `ITenantContext`
  (`Services/TenantContext.cs`). It reads `HttpContext.User` and nothing
  else, so there is no code path from a request parameter to the tenant.
- The one exception is unavoidable and narrow. Register and login are
  anonymous, so they name the tenant by slug in the body (§5.13). That
  only chooses which tenant to *join* or *log in to*. Login then proves
  membership with the password, and the result is signed into the token.
- A validly signed token without a positive integer `tenant_id` is
  rejected at authentication with 401 (`OnTokenValidated` in `Program.cs`).

**2. An EF Core global query filter scopes every query automatically.**
`AppDbContext` declares `HasQueryFilter(c => c.TenantId == CurrentTenantId)`
on `Candidate`. Relying on each query to remember its own
`WHERE tenant_id = …` is how leaks happen: the one endpoint someone writes
in a hurry is the one that forgets. With the filter, a query that never
mentions tenants is still scoped:

```csharp
_db.Candidates.Where(c => c.Id == id)            // CandidatesController.GetById
```
```sql
SELECT c.id, c.name, ... FROM candidates AS c
WHERE c.tenant_id = @ef_filter__CurrentTenantId AND c.id = @id
LIMIT 1
```

That SQL was captured from the running API's EF log. Every `candidates`
query in the log carried the same predicate: search, count, keyset, `/me`,
by-id and the login lookup.

- **It fails closed.** With no tenant in context, the filter compares
  against 0, and tenant ids start at 1, so a query matches nothing.
- **Writes are covered too.** `SaveChanges` stamps a new candidate with
  the current tenant and refuses any insert, update or delete of a row in
  another tenant, or any change to `tenant_id`.
- **Nothing opts out.** There are no `IgnoreQueryFilters`, `FromSql` or
  `ExecuteSql` calls (grep in RUNBOOK §3).

**3. Another tenant's candidate id returns 404, not 403.** A 403 says "this
row exists, but it isn't yours". That confirms the id is real, and lets
anyone enumerate another tenant's ids by probing. The by-id query cannot
see another tenant's row at all (the filter), so it returns exactly the
response for an id that never existed: same status, same body.

### Evidence

**Automated:** `dotnet test tests/CandidateSearch.Api.Tests` runs 10
integration tests against the real API and a real PostgreSQL database.
They cover two tenants with overlapping data (including the same email in
both), search counts per tenant, cross-tenant 404, request tampering, the
generated SQL, the write guard, and a concurrent import into both tenants
at once, verified during and after. All 10 pass. With the query filter
deleted, all 10 fail. Captured output:
**[docs/tenant-isolation.md](docs/tenant-isolation.md)**.

**Checked by hand against the dev database** (seed: 15 alpha rows, 1 beta
row), with an alpha token:
- search `totalCount` 14, and no beta id in the results;
- `GET /api/candidates/<beta id>` → 404, identical to a missing id;
- the same id with a beta token → 200;
- `?tenantId=2&tenant_id=2` plus an `X-Tenant-Id: 2` header → still 14.

## 4. Troubleshooting

[RUNBOOK §4](docs/RUNBOOK.md#4-troubleshooting) lists the real problems
met during the build and how each was resolved:
- the CORS exposed-header problem;
- the move off `/mnt/c`;
- Windows npm on the WSL `PATH`;
- planner statistics and `VACUUM (ANALYZE)` after bulk loads;
- case-sensitive filter matching;
- seven smaller ones.

## 5. Technical decisions and trade-offs

### 5.1 One `candidates` table is both the login account and the profile

Every registered user is a candidate, and every candidate can log in, so one
row per person is the simplest model that fits. The payoff is in the search
path. Excluding yourself from your own results (Task 3) is
`WHERE id <> @me` on the table being searched, with no join to a `users`
table on the hottest query in the system.

The costs, which I accept:

- **Credentials live next to profile data.** `password_hash` must never be
  returned by accident, so every read projects explicit columns instead of
  returning the entity.
- **Wider rows.** The hash (~60 bytes) adds width to every row a search
  scans at the 10M-row scale.
- **Non-candidate users** (recruiters, admins) would need a separate table
  or role later. Nothing in the brief calls for one.

### 5.2 `date_of_birth` is stored, never a computed age column

Age changes every day, so a stored age starts going stale the day after it
is written. It can't be a generated column either: PostgreSQL requires
generated columns to be immutable, and age depends on `current_date`.

Storing the date means `minAge` / `maxAge` become a range on
`date_of_birth`, which can use an index:

- `minAge = N` → `date_of_birth <= today - N years`;
- `maxAge = M` → `date_of_birth >  today - (M + 1) years`.

That range is served by `ix_candidates_tenant_dob (tenant_id, date_of_birth)`.
Computing `age(date_of_birth)` in the `WHERE` clause instead would force a
scan of every row.

The trade-off is privacy: a full date of birth is more sensitive than an
age, so it is only ever returned to its owner (`/me`). Search returns the
computed `age`.

### 5.3 `tenant_id` from day one

The column has existed since the first migration, though multi-tenancy
came in Task 14:

- `tenant_id integer NOT NULL` on `candidates`;
- it is the leading column of every index;
- until Task 14 it was hardcoded to `1` in exactly one place
  (`AuthController.CurrentTenantId`), and written into the JWT as a
  `tenant_id` claim. Task 14 replaced the constant with a `tenants` table
  and a foreign key, without touching the column or any index.

Adding it later would mean adding a column to a table with millions of rows,
backfilling it, and rebuilding every index, including the unique constraint,
because "unique email" changes meaning. Doing it now costs 4 bytes per row
and one leading index column.

### 5.4 Email is unique per tenant, not globally

The constraint is `ux_candidates_tenant_email (tenant_id, email)`. Two
tenants (two companies) can each have a candidate with the same address.
A global constraint would let one tenant's sign-up fail because of another
tenant's data, which is itself a cross-tenant leak.

The cost: email alone no longer identifies an account. Login must know the
tenant before it can look the address up, so the login request carries the
tenant slug as well as registration (§5.13).

### 5.5 `ClockSkew = TimeSpan.Zero` and the `nbf` risk across servers

The JWT bearer default `ClockSkew` is 5 minutes, which means an "expired"
token keeps working for up to five more minutes. Setting it to zero on the
validation parameters makes `expiresIn` mean exactly what it says. The
expiry test (a 5 s token, called after 6 s → `401` plus
`x-token-expired: true`) only passes because of this.

The cost: `ClockSkew` applies to **both** `exp` and `nbf` (not-before), and
tokens are issued with `nbf = now`. On a single host the same clock issues
and validates tokens, so this is correct. With several hosts behind a load
balancer, if host B's clock is even slightly behind host A's, a token A just
issued can be rejected by B as "not yet valid". The result is occasional
401s right after login.

If this is scaled out, the options are, in order of preference:

1. keep hosts NTP-synchronised (real drift is milliseconds);
2. stop setting `nbf` on issuance (nothing here needs a future-dated token);
3. use a custom `LifetimeValidator` that allows a little skew on `nbf` but
   none on `exp`. `ClockSkew` alone can't treat the two differently.

### 5.6 `409 Conflict` on duplicate registration vs the login timing-leak protection

Login is built so it does not reveal which emails have accounts. An unknown
email is verified against a dummy BCrypt hash of the same work factor (12).
The wrong-password and unknown-email cases return the same body and take
the same time: both measured at roughly 0.45–0.53 s.

`/register` undoes some of that. The brief requires a `409` for an email
that is already registered, so anyone can find out whether an address has
an account by trying to register it. The 409 is also faster than a 201,
because it returns before hashing. That adds nothing, though: the status
code already gives the answer away.

I kept the 409 because the spec requires it, and I chose not to quietly
deviate from it. The usual alternative is to return the same `202 Accepted`
for every registration and email the person ("you already have an account"
or "confirm your address"). That needs an email-verification flow the brief
doesn't include. Mitigations that are compatible with a 409:

- rate-limit `/register` and `/login` per IP and per email, so checking
  addresses in bulk is slow;
- alert on high 409 rates.

### 5.7 The JWT in `localStorage`, per the brief, vs httpOnly cookies

The brief says to store the token in local or session storage, and the app
does exactly that (`frontend/src/auth/token.ts`).

The cost is real: any script that runs on the page, through an XSS hole or a
compromised dependency, can read the token and use it until it expires.
React's escaping of rendered text and a small dependency set reduce that
risk, but don't remove it.

The production answer is an **httpOnly, Secure, SameSite cookie** that page
JavaScript cannot read, plus **CSRF protection** (an anti-forgery token or
double-submit cookie), since the browser then attaches the credential by
itself. It wasn't built because it means deviating from the stated spec.
It would also change the API's auth contract (cookie instead of
`Authorization: Bearer`) and the CORS setup (credentials mode).

### 5.8 `EF.MultipleParameters` vs `= ANY(@arr)` for the education filter

The brief accepts "the EF Core Contains-over-a-list equivalent", so Npgsql's
default translation of `list.Contains(column)`, `education = ANY(@arr)`,
would have been compliant. I didn't keep it because, for a nullable column,
Npgsql emits:

```sql
education = ANY(@arr) OR (education IS NULL AND array_position(@arr, NULL) IS NOT NULL)
```

The extra NULL `OR` arm gets in the way of `ix_candidates_tenant_education`.
`EF.MultipleParameters` expands the list into one parameter per value, each
known to be non-null. That gives a plain
`education IN (@educations1, @educations2, …)` with no OR arm.

The cost: each distinct list length is a different SQL text, so it gets its
own cached plan (`IN` with 1, 2, 3 … values). For a multi-select of a
handful of education levels, that is a small, bounded number of plans.

### 5.9 NULLS LAST on the last-login sort

PostgreSQL's default puts NULLs **first** on `DESC`. Sorting by "most
recently active" would then open with everyone who never logged in, about
30% of the generated data. So `lastLoginAt` (and `age`) sort NULLs last in
both directions. EF generates `ORDER BY last_login_at IS NULL, last_login_at DESC, id`.

The cost showed up in Task 13. The leading `IS NULL` key stops the plain
`(tenant_id, last_login_at)` index from supplying the order, so every
request sorted the whole tenant: 25.8 s p95 and 11 timeouts at 10M.

The fix is the expression index
`ix_candidates_tenant_last_login_sort (tenant_id, (last_login_at IS NULL), last_login_at DESC)`
(migration `LastLoginSortIndex`). Two details of its definition were
checked with EXPLAIN:

- **The `IS NULL` expression is required.** A plain `DESC NULLS LAST`
  index orders rows the same way, but PostgreSQL does not use it for this
  `ORDER BY`.
- **`id` is deliberately left out.** With `id`, the planner moved the
  unfiltered search COUNT to a slower index-only scan of the new index.

The result at 10M: page query 8.7 s → 3.4 ms, scenario p95 21.8 s → 5.85 s.
The price is about 21% lower insert throughput. The index only serves the
**descending** sort.
[RESULTS §6](benchmark/RESULTS.md) has both plans and the write cost.

### 5.10 OFFSET vs keyset pagination

The brief's search uses page numbers, so `/api/candidates/search` uses
`LIMIT/OFFSET` plus an exact `COUNT(*)` for `totalCount`. Page numbers and
"page N of M" need both.

Task 13 measured the cost:

- OFFSET makes PostgreSQL produce and discard every earlier row. Page 5000
  took 1.5 s of OFFSET walking at 10M, on top of the COUNT.
- Every sort already ends with `id`, so the order is total and a keyset
  cursor is possible.

`/api/candidates/search/keyset` was therefore added as an
**alternative**: a `(created_at, id)` row-value cursor, no COUNT, no
OFFSET. At page-5000 depth on 10M rows it measured 11.8 ms p95 against
7.6 s.

What keyset gives up:

- no "jump to page N" and no total;
- one fixed sort order (`created_at DESC, id DESC`).

So it suits "load more" and infinite scroll, and the paged endpoint stays
for the brief's UI.

### 5.11 UTC dates, and what a user in IST sees after midnight

All date handling is UTC. That covers:

- "today" for age calculations (the `minAge`/`maxAge` boundaries and the
  `age` in the response);
- the inclusive day boundaries of `createdFrom/To` and `lastLoginFrom/To`;
- how the frontend displays dates.

A recruiter in IST (UTC+5:30) searching at 01:00 local time on the 23rd is
still on the **22nd** in UTC. So:

- `createdTo=<their today>` covers a UTC day that ended 5½ hours before
  their local midnight, and rows created in their first 5½ hours of "today"
  fall on the next UTC day;
- a candidate whose birthday is "today" for them doesn't count as a year
  older until 05:30 local time.

A production system would take the client's timezone, sent per request, or
a tenant-level timezone setting. It would compute "today" and the day
boundaries in that zone, then convert them to UTC instant ranges for the
query.

### 5.12 Smaller decisions

- **BCrypt work factor 12.** A login takes roughly 0.45–0.53 s on the
  development machine, almost all of it the hash. It is deliberately slow,
  and the dummy-hash timing protection (§5.6) relies on both paths paying
  that same cost.
- **`[Authorize]` sits on `CandidatesController` (the class)**, not on
  individual actions, so a new endpoint is protected by default instead of
  by someone remembering.
- **Registration requires email, password and a tenant slug.** The brief's
  own `/register` example posts just email and password. The tenant slug
  was added in Task 14 (§5.13). Profile fields stay optional and nullable,
  and a null never matches a filter.
- **Vocabularies are canonicalised on write.** Education and gender keep
  exact-match indexes; location is free text matched with `lower()` on both
  sides. See [API.md](docs/API.md) and
  [RUNBOOK §4.5](docs/RUNBOOK.md#45-case-sensitive-filter-matching).
- **`totalCount` and `items` are not read in one transaction.** A
  concurrent insert can make them disagree by a row until the next request.
  `REPEATABLE READ` on every search would cost two round trips and a held
  snapshot for a cosmetic guarantee.
- **The brief has no Task 8.** It goes from 7 to 9, and nothing has been
  assumed about what was intended.
- **The Task 11 commit cannot load search results on its own, by design.**
  The bearer header is Task 12 in the brief. Each commit compiles, and the
  history shows the order the work was done in.

### 5.13 How registration and login choose the tenant: a slug in the payload

A `tenants` table (`id`, unique `slug`, `name`) is referenced by
`candidates.tenant_id` through a foreign key. The `AddTenants` migration
provisions `alpha` (id 1) and `beta` (id 2): the two ids the seed and the
benchmark data already used.

- **Registration** takes `"tenant": "alpha"`. The slug is trimmed,
  lowercased and resolved to the tenant's id, and the new candidate is
  written with that id.
- **Login** takes the slug too. Email is unique only per tenant (§5.4), so
  `user@example.com` can be two separate accounts, and the server must know
  which one is meant. The resolved id goes into the JWT's `tenant_id` claim.
- **These two anonymous endpoints are the only places a tenant is ever
  read from request input.** Someone has to say which organisation they are
  joining or logging in to. On login, the password check then proves they
  belong to it. Every request after that takes the tenant from the signed
  claim alone.
- **Unknown slugs:**
  - **Registration** returns `400` (`errors.Tenant: ["Unknown tenant."]`),
    since a registrant must be told. That reveals which slugs exist, but
    slugs are not secret: users type them on the login screen.
  - **Login** treats an unknown slug exactly like an unknown email: the
    dummy BCrypt verify runs, and the response is the same `401` body,
    "Organisation, email or password is incorrect.", so the timing
    protection of §5.6 still holds.

**Alternatives considered:**

- **A subdomain per tenant** (`alpha.example.com`). Clean for users, but it
  needs wildcard DNS, TLS and host-based routing that a local assessment
  setup does not have. The server-side resolution would be identical, with
  the slug read from the host instead of the body.
- **Email-first discovery** (type your email, then pick from your tenants).
  This tells anyone which tenants an address belongs to, the very
  cross-tenant leak that isolation exists to prevent.
- **A numeric tenant id in the payload.** Opaque to users and trivially
  enumerable. The slug is the human-facing name, and the id stays internal.
- **Invitation codes.** The right answer for a closed product, but they need
  an invite-management flow the brief does not ask for.

### 5.14 Why a shared table with a `tenant_id` column, not schema- or database-per-tenant

All tenants' candidates live in one `candidates` table, told apart by
`tenant_id`. The three standard models:

| | Shared table + discriminator (chosen) | Schema per tenant | Database per tenant |
|---|---|---|---|
| Isolation enforced by | application (query filter, write guard), plus FK and per-tenant unique index | `search_path` / connection setup per request | separate databases and connection strings |
| Cost of a leak bug | one missing predicate exposes rows | a wrong `search_path` exposes a whole schema | a wrong connection string; least likely |
| New tenant | one `INSERT INTO tenants` | create a schema and run every migration in it | create a database, migrate, wire up the connection |
| Migrations | once | once per tenant (N schemas drift if one fails) | once per tenant, across servers |
| Connections | one pool | one pool, but `search_path` is per-connection state that must be reset | a pool per tenant; thousands of tenants exhaust connections |
| Cross-tenant ops (platform analytics, moving a candidate) | a `GROUP BY tenant_id` | a `UNION` over N schemas | cross-database queries; hard |
| Per-tenant backup, restore, delete | `DELETE … WHERE tenant_id = …`; restoring one tenant is a filtered export | `pg_dump -n` | `pg_dump` / drop the database |
| Noisy neighbour | shares everything; one big tenant affects the others' plans and cache | shares the server | can sit on its own server |

**Why shared fits this brief:**

- The workload is one search API over one entity type, with tenants of
  very different sizes (the benchmark set is 75k / 25k) and probably many
  small ones. One table means one set of indexes, one set of planner
  statistics, one migration path and one connection pool.
- Every index leads with `tenant_id` (§5.3), so a tenant's page query
  reads only that tenant's slice of an index. In the 10M plans
  (`benchmark/results/10m/explain.txt`), every page query is an index scan
  with `Index Cond: (tenant_id = 1 …)`.
- **The shared table does cost something, and the same plans show where.**
  The broad `COUNT(*)` queries, and one full-row query, are parallel
  sequential scans of the whole table, with `tenant_id = 1` applied only as
  a row filter. Tenant 1 is about 75% of the rows, so the planner rightly
  reads everything, including the other tenants' 25%. In a per-tenant
  database that scan would read only tenant 1's rows. Partitioning by
  tenant (below) removes it without giving up the shared model.
- The main risk of this model, a forgotten `WHERE`, is exactly what the
  global query filter removes (§3).
- Per-tenant unique email (§5.4) is a plain composite unique index here.
  Schema-per-tenant gets it for free, but at the cost of N copies of
  everything else.

**What I would change at larger scale, roughly in this order:**

1. **PostgreSQL row-level security as a second layer.** Do
   `ALTER TABLE candidates ENABLE ROW LEVEL SECURITY` with a policy
   `tenant_id = current_setting('app.tenant_id')::int`, set per transaction
   by the API, and connect as a non-owner role. Then even raw SQL or a
   future bug in the filter cannot cross tenants: the database refuses.
   It costs a `SET LOCAL` per transaction and care with pooled connections.
2. **List-partition `candidates` by `tenant_id`** once a few tenants
   dominate. Big tenants get their own partitions with their own
   statistics, and partition pruning means a big tenant's count scans only
   its own partition. Small tenants share a default partition, and
   deleting a tenant becomes `DETACH` + `DROP`. Application code is
   unchanged.
3. **Move the largest or most regulated tenants to their own database**
   (a "silo" for them, the shared "pool" for everyone else). That means a
   tenant → connection-string catalogue, the `tenants` table plus a column,
   resolved after the claim. This is the usual answer to "our contract
   requires our data on a separate server".
4. **Shard by tenant** (for example Citus, distributing on `tenant_id`)
   when one server is no longer enough. Because every query is already
   tenant-scoped and every index leads with `tenant_id`, queries route to
   one shard without rewriting.

Schema-per-tenant is the one I would not move to. It has most of
database-per-tenant's operational cost (N migrations, N sets of objects)
without its isolation or placement benefits.

## 6. Incomplete work and future improvements

### Not done

- **`work_mem` tuning: recommended, not done.**
  - At 10M rows, the `lower(location)` bitmap goes lossy at the default
    4 MB, so a 1.2% filter counts slower than no filter.
  - It is host configuration: a value tuned on this laptop would not
    transfer.
  - [RESULTS §7](benchmark/RESULTS.md).
- **Capped or estimated counts: recommended, not done.**
  - COUNT is the whole remaining cost of every page-1 query.
  - Each fix changes what `totalCount` means (an estimate, "10,000+", or a
    total on page 1 only). That is an API-contract and product decision.
- **No backend unit tests, and API integration tests for tenant isolation
  only.**
  - `tests/CandidateSearch.Api.Tests` (xUnit, `WebApplicationFactory`, real
    PostgreSQL) has 10 tests, all for Task 14
    ([docs/tenant-isolation.md](docs/tenant-isolation.md)). They cover
    tenant-scoped search and counts, cross-tenant 404, request tampering,
    signed tokens without `tenant_id`, the write guard, the same email in
    two tenants (201 / 201 / 409), and concurrent imports. Nothing else in
    the API has an xUnit test.
  - **The other automated tests are the 22 Playwright browser tests**
    (`frontend/e2e/search.spec.ts`). They reach the real API and PostgreSQL
    through the UI and cover:
    - login errors and success, and the bearer header on every request;
    - education serialisation and the API-served vocabularies;
    - one request per Search, and the empty, loading and stale-response
      states;
    - pagination limits, Reset, and URL state;
    - every sort option, and an invalid `sortBy` shown as the API's 400;
    - non-numeric age input;
    - the API stopping mid-session, and token expiry.
  - **Not covered by any automated test**, so a regression would go
    unnoticed:
    - the age-boundary arithmetic (`minAge`/`maxAge` at exactly 25 and 32,
      one day either side);
    - inclusive date-range boundaries and the NULL `last_login_at` rule;
    - case-insensitive location matching;
    - the `pageSize` > 100 → 400 rule and the other validation 400s;
    - registration validation: there is no register screen, and nothing
      tests the weak-password 400 (201 and 409 are covered by the tenant
      tests);
    - the concurrent duplicate-registration race within one tenant;
    - problem+json content types;
    - the "two SQL statements, one `IN`" query shape;
    - the keyset endpoint.
  - Each of these was **verified by hand** during development: curl
    against the seed, the captured EF SQL, and 10 parallel registrations →
    1 × 201, 9 × 409, one row. Those are one-off checks, not repeatable
    tests.
  - The benchmark harness measures performance; it asserts nothing.
- **Sort control: no functional gaps, but two performance gaps.**
  - The UI's "Sort by" dropdown offers all six `sortBy` × `sortOrder`
    combinations the API supports (created, last login, age, each both
    ways), and an e2e test exercises every one.
  - **Gap 1, ascending last-login.** `lastLoginAt asc` still sorts the
    whole tenant: the index from Task 13 serves only `desc`.
  - **Gap 2, age sorts.** Both age sorts use the same NULLS LAST form
    (`date_of_birth IS NULL, date_of_birth …`), which the plain
    `(tenant_id, date_of_birth)` index cannot supply either. They were
    **not benchmarked**, so their cost at 10M is unmeasured.
  - The keyset endpoint has one fixed order and is not offered in the UI.

### Future improvements

- **Indexes:** drop the two plain indexes nothing uses any more,
  `ix_candidates_tenant_location` and `ix_candidates_tenant_last_login_at`.
  Dropping the second would roughly offset the new sort index's write cost.
- **Sort indexes:** an ascending twin of the last-login expression index;
  benchmark the age sorts, and add a matching expression index if they
  show the same problem.
- **Backend tests:** extend `tests/CandidateSearch.Api.Tests` to the
  hand-verified cases listed above, and use Testcontainers PostgreSQL
  instead of a local server.
- **Tenancy:** PostgreSQL row-level security behind the EF filter, then
  partitioning by tenant, then a separate database for the largest tenants
  (§5.14).
- **Paging:** cap OFFSET depth (e.g. `page <= 500`), and use the keyset
  endpoint for "load more" in the UI.
- **Rate limiting** on `/register` and `/login` (§5.6).
- **Auth:** httpOnly cookie plus CSRF protection instead of `localStorage`
  (§5.7), and an `nbf` strategy before scaling out (§5.5).
- **Timezones:** per-request or per-tenant timezone for day boundaries
  and age (§5.11).
- **Benchmarking:** re-run with PostgreSQL, the API and the load generator
  on separate machines before reading anything into the absolute numbers.

## 7. Task status table

| Task | Status | Note |
|---|---|---|
| 1 | complete | schema, registration, login with BCrypt and JWT issuance (`aa3e975`) |
| 2 | complete | JWT validation, `[Authorize]`, claims-based current user (`169b238`, fixes `3da47ae`) |
| 3 | complete | search endpoint, caller excluded in SQL (`0c2393d`) |
| 4 | complete | age, gender, location filters (`0c2393d`; case-insensitive since `bb052c1`) |
| 5 | complete | education multi-select as one SQL `IN` (`0e36b37`) |
| 6 | complete | created-date range filter (`c5a4e4f`) |
| 7 | complete | last-login range filter, NULL never matches (`c5a4e4f`) |
| 8 | — | **does not exist in the brief**: it goes from 7 to 9 |
| 9 | complete | database-level pagination and total count (`f7b52ee`) |
| 10 | complete | whitelisted sorting (`f7b52ee`) |
| 11 | complete | React + TypeScript login and search screens (`faba4eb`) |
| 12 | complete | auth header, loading/error/empty states, 401 handling (`225b6d7`); e2e suite `618d6e6` |
| 13 | complete | 100k / 1M / 10M benchmark, plans, analysis (`360fcf5`, `494146a`, `644de19`); index re-measured (`0c8d131`) |
| 14 | complete | multi-tenancy: `tenants` table and tenant slug on register/login (`426b1b4`); tenant from the JWT claim only, EF global query filter, write guard, cross-tenant 404 (`638d4bb`); 10 integration tests including concurrent imports into both tenants, plus a negative control (`e8770b8`). Evidence: [docs/tenant-isolation.md](docs/tenant-isolation.md) |
| 15 | complete | the runbook: README and [docs/RUNBOOK.md](docs/RUNBOOK.md), with setup verified end to end on a fresh clone (`75cc95c`) |

**Bonus items.** These are the brief's five optional items: three done, two
not.

| Bonus item | Status |
|---|---|
| Swagger | **done**: Swagger UI at `/swagger`, Development only, with a bearer-token button for the protected endpoints (Task 1–2 commits) |
| tests | **done**: 22 Playwright browser tests (`618d6e6` onward) and 10 xUnit API integration tests for tenant isolation (`e8770b8`). No backend unit tests (§6) |
| docker-compose bringing up both containers | **not done**: `docker-compose.yml` defines PostgreSQL only, with no API service and no Dockerfile. It has never been run, because Docker is not installed in this environment |
| refresh tokens | **not done**: a single access token (`Jwt:ExpiresInSeconds`, default 3600 s); on expiry the user logs in again |
| debounced search + URL state sync | **done** (Task 11): search-as-you-type debounced at 400 ms (age fields search on blur); every filter, the sort and the page are synced to the URL, so they survive a refresh and can be shared |

## 8. AI usage disclosure

**Tool.** This project was built with an AI coding assistant: Claude Code,
running Anthropic's Claude Opus 5.5 model, in a terminal on the
development machine.

**What was AI-assisted.**

- **Tasks 1–2.** The source files existed before the assisted session
  began. They were source files only, with no project file. The assistant:
  - scaffolded the .NET project around them and set up the environment;
  - added the migration;
  - made them build;
  - fixed the bugs its verification found: problem+json content types,
    the 500 for a token without a tenant claim, and the 409 catching
    unrelated database errors (`3da47ae`).
- **Tasks 3–15.** The assistant wrote essentially all of it, from the
  author's task-by-task specifications:
  - the C# code, migrations and seed script;
  - the React/TypeScript frontend;
  - the Playwright suite and the xUnit tenant isolation tests;
  - the benchmark generator, harness and analysis scripts;
  - RESULTS.md and these documents.

**What the author decided.** The author:
- wrote the specification for each phase;
- fixed the design decisions in §5 and required that they not change (one
  table, `date_of_birth`, `tenant_id` from day one, per-tenant email,
  `ClockSkew = Zero`, the dummy-hash login, class-level `[Authorize]`,
  BCrypt 12);
- chose between the trade-offs the assistant presented (keeping the 409,
  `localStorage` per the brief, ascending age = youngest first);
- decided what was committed and pushed.

**How it was verified.** The standing rule was to report only observed
results. Every check was run, and its raw output reported, before work was
called done:

- status codes from curl;
- the SQL EF Core actually generated;
- `EXPLAIN (ANALYZE, BUFFERS)` plans;
- the e2e runs and the integration test runs;
- for Task 14, a negative control: the query filter deleted, all 10
  isolation tests seen to fail, the filter restored;
- the benchmark runs.

Every number in these documents comes from such a run, and the benchmark
tables are generated from the committed raw results.

That checking was **done by the assistant**, and **reviewed by the author
from its reports**. Separately from the e2e suite, no independent human
test pass of the API has been recorded.

When the assistant changed course on its own, it is recorded in the
history and in the documents. The main example: replacing the first
last-login index after measuring its COUNT regression (RESULTS.md §6).

**Commit attribution.**
- The commits were originally created with a `Co-Authored-By: Claude …`
  trailer.
- On 2026-12-22 the author asked for the trailers to be removed. The
  history was rewritten (`git filter-branch`) and force-pushed. **No
  commit carries a Co-Authored-By line**: 27 commits as of Task 14, and
  later commits were made without one.
- This section is the disclosure in their place.

**Time taken.** Roughly **11 hours** of working sessions over three days,
measured from the session log and commit times:

- **22 December, about 6.5 hours** (13:06–19:42 UTC): Tasks 1–13,
  including an unattended benchmark run of about 2 hours.
- **23 December, about 2.5 hours:** the last-login index experiment,
  which included two unattended 45-minute benchmark runs.
- **31 December (IST), about 2.5 hours:**
  - this documentation and its fresh-clone verification, about 1.5 hours;
  - Task 14, about 45 minutes. The commits are timestamped 19:46–20:15 UTC
    on 30 December, which is the early hours of the 31st in IST.

About 8 of the 11 hours were active back-and-forth. The rest was waiting
on unattended runs.
