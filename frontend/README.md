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

Seeded login: organisation `alpha`, `user@example.com` / `Password@123`
(see `../seed/seed.sql`). The login form has an **Organisation** field (the
tenant slug), because the same email can be a different account in each
tenant.

## Checks

```bash
npx tsc -b      # strict TypeScript
npm run lint    # oxlint: no `any`, no non-null assertions, hook dependencies
npm run build
```

## End-to-end tests

`e2e/search.spec.ts` is a [Playwright](https://playwright.dev) suite. It
drives a real browser against the real Vite dev server, the real API and
PostgreSQL, and covers:

- login: wrong password shows the API's message; success stores the token;
- search: rows, caller excluded, bearer header on every request,
  `education=B.Tech,MBA`, one request per Search, empty state, loading
  state, the stale-response guard, prev/next limits, Reset back to page 1,
  URL state surviving a refresh;
- the API stopped mid-session (readable error);
- an expired token (redirect plus "session expired");
- no unhandled errors over the whole run.

One-time setup:

```bash
npm install
npx playwright install chromium      # Playwright's own Chromium (~130 MB, no sudo)
sudo apt-get install -y libnss3      # WSL/Ubuntu only: the one system library Chromium was missing
                                     # (general form: sudo npx playwright install-deps chromium)
```

Run it. PostgreSQL must be up with the schema applied
(`dotnet ef database update`):

```bash
npm run e2e                          # report: npx playwright show-report
```

What `npm run e2e` does by itself:

- builds the API and loads `../seed/seed.sql`, using `PGHOST` / `PGUSER` /
  `PGPASSWORD` / `PGDATABASE`, which default to the docker-compose values;
- starts **its own** API on `:5055` and Vite on `:5174`, so it never
  collides with dev servers on `:5000` / `:5173`;
- gives the test API `Cors__Origins__0=http://localhost:5174` (no wildcard
  CORS);
- owns that API process, because two tests must stop it and restart it with
  `Jwt__ExpiresInSeconds=5`.

`E2E_BROWSER_CHANNEL=chrome` (or `msedge`) uses an installed browser instead
of Playwright's Chromium. `E2E_SKIP_SEED=1` skips seeding.

## Layout

| Path | What |
|---|---|
| `src/api/client.ts` | the one fetch wrapper: base URL, JSON, bearer header, problem+json errors, **the 401 interceptor** |
| `src/hooks/useCandidateSearch.ts` | search request with explicit loading/success/error status and the stale-response guard |
| `src/components/UnauthorizedRedirect.tsx` | connects the 401 interceptor to the router, once |
| `src/api/auth.ts`, `src/api/candidates.ts` | typed login, search and filter-options calls |
| `src/hooks/useFilterOptions.ts` | loads the education/gender vocabularies from `GET /api/candidates/filter-options` |
| `src/api/guards.ts` | runtime checks that narrow JSON from `unknown` to the DTO types |
| `src/types/` | TypeScript mirrors of the API DTOs, plus search-form types |
| `src/lib/searchParams.ts` | form ⇄ params ⇄ query string (API request and browser URL) |
| `src/pages/` | `Login`, `CandidateSearch` |
| `src/components/` | filter panel, sort control, results table, pagination, route guard |
| `e2e/` | Playwright end-to-end suite (`npm run e2e`) |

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
can be shared and survives a refresh. The education checkboxes and the gender dropdown are rendered from
`GET /api/candidates/filter-options`. The frontend holds no copy of either
list. A selection serialises to a single comma-separated parameter,
`education=B.Tech,MBA`, in the API's canonical casing and display order.
**Sort control.** A "Sort by" dropdown above the table offers every
`sortBy` × `sortOrder` the API supports: created, last login and age, each
in both directions. It writes them to the URL and goes back to page 1. The
API default (`createdAt desc`) is left out of the URL.

**The URL never disagrees with the API.** Nothing in the URL is silently
dropped.

- Every value the request can carry is passed through unchanged: `sortBy`,
  `sortOrder`, education, gender, dates, and out-of-range numbers such as
  `pageSize=500`.
- The API, the single validator, answers a bad value with a 400, and the
  table shows that message with a **Reset filters** button. Reset keeps the
  page size and sort only if the API accepts them, so it always gets you out
  of a rejected link.
- A value the request cannot carry at all, such as `minAge=abc`, is reported
  the same way and is not sent.

**Age inputs search on blur**, or on Enter / Search, never per keystroke.
Typing "30" does not search for "3". Location, checkboxes and dates search
400 ms after the last change. A form update caused by the URL (back /
forward, a pasted link) never triggers a search by itself. Dates in the table are shown in UTC,
matching the API's UTC-day date filters.
