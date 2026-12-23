# Candidate Search

Backend: ASP.NET Core Web API · PostgreSQL · EF Core · JWT · BCrypt (`src/`)
Frontend: React · TypeScript · Vite (`frontend/`)

## 1. Prerequisites

Developed and tested on **WSL2, Ubuntu 26.04**, with these versions:

| Tool | Version | Notes |
|---|---|---|
| .NET SDK | 10.0.116 | `sudo apt-get install dotnet-sdk-10.0`, from **Ubuntu's own archive**. Microsoft's apt feed has no .NET packages for Ubuntu 24.04 and later. |
| dotnet-ef | 10.0.16 | Pinned in `dotnet-tools.json`; run `dotnet tool restore`. A global dotnet-ef 11 is a major version ahead of EF Core 10. |
| PostgreSQL | 17 | `docker compose up -d`, or a local install with user/password `postgres`/`postgres` and database `candidate_search`, which needs no config change. |
| Node.js | v26.15.1 (LTS) | Linux build in `~/.local/node`; see below. |
| Chromium libs | `libnss3` | Only for the e2e suite: `sudo apt-get install -y libnss3`. |

**Keep the repository on the Linux filesystem** (e.g. `~/projects/candidate-search`),
not under `/mnt/c`. Files under `/mnt/c` are reached through WSL's 9p bridge:
- Vite never sees changes made from Windows, so it serves stale code until
  restarted;
- builds and `npm install` are several times slower;
- any performance measurement is distorted.

**Node on WSL: the Windows-npm-on-PATH problem.** WSL appends the Windows
`PATH` to the Linux one. On a machine with Node installed for Windows but
not in WSL, `npm` inside WSL silently resolves to
`/mnt/c/Program Files/nodejs/npm`. That npm installs **Windows** native
binaries (esbuild, rollup) into a Linux project, and the build breaks in
confusing ways.

The fix used here: install the official Linux build into your home
directory (no sudo), verify its checksum, and put it **first** on `PATH`:

```bash
V=v26.15.1; F=node-$V-linux-x64.tar.xz
mkdir -p ~/.local && cd ~/.local
curl -fsSLO https://nodejs.org/dist/$V/$F
curl -fsSL https://nodejs.org/dist/$V/SHASUMS256.txt | grep " $F\$" | sha256sum -c -   # must print: OK
mkdir -p node && tar -xJf $F -C node --strip-components=1 && rm $F
echo 'export PATH="$HOME/.local/node/bin:$PATH"' >> ~/.profile && . ~/.profile
command -v node npm   # must be ~/.local/node/bin/..., NOT /mnt/c/...
```

nvm, or `appendWindowsPath=false` in `/etc/wsl.conf`, also works. What
matters is that `command -v npm` points inside Linux.

The project was originally scaffolded with
`dotnet new webapi -n CandidateSearch.Api --use-controllers`. Everything
that produced is committed, so there is nothing to scaffold.

NuGet packages float on the `10.*` line. Unpinned `dotnet add package`
would pull the 11.x packages, which require .NET 11.

## 2. Start PostgreSQL

```bash
docker compose up -d
```

## 3. Create the schema and seed it

The migrations are committed, so this applies them rather than creating
them. `dotnet tool restore` installs the pinned `dotnet-ef` from
`dotnet-tools.json`.

```bash
dotnet tool restore
cd src/CandidateSearch.Api
dotnet ef database update
cd ../..
psql -h localhost -U postgres -d candidate_search -f seed/seed.sql
# or: docker compose exec -T db psql -U postgres -d candidate_search < seed/seed.sql
```

`seed/seed.sql` is idempotent: it upserts on `(tenant_id, email)` and
touches no other rows. It loads 16 candidates covering every search edge
case: age boundaries at exactly 25 and 32 and one day either side,
inclusive-day `created_at` boundaries, NULL `last_login_at` /
`date_of_birth` / `education`, a lowercase-stored location, and a second
tenant. Every seeded password is `Password@123`. Log in as
`user@example.com` to be "the caller".

## 4. Run

```bash
cd src/CandidateSearch.Api
dotnet run --urls http://localhost:5000   # the examples below and frontend/.env.example use :5000
```

