-- The two statements of the sort-last-login scenario, exactly as EF Core
-- generates them (results/ef-generated-sql.txt), with the caller's id as :caller.
\echo '--- COUNT (the same statement as the unfiltered search: an index must not change it for the worse)'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT count(*)::int
FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller;

\echo '--- page'
EXPLAIN (ANALYZE, BUFFERS, SETTINGS)
SELECT c.id, c.name, c.date_of_birth, c.education, c.location, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.tenant_id = 1 AND c.id <> :caller
ORDER BY c.last_login_at IS NULL, c.last_login_at DESC, c.id
LIMIT 20 OFFSET 0;
