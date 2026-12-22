// Search scenarios. `path` may contain ${NAME} placeholders filled from the
// environment (e.g. a keyset cursor computed by run-search.sh).

export const SCENARIOS = [
  {
    name: 'unfiltered',
    description: 'Unfiltered page 1 (default sort created_at desc) — COUNT(*) over the whole tenant',
    path: '/api/candidates/search?page=1&pageSize=20',
  },
  {
    name: 'education',
    description: 'Education multi-select: education IN (B.Tech, MBA, M.Tech)',
    path: '/api/candidates/search?education=B.Tech,MBA,M.Tech&page=1&pageSize=20',
  },
  {
    name: 'age-location',
    description: 'Age 25-35 + location=kochi (lowercase: exercises the lower(location) functional index)',
    path: '/api/candidates/search?minAge=25&maxAge=35&location=kochi&page=1&pageSize=20',
  },
  {
    name: 'deep-page',
    description: 'Deep page: page 5000 of 20 (OFFSET 99,980)',
    path: '/api/candidates/search?page=5000&pageSize=20',
  },
  {
    name: 'sort-last-login',
    description: 'sortBy=lastLoginAt desc (NULLS LAST ordering: ORDER BY last_login_at IS NULL, last_login_at DESC)',
    path: '/api/candidates/search?sortBy=lastLoginAt&sortOrder=desc&page=1&pageSize=20',
  },
  {
    name: 'keyset-first',
    description: 'Keyset endpoint, first page (no COUNT, no OFFSET)',
    path: '/api/candidates/search/keyset?pageSize=20',
  },
  {
    name: 'keyset-deep',
    description: 'Keyset endpoint at the same depth as page 5000 (cursor after row 99,980)',
    path: '/api/candidates/search/keyset?pageSize=20&after=${KEYSET_DEEP_CURSOR}',
  },
];

/** Scenarios used for the search-while-inserting comparison. */
export const CONCURRENT_SCENARIOS = ['unfiltered', 'education', 'age-location'];
