# Demo checklist

A 10-minute walk-through for mentors. Each step names what to show and the result to expect.

## Before the demo

- [ ] `git pull`, then `dotnet test` in `backend` and `npm test` in `frontend` are green.
- [ ] API running with the `https` profile, frontend with `npm run dev` (or `docker compose up --build`).
- [ ] A first admin exists (user-secrets `SeedAdmin:*` or the `SEED_ADMIN_*` values in `.env`).
- [ ] One normal user account and a few tasks with different statuses, priorities and due dates.

## Functional flow

| # | Step | Expected |
|---|---|---|
| 1 | Sign up a new user | Redirect to sign-in with "Account created". The new account is a **member**, never an admin. |
| 2 | Sign in with a wrong password | One generic message; after 5 failures the account is locked for 15 minutes. |
| 3 | Sign in as the member | Dashboard with Pending / In progress / Completed counts for **their** tasks only. |
| 4 | Create a task (category, priority, due date) | Task detail page opens; no "Assign to" field for members. |
| 5 | Task list: search, filter by status, sort by priority, change page | The URL changes and the API does the filtering (check the network tab). |
| 6 | Reload the browser | Still signed in (session restored from the HttpOnly cookie, no token in storage). |
| 7 | Sign in as the admin in another browser | Dashboard shows all tasks; admin assigns a task to the member. |
| 8 | Member opens the assigned task | Can change the status, cannot edit or delete. |
| 9 | Admin → Users → "Make admin" on the member | Member gets admin pages on the next request. |
| 10 | Admin → Categories: add, rename, try to delete a used one | Delete is refused with a clear message (409). |
| 11 | Delete a task | It disappears from lists and counts; the row stays in the database with `IsDeleted = 1`. |
| 12 | Profile → change password | Signed out everywhere; old password no longer works. |

## Security points to show

| Check | How |
|---|---|
| IDOR protection | Copy a task URL from the admin, open it as another member → "Task not found" (API returns 404). |
| Stale edit | Open the same task in two tabs, save in both → the second save shows the conflict message (409). |
| XSS | Create a task titled `<img src=x onerror=alert(1)>` → shown as plain text. |
| Admin API as member | In Swagger, call `GET /api/v1/users` with a member token → 403. |
| Rate limit | Six fast logins → 429 Too Many Requests. |
| Headers | DevTools → Network → response headers: CSP, `X-Content-Type-Options`, `X-Frame-Options`, no `Server`. |
| Quality | CI checks on the pull request (build, tests, lint, audit, gitleaks, Docker build) and the SonarQube quality gate. |
