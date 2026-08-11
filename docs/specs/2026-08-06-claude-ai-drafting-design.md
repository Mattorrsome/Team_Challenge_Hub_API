# Real AI Drafting via the Claude API — Design

**Date:** 2026-08-06
**Status:** Approved
**Parent spec:** `2026-07-27-backend-design.md` (AI Drafting Service → Options for
a real implementation). This design implements Option 1 (Claude API direct) and
Option 2 (structured output for the options list) together.
**Companion frontend spec:**
`../../../Team_Challenge_Hub_Angular/docs/specs/2026-08-06-ai-draft-error-handling-design.md`

## Problem Statement

`MockAiDraftService` returns a deterministic template transform, so the two
draft endpoints produce output that reads as filler rather than assistance.
Replace it with a real Claude API implementation behind the existing
`IAiDraftService` interface, without making the mock unavailable and without
putting live API calls into the test suite.

## Scope

In scope:
- `ClaudeAiDraftService` implementing `IAiDraftService` against the `Anthropic`
  SDK.
- Structured output for `DraftSolutionOptionsAsync`.
- Configuration-driven choice between the mock and the real provider.
- A 503 failure contract for provider outages, refusals, and empty responses.
- Input length caps on the two fields that feed prompts.

Out of scope:
- Streaming responses (outputs are short; the endpoints are request/response).
- Tool use, prompt caching, the Batches API (no tools, no shared prefix, no
  batch workload).
- Removing `MockAiDraftService` — it remains the test and offline-demo
  implementation.
- Changing the human review gate. Draft endpoints still persist nothing.

## Decisions

| Decision | Choice | Why |
|---|---|---|
| Provider selection | `AiDrafting:Provider` config value (`mock` \| `claude`) | Explicit and overridable per environment. Startup throws when `claude` is selected without a key, so a misconfigured deploy fails loudly instead of silently serving template text as AI output. |
| Failure behaviour | 503 with a specific message, surfaced inline by the frontend | The generic ≥500 snackbar reads as "the app broke". An inline message next to the button tells the user the draft is unavailable and they can write it manually. |
| Config surface | Provider, ApiKey, Model | Model in config allows a cost experiment without a rebuild. Effort, token limits, and prompts stay in code, where the tests that depend on their output live. |
| Test seam | None | The only non-trivial logic is JSON → options list, which is testable as a static method. An interface with one production implementation, existing only so a fake can stand in for it, would prove less than the one-off manual verification below. |
| Structured output via `Messages.Create<T>` | Rejected | The SDK's generic `Messages.Create<T>` with a `StructuredOutputModel` class generates the JSON schema and parses the result, which would delete both `OptionsFormat()` and `ParseOptions`. Not chosen: `ParseOptions` is the only unit-testable logic in the class, and the "no transport seam" decision above rests on that testability — deleting it would leave nothing to test. |

## Architecture

No structural change. `IAiDraftService` is already the seam;
`ChallengesController` cannot tell which implementation it holds.

```
ChallengesController
  └── IAiDraftService ──┬── MockAiDraftService    (Provider = mock, default)
                        └── ClaudeAiDraftService  (Provider = claude)
                              └── AnthropicClient (singleton)
```

### New files

- `Services/AiDraftingOptions.cs`

  ```csharp
  public enum AiDraftingProvider { Mock, Claude }

  public class AiDraftingOptions
  {
      public AiDraftingProvider Provider { get; set; } = AiDraftingProvider.Mock;
      public string? ApiKey { get; set; }
      public string Model { get; set; } = "claude-sonnet-4-6";
  }
  ```

- `Services/ClaudeAiDraftService.cs` — implements `IAiDraftService`; constructor
  takes `AnthropicClient`, `IOptions<AiDraftingOptions>`, and
  `ILogger<ClaudeAiDraftService>`.
- `Services/AiDraftUnavailableException.cs` — carries the user-facing message.

### Changed files

- `TeamChallengeHub.Api.csproj` — add the `Anthropic` package (version as
  resolved by `dotnet add package`, not guessed here) and
  `<InternalsVisibleTo Include="TeamChallengeHub.Api.Tests" />`.
