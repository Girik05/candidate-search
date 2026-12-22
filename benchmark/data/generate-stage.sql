-- =============================================================================
-- Bulk candidate generator — one INSERT ... SELECT over generate_series.
--
-- psql variables (set by load-stage.sh / concurrent-insert.sh):
--   :first, :last   row numbers g to generate, inclusive
--   :domain         email domain, default bench.example (concurrent-insert
--                   uses concurrent.example so its rows can be removed after)
--
-- Every attribute is derived from a hash of the row number g (hashint8extended
-- with a different seed per attribute), not from random(): the data is fully
-- deterministic, so any stage can be dropped and regenerated identically, and
-- staged loads (100k -> 1M -> 10M) produce the same rows as one big load.
--
-- Distributions (realistic, not uniform where it matters):
--   tenant_id      75% tenant 1, 25% tenant 2 (ready for Task 14)
--   date_of_birth  ages 18-64 on 2026-12-22, uniform
--   gender         canonical vocabulary, weighted (46/46/3/2/3)
--   education      canonical vocabulary (all 17), weighted toward B.Tech/B.Sc/MBA
--   location       ~25 Indian cities, Zipf-like weights, plus ~3% messy free
--                  text casing ('kochi', 'bangalore') — location is free text
--   created_at     uniform over the 5 years before 2026-12-22
--   last_login_at  30% NULL (never logged in); otherwise between created_at
--                  and 2026-12-22
-- education and gender use exactly the canonical values in
-- Domain/CandidateVocabulary.cs, as the API stores them.
-- =============================================================================
\set ON_ERROR_STOP on
\if :{?domain}
\else
  \set domain 'bench.example'
\endif

WITH
gender AS (
  SELECT array_agg(v ORDER BY o, n) AS a
  FROM (VALUES (1, 'Female', 46), (2, 'Male', 46), (3, 'Non-binary', 3), (4, 'Other', 2),
               (5, 'Prefer not to say', 3)) AS x(o, v, w),
       generate_series(1, w) AS n
),
education AS (
  SELECT array_agg(v ORDER BY o, n) AS a
  FROM (VALUES (1, 'High School', 4), (2, 'Diploma', 6), (3, 'B.A', 6), (4, 'B.Com', 8),
               (5, 'B.Sc', 9), (6, 'BBA', 4), (7, 'BCA', 5), (8, 'B.E', 7), (9, 'B.Tech', 18),
               (10, 'M.A', 3), (11, 'M.Com', 3), (12, 'M.Sc', 5), (13, 'MCA', 5), (14, 'M.E', 2),
               (15, 'M.Tech', 6), (16, 'MBA', 8), (17, 'PhD', 1)) AS x(o, v, w),
       generate_series(1, w) AS n
),
location AS (
  SELECT array_agg(v ORDER BY o, n) AS a
  FROM (VALUES (1, 'Bangalore', 14), (2, 'Mumbai', 12), (3, 'Delhi', 12), (4, 'Hyderabad', 9),
               (5, 'Chennai', 9), (6, 'Pune', 8), (7, 'Kolkata', 6), (8, 'Kochi', 4),
               (9, 'Ahmedabad', 4), (10, 'Jaipur', 3), (11, 'Lucknow', 2), (12, 'Chandigarh', 2),
               (13, 'Indore', 2), (14, 'Coimbatore', 2), (15, 'Thiruvananthapuram', 2),
               (16, 'Noida', 2), (17, 'Gurugram', 2), (18, 'Bhubaneswar', 1), (19, 'Nagpur', 1),
               (20, 'Mysuru', 1), (21, 'Visakhapatnam', 1),
               -- messy free-text casing, as real users type it
               (22, 'kochi', 1), (23, 'bangalore', 1), (24, 'MUMBAI', 1)) AS x(o, v, w),
       generate_series(1, w) AS n
),
first_names AS (
  SELECT ARRAY['Aarav','Aditi','Akash','Ananya','Arjun','Deepa','Divya','Farhan','Gita','Harish',
               'Isha','Jay','Kavya','Kiran','Lakshmi','Manoj','Meera','Neha','Nikhil','Pooja',
               'Priya','Rahul','Ravi','Rohan','Sanjay','Sara','Sneha','Tara','Varun','Zoya'] AS a
),
last_names AS (
  SELECT ARRAY['Agarwal','Bhat','Chopra','Das','Desai','Gupta','Iyer','Jain','Joshi','Kapoor',
               'Khan','Kumar','Menon','Mehta','Mishra','Nair','Patel','Pillai','Rao','Reddy',
               'Shah','Sharma','Singh','Sinha','Thomas','Varma','Verma','Yadav','Pandey','George'] AS a
)
INSERT INTO candidates (tenant_id, email, password_hash, name, date_of_birth, gender,
                        location, education, created_at, last_login_at)
SELECT
  CASE WHEN h.tenant < 75 THEN 1 ELSE 2 END,
  'c' || g || '@' || :'domain',
  '$2a$12$SO2u.1idxUG6IIXV.hGgjOMS0ttgh.TJjgrlX1h3qRWytl2rij.Cu',   -- Password@123, like seed/seed.sql
  fn.a[1 + h.fname % cardinality(fn.a)] || ' ' || ln.a[1 + h.lname % cardinality(ln.a)],
  DATE '2026-12-22' - (6575 + (h.dob % 17166))::int,                 -- 18..64 years before
  ge.a[1 + h.gender % cardinality(ge.a)],
  lo.a[1 + h.loc % cardinality(lo.a)],
  ed.a[1 + h.edu % cardinality(ed.a)],
  ts.created_at,
  CASE WHEN h.never < 30 THEN NULL
       ELSE ts.created_at + (h.login_frac / 1000000.0) * (TIMESTAMPTZ '2026-12-22 00:00:00+00' - ts.created_at)
  END
FROM generate_series(:first::bigint, :last::bigint) AS g
CROSS JOIN gender AS ge
CROSS JOIN education AS ed
CROSS JOIN location AS lo
CROSS JOIN first_names AS fn
CROSS JOIN last_names AS ln
CROSS JOIN LATERAL (
  SELECT (hashint8extended(g, 1)  & 9223372036854775807) % 100       AS tenant,
         (hashint8extended(g, 2)  & 9223372036854775807)             AS fname,
         (hashint8extended(g, 3)  & 9223372036854775807)             AS lname,
         (hashint8extended(g, 4)  & 9223372036854775807)             AS dob,
         (hashint8extended(g, 5)  & 9223372036854775807)             AS gender,
         (hashint8extended(g, 6)  & 9223372036854775807)             AS loc,
         (hashint8extended(g, 7)  & 9223372036854775807)             AS edu,
         (hashint8extended(g, 8)  & 9223372036854775807) % 157680000 AS created_s,  -- 5 years of seconds
         (hashint8extended(g, 9)  & 9223372036854775807) % 100       AS never,
         (hashint8extended(g, 10) & 9223372036854775807) % 1000000   AS login_frac
) AS h
CROSS JOIN LATERAL (
  SELECT TIMESTAMPTZ '2026-12-22 00:00:00+00' - h.created_s * INTERVAL '1 second' AS created_at
) AS ts;