Swagger: `http://localhost:5000/swagger`. A plain `dotnet run` uses the
port from `Properties/launchSettings.json`.

## 5. Verify Task 1

```bash
# register — expect 201
curl -i -X POST http://localhost:5000/api/auth/register \
  -H "Content-Type: application/json" \
  -d '{"email":"user@example.com","password":"Password@123","name":"Anjali",
       "dateOfBirth":"1998-04-12","gender":"Female",
       "location":"Kochi","education":"M.Tech"}'

# same email again — expect 409
# weak password — expect 400 with a validation body
# login, right password — expect 200 {token, expiresIn}
curl -i -X POST http://localhost:5000/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"user@example.com","password":"Password@123"}'

# login, wrong password — expect 401, same message as unknown email
```

Check the hash is real, and that `last_login_at` moved:

```sql
SELECT email, left(password_hash, 7) AS algo, created_at, last_login_at
FROM candidates;
```

`algo` must read `$2a$12$` — never the plain password.

## Configuration

No secrets in source. `appsettings.Development.json` holds local-only values;
for anything else use environment variables or user-secrets:

```bash
dotnet user-secrets init
dotnet user-secrets set "Jwt:SigningKey" "<a 32+ char random string>"
dotnet user-secrets set "ConnectionStrings:Postgres" "<connection string>"
```

## 6. Verify Task 2

```bash
TOKEN=$(curl -s -X POST http://localhost:5000/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"user@example.com","password":"Password@123"}' | jq -r .token)

# no token            -> 401 problem+json
curl -i http://localhost:5000/api/candidates/me

# malformed token     -> 401, not 500
curl -i http://localhost:5000/api/candidates/me -H "Authorization: Bearer not-a-jwt"

# wrong signature     -> 401
curl -i http://localhost:5000/api/candidates/me -H "Authorization: Bearer $TOKEN.tampered"

# valid token         -> 200 with the caller's own profile
curl -i http://localhost:5000/api/candidates/me -H "Authorization: Bearer $TOKEN"
```

Expiry: set `Jwt:ExpiresInSeconds` to `5`, log in, wait six seconds, call
`/api/candidates/me`. Expect 401 and an `x-token-expired: true` header.
With the default `ClockSkew` it would still have worked for five more minutes.

## 7. Candidate search — `GET /api/candidates/search` (Tasks 3-10)

Requires a bearer token (no token → `401`). Every parameter is optional and a
filter is applied only when its parameter is supplied.

| Parameter | Meaning |
|---|---|
| `minAge`, `maxAge` | 0–150; `minAge` ≤ `maxAge` |
| `gender` | one of the gender vocabulary, any casing; unknown value → `400` |
| `location` | free text, case-insensitive |
| `education` | comma-separated multi-select from the education vocabulary, any casing, e.g. `b.tech,MBA`; unknown value → `400` |
| `createdFrom`, `createdTo` | `yyyy-MM-dd`, inclusive, UTC days; from ≤ to |
| `lastLoginFrom`, `lastLoginTo` | `yyyy-MM-dd`, inclusive, UTC days; from ≤ to; **never matches a NULL `last_login_at`** |
| `page` | default `1`, must be ≥ 1 |
| `pageSize` | default `20`, must be 1–100. Above 100 is a `400`, not silently clamped |
| `sortBy` | `createdAt` \| `lastLoginAt` \| `age`, case-insensitive; default `createdAt`; anything else is a `400` |
| `sortOrder` | `asc` \| `desc`, case-insensitive; default `desc` |

Response:

```json
{ "page": 1, "pageSize": 20, "totalCount": 14,
  "items": [ { "id": 2, "name": "Asha", "age": 25, "education": "B.Tech",
               "location": "Kochi", "createdAt": "…", "lastLoginAt": "…" } ] }
```

Invalid paging or sort input, a reversed range, or a malformed date returns
`400` ValidationProblemDetails before any SQL runs.

**Everything runs in PostgreSQL.** The action builds one `IQueryable`, every
filter adds a `Where` to it, and it is materialised once at the end. There is
no `ToList`/`AsEnumerable` before the final projection, and no LINQ-to-Objects
filtering anywhere. The projection selects only the response columns, never
`password_hash`.

