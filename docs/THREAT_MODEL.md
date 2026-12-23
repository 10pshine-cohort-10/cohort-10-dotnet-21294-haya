# Threat model

A short STRIDE-style model of the Task Management Tool. It lists what we protect, who might attack it, where
trust changes, and how each main threat is handled. Evidence for every control is in
[SECURITY_CHECKLIST.md](SECURITY_CHECKLIST.md).

## 1. System overview

```mermaid
flowchart LR
    B[Browser<br/>React SPA] -- HTTPS --> N[nginx<br/>static files + /api proxy]
    N -- HTTP, private network --> A[ASP.NET Core API]
    A -- TDS, Encrypt=True, internal network --> D[(SQL Server)]
    A -- structured logs --> L[(Serilog files / console)]
```

| Component | Responsibility | Runs as |
|---|---|---|
| React SPA | UI only. Holds the access token in memory. Route guards are convenience, not security. | Browser |
| nginx | Serves the built SPA with a strict CSP, forwards `/api` to the API, overwrites `X-Forwarded-For`. | Non-root container, read-only file system |
| API | All authentication, authorization, validation and business rules. | Non-root chiseled container, read-only file system |
| SQL Server | Users, tasks, categories, hashed refresh tokens. | Internal network only, no published port |

## 2. Assets

| Asset | Why it matters |
|---|---|
| User credentials (password hashes) | Account takeover; password reuse on other sites. |
| Sessions (access token, refresh token cookie) | Act as the user without the password. |
| Admin role | Sees every task, assigns work, promotes users. |
| Task data | May contain private or business information; must stay within its owner, assignee and admins. |
| JWT signing key, database password | Forge tokens for any user; read or change all data. |
| Audit trail (audit columns, logs) | Needed to investigate abuse; must not leak secrets itself. |

## 3. Actors

| Actor | Capability |
|---|---|
| Anonymous internet user | Can call register, login, refresh, logout, health. |
| Signed-in member | Valid token for their own account; may try to reach other users' tasks or admin features. |
| Malicious administrator / stolen admin account | Full application rights; limited by audit logging and self-demotion rules. |
| Attacker with XSS in the page | Runs script in the SPA origin. |
| Network attacker | Observes or tampers with traffic outside TLS. |
| Compromised dependency | Malicious code in an npm/NuGet package or GitHub Action. |

## 4. Trust boundaries

1. **Browser → nginx/API**: everything from the client is untrusted (body, query, headers, cookies, token claims
   other than the signed ones).
2. **nginx → API**: only the configured proxy address may set `X-Forwarded-For` / `X-Forwarded-Proto`.
3. **API → SQL Server**: parameterized EF Core queries only; the database is not reachable from outside.
4. **CI → repository**: third-party actions pinned to commit SHAs; secrets never in the repository.

## 5. Threats and mitigations

| # | STRIDE | Threat | Mitigation |
|---|---|---|---|
| T1 | Spoofing | Password guessing / credential stuffing | Account lockout after 5 failures (one atomic update), 5 req/min per IP on credential endpoints, common-password list, 12-character minimum, generic error message. |
| T2 | Spoofing | Stolen refresh token | HttpOnly + Secure + SameSite=Strict cookie scoped to `/api/v1/auth`; rotation on every use; reuse revokes the whole family; absolute 7-day lifetime; only a SHA-256 hash is stored. |
| T3 | Spoofing | Forged or tampered JWT | HS256 pinned, issuer/audience/lifetime/signature validated, key ≥ 256 bits from secret configuration, app refuses to start without it. |
| T4 | Tampering | Mass assignment (role, owner, ids in the body) | Request DTOs only; role is never read from registration; owner comes from the token `sub`. |
| T5 | Tampering | Lost updates by concurrent edits | SQL Server `rowversion`; stale writes return 409. |
| T6 | Tampering / Elevation | IDOR: reading or changing another user's task | Object-level checks in `TaskService` for every read and write; invisible tasks return 404. |
| T7 | Elevation | Member calls admin endpoints, or an old admin token after demotion | `AdminOnly` policy checks the role **in the database** on every request, not the token claim. |
| T8 | Elevation | Admin locks everyone out | Admins cannot change their own role; serializable transaction re-checks the actor. |
| T9 | Tampering | SQL injection through search/sort | LINQ only, LIKE wildcards escaped, sort field whitelist mapped to fixed expressions. |
| T10 | Tampering | XSS through task titles/descriptions | React escapes all text (no `dangerouslySetInnerHTML`), strict CSP without `unsafe-inline`, server rejects control characters. |
| T11 | Spoofing | CSRF on cookie-based endpoints | SameSite=Strict cookie and a required `X-Requested-With` header on refresh/logout; other endpoints use bearer tokens, which browsers never attach automatically. |
| T12 | Information disclosure | Token theft from storage via XSS | Access token in memory only (never localStorage); refresh token not readable by JavaScript. |
| T13 | Information disclosure | Errors leaking internals | Global exception handler returns ProblemDetails without stack traces; Swagger only in Development. |
| T14 | Information disclosure | Secrets or personal data in logs | Message templates with ids only; passwords, tokens, titles and descriptions are never logged. |
| T15 | Denial of service | Flooding, huge payloads, huge pages | Global 100 req/min per IP, 1 MB body limit, page size ≤ 100, string length limits, refresh/logout 30 req/min. |
| T16 | Spoofing | Fake client IP to bypass rate limits | Forwarded headers trusted only from the configured proxy; `ForwardLimit = 1`; nginx overwrites the header. |
| T17 | Repudiation | Denying an action | Audit columns (`CreatedBy/At`, `UpdatedBy/At`, `DeletedBy/At`), soft delete, logs with user id, IP and correlation id for logins, lockouts, token reuse, role changes and deletes. |
| T18 | Tampering | Malicious dependency or CI action | Lock files, exact versions, `npm ci --ignore-scripts`, Dependabot, `npm audit` / NuGet vulnerability checks, gitleaks, actions pinned to SHAs. |

## 6. Residual risks and accepted limitations

- **Access tokens stay valid until they expire** (15 minutes by default) after logout or a password change.
  Refresh sessions are revoked immediately; a token deny-list was not added to keep the API stateless.
- **XSS would still allow actions as the user** while the page is open (the token is in memory). CSP and React's
  escaping make XSS unlikely, but no SPA can fully prevent this.
- **The demo `docker-compose.yml` uses the `sa` account** and applies migrations on start-up. A real deployment
  should use a least-privilege database login, run migrations as a release step, and terminate TLS in front of
  nginx (then enable HSTS there).
- **Audit events are written to logs after the database commit.** If the process crashes in between, the audit
  columns still show who changed the row last, but the log line is missing. A dedicated audit table written in
  the same transaction would close this gap.
- **No multi-factor authentication** and no e-mail verification (out of scope for the internship project).