- `Program.cs:17` — the single DI line becomes a provider branch.
- `appsettings.json` — add `"AiDrafting": { "Provider": "mock", "Model": "claude-sonnet-4-6" }`.
  **No key**: both appsettings files are tracked in git.
- `DTOs/ChallengeDtos.cs` — length caps (see Input Caps).
- `README.md` — how to enable the real provider.

Untouched: `IAiDraftService`, `MockAiDraftService`, `ChallengeService`, every
migration, the status flow, and the response DTOs.

### DI wiring

```csharp
// Program.cs — replaces line 17
builder.Services.Configure<AiDraftingOptions>(builder.Configuration.GetSection("AiDrafting"));
var aiOptions = builder.Configuration.GetSection("AiDrafting").Get<AiDraftingOptions>() ?? new();

if (aiOptions.Provider == AiDraftingProvider.Claude)
{
    // Fail at startup, not on the first user click.
    if (string.IsNullOrWhiteSpace(aiOptions.ApiKey))
        throw new InvalidOperationException(
            "AiDrafting:Provider is 'claude' but AiDrafting:ApiKey is not set. " +
            "Use 'dotnet user-secrets set AiDrafting:ApiKey <key>' locally.");

    builder.Services.AddSingleton(new AnthropicClient
    {
        ApiKey = aiOptions.ApiKey,
        // SDK default is 10 minutes — unusable behind a UI click. With one
        // retry the worst case is ~60s rather than ~30 minutes.
        Timeout = TimeSpan.FromSeconds(30),
        MaxRetries = 1,
    });
    builder.Services.AddScoped<IAiDraftService, ClaudeAiDraftService>();
}
else
{
    builder.Services.AddScoped<IAiDraftService, MockAiDraftService>();
}
```

The client is a singleton because it owns an `HttpClient`. The service stays
scoped, matching every other registration in `Program.cs`.

### Key handling

The key travels through .NET configuration, never a bespoke environment read:

- Local: `dotnet user-secrets set AiDrafting:ApiKey <key>`
- Deployed: the `AiDrafting__ApiKey` environment variable, or a key vault

One config system, so the startup check is a plain null test, and no tracked
file ever contains the key.

## The Two Calls

Common to both: no streaming, no tools, adaptive thinking left at the Claude
Opus 5 default (the `Thinking` parameter is omitted), `Effort.Low` because both
are short drafting tasks.

`MaxTokens` is 8192 for the problem statement and 4096 for the options —
deliberately above what the text needs, because `MaxTokens` caps thinking plus
response text. A tight budget truncates the answer mid-sentence instead of
failing cleanly. The headroom matters more than it looks: no `Thinking`
parameter is passed (adaptive thinking is the Claude Opus 5 default), and
adaptive thinking draws from the same `MaxTokens` budget as the response text,
so a budget sized only for the expected prose can be consumed by thinking
before any output text is written. The original value here was 2048, which
review found too tight for that reason; `MaxTokens` is a ceiling, not a spend
commitment, so the extra headroom costs nothing on a normal draft. `ReadText`
treats `stop_reason: "max_tokens"` as a failure rather than returning the
partial text — see Error Handling.

### DraftProblemStatementAsync

Plain text response. System prompt (fixed in code):

> You turn rough delivery-challenge notes into a concise problem statement for a
> team review. Output exactly three labelled sections: `Problem:`, `Impact:`,
> `Context:` — one short paragraph each. Use only information present in the
> notes; if the notes don't cover impact or context, write `Not specified`.
> Output the statement only: no preamble, no markdown.

User content is the (capped) `RawNotes`. The response is the concatenation of
its `TextBlock` texts, trimmed.

The labelled shape matches what `MockAiDraftService` already produces, so the
frontend panel and `MockAiDraftServiceTests` assertions stay meaningful under
both providers.

### DraftSolutionOptionsAsync

Structured output. System prompt (fixed in code):

> You propose distinct solution options for a delivery challenge. Return 2-3
> options. Each is one self-contained paragraph naming the approach and its main
> trade-off. Options must be materially different from one another, not
> rewordings. Base them only on the problem statement.