**The caller is excluded in SQL** (Task 3): `WHERE c.id <> @callerId`, with the
id read from the JWT via `ICurrentUser`. It is never filtered out of the
results afterwards. Results are also scoped to the caller's `tenant_id`.

**Age filters become `date_of_birth` ranges.** The boundary dates are computed
in C# from today's UTC date, and the column is compared against them as
parameters:

- `minAge = N` → `date_of_birth <= today − N years` (has had their Nth birthday)
- `maxAge = M` → `date_of_birth >  today − (M + 1) years` (hasn't had their
  (M+1)th birthday yet)

Both bounds are inclusive: someone who turned 25 today matches `minAge=25`,
and someone whose 33rd birthday is tomorrow matches `maxAge=32`. No function
is applied to the column, so `ix_candidates_tenant_dob` can serve the range.
A candidate with no date of birth never matches an age filter. `age` in the
response is computed from the fetched `date_of_birth` using the same
birthday rule.

**Matching ignores case, handled differently for the two kinds of field.**

- **`education` and `gender` are controlled vocabularies.** The lists are in
  `Domain/CandidateVocabulary.cs`. They are normalised to canonical casing
  **on write**: registration stores `b.tech` as `B.Tech`, and the
  `NormaliseVocabularyAndLowerLocationIndex` migration rewrote existing rows.
  Search accepts any casing, maps it to the canonical form in C#, then
  matches **exactly**, so the plain `(tenant_id, education)` /
  `(tenant_id, gender)` indexes and the single `IN` still apply. A value
  outside the vocabulary is a `400`, both at registration and in search.
  The migration leaves a stored value that matches no entry (e.g.
  `B.Sc (Hons)`) unchanged; it can't be searched for until it is corrected.
- **`location` is free text**, so it can't be canonicalised. It is matched
  as `lower(location) = lower(@location)`, with both sides lowered by
  PostgreSQL, and served by a functional index:
  `ix_candidates_tenant_location_lower ON candidates (tenant_id, lower(location))`.
  EF Core can't model an expression index, so the migration creates it in
  raw SQL. `lower()` is mapped as an EF database function
  (`Data/PgFunctions.cs`). Otherwise EF would compute `@location.ToLower()`
  in .NET, using the current culture, and send the already-lowered value.
  `EXPLAIN` on 200k rows confirms the count query does
  `Index Scan using ix_candidates_tenant_location_lower`.
  The old `ix_candidates_tenant_location` no longer serves search; it
  could be dropped.

**`GET /api/candidates/filter-options`** (`[Authorize]`, like every candidate
endpoint) returns `{ "educations": [...], "genders": [...] }` straight from
`CandidateVocabulary`, in canonical casing and display order. The frontend
renders its education checkboxes and gender dropdown from it, so the lists
exist only in the backend. Adding a degree means editing one file. Any
existing rows with a new casing would need a normalising migration, like
the first one.

**Education is one SQL `IN`.** The parameter is split on commas, each value
is trimmed and mapped to its canonical casing, empty entries and duplicates
are dropped, and the result becomes a single
`WHERE education IN (@educations1, @educations2, …)`. It is never one query
per value, a chain of ORs, or an in-memory filter.

- **An empty list means no filter.** If `education` is present but parses to
  nothing (`education=`, `education=,,`), it is treated as if it were
  omitted, not as "match nothing". A cleared multi-select in a UI sends
  exactly this, and the user means "any education".
- **A NULL education never matches.**
- **Values can't contain commas**, since the comma is the separator.
- **Why the query uses `EF.MultipleParameters`.** Npgsql's default
  translation of `list.Contains(column)` is
  `education = ANY(@array) OR (education IS NULL AND array_position(@array, NULL) IS NOT NULL)`.
  The second arm appears because the column is nullable, and that `OR`
  works against `ix_candidates_tenant_education`. Expanding to one
  parameter per value gives a plain `IN` with no null arm. The cost is that
  each list length gets its own cached plan, which is fine for a handful of
  values.

