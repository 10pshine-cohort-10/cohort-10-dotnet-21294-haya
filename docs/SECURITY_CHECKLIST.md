# Security checklist (OWASP Top 10, 2025)

Each control lists where it is implemented and which automated test proves it. Paths are relative to the
repository root; tests run in CI on every pull request.

Legend: ✅ implemented and tested · ⚠️ implemented with a documented limitation (see the threat model).

## A01 Broken access control

| Control | Status | Evidence |
|---|---|---|
| Every endpoint requires a signed-in user unless marked `[AllowAnonymous]` | ✅ | Fallback policy in `backend/src/TaskManagement.Api/Extensions/ServiceCollectionExtensions.cs`; `ApiFoundationTests` |
| Admin endpoints use the `AdminOnly` policy, role read from the database | ✅ | `Security/ActiveAdminAuthorization.cs`; `UsersTests.List_ReturnsForbidden_WhenTokenSaysAdminButDatabaseDoesNot`, `ChangeRole_DemotedAdmin_LosesAccessImmediately_EvenWithOldToken` |
| Object-level authorization on tasks, 404 for invisible tasks | ✅ | `Infrastructure/Tasks/TaskService.cs`; IDOR tests in `TasksTests` |
| Assignee may only change the status; only admins assign | ✅ | `TasksTests` (assignee and owner rules) |
| No mass assignment (role, owner, ids) | ✅ | Request DTOs in `Application/*/…Contracts.cs`; `AuthTests` (register cannot set role), `TasksTests` (over-posting) |
| No self-promotion, admins cannot change their own role | ✅ | `UsersTests.ChangeRole_UserCannotPromoteThemselves`, `ChangeRole_AdminCannotChangeOwnRole`, `TwoAdmins_DemotingEachOtherAtTheSameTime_LeaveOneAdmin` |
| Frontend route guards are UX only | ✅ | `frontend/src/auth/guards.tsx`, `frontend/src/lib/permissions.ts`; `App.test.tsx` |

## A02 Security misconfiguration

| Control | Status | Evidence |
|---|---|---|
| HTTPS redirection, HSTS outside Development | ✅ | `Extensions/WebApplicationExtensions.cs` |
| Security headers on API responses (CSP `default-src 'none'`, nosniff, frame denial, referrer, permissions), no `Server` header | ✅ | `Middleware/SecurityHeadersMiddleware.cs`, Kestrel `AddServerHeader = false`; `ApiFoundationTests` |
| Strict CSP for the SPA (`'self'` only, no inline script/style) | ✅ | `frontend/nginx/security-headers.conf` (checked by `nginx -t` in CI) |
| CORS: explicit origins, fail closed, never `*` with credentials | ✅ | `Options/CorsSettings.cs`; `CorsSettingsTests` |
| Swagger only in Development, ProblemDetails without internals | ✅ | `WebApplicationExtensions.cs`; `ApiFoundationTests` |
| Forwarded headers only from the configured proxy | ✅ | `Options/ReverseProxySettings.cs`; `ReverseProxySettingsTests` |
| Containers run as non-root with read-only file systems and no capabilities | ✅ | `backend/Dockerfile`, `frontend/Dockerfile`, `docker-compose.yml` |

## A03 Software supply chain failures

| Control | Status | Evidence |
|---|---|---|
| Exact versions and committed lock files (NuGet and npm) | ✅ | `Directory.Packages.props`, `packages.lock.json`, `frontend/package-lock.json`, `.npmrc` (`save-exact`) |
| Locked restore in CI and Docker; npm install scripts disabled | ✅ | `RestoreLockedMode` in `Directory.Build.props`; `npm ci --ignore-scripts` in CI and `frontend/Dockerfile` |
| Dependabot for NuGet, npm and GitHub Actions | ✅ | `.github/dependabot.yml` |
| Vulnerability checks fail the build on high/critical | ✅ | `ci.yml`: `dotnet list package --vulnerable`, `npm audit --audit-level=high` |
| Secret scanning of the full history | ✅ | `ci.yml` gitleaks job (checksum-verified binary) |
| GitHub Actions pinned to commit SHAs | ✅ | `.github/workflows/ci.yml` |

## A04 Cryptographic failures

| Control | Status | Evidence |
|---|---|---|
| Passwords hashed with PBKDF2 (ASP.NET Core Identity hasher), rehash on upgrade | ✅ | `Infrastructure/Security/PasswordHasherAdapter.cs`; `AuthTests` |
| JWT key ≥ 256 bits from secret configuration; start-up fails otherwise | ✅ | `Options/JwtSettings.cs`; `JwtConfigurationTests` |
| Refresh tokens: 512-bit CSPRNG value, only the SHA-256 hash stored | ✅ | `Security/RefreshTokenGenerator.cs`; `RefreshTokenGeneratorTests` |
| Database connection encrypted in production | ✅ | `Encrypt=True` in `docker-compose.yml`; README production notes |
| No personal data in the JWT | ✅ | `JwtTests` (decoded claims contain no e-mail, name or hash) |

## A05 Injection

