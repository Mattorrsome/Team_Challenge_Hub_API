# Team Challenge Hub API — Implementation Plan

**Status:** All planned phases are implemented. Baseline on 2026-08-13:
`dotnet test` → **97 passed, 0 failed**.
**Last consolidated:** 2026-08-13
**Spec:** `../../specs/backend-design.md`

This document replaces the four dated backend plans
(`2026-07-29-backend-api`, `2026-08-04-auth-roles-backend`,
`2026-08-06-claude-ai-drafting`, `2026-08-11-challenge-author-attribution`).
Their per-step instructions and code snippets are not reproduced — the code and
the passing suite are the source of truth for what landed. What is kept here is
the phase order, the constraints that still bind future work, the verification
that is still outstanding, and what comes next.

**Goal:** an ASP.NET Core 8 Web API for delivery challenges — CRUD, a
centrally-enforced status flow, cookie-session auth with roles, owner-scoped
content writes, and AI drafting behind a configuration switch.

**Architecture:** Controller → Service → `DbContext`. Controllers are thin
(HTTP ↔ DTO mapping and authorization); `ChallengeService` owns orchestration
and is the single home for status transitions; `IAiDraftService` is the
provider seam and its draft endpoints never call `SaveChangesAsync`.

---

## Standing Constraints

These bound the original work and still bind any change to it.

- `net8.0`, controller-based Web API. Do not upgrade the framework; keep NuGet
  on the `8.0.11` line. `Nullable` and `ImplicitUsings` enabled.
- EF Core + SQLite. The database file stays out of source control.
- Controllers never touch `AppDbContext`; all querying lives in a service.
  Entities are never returned from a controller — DTOs only.
- Status transitions are validated **only** through
  `ChallengeService.TransitionStatus`'s single `(from, to)` lookup table.
- Draft endpoints are read-only: no code path in them may call
  `SaveChangesAsync`.
- No authentication bypass: identity comes from session claims. There is no
  `X-User-Id` fallback.
- Never log or return a password, a password hash, `RawNotes`, or
  `ProblemStatement`.
- The Anthropic API key must never appear in a tracked file. `appsettings.json`
  and `appsettings.Development.json` are both tracked, and tracked config keeps
  `AiDrafting:Provider = "mock"` so a fresh clone needs no key to build, test,
  or demo.
- Prompts, effort levels, and token limits live in code, not configuration.
- Roles are the exact strings `Collaborator` and `Admin` — the frontend union
  type and `[Authorize(Roles = "Admin")]` both depend on that casing.
- Integration tests run against an isolated SQLite test database via
  `WebApplicationFactory<Program>`, forced onto the mock AI provider.
- Commands run from the repo root: `dotnet build`, `dotnet test`,
  `dotnet test --filter <TestName>`. Migrations:
  `dotnet ef migrations add <Name> --project src/TeamChallengeHub.Api`.

---

## Phase 1 — Core API *(complete 2026-07-31)*

Ten tasks, in order: solution scaffolding → entities, `AppDbContext`, seed
migration → DTOs → `MockAiDraftService` → `ChallengeService` with the
transition table → users endpoint and the integration-test harness → challenge
CRUD → read-only draft endpoints → options, selection, explicit status
transitions → CORS, HTTPS, final DI wiring.

Landed on top of the plan: `DELETE /api/challenges/{id}` and
`DELETE /api/challenges/{id}/options/{optionId}` (2026-07-31), resolving the
original spec's Scope-vs-API-Surface contradiction in favour of "CRUD" — see
`../../2026-07-31-gap-analysis.md` F3/T1.

The per-step checkboxes in the original plan were never ticked during
execution and were deliberately left unticked: the red-phase gates and per-task
commits cannot be reconstructed after the fact, so ticking them retroactively
would have recorded verification nobody observed.

## Phase 2 — Auth & Roles *(complete)*

Six tasks: `User` gains `Username`/`PasswordHash`/`Role` with a seed-updating
migration → cookie authentication wiring → `AuthController` (signup, signin,
signout, me) → `[Authorize]` replaces `X-User-Id` on challenges and
`RequireUserIdAttribute` is deleted → admin-only user management → README.

Shipped **before** the companion Angular plan. The frontend was knowingly
broken between the two; `X-User-Id` was not kept alive as a bridge.

## Phase 3 — Claude AI Drafting *(code complete; manual verification outstanding)*

Five tasks: configuration plumbing and the `Program.cs` provider branch →
`ClaudeAiDraftService` → the 503 contract on both draft endpoints → input
length caps → documentation and manual verification.

Shipped independently of the frontend half. Until the Angular error-messaging
plan landed, a draft failure showed the generic snackbar rather than an inline
message — worse messaging, not a broken state.

**Steps 2, 5 and 6 of the manual verification have not passed** (see the
spec's Manual verification table; 2 and 6 are blocked on Anthropic Console
credit). That pass is the *entire* substitute for automated coverage of the
transport path, because the design declined a transport seam. Until it
completes the feature is merged-but-dark: **do not set
`AiDrafting:Provider = claude` in any environment.**

## Phase 4 — Challenge Author Attribution *(complete)*

Two tasks: `SubmittedByName` on `ChallengeDto`, `.Include(c =>
c.SubmittedByUser)` on the three read queries, and the mapping in `ToDto` →
an explicit reference load in `CreateAsync`, the one path that builds its
entity in memory rather than reading it back.

No schema change, no migration, no new endpoint, no authorization change.

Follow-up after review: `SignUp` no longer sets `Name = username` — the
request carries an optional `Name` and the server derives one from the handle
when it is absent.

---

## Remaining Work

Ordered by what unblocks the most.

1. **Finish the Claude manual verification** — steps 2, 5, 6 in the spec. Needs
   Anthropic Console credit and a running server; cannot be delegated to an
   automated agent. This is the gate on enabling the real provider anywhere.
2. **Data-handling review** before `Provider = claude` runs outside a local
   demo — `RawNotes` and `ProblemStatement` leave the deployment at that point.
   Fold the server-side `fallbacks` question (spec Open Item 3) into the same
   review rather than deciding it separately.
3. **Thread a `CancellationToken` through `IAiDraftService`** (spec Open Item
   1) — an interface signature change, which is why it was not done inside the
   drafting plan.
4. **Give the ownership check its own projection** —
   `Task<int?> GetOwnerIdAsync(int id)` on `IChallengeService` (spec Open Items
   5 and 6). A new service seam, so its own change.
5. **Collect a display name on the Angular sign-up form** (spec Open Item 7).
   The API accepts `Name` today and needs no further change.
6. **Cheap fixes** whenever the surrounding code is next touched: the surrogate
   pair in `Truncate` (Open Item 2), and documenting `AiDrafting:Model` as
   overridable in the README — it is configurable precisely so a cheaper model
   can be tried without a rebuild, and the README never says so.

## Deferred / accepted, not planned

Carried from the specs and deliberately not built: no rate limiting or lockout
on failed sign-ins, no password reset, no email verification, no MFA, no
multi-session management, no guard against an admin demoting themselves, and no
cascade or reassignment when deleting a user who owns challenges (409 instead).

## Definition of Done for any change here

- `dotnet test` passes with no reduction in the 97-test baseline.
- No entity is returned from a controller and no controller touches
  `AppDbContext`.
- Any new challenge-response path populates `SubmittedByUser`, because a missing
  `Include` fails silently as an empty string rather than an error.
- No tracked file gains an API key or the value `claude`.
- Superseded or rejected decisions are appended to the spec's Decision Log
  rather than left as contradictions in the prose.
</content>
