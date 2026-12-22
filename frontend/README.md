# Candidate Search — frontend

React + TypeScript (Vite) client for `CandidateSearch.Api`. A separate project
from the backend in `../src`.

## Run

```bash
cp .env.example .env      # sets VITE_API_BASE_URL (default http://localhost:5000)
npm install
npm run dev               # http://localhost:5173
```

The API must be running, and must allow this origin: `Cors:Origins` in
`../src/CandidateSearch.Api/appsettings.json` contains `http://localhost:5173`.
If Vite says the port is taken, free 5173 rather than changing CORS to allow
any origin.

Seeded login: `user@example.com` / `Password@123` (see `../seed/seed.sql`).

## Checks

```bash
npx tsc -b      # strict TypeScript
npm run lint    # oxlint: no `any`, no non-null assertions, hook dependencies
npm run build
```

## Layout

| Path | What |
|---|---|
| `src/api/client.ts` | the one fetch wrapper: base URL, JSON, problem+json errors |
| `src/api/auth.ts`, `src/api/candidates.ts` | typed login and search calls |
| `src/api/guards.ts` | runtime checks that narrow JSON from `unknown` to the DTO types |
| `src/types/` | TypeScript mirrors of the API DTOs, plus search-form types |
| `src/lib/searchParams.ts` | form ⇄ params ⇄ query string (API request and browser URL) |
| `src/pages/` | `Login`, `CandidateSearch` |
| `src/components/` | filter panel, results table, pagination, route guard |

The browser URL is the source of truth for the applied search, so a search
can be shared and survives a refresh. The education checkboxes serialise to
a single comma-separated parameter, `education=B.Tech,MBA`, using the
canonical casing the API stores. Dates in the table are shown in UTC,
matching the API's UTC-day date filters.
