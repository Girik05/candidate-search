-- =============================================================================
-- Candidate Search — development / test seed
--
--   psql -h localhost -U postgres -d candidate_search -f seed/seed.sql
--   # or, with docker compose:
--   docker compose exec -T db psql -U postgres -d candidate_search < seed/seed.sql
--
-- Run AFTER `dotnet ef database update`. Idempotent and non-destructive: rows
-- are upserted on (tenant_id, email), so re-running refreshes these 16 rows
-- and touches nothing else.
--
-- Every row's password is: Password@123  (bcrypt, work factor 12)
-- Log in as user@example.com to act as "the caller" (id excluded from search).
--
-- The four age-boundary rows are computed from TODAY'S UTC DATE on every run,
-- so they stay exactly on the boundary whenever the script is run:
--   Asha    exactly 25 today              -> matches minAge=25
--   Ben     24, turns 25 tomorrow         -> does NOT match minAge=25
--   Chitra  32, turns 33 tomorrow         -> matches maxAge=32
--   Dev     exactly 33 today              -> does NOT match maxAge=32
-- Other fixtures: created_at at 00:00:00, 12:00 and 23:59:59.999 on
-- 2026-09-22 with neighbours one tick either side (inclusive day ranges);
-- four NULL last_login_at rows; one NULL date_of_birth; one NULL education;
-- Hari's location stored as lowercase 'kochi' (case-insensitive location);
-- one tenant-2 row that must never appear in tenant-1 results.
--
-- education and gender use the canonical casing from CandidateVocabulary.
-- This file is the base for the Task 13 bulk generator.
-- =============================================================================
\set ON_ERROR_STOP on

BEGIN;

INSERT INTO candidates (tenant_id, email, password_hash, name, date_of_birth, gender,
                        location, education, created_at, last_login_at)
SELECT v.tenant_id, v.email,
       '$2a$12$SO2u.1idxUG6IIXV.hGgjOMS0ttgh.TJjgrlX1h3qRWytl2rij.Cu',   -- Password@123
       v.name, v.dob, v.gender, v.location, v.education, v.created_at, v.last_login_at
FROM (SELECT (now() AT TIME ZONE 'UTC')::date AS d) AS today,
     LATERAL (VALUES
  -- tenant, email,              name,          date_of_birth,                                         gender,   location,    education, created_at,                               last_login_at
  (1, 'user@example.com', 'Caller Self', '1996-01-01'::date,                                       'Male',   'Kochi',     'B.Tech',  '2026-12-22 13:57:04+00'::timestamptz,    '2026-12-22 13:57:14+00'::timestamptz),
  (1, 'asha@x.com',       'Asha',        (today.d - interval '25 years')::date,                    'Female', 'Kochi',     'B.Tech',  '2026-09-22 00:00:00+00',                 '2026-12-01 10:00+00'),
  (1, 'ben@x.com',        'Ben',         (today.d - interval '25 years' + interval '1 day')::date, 'Male',   'Kochi',     'MBA',     '2026-09-22 12:00:00+00',                 NULL),
  (1, 'chitra@x.com',     'Chitra',      (today.d - interval '33 years' + interval '1 day')::date, 'Female', 'Bangalore', 'MBA',     '2026-09-22 23:59:59.999+00',             '2026-12-10 09:00+00'),
  (1, 'dev@x.com',        'Dev',         (today.d - interval '33 years')::date,                    'Male',   'Bangalore', 'M.Tech',  '2026-09-23 00:00:00+00',                 '2026-12-15 09:00+00'),
  (1, 'esha@x.com',       'Esha',        '1998-04-12'::date,                                       'Female', 'Kochi',     'B.Tech',  '2026-09-21 23:59:59+00',                 '2026-01-01 00:00:00+00'),
  (1, 'farhan@x.com',     'Farhan',      '1990-01-01'::date,                                       'Male',   'Chennai',   'PhD',     '2026-08-01 08:00:00+00',                 '2026-11-01 08:00+00'),
  (1, 'gita@x.com',       'Gita',        '1995-06-15'::date,                                       'Female', 'Chennai',   'B.Sc',    '2026-07-15 08:00:00+00',                 NULL),
  (1, 'hari@x.com',       'Hari',        '2000-03-03'::date,                                       'Male',   'kochi',     'B.Tech',  '2026-10-01 08:00:00+00',                 '2026-12-20 08:00+00'),
  (1, 'isha@x.com',       'Isha',        '1985-05-05'::date,                                       'Female', 'Mumbai',    'MBA',     '2026-06-01 08:00:00+00',                 '2026-10-10 08:00+00'),
  (1, 'jay@x.com',        'Jay',         NULL::date,                                               'Male',   'Mumbai',    'B.Tech',  '2026-11-11 08:00:00+00',                 NULL),
  (1, 'kavya@x.com',      'Kavya',       '1999-09-09'::date,                                       'Female', 'Delhi',     'M.Tech',  '2026-05-05 08:00:00+00',                 '2026-12-21 08:00+00'),
  (1, 'leo@x.com',        'Leo',         '1970-02-02'::date,                                       'Male',   'Delhi',     'MBA',     '2026-04-04 08:00:00+00',                 '2026-09-09 08:00+00'),
  (1, 'mira@x.com',       'Mira',        '2003-07-07'::date,                                       'Female', 'Pune',      'B.Com',   '2026-03-03 08:00:00+00',                 NULL),
  (1, 'nikhil@x.com',     'Nikhil',      '1992-12-31'::date,                                       'Male',   'Pune',      NULL,      '2026-02-02 08:00:00+00',                 '2026-08-08 08:00+00'),
  (2, 'tenant2@x.com',    'OtherTenant', '1998-01-01'::date,                                       'Female', 'Kochi',     'B.Tech',  '2026-09-22 10:00:00+00',                 '2026-12-01 10:00+00')
) AS v(tenant_id, email, name, dob, gender, location, education, created_at, last_login_at)
ON CONFLICT (tenant_id, email) DO UPDATE SET
    password_hash = EXCLUDED.password_hash,
    name          = EXCLUDED.name,
    date_of_birth = EXCLUDED.date_of_birth,
    gender        = EXCLUDED.gender,
    location      = EXCLUDED.location,
    education     = EXCLUDED.education,
    created_at    = EXCLUDED.created_at,
    last_login_at = EXCLUDED.last_login_at;

COMMIT;

SELECT c.id, c.tenant_id AS t, c.name, c.date_of_birth AS dob,
       date_part('year', age((now() AT TIME ZONE 'UTC')::date, c.date_of_birth))::int AS age_today,
       c.gender, c.location, c.education, c.created_at, c.last_login_at
FROM candidates AS c
WHERE c.email = 'user@example.com' OR c.email LIKE '%@x.com'
ORDER BY c.tenant_id, c.id;