**Date ranges are inclusive, by calendar day, in UTC.** `createdTo=2026-09-22`
includes everything on the 22nd, up to `23:59:59.999…`. The upper bound is
`created_at < 2026-09-23T00:00:00Z` (the start of the next day), not
midnight of the 22nd, which would drop the whole day. `lastLoginFrom` /
`lastLoginTo` follow the same rule. The dates are interpreted as UTC days;
a client in another timezone should convert before calling.

**A NULL `last_login_at` never matches a last-login filter.** A candidate who
has never logged in is excluded whenever `lastLoginFrom` or `lastLoginTo` is
supplied, as the brief instructs. This is explicit in the code and the SQL
(`last_login_at IS NOT NULL`), rather than left to how SQL compares NULLs.
Without a last-login filter, those candidates are returned as normal, with
`lastLoginAt: null`.

**Pagination happens in the database.** `COUNT(*)` runs on the filtered query
before paging, then `ORDER BY … LIMIT @pageSize OFFSET (page-1)*pageSize`
fetches only the requested page. That is exactly **two SQL statements per
request**. A `page` past the end returns `items: []` with the true
`totalCount`.

**Sorting is a whitelist.** `sortBy` / `sortOrder` are matched against fixed
literals in one `switch`, and each case maps to a typed `OrderBy`. The
parameter is never put into SQL or into a dynamic LINQ string, and the
validator uses the same whitelist, so an unknown value is a `400`, not a
silent fallback.

- **Every sort ends with `ThenBy(id)`.** When values tie (same `created_at`,
  same birthday), the order is still fixed, so a row can't repeat or go
  missing between pages.
- **`age` sorts by `date_of_birth` in the opposite direction.** Ascending
  age (youngest first) is `date_of_birth DESC`. Descending age (oldest
  first) is `date_of_birth ASC`.
- **NULLs sort last** for `lastLoginAt` and `age`, in both directions
  (`ORDER BY col IS NULL, col …`). PostgreSQL's default puts NULLs first on
  `DESC`, which would open "most recently active" with everyone who never
  logged in. The cost is that the leading `IS NULL` key stops the plain
  `(tenant_id, last_login_at)` / `(tenant_id, date_of_birth)` indexes from
  supplying the order. If Task 13 shows it matters, an expression index on
  `(tenant_id, (last_login_at IS NULL), last_login_at DESC)` matches that
  `ORDER BY` exactly. The default sort (`created_at`, which is `NOT NULL`)
  has no such key and is index-friendly.

**Proof it runs in PostgreSQL.** This SQL was captured from the EF Core log
for a single request with every filter set. Parameter values in the log
are **off by default**, because they would include emails and bcrypt
hashes. They were switched on for this one capture with the opt-in flag
`Database__EnableSensitiveDataLogging=true`, which is only honoured in
Development. Note the lowercase/mixed-case inputs:

`GET /api/candidates/search?minAge=20&maxAge=40&gender=Female&location=kochi&education=b.tech,MBA&createdFrom=2026-01-01&createdTo=2026-12-31&lastLoginFrom=2026-01-01&lastLoginTo=2026-12-31&sortBy=lastLoginAt&sortOrder=desc&page=1&pageSize=10`

It produced exactly two statements. Parameter values from the log:

- `@bornOnOrBefore='2006-12-22'`, `@bornAfter='1985-12-22'`
- `@g='Female'`, `@l='kochi'`
- `@educations1='B.Tech'`, `@educations2='MBA'` (canonicalised from `b.tech`)
- `@p12=10`, `@p=0`

```sql
-- 1) total count
SELECT count(*)::int
FROM candidates AS c
WHERE c.tenant_id = @tenantId AND c.id <> @callerId AND c.date_of_birth <= @bornOnOrBefore AND c.date_of_birth > @bornAfter AND c.gender = @g AND lower(c.location) = lower(@l) AND c.education IN (@educations1, @educations2) AND c.created_at >= @start AND c.created_at < @end AND c.last_login_at IS NOT NULL AND c.last_login_at >= @start9 AND c.last_login_at < @end10

-- 2) the page
SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.tenant_id = @tenantId AND c.id <> @callerId AND c.date_of_birth <= @bornOnOrBefore AND c.date_of_birth > @bornAfter AND c.gender = @g AND lower(c.location) = lower(@l) AND c.education IN (@educations1, @educations2) AND c.created_at >= @start AND c.created_at < @end AND c.last_login_at IS NOT NULL AND c.last_login_at >= @start9 AND c.last_login_at < @end10
ORDER BY c.last_login_at IS NULL, c.last_login_at DESC, c.id
LIMIT @p12 OFFSET @p
```

