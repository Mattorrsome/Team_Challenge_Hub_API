# Deferred Review Findings — Claude AI Drafting

**Date:** 2026-08-06
**Status:** Open — none of these are fixed
**Source:** task reviews and the whole-branch review of `3e5c5eb..47beee5`, during
execution of `../superpowers/plans/2026-08-06-claude-ai-drafting.md`
**Related:** `2026-08-06-claude-ai-drafting-design.md`
**Companion:** `../../../Team_Challenge_Hub_Angular/docs/specs/2026-08-06-deferred-review-findings.md`

Everything here was raised by a reviewer, judged real or arguable, and
deliberately **not** fixed on that branch. Items the reviews found and that
*were* fixed are absent — they live in the git history.

The execution ledger these were harvested from is git-ignored scratch, so this
document is the durable record. Nothing below blocks merge.

## 1. No `CancellationToken` reaches the provider

**Severity:** Minor, but the most likely of these to matter in practice
**Where:** `src/TeamChallengeHub.Api/Services/IAiDraftService.cs`,
`ClaudeAiDraftService.SendAsync`, both draft actions in `ChallengesController`

`MessageService.Create` accepts a `CancellationToken`, but `IAiDraftService`
declares none, so `HttpContext.RequestAborted` cannot propagate. A user who
navigates away mid-draft still burns the full 30-second timeout plus its retry,
and the tokens the model generates in that window are billed.

**Why it was deferred:** fixing it means changing the `IAiDraftService`
signature, which the plan explicitly froze ("`IAiDraftService` … keep working
unchanged"). That is a deliberate deviation, not a slip, so it belongs in its
own change.

**Fix sketch:** add `CancellationToken cancellationToken = default` to both
interface methods; pass `HttpContext.RequestAborted` from the two controller
actions; thread it into `Messages.Create`; add the parameter to
`MockAiDraftService` (it can ignore it). Existing callers keep compiling because
of the default. Note that a cancelled request will surface as
`TaskCanceledException`, which the service already maps to
`AiDraftUnavailableException` — decide whether a deliberate cancellation should
instead propagate as a cancellation rather than a 503.

## 2. `Truncate` can split a surrogate pair

**Severity:** Cosmetic
**Where:** `ClaudeAiDraftService.Truncate`

`text[..4000]` can cut between the high and low halves of a surrogate pair,
leaving a lone surrogate at the end of the prompt. Only reachable for challenge
rows created before the 4000-character DTO cap existed, and only when character
4000 lands mid-pair. `Utf8JsonWriter` substitutes U+FFFD rather than throwing,
so the consequence is one replacement character at the very end of a truncated
prompt.

**Fix sketch:** if `char.IsHighSurrogate(text[MaxPromptCharacters - 1])`, cut one
character shorter.

## 3. Server-side `fallbacks` is not used

**Severity:** Future consideration, not a defect
**Where:** the `MessageCreateParams` in `ClaudeAiDraftService.SendAsync`

Current Claude API guidance is to opt into the server-side `fallbacks` parameter
on `claude-opus-5` so that a policy refusal is re-served by another model inside
the same call, rather than surfaced to the caller. This service instead maps a
refusal to a 503 carrying "the AI declined to draft this content — try rewording
the notes."

**Why that is defensible for now:** delivery-challenge notes are ordinary
business text, so refusals should be vanishingly rare, and when one does happen
the user is the right person to reword the input. Adding a fallback model also
adds a second provider path to reason about and pay for.

**Revisit if:** refusals actually show up in practice. The design's Security &
Privacy section already requires a data-handling review before the provider is
enabled outside a local demo; a fallback model would extend the set of models
seeing `RawNotes`, so it belongs in that same review rather than bolted on
afterwards.

## 4. Triaged ship-as-is

Recorded so they are not re-raised as new findings. The whole-branch review
looked at each and judged it not worth a commit.

| Item | Why it stands |
|---|---|
| The explanatory comment sits on the first controller catch block only, not the second | The two blocks are eight lines apart in one file; the comment reads as covering both draft endpoints. |
| "Never construct a real `AnthropicClient` under test" comment is on `CustomWebApplicationFactory`, while the `UseSetting` it explains now lives in the extracted `SqliteWebApplicationFactory` base | The base carries its own accurate XML doc making the same point, and the derived comment is still true of that factory. Redundant, not misleading. |
| `README.md` says "startup fails with an actionable message" without naming `InvalidOperationException` | An operator who hits it reads the real exception message, which already names `AiDrafting:ApiKey`. |
| UTF-8 BOM added to `TeamChallengeHub.Api.csproj` by `dotnet user-secrets init` | MSBuild reads it fine, and `launchSettings.json` already carried a BOM before this branch — it matches local convention rather than breaking it. |

One genuine gap in that group, worth folding into the next documentation pass
rather than leaving implicit: **`AiDrafting:Model` is not documented as
overridable.** The README's table shows `claude-opus-5` as the default but never
tells the reader they can set the key to try a cheaper model — which was one of
the stated reasons for putting `Model` in configuration at all.

## 5. Outstanding, not a finding: the manual verification has not run

`2026-08-06-claude-ai-drafting-design.md` → Manual verification, and Steps 4-6
of Task 5 in the plan, are **not done**. The design named that pass as the
*entire* substitute for automated coverage of the transport path, because it
deliberately declined a transport seam.

Until it runs, the feature is merged-but-dark: tracked config keeps
`AiDrafting:Provider` at `mock`, so a fresh clone is unaffected. **Do not enable
`claude` in any environment before that pass completes.** It requires a real API
key and a running server, so it cannot be delegated to an automated agent.

Two steps the whole-branch review added to it, both cheap and both aimed at
turning an assumption into a checked fact:

- After the deliberately-bad-key step, grep the console output for `sk-ant`.
  Anthropic's error bodies are not believed to echo the key, but that is an
  SDK-version-dependent assumption, and `_logger.LogError(ex, …)` writes the
  SDK exception's message and stack.
- Drive one draft with roughly 4000 characters of real notes and inspect
  `stop_reason`. Short demo notes will never exhaust the token budget, so this
  is the only cheap way to learn whether 8192 is genuinely sufficient with
  adaptive thinking sharing it.

## 6. Full-exception logging is a residual key-exposure surface

**Severity:** Minor, accepted — raised independently by two reviewers
**Where:** the two `_logger.LogError(ex, "Claude drafting call failed during {Operation}.", operation)`
call sites in `ClaudeAiDraftService.SendAsync`

Passing the exception to `ILogger`'s exception overload renders its message and
stack trace. Anthropic's error bodies are not believed to echo the API key or the
request body, so this is fine today — but that is an assumption about a third
party's error format, not a property this code enforces.

**Why it stands:** the alternative is logging `ex.GetType().Name` and dropping the
detail, which would make a real provider failure much harder to diagnose. The
trade favours keeping the detail.

**How it is mitigated instead:** the manual verification (section 5) now greps
console output for `sk-ant` after the deliberately-bad-key step, which converts
the assumption into a checked fact for that SDK version. Re-check it after an
`Anthropic` package upgrade — the assumption is version-dependent, and nothing
in the test suite can catch a change in it.
