# Team Challenge Hub — Auth & Roles (Backend)

**Date:** 2026-08-03
**Status:** Approved
**Base spec:** `2026-07-27-backend-design.md`
**Companion spec:**
`../../../Team_Challenge_Hub_Angular/docs/specs/2026-08-03-auth-roles-frontend.md`

## Problem Statement

The base spec's `X-User-Id` header is explicitly documented as unverified
self-reported identity. This introduces real credential-based sign-up/sign-in,
a server-issued session, and a collaborator/admin role split with admin-only
user management — closing that gap while staying at demo scale (no MFA,
password reset, or email verification).

## Scope

In scope:
- `User` entity gains `Username`, `PasswordHash`, `Role`
- Sign-up / sign-in / sign-out endpoints, cookie-based session
- `[Authorize]` on all challenge/option write endpoints (replaces
  `X-User-Id` header entirely)
- Admin-only user management: list, delete (blocked if owns challenges),
  change role
- `GET /api/challenges?userId=` stays as a filter param, but the acting
  user's identity now comes from the session, not a header

Out of scope:
- Password reset / email verification / MFA
- Rate limiting on sign-in attempts (documented gap, see Security)
- Multi-session management (e.g. "sign out everywhere")

## Data Model Changes

```
User
  Id (int, PK)
  Username (string, required, unique, max 50)
  PasswordHash (string, required)
  Role (enum: Collaborator, Admin; default Collaborator)
  Name (string)                          # existing display name, unchanged
```

Migration updates the existing 5 seeded users: each gets `PasswordHash` for a
documented default password (`ChangeMe123!`, hashed with the same hasher used
for sign-up), one seeded user set to `Role = Admin`, the rest
`Role = Collaborator`.

## API Surface (additions/changes)

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/auth/signup` | create account (Username, Password) → `Collaborator` role, auto-signs-in |
| POST | `/api/auth/signin` | validate credentials, issue HttpOnly signed session cookie |
| POST | `/api/auth/signout` | clear session cookie |
| GET | `/api/auth/me` | current session's user (id, username, role), 401 if none |
| GET | `/api/users` | **admin-only** — list all users incl. role |
| DELETE | `/api/users/{id}` | **admin-only** — delete user; 409 if user owns any challenges |
| PUT | `/api/users/{id}/role` | **admin-only** — change a user's role |

All existing challenge/option endpoints from the base spec keep their
routes; their identity source changes from `X-User-Id` header to
`[Authorize]`-resolved session user. `X-User-Id` header support is removed
entirely, not kept as a fallback.

## Auth Mechanics

- ASP.NET Core cookie authentication (`AddAuthentication().AddCookie(...)`):
  HttpOnly, `SameSite=Lax` (frontend and API are different origins in dev —
  documented as a config point if `SameSite=None; Secure` is needed
  depending on deploy topology), signed/encrypted via the framework's data
  protection.
- Passwords hashed with ASP.NET Core Identity's `PasswordHasher<User>` (no
  need to pull in full Identity — just the hasher), never stored or logged
  in plaintext.
- `[Authorize]` on all challenge/option controllers; `[Authorize(Roles =
  "Admin")]` on the new user-management endpoints.
- CORS updated: `AllowCredentials()` with an explicit frontend origin (no
  wildcard, which is incompatible with credentialed requests).

## Role Rules

> **Superseded in part by `2026-08-05-challenge-ownership-backend.md`.** The
> second bullet below no longer holds: challenge/option content writes are now
> owner-or-admin. The review workflow (status transitions) does remain
> identical for both roles.

- Two roles: `Collaborator` (default), `Admin`.
- The only role-gated actions are the three admin endpoints above (list
  users, delete user, change role) — everything else (create/edit/delete own
  challenges, review workflow) is identical for both roles, per the
  original request's scope.
- An admin can change any user's role, including demoting themselves — no
  extra guard against self-demotion (small trusted-team scale; document as
  an accepted risk, not a defect).

## Deletion Rules (new)

- `DELETE /api/users/{id}` returns 409 if `SubmittedByUserId` matches any
  existing challenge — admin must be told to have those challenges removed
  first (no cascade, no reassignment endpoint in this scope).
- Existing challenge/option deletion rules (base spec) unchanged.

## Validation

- Sign-up: `Username` required, unique (400 with a field error on conflict,
  matching the existing DTO validation pattern — not 409), max 50 chars;
  `Password` required, minimum length 8 (data annotation, no complexity
  rules beyond length — demo scale).
- Sign-in: generic "invalid username or password" error on failure (doesn't
  reveal whether the username exists).

## Testing

- **Unit test** (xUnit): password hashing round-trip (hash then verify);
  role-check logic for admin-only actions.
- **Integration test** (`WebApplicationFactory`): sign-up → sign-in →
  authenticated request succeeds; unauthenticated request to a protected
  route returns 401; non-admin request to an admin route returns 403;
  delete-user-with-challenges returns 409.

## Security & Privacy

- Session cookie is HttpOnly + signed — not readable by frontend JS,
  mitigating XSS token theft (improvement over the base spec's
  fully-client-controlled `X-User-Id`).
- No rate limiting or lockout on repeated failed sign-in attempts —
  documented gap, acceptable at demo/small-team scale; would need
  addressing (e.g. `AspNetCoreRateLimit` or a simple attempt counter) before
  any internet-facing deployment.
- Default seeded-user password (`ChangeMe123!`) is documented in this spec
  and should be rotated if this app is ever exposed beyond a trusted local
  demo.
- Still no email verification — usernames are unverified identifiers, same
  trust model as the base spec's "no PII beyond a display name" stance.

## Assumptions

- Lightweight auth confirmed: username + password, no email, cookie session
  — not full production identity — confirmed during design discussion
  (2026-08-03).
- Seeded users keep their data via default passwords rather than being
  dropped, so existing demo challenges retain valid owners — confirmed
  during design discussion (2026-08-03).

## Open Questions

None — all decisions confirmed during design discussion (2026-08-03).
