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
| Testing | xUnit |
| Code quality | SonarCloud (C#, JavaScript/TypeScript), CodeRabbit PR reviews |
| CI | GitHub Actions |

## Repository structure

```
backend/
  TaskManagement.slnx
  src/      -> API, application, domain and infrastructure projects
  tests/    -> unit and integration tests
frontend/   -> React app (added in a later phase)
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

> The backend solution is added in the next phase; these commands apply once the `backend/` folder exists.

```bash
cd backend
dotnet restore
dotnet build
dotnet test
```

Secrets (JWT signing key, database connection string, default admin credentials) are **never** stored in the
repository. In development they are provided with [user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets);
in other environments with environment variables. Exact keys and run instructions will be documented here as the
backend is built.

### Frontend

Setup instructions will be added together with the frontend.

## Branching and workflow

- No direct commits to `main`.
- Work happens on short-lived branches created from `main`:
  `feature/<name>`, `fix/<name>`, `chore/<name>`, `docs/<name>`.
- Commits follow [Conventional Commits](https://www.conventionalcommits.org/) (e.g. `feat(auth): add login endpoint`).
- Every change goes through a pull request into `main`; CI (build, tests, secret scan, SonarCloud) and the
  CodeRabbit review must pass before merging.
