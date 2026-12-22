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
| `src/api/client.ts` | the one fetch wrapper: base URL, JSON, bearer header, problem+json errors, **the 401 interceptor** |
| `src/hooks/useCandidateSearch.ts` | search request with explicit loading/success/error status and the stale-response guard |
| `src/components/UnauthorizedRedirect.tsx` | connects the 401 interceptor to the router, once |
| `src/api/auth.ts`, `src/api/candidates.ts` | typed login and search calls |
| `src/api/guards.ts` | runtime checks that narrow JSON from `unknown` to the DTO types |
| `src/types/` | TypeScript mirrors of the API DTOs, plus search-form types |
| `src/lib/searchParams.ts` | form ⇄ params ⇄ query string (API request and browser URL) |
| `src/pages/` | `Login`, `CandidateSearch` |
| `src/components/` | filter panel, results table, pagination, route guard |

## API handling

- **Auth header.** Every protected call (`auth: true`) sends
  `Authorization: Bearer <token>`.
- **401, in one place.** `request()` in `client.ts` handles it: it clears the
  token and calls the single registered handler, which navigates to `/login`.
  - If the API sent `x-token-expired: true`, the login screen says "Your
    session has expired". Otherwise it says the session is no longer valid.
  - The API has to list that header in `Access-Control-Expose-Headers`.
    Browsers hide unlisted headers from cross-origin JavaScript.
  - A 401 from **login** (wrong password) is not intercepted. It is shown
    on the form.
- **Loading / error / empty** are explicit table states:
  - **loading:** a spinner line plus dimmed previous rows, or a loading row
    when there is nothing to keep;
  - **error:** the API's message, or "could not reach the server", with Retry;
  - **empty:** "no candidates match your filters";
  - **past the end:** "page past the end" with a link to page 1.
- **Stale responses.** Each search aborts the previous request
  (`AbortController`), and a request sequence number drops any response
  that isn't the newest. Fast filter changes can't let an older result
  overwrite a newer one.

The browser URL is the source of truth for the applied search, so a search
can be shared and survives a refresh. The education checkboxes serialise to
a single comma-separated parameter, `education=B.Tech,MBA`, using the
canonical casing the API stores. Dates in the table are shown in UTC,
matching the API's UTC-day date filters.