| Control | Status | Evidence |
|---|---|---|
| EF Core LINQ only, no raw SQL | ✅ | No `FromSqlRaw` / `ExecuteSqlRaw` in the code base; SQL payload tests in `UsersTests`, `TasksTests` |
| LIKE wildcards treated as text | ✅ | `UsersTests.List_TreatsLikeWildcardsAsPlainText`, `TasksTests` |
| Sort field whitelist | ✅ | `Application/Tasks/TaskContracts.cs` (`TaskSortFields`); `TaskValidatorsTests` |
| FluentValidation on every request DTO; control characters rejected | ✅ | `Application/*/…Validators.cs`; validator unit tests |
| React output escaping, no `dangerouslySetInnerHTML` | ✅ | ESLint + code search; `App.test.tsx` ("renders task descriptions as text, never as HTML") |
| Structured logging with message templates (no log injection) | ✅ | `[LoggerMessage]` source-generated logs in `Logging/InfrastructureLog.cs` |

## A06 Insecure design

| Control | Status | Evidence |
|---|---|---|
| Threat model | ✅ | [THREAT_MODEL.md](THREAT_MODEL.md) |
| Rate limits: global, credential endpoints, session endpoints | ✅ | `Options/RateLimitingSettings.cs`; `AuthRateLimitTests`, `SessionRateLimitTests`, `ApiFoundationTests` |
| Body size limit, page size ≤ 100, string length limits | ✅ | `ConfigureKestrelLimits`, `Application/Common/Paging.cs`; paging validation tests |
| Optimistic concurrency on tasks | ✅ | `rowversion`; `TasksTests` parallel update test (one success, rest 409) |
| Race-safe sessions (login, refresh, logout, password change serialized per user) | ✅ | `AuthService.InUserTransactionAsync`; race tests in `AuthTests` |

## A07 Authentication failures

| Control | Status | Evidence |
|---|---|---|
| Short-lived access token, algorithm pinned, small clock skew | ✅ | `Security/ConfigureJwtBearerOptions.cs`; `JwtTests` |
| Refresh rotation, reuse detection, revoke on logout and password change | ✅ | `AuthTests` (rotation, reuse, logout, change password) |
| Refresh token in HttpOnly/Secure/SameSite=Strict cookie scoped to `/api/v1/auth`; access token in memory | ✅ | `Security/RefreshTokenCookie.cs`; `frontend/src/api/client.ts`; `client.test.ts` |
| CSRF header on refresh/logout | ✅ | `AuthTests` (missing header → 403); frontend sends `X-Requested-With` |
| Password policy and common-password list; lockout | ✅ | `PasswordRules.cs`; `AuthValidatorsTests`; `AuthTests` lockout test; lockout applied in one atomic update |
| Generic login error (no user enumeration), equal work for unknown users | ✅ | `AuthService.LoginAsync` (dummy hash verification); `AuthTests` |
| Seeded admin password only from secret configuration, same rules as registration | ✅ | `SeedAdminSettings`; `SeedAdminSettingsTests` |
| Password change only clears the caller's own cookie | ✅ | `AuthTests.ChangePassword_KeepsAnotherAccountsCookieInTheSameBrowser` |

## A08 Software or data integrity failures

| Control | Status | Evidence |
|---|---|---|
| CI must pass: build (warnings as errors), tests, lint, audit, secret scan, image builds | ✅ | `.github/workflows/ci.yml` |
| Code review on every PR (CodeRabbit + mentor), SonarQube quality gate | ✅ | PR history |
| System.Text.Json with DTOs only, no polymorphic deserialization | ✅ | Controllers bind records only |

## A09 Security logging and alerting failures

| Control | Status | Evidence |
|---|---|---|
| Logins, failures, lockouts, token reuse, role changes, deletes logged with user id, IP, correlation id | ✅ | `Logging/InfrastructureLog.cs`, `Middleware/CorrelationIdMiddleware.cs` |
| No passwords, tokens, connection strings or task content in logs | ✅ | Log templates contain ids only |
| Audit columns and soft delete | ✅ | `Persistence/Interceptors/AuditSaveChangesInterceptor.cs`; `AuditSaveChangesInterceptorTests` |
| Audit log line written in the same transaction as the change | ⚠️ | Logged after commit; see threat model §6 |

## A10 Mishandling of exceptional conditions

| Control | Status | Evidence |
|---|---|---|
| Global exception handler → ProblemDetails, no stack traces | ✅ | `ErrorHandling/GlobalExceptionHandler.cs`; `GlobalExceptionHandlerTests` |
| Fail closed (authorization errors deny, missing config stops start-up) | ✅ | `ActiveAdminHandler`; options `ValidateOnStart` tests |
| Correct status codes (400/401/403/404/409/429/500) | ✅ | Integration tests across controllers |
| Frontend: one silent refresh on 401, otherwise sign out; friendly error states | ✅ | `frontend/src/api/client.ts`; `client.test.ts` |

## Release gate (run before every PR)

- [x] `dotnet build -warnaserror` and `dotnet test` (unit + integration on SQL Server)
- [x] `npm run lint`, `npm run format:check`, `npm run test:coverage`, `npm run build`
- [x] `dotnet list package --vulnerable --include-transitive` and `npm audit` clean
- [x] gitleaks: no leaks
- [x] SonarQube quality gate passed (0 bugs, 0 vulnerabilities, hotspots reviewed)
