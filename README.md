# Candidate Search — Tasks 1-2: Registration, Login, JWT Auth

Backend: ASP.NET Core Web API · PostgreSQL · EF Core · JWT · BCrypt

## 1. Create the project (run once)

```bash
mkdir -p src && cd src
dotnet new webapi -n CandidateSearch.Api --use-controllers
cd CandidateSearch.Api

dotnet add package Npgsql.EntityFrameworkCore.PostgreSQL
dotnet add package Microsoft.EntityFrameworkCore.Design
dotnet add package Microsoft.AspNetCore.Authentication.JwtBearer
dotnet add package BCrypt.Net-Next
dotnet add package Swashbuckle.AspNetCore

dotnet tool install --global dotnet-ef        # once per machine
```

Then copy the files from this folder over the generated ones
(`Program.cs`, `appsettings*.json`, `Domain/`, `Data/`, `Features/`,
`Services/`, `Common/`). Delete the generated `WeatherForecast` sample.

## 2. Start PostgreSQL

```bash
docker compose up -d
```

## 3. Create the schema

```bash
cd src/CandidateSearch.Api
dotnet ef migrations add InitialCandidate
dotnet ef database update
```

## 4. Run

```bash
dotnet run
```

Swagger: `https://localhost:<port>/swagger`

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
