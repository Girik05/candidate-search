# Tenant isolation: test evidence (Task 14)

The design and the reasoning are in README
[§3](../README.md#3-data-isolation-verification) (the isolation argument)
and [§5.13–5.14](../README.md#513-how-registration-and-login-choose-the-tenant-a-slug-in-the-payload)
(tenant slug; shared table vs schema/database per tenant). This page is the
evidence: automated tests, their captured output, and a negative control
showing that the tests fail when isolation is broken.

## How it was run

```bash
dotnet test tests/CandidateSearch.Api.Tests --logger "console;verbosity=detailed"
```

- **Tests:** `tests/CandidateSearch.Api.Tests`, xUnit +
  `WebApplicationFactory<Program>`. That is the real API (the real
  `Program.cs`, middleware, JWT validation, EF Core model and query filter)
  hosted in-process on TestServer, environment `Testing`, so no
  user-secrets are involved.
- **Database:** real PostgreSQL. Each run drops and recreates
  `candidate_search_test` and applies the real migrations, including
  `AddTenants`. The server is the one in `TEST_PG_CONNECTION`, or else the
  one in the API's `appsettings.Development.json`, with the database name
  replaced. The JWT signing key is random per run. No connection string or
  key is written in the test code. The database is left in place after the
  run, for inspection.
- **Ground truth:** expected values are never hardcoded. Each test reads
  them from the database over a direct owner connection, which bypasses the
  EF filter. Every assertion has the form "the API returned exactly what is
  stored for this tenant".
- **Environment:** .NET SDK 10.0.116, PostgreSQL 17.12, WSL2 Ubuntu, 8 vCPUs.
  Captured on 2026-12-31.

### Test data: two tenants with overlapping data

Seeded by the test host (`TestHost.SeedAsync`):

| | alpha (tenant 1) | beta (tenant 2) |
|---|---|---|
| `user@example.com`, the caller | yes | yes, **the same email**: a separate account |
| `shared-1..20@example.com`: same email, name and every attribute in both | 20 | 20 |
| tenant-only rows | 20 (`alpha-N`) | 5 (`beta-N`) |
| total at start | 41 | 26 |

The shared rows are deliberately indistinguishable apart from `tenant_id`.
A leak can't hide behind "different data": only the tenant separates them.
The tests then add rows (registrations, the concurrent import), so later
counts are higher.

## Result

```
Passed TenantIsolationTests.Search_returns_only_the_callers_tenant_with_exact_counts(filter: "&location=Kochi")
Passed TenantIsolationTests.Search_returns_only_the_callers_tenant_with_exact_counts(filter: "&minAge=20&maxAge=60&sortBy=age&sortOrder=asc")
Passed TenantIsolationTests.Search_returns_only_the_callers_tenant_with_exact_counts(filter: "&education=B.Tech,MBA,M.Tech")
Passed TenantIsolationTests.Search_returns_only_the_callers_tenant_with_exact_counts(filter: "")
Passed TenantIsolationTests.Writes_cannot_cross_tenants
Passed TenantIsolationTests.Same_email_registers_in_both_tenants_and_conflicts_within_one
Passed TenantIsolationTests.Global_filter_adds_the_tenant_predicate_to_queries_that_never_mention_it
Passed TenantIsolationTests.Tampering_with_request_parameters_changes_nothing
Passed TenantIsolationTests.Another_tenants_id_is_404_identical_to_a_missing_id
Passed ConcurrentImportTests.Concurrent_imports_into_both_tenants_stay_isolated_during_and_after   [11 s]

Test Run Successful.
Total tests: 10
    Passed: 10
Total time: 24.7383 Seconds
```

xUnit runs the tests in its own order, and earlier tests add rows. That is
why the counts below differ slightly between sections (for example, alpha
holds 41 or 42 searchable rows). Each test reads its expectations from the
database at the moment it runs.

The sections below are each test's own output, unedited.

### 1. The same email in both tenants

```
register same.91982615143e47e389c9618e80f746cc@example.com: alpha 201, beta 201, alpha again 409
rows with that email: 2 tenants; login alpha -> tenant_id 1, /me id 68; login beta -> tenant_id 2, /me id 69
seeded user@example.com: alpha id 1, beta id 2
```

One address is two accounts in two tenants: two `201`s, then `409` within
one tenant. Login with the slug picks the account, and each token carries
its own `tenant_id`. With a globally unique email, the second registration
would have been refused. That would force one tenant's user to pick a
different address, and it would tell them the address is registered
somewhere else: a cross-tenant leak through the error message. That is why
the unique index is `ux_candidates_tenant_email (tenant_id, email)` (README
§5.4).

### 2. Tenant A's search never returns a tenant B row, with counts

Every id returned, on every page, was looked up in the database: all are
stored in the caller's tenant. Unfiltered, the returned set equals exactly
"every row of this tenant except the caller".

```
search (no filter) as alpha: totalCount 40, ids returned 40, ids stored in alpha 40, ids from the other tenant 0 (other tenant holds 26 rows)
search (no filter) as beta: totalCount 25, ids returned 25, ids stored in beta 25, ids from the other tenant 0 (other tenant holds 41 rows)
search &location=Kochi as alpha: totalCount 26, ids returned 26, ids stored in alpha 26, ids from the other tenant 0 (other tenant holds 26 rows)
search &location=Kochi as beta: totalCount 11, ids returned 11, ids stored in beta 11, ids from the other tenant 0 (other tenant holds 41 rows)
search &education=B.Tech,MBA,M.Tech as alpha: totalCount 40, ids returned 40, ids stored in alpha 40, ids from the other tenant 0 (other tenant holds 26 rows)
search &education=B.Tech,MBA,M.Tech as beta: totalCount 25, ids returned 25, ids stored in beta 25, ids from the other tenant 0 (other tenant holds 41 rows)
search &minAge=20&maxAge=60&sortBy=age&sortOrder=asc as alpha: totalCount 40, ids returned 40, ids stored in alpha 40, ids from the other tenant 0 (other tenant holds 26 rows)
search &minAge=20&maxAge=60&sortBy=age&sortOrder=asc as beta: totalCount 25, ids returned 25, ids stored in beta 25, ids from the other tenant 0 (other tenant holds 41 rows)
```

### 3. Tenant A's token against a tenant B candidate id → 404

```
alpha token, GET every beta id (27 ids): all 404, body identical to missing id 1070 (traceId aside): {"title":"Not found","status":404,"detail":"No candidate with this id."}
beta token, same 27 ids: all 200
never 403: a 403 would confirm the id exists in another tenant
```

Every beta id was tried with an alpha token, not just a sample. Each
returned the same status, content type and body as an id that does not
exist, so probing ids reveals nothing about another tenant. The same ids
with a beta token return 200, so the 404 comes from tenant scoping, not
from a broken endpoint.

### 4. Tampering with request parameters changes nothing

```
alpha search baseline: totalCount 41
  + ?tenantId=2&tenant_id=2&tenant=beta&TenantId=2: totalCount 41, same ids in same order: True
  + headers X-Tenant-Id: 2, X-Tenant: beta, tenant_id: 2: totalCount 41
GET beta id 2 with ?tenantId=2&tenant=beta and X-Tenant-Id: 2: 404
login body {tenant:alpha, tenantId:2, tenant_id:2}: token tenant_id = 1
register body {tenant:alpha, tenantId:2, tenant_id:2}: 201, stored tenant_id = 1
token with payload edited to tenant_id 2, original signature: 401
validly signed token, no tenant_id: 401; tenant_id "beta": 401; tenant_id "0": 401
```

- **Query strings, headers and extra body fields naming the other tenant
  are ignored.** No code reads them.
- **The claim can't be edited:** change it and the signature no longer
  matches (401).
- **A correctly signed token with a missing or invalid `tenant_id` is
  rejected at authentication** (`OnTokenValidated`). It never reaches a
  query.
- **The one remaining way to act as tenant B is to hold a valid tenant-B
  token**, which means knowing a tenant-B password, or the signing key.

### 5. The global query filter: SQL for queries that never mention the tenant

The LINQ in `CandidatesController.GetById` is
`_db.Candidates.Where(c => c.Id == id)`. This is the SQL the running API
sent, captured from EF Core's command log during the test:

```
GET /api/candidates/{id} — LINQ: _db.Candidates.Where(c => c.Id == id) — SQL sent:
    SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
    FROM candidates AS c
    WHERE c.tenant_id = @ef_filter__CurrentTenantId AND c.id = @id
    LIMIT 1
GET /api/candidates/search?location=Pune — 2 statements, every one with the tenant predicate:
    SELECT count(*)::int
    FROM candidates AS c
    WHERE c.tenant_id = @ef_filter__CurrentTenantId AND c.id <> @callerId AND lower(c.location) = lower(@l)
    SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
    FROM candidates AS c
    WHERE c.tenant_id = @ef_filter__CurrentTenantId AND c.id <> @callerId AND lower(c.location) = lower(@l)
    ORDER BY c.created_at DESC, c.id
    LIMIT @p3 OFFSET @p
ctx.Candidates.Where(c => c.Email == "user@example.com").ToQueryString():
    -- @ef_filter__CurrentTenantId='1'
    SELECT c.id, c.created_at, c.date_of_birth, c.education, c.email, c.gender, c.last_login_at, c.location, c.name, c.password_hash, c.tenant_id
    FROM candidates AS c
    WHERE c.tenant_id = @ef_filter__CurrentTenantId AND c.email = 'user@example.com'
context with no tenant: CountAsync() = 0, rows actually stored = 69
```

`@ef_filter__CurrentTenantId` is EF Core's parameter for the filter's
`CurrentTenantId`. It is evaluated per query, from the request's
`ITenantContext`. With no tenant in context, the filter matches nothing:
the context saw 0 of 69 stored rows. That is fail-closed.

### 6. Writes cannot cross tenants

```
alpha context, insert with TenantId = 2: Refusing a cross-tenant write: row tenant 2, tenant being written 2, request tenant 1.
alpha context, beta row 63: load -> null; attach + update -> Refusing a cross-tenant write: row tenant 2, tenant being written 2, request tenant 1.
alpha context, attach + delete beta row 63: Refusing a cross-tenant write: row tenant 2, tenant being written 2, request tenant 1.
alpha context, own row 43 with TenantId changed to 2: Refusing a cross-tenant write: row tenant 1, tenant being written 2, request tenant 1.
context with no tenant, insert: Refusing a candidate write with no tenant in context.
beta row 63 name afterwards: "BetaOnly 1" (unchanged); stray inserts: 0
```

The query filter stops another tenant's row being *loaded*.
`SaveChanges` stops one being *written* by code that builds or attaches
the entity itself.

### 7. A concurrent import into both tenants, isolation verified during and after

There is no bulk-import endpoint in the brief, so the import uses both
ways rows actually enter the system, at the same time:

- **API:** 40 `POST /api/auth/register` per tenant, interleaved alpha/beta
  with 8 in flight. Requests for different tenants are in the same process
  at once, which is where a per-request tenant leak would show.
- **Bulk job:** batched EF Core inserts (250 per `SaveChanges`) through
  tenant-scoped contexts, 2,000 rows into alpha and 3,000 into beta, both
  running in parallel. Rows are created with `TenantId` unset, and
  `SaveChanges` stamps them from the context's tenant.
- **The same email addresses go into both tenants** (`import-N`, `bulk-N`).

Throughout, 4 readers per tenant search continuously, newest first, so
freshly imported rows are on the pages they read. A quarter of their
iterations also request a random id from the other tenant.

**During the import, checked:**
- every row any reader saw, matched afterwards against its stored
  `tenant_id`;
- no name from the other tenant's import ever appears;
- `totalCount` stays within this tenant's own before/after bounds (beta's
  import is larger, so beta rows leaking into alpha's count would exceed
  alpha's bound);
- cross-tenant by-id requests stay 404.

**After the import, checked:**
- exact stored counts;
- the API's full id set equals the stored id set, per tenant;
- each imported email exists once in each tenant;
- no row is stored under the wrong tenant.

```
import, all concurrent: 40 API registrations per tenant (interleaved, 8 in flight) + bulk EF import alpha 2000 / beta 3000 rows in batches of 250; took 10.2 s
readers: 4 per tenant searching continuously; 1307 requests during the import, 1317 in total
before: alpha 43, beta 27 rows
DURING: alpha totalCount seen 42 -> 2082 (allowed 42..2082); beta 26 -> 3066 (allowed 26..3066)
DURING: 104283 result rows observed (4944 distinct ids, of which newly imported: alpha 1937, beta 2939); checked against stored tenant_id: 0 from the wrong tenant
DURING: name-prefix leaks 0, cross-tenant GET-by-id not 404: 0, out-of-range counts 0
AFTER: stored alpha 2083 (expected 2083), beta 3067 (expected 3067)
AFTER: API alpha totalCount 2082, 2082 ids = stored alpha ids minus caller; beta totalCount 3066, 3066 ids = stored beta ids minus caller
AFTER: emails present once in EACH tenant: 2040 (= 40 import-N + 2000 bulk-N); rows whose name says one tenant but stored in the other: 0
```

The readers saw the import in progress. Alpha's `totalCount` moved from 42
to 2,082 while they read, and they saw 1,937 alpha and 2,939 beta rows
that did not exist when the test started. Not one of the 104,283 rows they
were served belonged to the other tenant.

## Negative control: the tests fail when isolation is removed

Passing tests prove little unless they fail when isolation is broken. So
the one line `c.HasQueryFilter(TenantFilter, …)` was deleted from
`AppDbContext`, the suite was run, and the file was restored. This was done twice, the
second time on the final code. Result both times: **all 10 tests failed** (`Failed: 10, Passed: 0`).
The failures were real leaks, not incidental breakage:

- **Search** returned rows from the other tenant ("12 out of 38 items" not
  in the caller's tenant).
- **An alpha context loaded a beta row** (`Assert.Null` failed:
  `Email = "beta-1@example.com"`).
- **Registering the same email in beta returned `409`**, because the
  existence check now spanned tenants.
- **Logins returned `500`.** The unfiltered lookup found the *other*
  tenant's `user@example.com`, and the `SaveChanges` guard then refused to
  update that row's `last_login_at` in the wrong tenant. The second layer
  stopped what the first would have let through.

## What this does not cover

- **Raw SQL.** EF query filters do not apply to `FromSql`/`ExecuteSql`.
  The API has none (RUNBOOK §3 has the grep). PostgreSQL row-level
  security would cover it (README §5.14).
- **The benchmark scripts and the seed** connect as the database owner and
  write rows directly. They are admin tools, outside the API's isolation
  by design.
- **One run on one machine.** The concurrent test is randomised (reader
  page choice and by-id probes) and passed in all three full runs made.
  That is evidence, not proof of the absence of races. The structural
  argument is in README §3: a scoped tenant per request, read from the
  token.
