-- EXPLAIN (ANALYZE, BUFFERS) of the SQL the API generates for each benchmark
-- scenario. The statements are EF Core's own (see results/ef-generated-sql.txt)
-- with the parameter values written in: Npgsql sends unprepared parameterised
-- statements, so PostgreSQL plans each with the actual values — a custom plan,
-- the same plan these literals produce.
--
-- psql variables (set by explain.sh): :caller, :born_on_or_before,
-- :born_after, :cursor_ts, :cursor_id
\pset pager off

\echo '==================================================================='
\echo 'unfiltered page 1 — statement 1: COUNT'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT count(*)::int FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller;

\echo 'unfiltered page 1 — statement 2: page'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller
ORDER BY c.created_at DESC, c.id
LIMIT 20 OFFSET 0;

\echo '==================================================================='
\echo 'education multi-select — COUNT'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT count(*)::int FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller AND c.education IN ('B.Tech', 'MBA', 'M.Tech');

\echo 'education multi-select — page'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller AND c.education IN ('B.Tech', 'MBA', 'M.Tech')
ORDER BY c.created_at DESC, c.id
LIMIT 20 OFFSET 0;

\echo '==================================================================='
\echo 'age 25-35 + location=kochi — COUNT'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT count(*)::int FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller
  AND c.date_of_birth <= :'born_on_or_before' AND c.date_of_birth > :'born_after'
  AND lower(c.location) = lower('kochi');

\echo 'age 25-35 + location=kochi — page'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller
  AND c.date_of_birth <= :'born_on_or_before' AND c.date_of_birth > :'born_after'
  AND lower(c.location) = lower('kochi')
ORDER BY c.created_at DESC, c.id
LIMIT 20 OFFSET 0;

\echo '==================================================================='
\echo 'deep page 5000 — page (its COUNT is the unfiltered COUNT above)'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller
ORDER BY c.created_at DESC, c.id
LIMIT 20 OFFSET 99980;

\echo '==================================================================='
\echo 'sortBy=lastLoginAt desc — page (its COUNT is the unfiltered COUNT above)'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller
ORDER BY c.last_login_at IS NULL, c.last_login_at DESC, c.id
LIMIT 20 OFFSET 0;

\echo '==================================================================='
\echo 'keyset — first page (the only statement: no COUNT)'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller
ORDER BY c.created_at DESC, c.id DESC
LIMIT 21;

\echo 'keyset — at the depth of page 5000 (cursor after row 99,980)'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller AND (c.created_at, c.id) < (:'cursor_ts'::timestamptz, :cursor_id)
ORDER BY c.created_at DESC, c.id DESC
LIMIT 21;
