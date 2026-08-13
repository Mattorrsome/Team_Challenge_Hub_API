# Team Challenge Hub — Backend Design

**Status:** Current. This is the single authoritative backend spec.
**Last consolidated:** 2026-08-13
**Companion (frontend):** `../../../Team_Challenge_Hub_Angular/docs/specs/`
**Plan:** `../superpowers/plans/backend-plan.md`

This document replaces the five dated backend specs that preceded it
(`2026-07-27-backend-design`, `2026-08-03-auth-roles-backend`,
`2026-08-05-challenge-ownership-backend`, `2026-08-06-claude-ai-drafting-design`,
and the two `deferred-review-findings` files). Where those contradicted each
other, the later decision is stated here as the only decision; what was
superseded or rejected is recorded in [Decision Log](#decision-log).

---

## Problem Statement

Provide a Web API that lets team members submit delivery challenges, request
AI-assisted drafts of a problem statement and solution options (never
auto-persisted), accept human-reviewed versions, select an option, and move a
challenge through a controlled review status flow — with real credential-based
sessions, a collaborator/admin role split, and owner-scoped content editing.

## Scope

In scope:
- CRUD for challenges and solution options
- Status transition validation (only defined moves allowed)
- AI drafting behind `IAiDraftService`, with a mock default and a real Claude
  provider selected by configuration
- Credential sign-up/sign-in, HttpOnly cookie session, `Collaborator`/`Admin`
  roles, admin-only user management
- Owner-or-admin enforcement on challenge/option **content** writes
- Author display name on every challenge response
- SQLite persistence via EF Core

Out of scope:
- Password reset, email verification, MFA, sign-in rate limiting/lockout,
  multi-session management
- Streaming, tool use, prompt caching, the Batches API for the Claude provider
- Multi-tenant/organization concepts, co-owners, ownership transfer
- Filtering or sorting challenges by author

## Tech Stack

- ASP.NET Core 8 (LTS) Web API, controller-based. Do not upgrade the target
  framework; NuGet stays on the `8.0.11` line.
- EF Core 8 + SQLite (file-based; db file git-ignored)
- Cookie authentication + `PasswordHasher<User>` from
  `Microsoft.Extensions.Identity.Core` (not full Identity)
- The `Anthropic` .NET SDK for the real drafting provider
- xUnit; `WebApplicationFactory<Program>` for integration tests against an
  isolated SQLite test database

## Architecture

Controller → Service → `DbContext`. Controllers are thin (HTTP ↔ DTO mapping,
authorization checks); they never touch `AppDbContext` and never return
entities.

```
src/TeamChallengeHub.Api/
  Program.cs                       # DI, auth, CORS, AI provider branch
  appsettings.json
  Controllers/
    AuthController.cs              # signup / signin / signout / me
    UsersController.cs             # admin-only user management
    ChallengesController.cs        # challenges, options, drafts, status
  Services/
    IChallengeService / ChallengeService     # status transitions, orchestration
    IAiDraftService                          # drafting seam
      MockAiDraftService                     # Provider = mock (default)
      ClaudeAiDraftService                   # Provider = claude
    AiDraftingOptions.cs
    AiDraftUnavailableException.cs
  Data/
    AppDbContext.cs
    Entities/  (User, Challenge, SolutionOption, ChallengeStatus)
    Migrations/
  DTOs/
    AuthDtos.cs, UserDto.cs, ChallengeDtos.cs, SolutionOptionDtos.cs
tests/TeamChallengeHub.Api.Tests/
  Unit/         MockAiDraftServiceTests, ChallengeServiceTests,
                ClaudeAiDraftServiceTests
  Integration/  SqliteWebApplicationFactory, CustomWebApplicationFactory,
                AuthTestClient, UsersEndpointTests, ChallengesEndpointTests
```

`ChallengesController` cannot tell which `IAiDraftService` implementation it
holds. Swapping providers is a configuration value, not a code change.

## Data Model

```
User
  Id (int, PK)
  Username (string, required, unique, max 50)   # login handle
  PasswordHash (string, required)
  Role (enum: Collaborator, Admin; default Collaborator)
  Name (string)                                  # display name, never empty

Challenge
  Id (int, PK)
  Title (string, required, max 200)
  RawNotes (string, required)
  ProblemStatement (string, nullable until drafted+accepted)
  Status (enum: Submitted, ProblemStatementDrafted, OptionsDrafted,
          OptionSelected, InReview, Approved, Rejected)
  SubmittedByUserId (int, FK -> User)
  SubmittedByUser (navigation)
  CreatedAt / UpdatedAt (UTC datetime)

SolutionOption
  Id (int, PK)
  ChallengeId (int, FK -> Challenge, cascade delete)
  Text (string, required)
  IsSelected (bool, default false)
  CreatedAt (UTC datetime)
```

Five users are seeded via `HasData`; there is no user-creation endpoint beyond
sign-up. Roles are the exact strings `Collaborator` and `Admin` — the frontend
union type and `[Authorize(Roles = "Admin")]` both depend on that casing.

| Id | Username | Name | Role |
|---|---|---|---|
| 1 | `alex.kim` | Alex Kim | Admin |
| 2 | `jordan.patel` | Jordan Patel | Collaborator |
| 3 | `sam.rivera` | Sam Rivera | Collaborator |
| 4 | `taylor.nguyen` | Taylor Nguyen | Collaborator |
| 5 | `morgan.chen` | Morgan Chen | Collaborator |

Seeded password: `ChangeMe123!` (hashed with the same hasher as sign-up).
Rotate before any exposure beyond a trusted local demo.

## API Surface

Identity comes from the session cookie's `ClaimTypes.NameIdentifier` claim.
There is no `X-User-Id` header — it was removed entirely, not kept as a
fallback.

### Auth

| Method | Route | Auth | Purpose |
|---|---|---|---|
| POST | `/api/auth/signup` | anonymous | create account (`Username`, `Password`, optional `Name`) → `Collaborator`, auto-signs-in |
| POST | `/api/auth/signin` | anonymous | validate credentials, issue HttpOnly signed session cookie (`tch_session`) |
| POST | `/api/auth/signout` | session | clear the session cookie |
| GET | `/api/auth/me` | session | current user (id, username, name, role); 401 if none |

### Users

| Method | Route | Auth | Purpose |
|---|---|---|---|
| GET | `/api/users` | Admin | list all users incl. role |
| DELETE | `/api/users/{id}` | Admin | delete user; **409** if the user owns any challenge |
| PUT | `/api/users/{id}/role` | Admin | change a user's role |

### Challenges & options

| Method | Route | Auth | Purpose |
|---|---|---|---|
| GET | `/api/challenges?status=&userId=` | session | list, optional filters |
| GET | `/api/challenges/{id}` | session | detail incl. options |
| POST | `/api/challenges` | session | create (`Title`, `RawNotes`); status = `Submitted`, author = session user |
| PUT | `/api/challenges/{id}` | owner or Admin | update Title/ProblemStatement (human-accepted text) |
| DELETE | `/api/challenges/{id}` | owner or Admin | delete from any status; options cascade |
| POST | `/api/challenges/{id}/draft-problem-statement` | session | AI draft from RawNotes — **read-only, not persisted** |
| POST | `/api/challenges/{id}/draft-solution-options` | session | AI draft 2-3 options — **read-only, not persisted** |
| POST | `/api/challenges/{id}/options` | owner or Admin | persist a human-accepted option |
| PUT | `/api/challenges/{id}/options/{optionId}/select` | owner or Admin | mark one option selected, deselect others; status → `OptionSelected` |
| DELETE | `/api/challenges/{id}/options/{optionId}` | owner or Admin | delete an option; **409** if it is the selected one |
| PUT | `/api/challenges/{id}/status` | session | transition status; **409** if the move isn't allowed from the current state |

### `ChallengeDto`

```csharp
public record ChallengeDto(
    int Id,
    string Title,
    string RawNotes,
    string? ProblemStatement,
    string Status,
    int SubmittedByUserId,
    string SubmittedByName,      // author's display name
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<SolutionOptionDto> Options
);
```

Six endpoints return this shape: `GET /api/challenges`,
`GET /api/challenges/{id}`, `POST /api/challenges`, `PUT /api/challenges/{id}`,
`PUT /api/challenges/{id}/options/{optionId}/select`,
`PUT /api/challenges/{id}/status`. `POST .../options` returns a
`SolutionOptionDto`; the `draft-*` and `DELETE` endpoints are unaffected.

`SubmittedByName` carries `User.Name`, **never** `User.Username`. A login handle
on an endpoint any signed-in user can call for any challenge id would publish a
harvestable list of valid sign-in identifiers; a display name is a label.

## Status Transition Rules

```
Submitted               -> ProblemStatementDrafted   (on accepting the problem statement)
ProblemStatementDrafted -> OptionsDrafted            (on accepting the first option)
OptionsDrafted          -> OptionSelected            (on selecting an option)
OptionSelected          -> InReview                  (explicit user action)
InReview                -> Approved | Rejected       (explicit review decision)
```

Enforced centrally by `ChallengeService.TransitionStatus` against a single
lookup table of allowed `(from, to)` pairs. Every caller — other service
methods, controllers, tests — routes through that one method.

### Deletion rules

Documented alongside `AllowedTransitions` in `ChallengeService`, because
deletion interacts with the status flow:

- A challenge is deletable from any status; its options go with it via the FK
  cascade.
- The **selected** option cannot be deleted — 409. Clearing the selection would
  be the only backwards move in a table that models forward transitions
  exclusively; instead the caller selects a different option (which deselects
  this one) and then deletes it.
- `DELETE /api/users/{id}` is 409 while that user owns any challenge — no
  cascade, no reassignment endpoint.

## Authorization Rules

A challenge's **content** is owned; its **workflow** is shared.

- A request may mutate content when the acting user is `Admin` **or** when
  `challenge.SubmittedByUserId` equals the acting user's id. Five endpoints
  carry this check (marked "owner or Admin" above).
- Status transitions stay open to any signed-in user. Gating them would let an
  owner advance their own challenge from `InReview` to `Approved` —
  self-approval makes the review step a formality.
- Read endpoints stay open to any signed-in user.
- The only role-gated routes are the three `/api/users` admin endpoints.
- An admin may change any user's role, including demoting themselves — no
  self-demotion guard, an accepted risk at trusted-team scale.

### Status code order

Existence is checked before ownership: a missing challenge is **404**, someone
else's challenge is **403**. This reveals that an id exists, accepted at
trusted-team scale — collapsing both to 404 would hide the distinction from
legitimate users debugging a broken link, and ids are already enumerable
through the shared review workflow. 403 bodies carry no owner detail.

Enforcement lives in `ChallengesController` (`DenyIfCannotEdit`), which already
resolves the acting user — deliberately not an action filter, which would have
to load the challenge the action then loads again.

## Auth Mechanics

- ASP.NET Core cookie authentication: HttpOnly, `SameSite=Lax`, signed and
  encrypted via data protection. `SameSite=None; Secure` is the config point if
  the deploy topology needs cross-site cookies.
- Passwords hashed with `PasswordHasher<User>`; never stored, logged, or
  returned.
- CORS: explicit frontend origin (`AllowedOrigin`, default
  `http://localhost:4200`) with `AllowCredentials()` — no wildcard, which is
  incompatible with credentialed requests.
- HTTPS redirection enabled (Kestrel dev cert locally).

### Sign-up display name

`SignUpRequest` carries an optional `Name`. When absent, the server derives a
display name from the username (`casey.nolan` → `Casey Nolan`) rather than
publishing the handle verbatim. Seeded users carry real names via `HasData`, so
`Name` is never empty and `ToDto`'s `?? string.Empty` fallback is unreachable.

## AI Drafting

```csharp
public interface IAiDraftService
{
    Task<string> DraftProblemStatementAsync(string rawNotes);
    Task<IReadOnlyList<string>> DraftSolutionOptionsAsync(string problemStatement);
}
```

| `AiDrafting:Provider` | Implementation | Behaviour |
|---|---|---|
| `mock` (default, tracked config) | `MockAiDraftService` | Deterministic template transform, no external calls |
| `claude` | `ClaudeAiDraftService` | Real Claude API calls |

`MockAiDraftService` produces the same `Problem: / Impact: / Context:` labelled
shape as the real provider, so frontend panels and its unit tests stay
meaningful under both. It is the test and offline-demo implementation, not dead
code.

### Configuration

```csharp
public class AiDraftingOptions
{
    public AiDraftingProvider Provider { get; set; } = AiDraftingProvider.Mock;
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "claude-sonnet-4-6";
}
```

Only Provider, ApiKey, and Model are configurable — Model so a cost experiment
needs no rebuild. Effort, token limits, and prompts stay in code, where the
tests that depend on their output live.

Startup **throws** when `Provider = claude` and no key is configured, so a
misconfigured deploy fails loudly instead of silently serving template text as
AI output. The key travels through .NET configuration only:

- Local: `dotnet user-secrets set AiDrafting:ApiKey <key>` (and
  `AiDrafting:Provider claude` — provider goes in user-secrets too, so no
  tracked file ever says `claude`)
- Deployed: `AiDrafting__ApiKey` / `AiDrafting__Provider`, or a key vault

`AnthropicClient` is a singleton (it owns an `HttpClient`) with
`Timeout = 30s` and `MaxRetries = 1` — the SDK default of 10 minutes is
unusable behind a UI click; worst case becomes ~60s rather than ~30 minutes.
`ClaudeAiDraftService` is scoped, matching every other registration.

### The two calls

Common to both: no streaming, no tools, no `Thinking` parameter (adaptive
thinking is the model default), `Effort.Low` — both are short drafting tasks.

`MaxTokens` is 8192 for the problem statement and 4096 for the options,
deliberately above what the text needs: `MaxTokens` caps thinking **plus**
response text, and adaptive thinking draws from the same budget before any
output text is written. A tight budget truncates mid-sentence instead of
failing cleanly. It is a ceiling, not a spend commitment, so headroom costs
nothing on a normal draft; `stop_reason: "max_tokens"` is treated as a failure
rather than returning partial text.

**`DraftProblemStatementAsync`** — plain text. System prompt (in code):

> You turn rough delivery-challenge notes into a concise problem statement for a
> team review. Output exactly three labelled sections: `Problem:`, `Impact:`,
> `Context:` — one short paragraph each. Use only information present in the
> notes; if the notes don't cover impact or context, write `Not specified`.
> Output the statement only: no preamble, no markdown.

**`DraftSolutionOptionsAsync`** — structured output. System prompt (in code):

> You propose distinct solution options for a delivery challenge. Return 2-3
> options. Each is one self-contained paragraph naming the approach and its main
> trade-off. Options must be materially different from one another, not
> rewordings. Base them only on the problem statement.

`OutputConfig.Format` is a `JsonOutputFormat` whose schema is
`{ options: string[] }`, `required: ["options"]`,
`additionalProperties: false`. The option **count lives in the prompt, not the
schema** — structured outputs do not support array constraints such as
`minItems`, so a count there would be silently dropped. A new schema compiles
on first use and is cached 24 hours, so the first options request after a
deploy is measurably slower.

Parsing is `internal static ParseOptions(string json)`: deserialize, throw
`AiDraftUnavailableException` on malformed JSON or an empty/absent list, and
`Take(3)` to keep the documented 2-3 contract even if the model returns more.
This is the class's only unit-testable logic — see [Testing](#testing).

### Error handling

`ClaudeAiDraftService` translates six failure classes into
`AiDraftUnavailableException`, which both controller actions map to
**503 `{ error }`** inline:

| Failure | Message theme |
|---|---|
| `AnthropicException` (rate limit, 5xx, bad key, malformed body, IO) | Unavailable — try again |
| Timeout | Unavailable — try again |
| `StopReason == "refusal"` | Declined — edit the notes and retry |
| `stop_reason: "max_tokens"` | Unexpected response — try again |
| No usable text block in the response | Unexpected response — try again |
| Malformed or empty structured payload (options only) | Unexpected response — try again |

The status is always 503; the message differs, because an outage is worth
retrying while a refusal means the input needs editing. Two inline `catch`
blocks matching the controller's existing `new { error = ... }` style — no
exception middleware for two call sites. Nothing is persisted by these
endpoints, so a failure costs one click and leaves no partial state.

`ILogger<ClaudeAiDraftService>` logs the exception and the failing operation. It
must **never** log `RawNotes` or `ProblemStatement`.

### Input caps

`RawNotes` and `ProblemStatement` are capped at **4000 characters**, in two
layers guarding different holes:

1. `[MaxLength(4000)]` on both DTO fields → 400 with field errors through
   existing `ModelState` validation. DTO-only, so **no migration**.
2. Defensive truncation in `ClaudeAiDraftService` before the prompt is built —
   rows created before the cap existed can still hold unbounded text, and the
   service is the last point before a billed call.

## Human Review Gate

Draft endpoints never write to the database — they return generated text only.
Persistence happens solely through the explicit `PUT`/`POST` endpoints carrying
the (possibly human-edited) final text. Enforced by no draft code path calling
`SaveChangesAsync`.

## Validation

- Data Annotations on request DTOs (`[Required]`, `[MaxLength]`) + `ModelState`
  → 400 with field errors.
- Sign-up: `Username` required, unique, max 50 — a conflict is **400 with a
  field error**, not 409, matching the existing DTO validation pattern.
  `Password` required, min length 8, no complexity rules (demo scale).
- Sign-in failure: generic "invalid username or password", which does not
  reveal whether the username exists.
- Status transition validity in the service layer → 409.

## Testing

- **Unit:** `ChallengeService.TransitionStatus` (valid succeeds, invalid
  fails); password hashing round-trip; `MockAiDraftService` output shape;
  `ClaudeAiDraftServiceTests` covering `ParseOptions` (well-formed JSON yields
  the list, four options yield three, empty array throws, malformed JSON
  throws).
- **Integration** (`WebApplicationFactory` + SQLite test db):
  - full create → draft → accept flow, asserting the persisted status
  - `DraftProblemStatement_returns_draft_without_persisting`
  - sign-up → sign-in → authenticated request; 401 unauthenticated; 403
    non-admin on an admin route; 409 deleting a user who owns challenges
  - owner edits their own challenge; non-owner collaborator gets 403 on
    `PUT /api/challenges/{id}`; admin edits another user's challenge; a
    non-owner can still advance status; a missing id is still 404, not 403
  - `SubmittedByName` is present and correct on each path that builds a
    `ChallengeDto`, including `POST` (the `CreateAsync` path, the only one that
    is not a query) and a challenge authored by another user
  - the 503 contract, via a factory variant registering a stub
    `IAiDraftService` that throws `AiDraftUnavailableException`
- `CustomWebApplicationFactory` sets `AiDrafting:Provider = mock`, so no
  `AnthropicClient` is ever constructed under test and CI needs no key —
  regardless of a real key sitting in local user-secrets.

**No transport seam for the Claude provider.** An interface with one production
implementation existing only so a fake can stand in for it would prove less
than the manual pass below. The stated cost: whether the outgoing request is
shaped correctly, and whether a genuine SDK failure maps to the exceptions
caught, is covered only by that manual pass.

### Manual verification (Claude provider)

Needs a real key and a running server; cannot be delegated to an automated
agent.

| # | Step | Status (2026-08-08) |
|---|---|---|
| 1 | user-secrets hold `Provider=claude` + a real key; no tracked file changed | Done |
| 2 | Create a challenge, call both draft endpoints: three labels present, 2-3 materially different options, tolerable timing | **Blocked** — live call reaches Anthropic (auth accepted) then `invalid_request_error: Your credit balance is too low`. Re-run once credit is added. |
| 3 | Deliberately bad key → 503 with the inline message, not a 500, no hang | Done |
| 4 | Grep the run log for `sk-ant` and the bad key string | Done — no match; logged exception is `AnthropicUnauthorizedException` / `"invalid x-api-key"` only |
| 5 | Remove the key, keep `Provider=claude` → startup throws naming `AiDrafting:ApiKey` | **Open** — not exercised live |
| 6 | Draft ~4000 characters of real notes, inspect `stop_reason` on both calls to confirm 8192 is genuine headroom with adaptive thinking | **Open** — blocked on the same credit issue |
| 7 | `dotnet test` with no user-secrets set | Done — all green on the mock path |

**Do not enable `claude` in any environment before steps 2, 5 and 6 pass.**
Tracked config keeps `Provider: mock`, so the feature is merged-but-dark and a
fresh clone is unaffected.

## Security & Privacy

- The session cookie is HttpOnly and signed — unreadable by frontend JS,
  mitigating XSS token theft. Identity comes from session claims and cannot be
  spoofed by the caller.
- No rate limiting or lockout on failed sign-ins — accepted at demo scale;
  needs addressing before any internet-facing deployment.
- No email verification; usernames are unverified identifiers.
- The seeded default password is documented above and must be rotated before
  any non-trusted exposure.
- The SQLite database file is git-ignored.
- `Username`, `PasswordHash`, and `Role` are never serialized on a challenge
  response — `ToDto` maps exactly one property off the navigation property,
  never the `User` object.
- The author's **display name** is visible to any signed-in user who can fetch
  a challenge, so display names of all authors are enumerable. Accepted at
  trusted-team scale.
- The API key lives in user-secrets or an environment variable, never a tracked
  file. Prompt content is never logged.
- `RawNotes` and `ProblemStatement` are business-sensitive internal-use text.
  They leave the deployment when `Provider = claude`; **a data-handling review
  is due at the moment that provider is enabled.** Length caps bound both
  per-request cost and the volume of sensitive text sent to a third party.

## Assumptions

- Single-instance deployment; no concurrency control beyond EF Core's default
  optimistic behaviour.
- SQLite is sufficient; a swap to SQL Server touches only the connection string
  and provider registration.
- Seeded users are fixed at migration time and keep their data via default
  passwords, so existing demo challenges retain valid owners.
- Lightweight auth (username + password, no email, cookie session) rather than
  full production identity.
- Content is owned but workflow is shared; admins override ownership on all
  five gated endpoints.
- The display name, not the login handle, is what the UI shows.

## Open Items

Reviewer findings judged real and deliberately not fixed. Nothing here blocks
merge; items fixed during review are absent — they live in git history.

### 1. No `CancellationToken` reaches the provider

*Minor; the most likely of these to matter.* `IAiDraftService` declares none, so
`HttpContext.RequestAborted` cannot propagate. A user who navigates away
mid-draft still burns the 30s timeout plus retry, and the tokens generated in
that window are billed.

**Fix sketch:** add `CancellationToken cancellationToken = default` to both
interface methods (existing callers keep compiling), pass
`HttpContext.RequestAborted` from the two actions, thread it into
`Messages.Create`, add the parameter to `MockAiDraftService`. Decide whether a
deliberate cancellation should propagate as a cancellation rather than the 503
that `TaskCanceledException` currently produces.

### 2. `Truncate` can split a surrogate pair

*Cosmetic.* `text[..4000]` can cut between the halves of a surrogate pair.
Reachable only for rows predating the DTO cap, and only when character 4000
lands mid-pair; `Utf8JsonWriter` substitutes U+FFFD rather than throwing.
**Fix:** if `char.IsHighSurrogate(text[MaxPromptCharacters - 1])`, cut one
character shorter.

### 3. Server-side `fallbacks` is not used

*Future consideration, not a defect.* A refusal surfaces as a 503 rather than
being re-served by another model inside the same call. Defensible: delivery
notes are ordinary business text, refusals should be vanishingly rare, and the
user is the right person to reword the input. **Revisit if** refusals show up in
practice — and fold it into the data-handling review rather than bolting it on,
since a fallback model widens the set of models seeing `RawNotes`.

### 4. Full-exception logging is a residual key-exposure surface

*Minor, accepted; raised by two reviewers independently.* `_logger.LogError(ex,
…)` renders the SDK exception's message and stack. Anthropic's error bodies are
not believed to echo the key or request body — an assumption about a third
party's format, not a property this code enforces. Dropping to
`ex.GetType().Name` would make real failures much harder to diagnose, so the
detail stays; manual verification step 4 converts the assumption into a checked
fact **for that SDK version only**. Re-check after any `Anthropic` package
upgrade.

### 5. The ownership check materializes a full `User` on every write

*Minor — efficiency and a widened in-memory exposure surface.*
`DenyIfCannotEdit` needs only `SubmittedByUserId` but reads through
`GetByIdAsync`, which now carries `.Include(c => c.SubmittedByUser)`. Three
endpoints that never build a `ChallengeDto` join `Users` and materialize a
tracked `User` — `Username`, `Role`, `PasswordHash` — that is discarded; two
others do the join twice per request. Nothing reaches the wire; what changed is
that hashes are read into process memory on more requests than before.

**Fix sketch:** add `Task<int?> GetOwnerIdAsync(int id)` to `IChallengeService`
projecting just the owner id, and have `DenyIfCannotEdit` call it. The nullable
return is load-bearing — it must keep distinguishing 404 from 403.

### 6. `GetAllAsync` repeats the author's columns once per option row

*Minor, same root cause as 5.* The reference join sits in the same query as the
`Options` collection join, so EF Core's single-query strategy multiplies the
author's columns — `PasswordHash` among them — by the option count. **Fix:**
`.AsSplitQuery()` on that one query, but only if a trace shows it mattering;
split queries trade one wide result for several round trips.

### 7. A derived display name is still a function of the login handle

*Minor, accepted; cross-repo.* When sign-up supplies no `Name`, the server
derives one from the username — reversible, so it narrows rather than closes
the exposure. Closing it needs the Angular sign-up form to collect a display
name and pass it through `AuthService.signUp`; the API accepts it today and
needs no further change. Seeded users are unaffected.

### Triaged ship-as-is

Recorded so they are not re-raised:

| Item | Why it stands |
|---|---|
| The explanatory comment sits on the first controller catch block only | The two blocks are eight lines apart in one file; it reads as covering both. |
| The "never construct a real `AnthropicClient` under test" comment is on `CustomWebApplicationFactory` while the `UseSetting` lives in the `SqliteWebApplicationFactory` base | The base carries its own accurate XML doc; redundant, not misleading. |
| `README.md` says "startup fails with an actionable message" without naming `InvalidOperationException` | The operator reads the real message, which already names `AiDrafting:ApiKey`. |
| UTF-8 BOM added to the `.csproj` by `dotnet user-secrets init` | MSBuild reads it fine and `launchSettings.json` already carried one. |
| `GetAllAsync`'s trailing `.AsQueryable()` | **Not** dead code — load-bearing for `var query`'s inferred type, because `Include` returns `IIncludableQueryable`. Do not "simplify" it. |

The 2026-08-11 review found **no correctness bug**. It specifically failed to
break: `ToDto` being the only `ChallengeDto` construction site with all four
service methods populating `SubmittedByUser`, and the `?? string.Empty`
fallback being genuinely unreachable (non-nullable FK, `DeleteUser` 409s while
challenges exist, `Name` never empty).

## Open Questions

None. All design decisions were confirmed in discussion on their respective
dates; unresolved *work* is tracked under [Open Items](#open-items).

---

## Decision Log

Append-only. Never reorder or overwrite entries.

**2026-07-27 — Rejected: repository layer over `DbContext`.**
Reason: EF Core's `DbSet` already is the repository; a wrapper would add a layer
with no behaviour. Superseded by: services using `AppDbContext` directly.

**2026-07-27 — Rejected: streaming, tool use, prompt caching, the Batches API.**
Reason: drafts are short request/response, there are no tools, no large shared
prefix, and no batch workload. Superseded by: two plain `Messages.Create` calls.

**2026-07-31 — Superseded: "CRUD" in Scope vs. an API surface with no DELETE
routes.** Reason: the base spec contradicted itself. Superseded by: `DELETE
/api/challenges/{id}` and `DELETE /api/challenges/{id}/options/{optionId}`,
added 2026-07-31 (see `docs/2026-07-31-gap-analysis.md` F3/T1).

**2026-08-03 — Superseded: `X-User-Id` header as the identity source.**
Reason: self-reported, unforgeable-by-nobody, documented from the start as a
known gap. Superseded by: cookie sessions and `[Authorize]`. The header was
removed outright rather than kept as a fallback, and `RequireUserIdAttribute`
was deleted.

**2026-08-03 — Rejected: full ASP.NET Core Identity.** Reason: only the password
hasher was needed. Superseded by: `PasswordHasher<User>` from
`Microsoft.Extensions.Identity.Core`.

**2026-08-03 — Rejected: 409 on a duplicate sign-up username.** Reason:
inconsistent with the existing DTO validation pattern. Superseded by: 400 with
a field error.

**2026-08-05 — Superseded: "everything outside the three admin endpoints is
identical for both roles" (2026-08-03 Role Rules).** Reason: the same spec
described the collaborator surface as editing *own* challenges, a rule that had
never existed in code. Superseded by: owner-or-admin on the five content-write
endpoints. The review workflow does remain identical for both roles.

**2026-08-05 — Rejected: an action filter for the ownership check.** Reason: it
is the shape of the just-deleted `RequireUserIdAttribute`, and would load the
challenge the action then loads again. Superseded by: one private helper in
`ChallengesController`, checked at five call sites.

**2026-08-05 — Rejected: collapsing 403 to 404 to hide challenge existence.**
Reason: ids are already enumerable through the shared review workflow, and 404
would mislead legitimate users debugging a broken link. Superseded by: 404 for
missing, 403 for someone else's.

**2026-08-05 — Rejected: gating status transitions on ownership.** Reason:
self-approval would make the review step a formality. Superseded by: workflow
open to any signed-in user.

**2026-08-06 — Rejected: a hosted provider (`AnthropicBedrockMantleClient` /
`AnthropicFoundryClient`) instead of the first-party API.** Reason: it was the
contingency if a data-handling review ruled out sending `RawNotes` to
Anthropic directly; that review has not ruled it out. Superseded by:
`AnthropicClient` against the first-party API. Still the cheapest escape hatch
if the review lands the other way — only client construction changes,
`ClaudeAiDraftService` is unaffected.

**2026-08-06 — Rejected: `Messages.Create<T>` with a `StructuredOutputModel`.**
Reason: it would delete both `OptionsFormat()` and `ParseOptions` — and
`ParseOptions` is the only unit-testable logic in the class, which the
"no transport seam" decision rests on. Superseded by: a hand-written
`JsonOutputFormat` schema plus `ParseOptions`.

**2026-08-06 — Rejected: a transport seam so a fake client can be injected.**
Reason: an interface with one production implementation, existing only for a
fake, would prove less than the one-off manual verification. Superseded by:
`ParseOptions` unit tests plus the manual pass; the untested transport path is
the stated cost.

**2026-08-06 — Rejected: `minItems` in the structured-output schema.** Reason:
structured outputs do not support array constraints, so it would be silently
dropped. Superseded by: the 2-3 count stated in the prompt, plus `Take(3)`.

**2026-08-06 — Superseded: `MaxTokens = 2048`.** Reason: review found it too
tight — adaptive thinking draws from the same budget, so a budget sized for the
prose can be consumed before any output text is written. Superseded by: 8192
(problem statement) and 4096 (options).

**2026-08-06 — Rejected: prompts and effort levels in configuration.** Reason:
the tests that depend on their output live in code. Superseded by: only
Provider, ApiKey, and Model configurable.

**2026-08-06 — Rejected: exception middleware for the 503 translation.**
Reason: two call sites. Superseded by: two inline `catch` blocks matching the
controller's existing style.

**2026-08-06 — Rejected: an entity-column length limit for the input cap.**
Reason: it would need a migration for a constraint the DTO already enforces.
Superseded by: `[MaxLength(4000)]` on the DTO plus defensive truncation in the
service.

**2026-08-11 — Superseded: default model `claude-opus-5`.** Reason: cost —
the drafting tasks are short. Superseded by: `claude-sonnet-4-6` in
`appsettings.json` and as the `AiDraftingOptions.Model` default.

**2026-08-11 — Rejected: the frontend resolving author ids against
`GET /api/users`.** Reason: that endpoint is admin-only, so it could not serve
a collaborator viewing a peer's challenge. Superseded by: `SubmittedByName` on
`ChallengeDto`.

**2026-08-11 — Rejected: exposing `Username` on challenge responses.** Reason:
a login handle on an endpoint with no ownership check is a credential-stuffing
aid. Superseded by: `User.Name` only.

**2026-08-11 — Rejected: a query projection to `ChallengeDto` instead of
`Include` + map.** Reason: premature at this scale. Superseded by: `Include`,
with the projection kept as the documented fix if a trace ever shows the join
mattering.

**2026-08-12 — Superseded: `SignUp` setting `Name = username`.** Reason: it
published the sign-in handle verbatim as the byline the attribution feature
added — exactly the exposure Security & Privacy rules out. Superseded by: an
optional `Name` on `SignUpRequest`, with `DisplayNameFrom(username)` as the
fallback.

**2026-08-13 — Superseded: five dated backend specs and four dated plans.**
Reason: accumulated cross-references and reversals made current truth hard to
read. Superseded by: this document and `../superpowers/plans/backend-plan.md`.
</content>
</invoke>
