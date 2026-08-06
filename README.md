# Team Challenge Hub API

ASP.NET Core 8 Web API backing the Team Challenge Hub.

## Getting Started

### Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Build

```bash
dotnet build
```

### Database

Migrations are applied automatically on startup (`Program.cs` calls
`Database.Migrate()` before the app starts serving requests), so a fresh
clone works with no manual step.

If you ever need to apply migrations manually (e.g. to prep a database
without starting the app), run:

```bash
dotnet ef database update --project src/TeamChallengeHub.Api
```

### Run

```bash
dotnet run --project src/TeamChallengeHub.Api
```

### Test

```bash
dotnet test
```

## Authentication

Cookie-based sessions. `POST /api/auth/signup` and `POST /api/auth/signin`
issue an HttpOnly signed session cookie (`tch_session`); `POST
/api/auth/signout` clears it and `GET /api/auth/me` returns the current
session's user. The `X-User-Id` header is gone — every `/api/challenges` route
requires a session, and identity comes from the session's claims.

Two roles: `Collaborator` (default for new sign-ups) and `Admin`. Only the
`/api/users` endpoints are restricted to `Admin` outright; role also grants an
override on challenge content — see below.

The five seeded demo users have usernames `alex.kim`, `jordan.patel`,
`sam.rivera`, `taylor.nguyen`, `morgan.chen` and the default password
`ChangeMe123!` (`alex.kim` is the admin). Rotate these before exposing the app
beyond a local demo.

Challenge content is owner-or-admin: `PUT` and `DELETE /api/challenges/{id}`,
its two option routes, and the option-select route return 403 unless the caller
owns the challenge or is an `Admin`. A missing challenge is still 404 — existence
is checked before ownership. `PUT /api/challenges/{id}/status` is deliberately
NOT owner-gated, so a challenge can be reviewed by someone other than its author.

Known gaps, accepted at demo scale: no password reset, no email verification,
no MFA, and no rate limiting or lockout on repeated failed sign-ins.
