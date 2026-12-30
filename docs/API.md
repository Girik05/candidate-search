# API reference and manual checks

The endpoints, their contracts, and the curl checks used to verify Tasks 1–10
by hand. Setup is in [RUNBOOK.md](RUNBOOK.md#1-setup-instructions); the
examples assume the API is running on `http://localhost:5000` with the seed
loaded.

| Endpoint | Auth | Task |
|---|---|---|
| `POST /api/auth/register` | none | 1 |
| `POST /api/auth/login` | none | 1 |
| `GET /api/candidates/me` | bearer | 2 |
| `GET /api/candidates/{id}` | bearer | 14 (one candidate; another tenant's id is 404) |
| `GET /api/candidates/search` | bearer | 3–10 |
| `GET /api/candidates/filter-options` | bearer | (frontend support) |
| `GET /api/candidates/search/keyset` | bearer | 13 (alternative pagination) |

Swagger UI: `http://localhost:5000/swagger` (Development only).

## Register and log in (Tasks 1 and 14)

Both take a `tenant`: the organisation's slug, resolved against the
`tenants` table. The migration provisions `alpha` (id 1) and `beta` (id 2).
It is required on login too, because email is unique only per tenant: the
same address can be two separate accounts in two tenants.

```bash
# register — expect 201 (a new address; the seed already owns user@example.com in alpha)
curl -i -X POST http://localhost:5000/api/auth/register \
  -H "Content-Type: application/json" \
  -d '{"tenant":"alpha","email":"new.person@example.com","password":"Password@123","name":"Anjali",
       "dateOfBirth":"1998-04-12","gender":"Female",
       "location":"Kochi","education":"M.Tech"}'

# same email again, same tenant — expect 409
# same email in the other tenant ("tenant":"beta") — expect 201: a separate account
# unknown tenant — expect 400 with errors.Tenant = ["Unknown tenant."]
# weak password — expect 400 with a validation body
# login, right password — expect 200 {token, expiresIn}
curl -i -X POST http://localhost:5000/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"tenant":"alpha","email":"user@example.com","password":"Password@123"}'

# login with a wrong password, unknown email or unknown tenant — expect 401,
# the same body ("Organisation, email or password is incorrect.") and the
# same timing (a dummy BCrypt verify runs when nothing matched)
```

Seeded logins (every password `Password@123`): `user@example.com` in
`alpha`, the caller for the examples; `tenant2@x.com` in `beta`.

Check the hash is real, and that `last_login_at` moved:

```sql
SELECT email, left(password_hash, 7) AS algo, created_at, last_login_at
FROM candidates;
```

`algo` must read `$2a$12$`, never the plain password.

## Bearer validation (Task 2)

```bash
TOKEN=$(curl -s -X POST http://localhost:5000/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"tenant":"alpha","email":"user@example.com","password":"Password@123"}' | jq -r .token)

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

## Candidate search — `GET /api/candidates/search` (Tasks 3-10)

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

**`GET /api/candidates/filter-options`** returns
`{ "educations": [...], "genders": [...] }` straight from
`CandidateVocabulary`, in canonical casing and display order. The frontend
renders its education checkboxes and gender dropdown from it, so the lists
exist only in the backend.

**Education is one SQL `IN`.** The parameter is split on commas, each value
is trimmed and mapped to its canonical casing, empty entries and duplicates
are dropped, and the result becomes a single
`WHERE education IN (@educations1, @educations2, …)`. It is never one query
per value, a chain of ORs, or an in-memory filter.

- **An empty list means no filter.** `education=` or `education=,,` is
  treated as if it were omitted, not as "match nothing". A cleared
  multi-select in a UI sends exactly this, and the user means "any education".
- **A NULL education never matches.**
- **Values can't contain commas**, since the comma is the separator.
- Why `EF.MultipleParameters` rather than `= ANY(@arr)`: README §5.

**Date ranges are inclusive, by calendar day, in UTC.** `createdTo=2026-09-22`
includes everything on the 22nd. The upper bound is
`created_at < 2026-09-23T00:00:00Z` (the start of the next day), not
midnight of the 22nd, which would drop the whole day. `lastLoginFrom` /
`lastLoginTo` follow the same rule.

**A NULL `last_login_at` never matches a last-login filter**, as the brief
instructs. This is explicit in the code and the SQL
(`last_login_at IS NOT NULL`), rather than left to how SQL compares NULLs.
Without a last-login filter, those candidates are returned as normal, with
`lastLoginAt: null`.

**Pagination happens in the database.** `COUNT(*)` runs on the filtered query
before paging, then `ORDER BY … LIMIT @pageSize OFFSET (page-1)*pageSize`
fetches only the requested page: exactly **two SQL statements per request**.
A `page` past the end returns `items: []` with the true `totalCount`.

**Sorting is a whitelist.** `sortBy` / `sortOrder` are matched against fixed
literals in one `switch`, and each case maps to a typed `OrderBy`. The
parameter is never put into SQL or into a dynamic LINQ string, and the
validator uses the same whitelist, so an unknown value is a `400`, not a
silent fallback.

- **Every sort ends with `ThenBy(id)`**, so ties have a fixed order and a row
  can't repeat or go missing between pages.
- **`age` sorts by `date_of_birth` in the opposite direction.** Ascending
  age (youngest first) is `date_of_birth DESC`.
- **NULLs sort last** for `lastLoginAt` and `age`, in both directions
  (`ORDER BY col IS NULL, col …`). Why, and the index that serves it:
  README §5.

### Proof it runs in PostgreSQL

This SQL was captured from the EF Core log for a single request with every
filter set. Parameter values in the log are **off by default**, because they
would include emails and bcrypt hashes. They were switched on for this one
capture with the opt-in flag `Database__EnableSensitiveDataLogging=true`,
which is only honoured in Development.

`GET /api/candidates/search?minAge=20&maxAge=40&gender=Female&location=kochi&education=b.tech,MBA&createdFrom=2026-01-01&createdTo=2026-12-31&lastLoginFrom=2026-01-01&lastLoginTo=2026-12-31&sortBy=lastLoginAt&sortOrder=desc&page=1&pageSize=10`

It produced exactly two statements. Parameter values from the log (original
capture, 2026-12-22):

- `@bornOnOrBefore='2006-12-22'`, `@bornAfter='1985-12-22'`
- `@g='Female'`, `@l='kochi'`
- `@educations1='B.Tech'`, `@educations2='MBA'` (canonicalised from `b.tech`)
- page size 10, offset 0

The SQL text below was re-captured on 2026-12-31, after Task 14, without
parameter values. The only change from the original is the tenant
predicate: `c.tenant_id = @tenantId` used to be written in the query by
hand. It is now `c.tenant_id = @ef_filter__CurrentTenantId`, added by the
global query filter. EF also renumbered some generated parameter names.

```sql
-- 1) total count
SELECT count(*)::int
FROM candidates AS c
WHERE c.tenant_id = @ef_filter__CurrentTenantId AND c.id <> @callerId AND c.date_of_birth <= @bornOnOrBefore AND c.date_of_birth > @bornAfter AND c.gender = @g AND lower(c.location) = lower(@l) AND c.education IN (@educations1, @educations2) AND c.created_at >= @start AND c.created_at < @end AND c.last_login_at IS NOT NULL AND c.last_login_at >= @start8 AND c.last_login_at < @end9

-- 2) the page
SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.tenant_id = @ef_filter__CurrentTenantId AND c.id <> @callerId AND c.date_of_birth <= @bornOnOrBefore AND c.date_of_birth > @bornAfter AND c.gender = @g AND lower(c.location) = lower(@l) AND c.education IN (@educations1, @educations2) AND c.created_at >= @start AND c.created_at < @end AND c.last_login_at IS NOT NULL AND c.last_login_at >= @start8 AND c.last_login_at < @end9
ORDER BY c.last_login_at IS NULL, c.last_login_at DESC, c.id
LIMIT @p11 OFFSET @p
```

Every filter is in the `WHERE`, education is one `IN`, the caller is
excluded by `c.id <> @callerId`, and the `SELECT` lists only the response
columns (`date_of_birth` is fetched so `age` can be computed for the page's
rows; `password_hash` is never selected).

## Keyset search — `GET /api/candidates/search/keyset` (Task 13)

An **alternative** to the OFFSET search, which is unchanged. It takes the
same filters, returns `{ pageSize, items, nextCursor }`, and runs no COUNT
and no OFFSET. The order is fixed (`created_at DESC, id DESC`); pass the
previous response's opaque `nextCursor` back as `after`, which becomes the
row-value condition `(created_at, id) < (@afterCreatedAt, @afterId)`.
Measured at page-5000 depth on 10M rows: 11.8 ms p95 against 7.6 s for
OFFSET ([benchmark/RESULTS.md](../benchmark/RESULTS.md) §5).