Every filter is in the `WHERE`, education is one `IN`, the caller is
excluded by `c.id <> @callerId`, and the `SELECT` lists only the response
columns (`date_of_birth` is fetched so `age` can be computed for the page's
rows; `password_hash` is never selected).

## 8. Frontend — React + TypeScript (Tasks 11-12)

A separate project in [`frontend/`](frontend/README.md):

```bash
cd frontend
cp .env.example .env    # VITE_API_BASE_URL=http://localhost:5000
npm install
npm run dev             # http://localhost:5173 — log in as user@example.com / Password@123
```

The API's CORS policy allows only the origins in `Cors:Origins`
(`http://localhost:5173`). It also exposes `x-token-expired`, so the
frontend can tell "session expired" apart from "please log in".

**Browser end-to-end tests** (Playwright, real browser + real API +
PostgreSQL) run with `cd frontend && npm run e2e`. One-time setup and what
the suite covers are in
[frontend/README.md](frontend/README.md#end-to-end-tests).

## 9. Scalability benchmark (Task 13)

[`benchmark/`](benchmark/README.md) holds the staged data generation
(100k → 1M → 10M rows, via `generate_series`), the search and
concurrent-insert load harness, and the query-plan analysis.
**Results, plans and bottlenecks are in
[benchmark/RESULTS.md](benchmark/RESULTS.md).**

The benchmark also added `GET /api/candidates/search/keyset`, a keyset
(cursor) pagination **alternative** to the OFFSET search, which is
unchanged. It takes the same filters, returns
`{ pageSize, items, nextCursor }`, and runs no COUNT and no OFFSET.

After the benchmark, one of its recommendations was implemented and
re-measured: `ix_candidates_tenant_last_login_sort`, migration
`LastLoginSortIndex`. It is an expression index for `sortBy=lastLoginAt desc`.
At 10M rows it improved that scenario's p95 3.7×, for about 21% lower insert
throughput (RESULTS.md §6).

## Assumptions (Tasks 1-2)

- **Candidates are the users.** Registration creates the searchable profile and
  the login account in one table. This makes Task 3's "exclude me from my own
  results" a single `WHERE id <> @me` instead of a join.
- **Date of birth is stored, not age.** A stored age is stale the next day.
  `minAge`/`maxAge` in Task 4 becomes a range over `date_of_birth`, which can
  use an index.
- **Email is unique per tenant, not globally** — `ux_candidates_tenant_email`.
  Task 14 needs this; retrofitting it after seeding 10M rows does not.
- **Registration takes email + password only.** The brief's own `/register`
  example posts just those two, so profile fields are optional and nullable.
  Search filters apply "only when supplied", so a null never matches a filter.
- **`[Authorize]` sits on the controller class**, not on each action, so a new
  endpoint is protected by default instead of by someone remembering.
- **The brief has no Task 8.** It goes 7 → 9. Nothing has been assumed about
  what was intended.

## Technical decisions & trade-offs

### 1. `409 Conflict` on duplicate registration vs. the login timing protection

Login is built so it does not reveal which emails have accounts: an unknown
email is verified against a dummy BCrypt hash of the same cost (work factor
12). The wrong-password and unknown-email cases return the same body and take
the same time (both measured at roughly 0.45–0.53 s).

`/register` undoes some of that. The brief requires a `409` for an email that
is already registered, so anyone can find out whether an address has an
account by trying to register it. The 409 is also faster than a 201, because
it returns before hashing, but that adds nothing, since the status code
already gives the answer away.

I kept the 409 because the spec requires it, and I chose not to quietly
deviate from it. The usual alternative is to return the same `202 Accepted`
for every registration and email the person ("you already have an account"
or "confirm your address"). That needs an email-verification flow the brief
doesn't include. Mitigations that are compatible with a 409:

- rate-limit `/register` and `/login` per IP and per email, so checking
  addresses in bulk is slow;
- alert on high 409 rates.

### 2. `ClockSkew = TimeSpan.Zero` and the `nbf` risk across servers

The JWT bearer default `ClockSkew` is 5 minutes, which means an "expired"
token keeps working for up to five more minutes. Setting it to zero makes
`expiresIn` mean exactly what it says. The expiry test (5 s token, call after
6 s → `401` + `x-token-expired: true`) only passes because of this.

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

### 3. One `candidates` table is both the login account and the profile

Every registered user is a candidate, and every candidate can log in, so one
row per person is the simplest model that fits. The payoff is in the search
path. Excluding yourself from your own results (Task 3) is
`WHERE id <> @me` on the table being searched, with no join to a `users`
table on the hottest query in the system.

The costs, which I accept:

- **Credentials live next to profile data.** `password_hash` must never be
  returned by accident, so every read projects explicit columns (see
  `/api/candidates/me`) instead of returning the entity.
- **Wider rows.** The hash (~60 bytes) adds width to every row a search
  scans at the 10M-row scale.
- **Non-candidate users** (recruiters, admins) would need a separate
  table or role later. Nothing in Tasks 1-2 calls for one.

### 4. `date_of_birth` is stored, not `age`

Age changes every day, so a stored age starts going stale the day after it
is written. It can't be a generated column either: PostgreSQL requires
generated columns to be immutable, and age depends on `current_date`.

Storing the date means the `minAge` / `maxAge` filters become a range on
`date_of_birth`, which can use an index:

- `minAge = N` → `date_of_birth <= today - N years`
- `maxAge = M` → `date_of_birth >  today - (M + 1) years`

That range is served by `ix_candidates_tenant_dob (tenant_id, date_of_birth)`.
Computing `age(date_of_birth)` in the `WHERE` clause instead would force a
scan of every row. The trade-off is privacy: a full date of birth is more
sensitive than an age, so it is only ever returned to its owner.

### 5. `tenant_id` from day one

Multi-tenancy is a later task (Task 14), but the column exists now:

- `tenant_id integer NOT NULL` on `candidates`;
- it is the leading column of every index;
- email uniqueness is per tenant: `ux_candidates_tenant_email (tenant_id, email)`.

Until then the tenant is hardcoded to `1` in exactly one place
(`AuthController.CurrentTenantId`). It is written into the JWT as a
`tenant_id` claim, and `/me` already filters on the claim.

Adding it later would mean adding a column to a table with millions of rows,
backfilling it, and rebuilding every index, including the unique constraint,
because "unique email" changes meaning. Doing it now costs 4 bytes per row
and one leading index column. When tenancy becomes real, the hardcoded `1` is
replaced by tenant resolution, and a global query filter (or PostgreSQL
row-level security) makes the scoping impossible to forget.

### 6. Known limitations of the search (current behaviour, kept deliberately)

**`COUNT(*)` on every request is the main cost at scale.** Each search runs
an exact `COUNT(*)` over the filtered set before fetching the page. With
selective filters an index serves that cheaply. With broad or no filters
across millions of rows, PostgreSQL still has to visit every matching row,
and that count will dominate response time. `OFFSET` has the same problem
on deep pages: page 50,000 makes PostgreSQL produce and discard 999,980
rows first. The standard fixes are:

- **keyset (cursor) pagination**: `WHERE (created_at, id) < (@lastCreatedAt, @lastId) ORDER BY created_at DESC, id LIMIT 20`.
  The sort is already `… , id`, so the tiebreaker it needs is in place.
  Cost per page stays constant however deep you go.
- **estimated counts**: `pg_class.reltuples` for unfiltered totals, or
  `EXPLAIN`'s row estimate. Alternatively, count exactly only up to a cap
  ("10,000+").

Task 13 will measure this on the large dataset before either is adopted.

**`totalCount` and `items` are not read in one transaction.** They are two
separate statements, so an insert or delete committed between them can
leave `totalCount` one row out from what the pages contain. That is
acceptable for a search screen:

- the numbers are only ever briefly out of step, and the next request
  corrects them;
- nothing downstream relies on the two matching exactly;
- making them consistent would mean wrapping every search in a
  `REPEATABLE READ` transaction: two extra round trips and a held snapshot
  on the hottest endpoint, all for a cosmetic guarantee;
- at scale the count is likely to become an estimate anyway (see above).

**Education values cannot contain commas.** The multi-select is one
comma-separated query parameter, so a comma always separates two values.
That is a property of the parameter format, and the controlled vocabulary
contains no commas. If a value ever needs one, the fix is the repeated
parameter form (`?education=A&education=B`), not escaping.

**All date handling is UTC.** This covers "today" for age calculations
(minAge/maxAge boundaries and the `age` in the response) and the
inclusive day boundaries of `createdFrom/To` and `lastLoginFrom/To`.
Concretely, a recruiter in IST (UTC+5:30) searching at 01:00 local time on
the 23rd is still on the **22nd** in UTC. So:

- `createdTo=<their today>` covers a UTC day that ended 5½ hours before
  their local midnight;
- a candidate whose birthday is "today" for them doesn't count as a year
  older until 05:30 local time.

A production system would take the client's timezone, sent per request,
or a tenant-level timezone setting. It would compute "today" and the day
boundaries in that zone, then convert to UTC instant ranges for the query.

**Why the education filter uses `EF.MultipleParameters` rather than
`= ANY(@arr)`.** The brief accepts "the EF Core Contains-over-a-list
equivalent", so Npgsql's default translation of `list.Contains(column)`,
`education = ANY(@arr)`, would have been compliant. I didn't stay with it
because, for a nullable column, Npgsql emits:

```sql
education = ANY(@arr) OR (education IS NULL AND array_position(@arr, NULL) IS NOT NULL)
```

The extra NULL `OR` arm gets in the way of `ix_candidates_tenant_education`.
`EF.MultipleParameters` expands the list into one parameter per value,
each known to be non-null, which gives a plain
`education IN (@educations1, @educations2, …)` with no OR arm. The cost:
each distinct list length is a different SQL text, so it gets its own
cached plan (`IN` with 1, 2, 3 … values). For a multi-select of a handful
of education levels, that is a small, bounded number of plans.

### 7. Frontend trade-offs and environment notes

**The JWT is in `localStorage`, which is exposed to XSS. That is
spec-compliant and deliberate.** The brief says to store the token in local
or session storage, and the app does exactly that (`frontend/src/auth/token.ts`).

The cost is real: any script that runs on the page, through an XSS hole or
a compromised dependency, can read the token and use it until it expires.
React's escaping of rendered text and a strict dependency set reduce that
risk, but don't remove it.

The production answer is an **httpOnly, Secure, SameSite cookie** that page
JavaScript cannot read, plus **CSRF protection** (an anti-forgery token or
double-submit cookie), since the browser then attaches the credential by
itself. It wasn't built because it means deviating from the stated spec.
It would also change the API's auth contract (cookie instead of
`Authorization: Bearer`) and the CORS setup (credentials mode).

**The Task 11 commit cannot load search results on its own. That is
intentional, not a broken build.** The work is committed per task, and the
brief puts the API handling in Task 12: the bearer header, the 401
interceptor and the loading/error/empty states. At the Task 11 commit
(`faba4eb`), login and the search screen work, but every search request
goes out without a token and the API correctly answers 401. The next
commit (`225b6d7`, Task 12) adds the header. Each commit compiles, and the
history shows the order the work was done in.

**React StrictMode fires each search twice, in development only.**
`main.tsx` wraps the app in `<StrictMode>`. In development, React mounts,
unmounts and remounts components to expose unsafe effects. So each search
effect runs twice: the first request is aborted by the cleanup's
`AbortController` and the second one renders. You can see this in the
network tab during `npm run dev`. Production builds (`npm run build`) don't
do it. The e2e "one Search makes exactly one request" test counts requests
after the initial mount, so it measures real behaviour.
