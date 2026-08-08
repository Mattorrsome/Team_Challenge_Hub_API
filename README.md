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

## AI Drafting

The two draft endpoints run through `IAiDraftService`, selected by
configuration:

| `AiDrafting:Provider` | Implementation | Behaviour |
|---|---|---|
| `mock` (default) | `MockAiDraftService` | Deterministic template transform, no external calls |
| `claude` | `ClaudeAiDraftService` | Real Claude API calls (`claude-opus-5` by default) |

A fresh clone runs on `mock`, so no key is needed to build, test, or demo.

To use the real provider locally:

```bash
dotnet user-secrets set AiDrafting:Provider claude --project src/TeamChallengeHub.Api
dotnet user-secrets set AiDrafting:ApiKey <your-key> --project src/TeamChallengeHub.Api
```

Both settings go in user-secrets deliberately: no tracked file should say
`claude` or hold a key. In a deployment, use the `AiDrafting__Provider` and
`AiDrafting__ApiKey` environment variables or a key vault. Startup fails with
an actionable message if the provider is `claude` and no key is configured.

`RawNotes` and `ProblemStatement` are sent to Anthropic when the provider is
`claude`, and both are capped at 4000 characters. See the design spec's
Security & Privacy section — a data-handling review is due before enabling
this outside a local demo.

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
