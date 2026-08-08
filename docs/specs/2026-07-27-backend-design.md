# Team Challenge Hub — ASP.NET Core API Design

**Date:** 2026-07-27
**Status:** Approved
**Companion spec:** `../../../Team_Challenge_Hub_Angular/docs/specs/2026-07-27-frontend-design.md`

## Problem Statement

Provide a Web API that lets team members submit delivery challenges, request
AI-assisted drafts of a problem statement and solution options (never
auto-persisted), accept human-reviewed versions, select an option, and move a
challenge through a controlled review status flow.

**Note:** AI-assisted drafting has two implementations behind
`IAiDraftService`, selected by `AiDrafting:Provider`: `MockAiDraftService`
(default — deterministic template transform, no external calls) and
`ClaudeAiDraftService` (real Claude API). See
[AI Drafting Service](#ai-drafting-service) and
`2026-08-06-claude-ai-drafting-design.md`.

## Scope

In scope:
- CRUD for challenges and solution options
- Status transition validation (only defined moves allowed)
- AI drafting behind a swappable interface, with a mock default and a real Claude provider
- Seeded user list, identified via request header (no auth)
- SQLite persistence via EF Core

Out of scope:
- Authentication/authorization (documented as a known gap, see Security)
- Streaming, tool use, prompt caching, and the Batches API for the Claude provider (see `2026-08-06-claude-ai-drafting-design.md`)
- Multi-tenant/organization concepts

## Tech Stack

- ASP.NET Core 8 (LTS) Web API, controller-based
- EF Core + SQLite (file-based, real relational semantics, zero external
  dependency setup)
- Dependency injection for all services (`IAiDraftService`, `IChallengeService`,
  repository via `DbContext`)
- xUnit for unit + integration tests
- `WebApplicationFactory<Program>` for integration tests against a SQLite
  test database

## Architecture

Layered, clear boundaries:

```
Controllers/         # thin, map HTTP <-> DTOs, no business logic
  ChallengesController
  UsersController
Services/
  IChallengeService / ChallengeService     # status transitions, orchestration
  IAiDraftService / MockAiDraftService     # swap point for real LLM later
Data/
  AppDbContext
  Entities/  (Challenge, SolutionOption, User)
DTOs/
  ChallengeDto, CreateChallengeRequest, SolutionOptionDto, ...
```

Controllers depend only on service interfaces. `MockAiDraftService` is
registered in DI as `IAiDraftService`; swapping to a real provider later is a
one-line DI registration change plus a new class — no controller/service
changes required.

## Data Model

```
User
  Id (int, PK)
  Name (string)

Challenge
  Id (int, PK)
  Title (string, required, max 200)
  RawNotes (string, required)
  ProblemStatement (string, nullable until drafted+accepted)
  Status (enum: Submitted, ProblemStatementDrafted, OptionsDrafted,
          OptionSelected, InReview, Approved, Rejected)
  SubmittedByUserId (int, FK -> User)
  CreatedAt / UpdatedAt (UTC datetime)

SolutionOption
  Id (int, PK)
  ChallengeId (int, FK -> Challenge)
  Text (string, required)
  IsSelected (bool, default false)
  CreatedAt (UTC datetime)
```

Users are seeded via EF Core `HasData` migration (~5 fixed names) — no user
creation endpoint needed for this scope.

## API Surface

| Method | Route | Purpose |
|---|---|---|
| GET | `/api/users` | list seeded users for the picker |
| GET | `/api/challenges?status=` | list, optional status filter |
| GET | `/api/challenges/{id}` | detail incl. options |
| POST | `/api/challenges` | create (Title, RawNotes); `X-User-Id` header sets submitter; status = `Submitted` |
| PUT | `/api/challenges/{id}` | update Title/ProblemStatement (human-edited/accepted text) |
| POST | `/api/challenges/{id}/draft-problem-statement` | AI draft from RawNotes — **read-only, not persisted** |
| POST | `/api/challenges/{id}/draft-solution-options` | AI draft 2-3 options from ProblemStatement — **read-only, not persisted** |
| POST | `/api/challenges/{id}/options` | persist a human-accepted option |
| PUT | `/api/challenges/{id}/options/{optionId}/select` | mark one option selected, others deselected; status -> `OptionSelected` |
| PUT | `/api/challenges/{id}/status` | transition status; 409 if the requested transition isn't allowed from the current state |
| DELETE | `/api/challenges/{id}` | delete a challenge from any status; its options go with it via the FK cascade |
| DELETE | `/api/challenges/{id}/options/{optionId}` | delete an option; 409 if it is the selected one (see Status Transition Rules) |

`X-User-Id` header required on write endpoints; missing/unknown id -> 400.

## Status Transition Rules

```
Submitted -> ProblemStatementDrafted            (on accepting problem statement)
ProblemStatementDrafted -> OptionsDrafted        (on accepting first option)
OptionsDrafted -> OptionSelected                 (on selecting an option)
OptionSelected -> InReview                       (explicit user action)
InReview -> Approved | Rejected                  (explicit review decision)
```

Enforced centrally in `ChallengeService.TransitionStatus`, a single lookup
table of allowed `(from, to)` pairs — every caller (controller, tests) routes
through this one method, so there's exactly one place transition rules live.

### Deletion rules

Documented alongside `AllowedTransitions` in `ChallengeService`, since deletion
interacts with the status flow:

- A challenge is deletable from any status. Its options are removed by the FK
  cascade configured in the initial migration.
- The **selected** option cannot be deleted — 409. Clearing the selection and
  reverting to `OptionsDrafted` would be the only backwards move in a table that
  models forward transitions exclusively; instead the caller selects a different
  option (which deselects this one) and then deletes it.

## AI Drafting Service

```csharp
public interface IAiDraftService
{
    Task<string> DraftProblemStatementAsync(string rawNotes);
    Task<IReadOnlyList<string>> DraftSolutionOptionsAsync(string problemStatement);
}
```

`MockAiDraftService`: deterministic, template-based transform (e.g. splits
raw notes into sentences, wraps into a "Problem / Impact / Context"
structure; generates 2-3 templated option variations from the problem
statement). No external calls. Documented as the seam for a real LLM
provider (e.g. Claude API) — same interface, new implementation class, one
DI registration line changes.

### Options for a real implementation

All options keep `IAiDraftService` unchanged; only the DI registration in
`Program.cs:17` changes. Ranked from least to most work.

**Option 1 — Claude API direct (recommended).** Add the `Anthropic` NuGet
package and one `ClaudeAiDraftService` class. Two `client.Messages.Create`
calls, one per interface method. `claude-opus-5`, adaptive thinking (the
default — omit the parameter), `OutputConfig { Effort = Effort.Low }` since
both prompts are short drafting tasks. Config: `ANTHROPIC_API_KEY` from
environment / user-secrets, never appsettings.

```csharp
public class ClaudeAiDraftService(AnthropicClient client) : IAiDraftService
{
    public async Task<string> DraftProblemStatementAsync(string rawNotes)
    {
        var response = await client.Messages.Create(new MessageCreateParams
        {
            Model = "claude-opus-5",
            MaxTokens = 1024,
            OutputConfig = new OutputConfig { Effort = Effort.Low },
            System = "Rewrite the delivery-challenge notes as a problem "
                   + "statement with Problem / Impact / Context sections. "
                   + "Respond with the statement only, no preamble.",
            Messages = [new() { Role = Role.User, Content = rawNotes }],
        });

        return string.Concat(response.Content
            .Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
    }
    // DraftSolutionOptionsAsync: same shape + structured output (Option 2)
}
```

Registration: `builder.Services.AddSingleton(new AnthropicClient());` plus
`AddScoped<IAiDraftService, ClaudeAiDraftService>()`.

**Option 2 — structured output for the options list.** `DraftSolutionOptionsAsync`
returns `IReadOnlyList<string>`, so parsing prose into 2-3 options is the one
place a raw text response is fragile. Add `OutputConfig.Format` with a
`JsonOutputFormat` whose schema is `{ options: string[] }` and deserialize the
single text block. Removes all splitting/line-parsing code. Do this as part of
Option 1, not later.

**Option 3 — hosted provider instead of the Claude API.** If the
data-handling review (see Security & Privacy) rules out sending RawNotes to
the first-party API, the same SDK surface is available via
`AnthropicBedrockMantleClient` (`Anthropic.Bedrock`, model ID
`anthropic.claude-opus-5`) or `AnthropicFoundryClient` (`Anthropic.Foundry`).
Only the client construction changes; `ClaudeAiDraftService` is unchanged.

**Not needed for this design:** streaming (drafts are short and the endpoints
are request/response, not SSE), tool use (no tools to call), prompt caching
(no large shared prefix), the Batches API (interactive endpoints).

**Testing.** Integration tests must not make live API calls: the existing
`WebApplicationFactory` fixture overrides DI back to `MockAiDraftService`, so
`MockAiDraftServiceTests` and the end-to-end flow test stay offline and
deterministic. The mock stays in the codebase for that reason, not as dead
code.

**Failure handling.** A provider outage or rate limit must not corrupt state —
draft endpoints already persist nothing, so the correct behaviour is to map an
`AnthropicApiException` to 503 and let the user retry. No partial writes are
possible by construction.

## Human Review Gate

Draft endpoints never write to the database — they return generated text
only. Persistence only happens via the explicit `PUT`/`POST` endpoints that
carry the (possibly human-edited) final text. This is enforced by having no
code path in `MockAiDraftService` or its controller actions call
`SaveChangesAsync`.

## Validation

- Data Annotations on request DTOs (`[Required]`, `[MaxLength]`) +
  `ModelState` validation returning 400 with field errors.
- Status transition validity checked in service layer, returns 409.

## Testing

- **Unit test** (xUnit): `ChallengeService.TransitionStatus` — valid
  transition succeeds, invalid transition throws/returns failure result.
- **Integration test** (xUnit + `WebApplicationFactory`, SQLite test DB):
  full `POST /api/challenges` -> `POST .../draft-problem-statement` ->
  `PUT /api/challenges/{id}` flow, asserting final persisted status.

## Security & Privacy

- **No authentication** — `X-User-Id` is a self-reported header, not a
  verified identity. Documented as a known gap; production deployment would
  require real auth (e.g. OAuth/OIDC) before this header-based approach is
  trustworthy.
- CORS restricted to the Angular dev/deploy origin only.
- SQLite database file excluded from source control (`.gitignore`).
- No PII collected beyond a display name; RawNotes/ProblemStatement may
  contain business-sensitive text — documented as internal-use-only data,
  not to be sent to any external AI provider without a data-handling review
  (relevant once `IAiDraftService` gets a real implementation).
- HTTPS redirection enabled by default (Kestrel dev cert for local run).

## Assumptions

- Single-instance deployment, no concurrency/locking beyond EF Core's
  default optimistic behavior — acceptable at this scale.
- Seeded users are fixed at migration time; no admin UI to manage them.
- SQLite is sufficient for demo/eval purposes; a swap to SQL Server would
  only touch the connection string and provider registration (EF Core
  abstracts the rest).

## Open Questions

None — all decisions confirmed during design discussion (2026-07-27).