```csharp
OutputConfig = new OutputConfig
{
    Effort = Effort.Low,
    Format = new JsonOutputFormat
    {
        Schema = new Dictionary<string, JsonElement>
        {
            ["type"] = JsonSerializer.SerializeToElement("object"),
            ["properties"] = JsonSerializer.SerializeToElement(new
            {
                options = new { type = "array", items = new { type = "string" } }
            }),
            ["required"] = JsonSerializer.SerializeToElement(new[] { "options" }),
            ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
        },
    },
},
```

The option count lives in the prompt, **not** the schema: structured outputs do
not support array constraints such as `minItems`, so a count there would be
silently dropped.

Parsing is an `internal static` method — the unit-test target that makes a
transport seam unnecessary:

```csharp
private sealed record OptionsPayload(List<string> Options);

internal static IReadOnlyList<string> ParseOptions(string json)
{
    OptionsPayload? payload;
    try
    {
        payload = JsonSerializer.Deserialize<OptionsPayload>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }
    catch (JsonException ex)
    {
        throw new AiDraftUnavailableException(
            "The AI returned an unexpected response. Please try again.", ex);
    }

    if (payload?.Options is null || payload.Options.Count == 0)
        throw new AiDraftUnavailableException(
            "The AI returned no solution options. Please try again.");

    // Keep the documented 2-3 contract even if the model returns more.
    return payload.Options.Take(3).ToList();
}
```

A new schema is compiled on first use and cached for 24 hours, so the first
options request after a deploy is measurably slower than the rest.

## Error Handling

`ClaudeAiDraftService` translates six failure classes into
`AiDraftUnavailableException`:

| Failure | Message theme |
|---|---|
| `AnthropicException` (rate limit, 5xx, bad key, malformed response body, IO failure) | Unavailable — try again |
| Timeout | Unavailable — try again |
| `StopReason == "refusal"` | Declined — edit the notes and retry |
| `stop_reason: "max_tokens"` | Unexpected response — try again |
| No usable text block in the response | Unexpected response — try again |
| Malformed or empty structured payload (options only) | Unexpected response — try again |

Both controller actions wrap their single call:

```csharp
try
{
    var draft = await _aiDraftService.DraftProblemStatementAsync(challenge.RawNotes);
    return Ok(new DraftProblemStatementResponse(draft));
}
catch (AiDraftUnavailableException ex)
{
    return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
}
```

Two small blocks matching the controller's existing inline `new { error = ... }`
style — no exception middleware or filter for two call sites. The status is
always 503; the message differs, because an outage is worth retrying while a
refusal means the input needs editing.

Nothing is persisted by these endpoints, so a failure costs the user one click
and leaves no partial state. That is a property of the existing design, not
something this change adds.

`ILogger<ClaudeAiDraftService>` logs the exception and which operation failed.
It must **not** log `RawNotes` or `ProblemStatement`: the parent spec classifies
both as business-sensitive, and logs are the easiest place to leak them.

## Input Caps

`RawNotes` and `ProblemStatement` currently have no length limit. Behind a
billed API that is a cost vector: one signed-in user pasting a megabyte is
charged on every draft click. Two layers, guarding different holes:

1. `[MaxLength(4000)]` on `RawNotes` (`ChallengeDtos.cs:7`) and
   `ProblemStatement` (`:12`). Over-long input returns 400 with field errors
   through existing `ModelState` validation, which the frontend already
   surfaces inline. DTO-only change, so **no migration** — entity columns are
   unchanged.
2. Defensive truncation in `ClaudeAiDraftService` before the prompt is built.
   Challenges created before the cap existed can still hold unbounded text, and
   the service is the last point before the billed call.

## Testing

**Unit.** New `ClaudeAiDraftServiceTests` covering `ParseOptions` only:
well-formed JSON yields the list; four options yield three; an empty array
throws; malformed JSON throws. `MockAiDraftServiceTests` is unchanged.

