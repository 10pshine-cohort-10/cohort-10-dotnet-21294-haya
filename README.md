# cohort-10-dotnet-21294-haya
Cohort 10 — .NET Fullstack (.NET+ReactJS) assignment for HAYA AMIR KAZI

## Task Management Tool

A web-based task management system where users organize and track their tasks.

- Sign up / log in with JWT authentication (access token + rotating refresh token)
- Two roles: **Admin** and **User** (public sign-up always creates a User; Admin can promote users)
- Task CRUD with priority, category, due date and assignee (Admin can assign to anyone)
- Dashboard with Pending / In Progress / Completed counts
- Server-side search, filtering, sorting and pagination
- Soft delete (records are flagged as deleted, never removed)
- Structured logging with Serilog and global exception handling

> Status: in development. Features are delivered phase by phase through pull requests into `main`.

## Tech stack

| Area | Technology |
|---|---|
| Backend | ASP.NET Core Web API (.NET 10) |
| Database | SQL Server + Entity Framework Core (Code First, migrations) |
| Frontend | React (Vite + TypeScript) |
| Logging | Serilog |
| Testing | xUnit (backend), Vitest + React Testing Library (frontend) |
| Code quality | SonarCloud (C#, JavaScript/TypeScript), CodeRabbit PR reviews |
| CI | GitHub Actions |

## Repository structure

```
backend/
  TaskManagement.slnx
  src/      -> API, application, domain and infrastructure projects
  tests/    -> unit and integration tests
frontend/   -> React app (Vite + TypeScript), nginx config and Dockerfile
docs/       -> threat model and security checklist
.github/    -> CI workflow, Dependabot, PR template
```

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js 24 LTS](https://nodejs.org/) (includes npm)
- SQL Server 2022+ or SQL Server Express LocalDB
- Git

## Getting started

```bash
git clone https://github.com/10pshine-cohort-10/cohort-10-dotnet-21294-haya.git
cd cohort-10-dotnet-21294-haya
```

### Backend

```bash
cd backend
dotnet tool restore          # installs the local dotnet-ef tool
dotnet restore
dotnet build
dotnet test                  # integration tests create and drop their own LocalDB databases
```

#### Database

The development connection string points to SQL Server LocalDB (Windows authentication, no password) and the
API applies EF Core migrations automatically when it starts in Development. To apply them manually:

```bash
dotnet ef database update --project src/TaskManagement.Infrastructure --startup-project src/TaskManagement.Api
```

To create a new migration after changing the model:

```bash
dotnet ef migrations add <Name> --project src/TaskManagement.Infrastructure --startup-project src/TaskManagement.Api --output-dir Persistence/Migrations
```

Integration tests use LocalDB by default; set `TEST_SQL_CONNECTION` (server only, no database name) to use another
SQL Server.

#### Secrets and the default admin

Secrets (JWT signing key, production connection string, default admin credentials) are **never** stored in the
repository. In development they are provided with [user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets);
in other environments with environment variables (e.g. `ConnectionStrings__DefaultConnection`, `SeedAdmin__Password`).

The API refuses to start without a JWT signing key of at least 32 bytes. Generate a random one:

Run these from the `backend` folder:

```bash
dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48)" --project src/TaskManagement.Api
```

```powershell
# PowerShell alternative
$key = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
dotnet user-secrets set "Jwt:SigningKey" $key --project src/TaskManagement.Api
```

In other environments set `Jwt__SigningKey` as an environment variable or from a secret store.

The default admin is created once at startup, only if no admin exists yet:

```bash
dotnet user-secrets set "SeedAdmin:FullName" "Administrator" --project src/TaskManagement.Api
dotnet user-secrets set "SeedAdmin:Email" "admin@example.com" --project src/TaskManagement.Api
dotnet user-secrets set "SeedAdmin:UserName" "admin" --project src/TaskManagement.Api
dotnet user-secrets set "SeedAdmin:Password" "<a strong password, 12-128 characters>" --project src/TaskManagement.Api
```

Production connection strings must use `Encrypt=True`; production does not apply migrations at startup
(`Database:ApplyMigrationsOnStartup` is `false`), they are applied as a deployment step.

The `dotnet ef` commands do not read the application's configuration: they use the connection in the
`TASKMANAGEMENT_DESIGN_CONNECTION` environment variable, or local LocalDB when it is not set. To migrate another
database, set that variable for the command only (it is the same value as `ConnectionStrings__DefaultConnection`):

```bash
TASKMANAGEMENT_DESIGN_CONNECTION="<connection string>" \
  dotnet ef database update --project src/TaskManagement.Infrastructure --startup-project src/TaskManagement.Api
```

Alternatively, generate an idempotent SQL script and run it with your database tooling:

```bash
dotnet ef migrations script --idempotent --project src/TaskManagement.Infrastructure --startup-project src/TaskManagement.Api --output migrate.sql
```

#### Authentication

| Endpoint | Auth | Description |
|---|---|---|
| `POST /api/v1/auth/register` | anonymous | Creates an account. The role is always `User`, even if the request asks for another one. |
| `POST /api/v1/auth/login` | anonymous | Accepts user name or e-mail. Returns an access token (15 minutes by default) and sets the refresh token cookie. |
| `POST /api/v1/auth/refresh` | refresh cookie | Rotates the refresh token and returns a new access token. |
| `POST /api/v1/auth/logout` | refresh cookie | Revokes the session and clears the cookie. |
| `POST /api/v1/auth/change-password` | access token | Changes the password and revokes every refresh session. Access tokens that were already issued stay valid until they expire (`Jwt:AccessTokenMinutes`, 15 by default, plus 30 seconds clock skew). |

Security design:

- **Access token**: HS256 JWT, 15 minutes by default (`Jwt:AccessTokenMinutes`, allowed 1–60). The signature, issuer, audience and lifetime are always validated, only
  HS256 is accepted (no `alg: none`), and the token carries only the user id, user name and role. The frontend keeps
  it in memory and sends it as `Authorization: Bearer <token>`.
- **Refresh token**: 512-bit random value in an `HttpOnly`, `Secure`, `SameSite=Strict` cookie scoped to
  `/api/v1/auth`. Only its SHA-256 hash is stored. Every refresh rotates it. Reusing a rotated token revokes the
  whole session. A session lasts 7 days by default (`Auth:RefreshTokenDays`, allowed 1–30), and rotation does not extend it.
- **Race-safe sessions**: login, refresh, logout and password change each run in one transaction that first locks
  the user's row. So they never interleave for the same user: a login checked against an old password cannot
  keep a session after a password change, and a token created by a refresh is revoked by a logout or reuse
  detection that runs at the same moment.
- **CSRF**: refresh and logout also require the `X-Requested-With: XMLHttpRequest` header. Browsers only send it
  cross-origin after a CORS preflight, and CORS allows only the configured frontend origins.
- **Brute force**: 5 failed logins lock the account for 15 minutes, and the counter is updated atomically.
  Login, register and change-password are limited to 5 requests per minute per IP. Every failure returns the
  same message, and unknown accounts take as long to check as real ones.
- **Passwords**: 12–128 characters, at least 4 different characters, not a common password and not containing
  the user name or e-mail. They are hashed with PBKDF2 (ASP.NET Core Identity hasher).
- **Secure by default**: a fallback authorization policy requires a logged-in user on every endpoint that is not
  explicitly anonymous.

In development, Swagger UI (`/swagger`) has an **Authorize** button: log in with `POST /api/v1/auth/login` and paste
the `accessToken`.

#### Users and admin

| Endpoint | Access | What it does |
|---|---|---|
| `GET /api/v1/users/me` | access token | Returns your own profile. The id always comes from the token. |
| `GET /api/v1/users?search=&page=1&pageSize=20` | Admin | Lists active users. Search matches part of the name, user name or e-mail. `pageSize` is at most 100. |
| `PATCH /api/v1/users/{id}/role` | Admin | Body `{ "role": "Admin" }` or `{ "role": "User" }`. Promotes or demotes a user. |

- **Admin check on every request**: the `AdminOnly` policy needs the Admin role in the access token **and** in the
  database. A demoted admin loses access at once, even though the old token is still valid for up to 15 minutes.
- **At least one admin**: admins cannot change their own role, and a role change runs in a serializable
  transaction that checks the caller is still an admin. So two admins demoting each other at the same time
  cannot leave the system without an admin.
- **Search is safe**: search and paging run in SQL Server as parameterized queries. Characters such as `%`, `_`
  and `'` are matched as plain text.
- **Audit**: every role change is logged with the admin's id, the user's id and the old and new role, and the
  user's `UpdatedBy` / `UpdatedAt` fields are set.

#### Tasks and categories

| Endpoint | Access | What it does |
|---|---|---|
| `GET /api/v1/tasks` | access token | Search, filter, sort and page the tasks you may see (see query below). |
| `GET /api/v1/tasks/stats` | access token | Pending / InProgress / Completed counts for the dashboard. |
| `GET /api/v1/tasks/{id}` | access token | One task. |
| `POST /api/v1/tasks` | access token | Creates a task. Status defaults to `Pending`, priority to `Medium`. |
| `PUT /api/v1/tasks/{id}` | owner or Admin | Replaces the task's fields. Send the task's `rowVersion`. |
| `PATCH /api/v1/tasks/{id}/status` | owner, assignee or Admin | Changes only the status. Send the task's `rowVersion`. |
| `DELETE /api/v1/tasks/{id}` | owner or Admin | Soft delete: the row stays with `IsDeleted = true`. |
| `GET /api/v1/categories` | access token | Active categories, sorted by name. |
| `POST`, `PUT /api/v1/categories/{id}`, `DELETE /api/v1/categories/{id}` | Admin | Add, rename, soft delete. A category still used by tasks cannot be deleted (409). |

Task list query: `search`, `status`, `priority`, `categoryId`, `assignedToId`, `dueFrom`, `dueTo`,
`sortBy` (`title`, `dueDate`, `priority`, `status`, `createdAt`, `updatedAt`), `sortDir` (`asc` / `desc`), `page`,
`pageSize` (at most 100). Without `sortBy` the newest tasks come first.

- **Who sees what**: an Admin sees every task. A User sees the tasks they created and the tasks assigned to them.
  A task you may not see returns 404 (not 403), so its existence is not revealed. The role is read from the
  database on every request.
- **Who changes what**: the owner and Admins edit and delete a task. The assignee can only change its status.
  Only Admins assign tasks to other people.
- **Lost updates**: every task has a SQL Server `rowversion`. Updates must send it back; if someone else changed the
  task in the meantime, the API returns 409 instead of overwriting their change.
- **Safe queries**: everything runs in SQL Server through LINQ. `sortBy` is matched against a fixed list, never
  used as SQL. Priority and status sort by meaning (High > Medium > Low), not alphabetically. The dashboard
  counts come from one `GROUP BY` query.
- **Validation**: title 1–200 characters, description up to 2000 (line breaks allowed, other control characters
  not), due date between 2000 and 2100, category and assignee must exist and not be deleted.
- **Audit**: task and category changes are logged with ids only (never titles or descriptions), and every row
  keeps `CreatedBy` / `UpdatedBy` / `DeletedBy`.

### Frontend

```bash
cd frontend
npm ci                       # exact versions from package-lock.json
npm run dev                  # http://localhost:5173
```

Start the API first with the `https` launch profile (`dotnet run --project src/TaskManagement.Api --launch-profile https`
from `backend`). The Vite dev server forwards every `/api` request to `https://localhost:7121` (change it with
`API_PROXY_TARGET`, see `frontend/.env.example`), so the browser only talks to one origin: no CORS and the
`SameSite=Strict` refresh cookie works.

| Command | What it does |
|---|---|
| `npm run lint` | ESLint (strict TypeScript rules, React hooks rules), no warnings allowed |
| `npm run format:check` | Prettier check (`npm run format` fixes it) |
| `npm test` / `npm run test:coverage` | Vitest + React Testing Library, API mocked at the `fetch` level |
| `npm run build` | Type check and production build into `dist/` |

Screens: sign in / sign up, dashboard (status counts, progress, upcoming and recent tasks), task list (search,
filters, sorting and paging done by the API, kept in the URL so views can be shared), task detail (status
change, edit, delete), new/edit task form, profile with password change, and for admins the users page
(search, make admin / make member) and the categories page. Light and dark themes follow the system setting,
and every page works on phones.

Frontend security:

- The **access token lives only in memory**; after a reload the session is restored from the HttpOnly refresh
  cookie. Parallel `401` responses share **one** refresh call, because every refresh rotates the cookie.
- Refresh and logout send the `X-Requested-With` header the API requires.
- Post-login redirects only accept in-app paths (no open redirect).
- All user content is rendered as text by React; there is no `dangerouslySetInnerHTML` and the production
  CSP allows only `'self'` (no inline scripts or styles).
- Route guards and hidden buttons are only for convenience; the API enforces every rule.
- Forms validate with zod using the same limits as the API, and API field errors are shown on the right field.

## Run everything with Docker

```bash
cp docker.env.example .env   # then edit .env: SQL password, JWT key, optional first admin
docker compose up --build
```

Open <http://localhost:8080>. The stack has three containers:

```mermaid
flowchart LR
    Browser -- ":8080" --> web["web (nginx)<br/>React build + /api proxy"]
    web -- "frontend network" --> api["api (ASP.NET Core)"]
    api -- "internal network" --> db[("sqlserver")]
```

- `web` serves the React build with strict security headers and forwards `/api` to the API.
- `api` runs as a non-root user in a chiseled image with a read-only file system. It trusts `X-Forwarded-For`
  only from the `web` container (`ReverseProxy:KnownProxies`), so per-IP rate limits cannot be bypassed.
- `sqlserver` is on an internal network with no published port.
- Only port 8080 on `127.0.0.1` is published. For a real deployment put a TLS-terminating proxy in front,
  use a least-privilege database login instead of `sa`, and run migrations as a release step
  (`Database:ApplyMigrationsOnStartup` is only enabled in this compose file).

## Security documentation

- [docs/THREAT_MODEL.md](docs/THREAT_MODEL.md): assets, actors, trust boundaries, threats and mitigations.
- [docs/SECURITY_CHECKLIST.md](docs/SECURITY_CHECKLIST.md): OWASP Top 10 controls with the code and tests that prove them.
- [docs/DEMO_CHECKLIST.md](docs/DEMO_CHECKLIST.md): step-by-step demo with expected results.

## Branching and workflow

- No direct commits to `main`.
- Work happens on short-lived branches created from `main`:
  `feature/<name>`, `fix/<name>`, `chore/<name>`, `docs/<name>`.
- Commits follow [Conventional Commits](https://www.conventionalcommits.org/) (e.g. `feat(auth): add login endpoint`).
- Every change goes through a pull request into `main`; CI (build, tests, secret scan, SonarCloud) and the
  CodeRabbit review must pass before merging.