**Integration.** `CustomWebApplicationFactory` gains
`builder.UseSetting("AiDrafting:Provider", "mock")` next to the existing
`UseEnvironment("Testing")`. This exercises the real `Program.cs` branch and
guarantees no `AnthropicClient` is constructed under test, so
`ChallengesEndpointTests` stays offline and deterministic and CI needs no key.

**503 contract.** A second factory variant registers a stub `IAiDraftService`
that throws `AiDraftUnavailableException`, so the controller's translation to
`503 { error }` is covered end-to-end without a network call. The stub replaces
the interface the design already has — no new seam.

**Accepted gap.** What stays untested is the real provider path: whether the
outgoing request is shaped correctly, and whether a genuine SDK failure maps to
the exceptions caught. Nothing can force the real client to fail on demand
without the transport seam this design declined, so that half is covered by the
manual pass below. This is the stated cost of that decision.

**Manual verification (once):**

1. `dotnet user-secrets set AiDrafting:ApiKey <key>` and
   `dotnet user-secrets set AiDrafting:Provider claude` — provider goes in
   user-secrets too, so no tracked file ever says `claude`.
2. `dotnet run --project src/TeamChallengeHub.Api --launch-profile http`, create
   a challenge, call both draft endpoints. Confirm the statement carries all
   three labels and the options list holds 2-3 materially different entries.
3. Set a deliberately bad key. Confirm a 503 with the inline message — not a
   500, not a hang.
4. Grep the console output from step 3 for `sk-ant`. Confirm no match. The
   SDK's error bodies are not believed to echo the key, but that is an
   SDK-version-dependent assumption; this step checks it as a fact rather than
   trusting it.
5. Remove the key, keep `Provider=claude`. Confirm startup throws with the
   actionable message.
6. Draft with roughly 4000 characters of real notes (the input cap) and
   inspect `stop_reason` on both calls. Short demo notes never get close to
   truncating, so this is the only cheap way to learn whether 8192 is actually
   sufficient headroom with adaptive thinking on.
7. `dotnet test` with no user-secrets set. All green on the mock path.

**Verification status (2026-08-08):**

| Step | Result |
|---|---|
| 1 | Done. `dotnet user-secrets` holds `Provider=claude` + a real key; no tracked file changed. |
| 2 | Blocked, not a code issue. Live call reaches Anthropic (auth accepted) and fails with `invalid_request_error: Your credit balance is too low` — Console account has $0 credit. Re-run once credit is added. |
| 3 | Done. Bad key → `503 {"error":"AI drafting is unavailable right now. Please try again."}`. Not a 500, no hang. |
| 4 | Done. Grepped the run log for the bad key string and for `sk-ant`: no match. Logged exception is `Anthropic.Exceptions.AnthropicUnauthorizedException` / `"invalid x-api-key"` only. |
| 5 | Not re-run this pass (covered by the startup-throw code path in Decisions/DI wiring, not exercised live). |
| 6 | **Open**, blocked on the same $0 credit as step 2 — needs a real call to inspect `stop_reason`. |
| 7 | Done. `dotnet test` → 90/90 passed, mock path forced by `CustomWebApplicationFactory` regardless of the real key sitting in user-secrets. |

Open items before this design is fully verified: step 2 (real draft output), step 5 (startup throw), step 6 (`stop_reason` headroom check) — all pending Console credit except step 5.

## Rollout

Tracked configuration stays `Provider: "mock"`, so a fresh clone behaves
exactly as it does today. Enabling the real provider is a per-environment
secret, never a commit.

**Implementation order:** the API changes ship first and stand alone — until the
frontend spec's changes land, a draft failure falls back to the existing generic
snackbar, which is worse messaging but not a broken state. The frontend changes
then have a real 503 to test against.

## Security & Privacy

Extends the parent spec's Security & Privacy section:

- The API key lives in user-secrets or an environment variable, never in a
  tracked file.
- `RawNotes` and `ProblemStatement` leave the deployment when the provider is
  `claude`. The parent spec requires a data-handling review before that
  happens; enabling the provider is the moment that review becomes due.
- Prompt content is never logged.
- Length caps bound both per-request cost and the volume of business-sensitive
  text sent to a third party.
