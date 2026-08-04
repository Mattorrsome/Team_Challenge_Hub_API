# Gap Analysis — Team Challenge Hub API

Date: 2026-07-31

**Note:** This document is a historical record from before the authentication refactor (2026-08-04). References to `X-User-Id` header enforcement document what was in place at the time of this analysis. The current implementation uses cookie-based sessions instead.

Sources: `docs/specs/2026-07-27-backend-design.md`, `docs/superpowers/plans/2026-07-29-backend-api.md`
Method: spec + plan read in full, cross-checked against `src/TeamChallengeHub.Api` and `tests/TeamChallengeHub.Api.Tests`.

## Summary

Backend is functionally complete against the spec's API Surface table. All 9 endpoints, the status-transition rules, the human-review gate, `X-User-Id` enforcement, CORS, HTTPS redirection, and seed data are implemented. Test suite passes 22/22.

Findings below are one cross-repo contract break (owned by the frontend, listed here for visibility), one spec inconsistency, and one process gap. No missing backend features.

> **Update 2026-07-31 — all four findings closed.** F1 and F2 were fixed in the Angular repo (no backend change, as recommended). F3 was decided in favour of "CRUD": two `DELETE` routes are now specced and implemented. F4 is recorded in the plan header. The suite is now **28/28** — the 22/22 figure above is the pre-fix count.

---

## Findings

### F1 — Cross-repo contract break: draft-problem-statement response shape (Critical, frontend-owned) — RESOLVED 2026-07-31

`DraftProblemStatementResponse(string ProblemStatement)` in `src/TeamChallengeHub.Api/DTOs/ChallengeDtos.cs:31` serializes as:

```json
{ "problemStatement": "..." }
```

The Angular client declares `DraftProblemStatementResponse { text: string }` and reads `response.text`, which is `undefined` against this API. The draft→edit→accept flow is broken end to end.

The backend shape is the correct one — `problemStatement` matches the field it populates on the challenge, and `DraftSolutionOptionsResponse.Options` already follows the same naming convention. **Fix belongs in the Angular repo; do not rename this DTO.** Tracked as F1 in the Angular gap analysis.

Evidence: `DTOs/ChallengeDtos.cs:31`, `Controllers/ChallengesController.cs:60`.

**Resolved 2026-07-31 (Angular side, backend untouched):** the client interface and its one reader were renamed to `problemStatement`. Confirmed against a running instance — the endpoint returns `{"problemStatement":"..."}` — and the previously-failing E2E flow now passes.

### F2 — `SolutionOptionDto` omits `challengeId` while the client model declares it (Minor, latent) — RESOLVED 2026-07-31

`SolutionOptionDto(int Id, string Text, bool IsSelected, DateTime CreatedAt)` — `DTOs/SolutionOptionDtos.cs:5` — has no `challengeId`. The Angular `SolutionOption` interface declares `challengeId: number` as non-optional.

Currently harmless: no Angular template or service reads `option.challengeId`. Options are only ever fetched nested inside a parent `ChallengeDto`, so the parent id is always in scope and the field is redundant. **Recommendation: drop the field from the Angular model rather than add it to the DTO.** Tracked as F3 in the Angular gap analysis.

**Resolved 2026-07-31:** field dropped from the Angular model; `SolutionOptionDto` unchanged. `tsc --noEmit` confirmed nothing referenced it.

### F3 — Spec Scope says "CRUD" but the API Surface table defines no DELETE routes (Spec defect) — RESOLVED 2026-07-31

`docs/specs/2026-07-27-backend-design.md:17` (Scope) claims "CRUD for challenges and solution options". The same spec's API Surface table (lines 92–103) defines no `DELETE` route for either resource. The implementation follows the table — there is no `DELETE /api/challenges/{id}` or `DELETE /api/challenges/{id}/options/{optionId}` in `Controllers/ChallengesController.cs`.

This is a spec self-contradiction, not a missed implementation task. Needs a product decision: either correct the Scope wording, or add delete to the table and implement it.

**Resolved:** delete was confirmed intended. Both `DELETE` rows are in the API Surface table and implemented; see T1/T2 below.

### F4 — Plan checkboxes never updated (Process) — RESOLVED 2026-07-31

Every task in `docs/superpowers/plans/2026-07-29-backend-api.md` is still `- [ ]` across all 10 tasks, though the corresponding code, migration, and tests all exist and pass. Anyone reading the plan as the source of truth sees zero progress.

**Resolved 2026-07-31** via a status header rather than retroactive ticks — see T3 for why.

---

## Tasks

**All tasks resolved 2026-07-31.** `dotnet test` now passes 28/28 (was 22/22).

### T1 — Decide delete-endpoint scope (blocks nothing; do first, it is a 5-minute call)

- [x] Confirm whether delete was ever intended for challenges and solution options. **Decision: intended.** Scope's "CRUD" wording stands; the API Surface table was the incomplete side.
- [x] ~~If **not intended**: edit `docs/specs/2026-07-27-backend-design.md:17`...~~ Not taken.
- [x] If **intended**: add the two `DELETE` rows to the API Surface table, then implement per T2.

### T2 — Implement delete endpoints (only if T1 says intended)

- [x] `DELETE /api/challenges/{id}` on `Controllers/ChallengesController.cs`, guarded by `[RequireUserId]` to match every other write endpoint. Returns 204, or 404 if the challenge does not exist.
- [x] `DELETE /api/challenges/{id}/options/{optionId}`, same guard.
- [x] Decide and document the rule for deleting a *selected* option — **reject with 409**. Clearing the selection and reverting to `OptionsDrafted` would be the only backwards move in `AllowedTransitions`, which models forward transitions exclusively; instead the caller selects a different option (deselecting this one) and then deletes it. Rule documented next to `AllowedTransitions` in `Services/ChallengeService.cs` and enforced in `DeleteOptionAsync`, not in the controller. Also written up under Status Transition Rules → Deletion rules in the spec.
- [x] Cascade delete for a challenge's options is already configured in `Migrations/20260730062640_InitialCreate.cs`; no migration needed. Confirmed by asserting the orphaned option row is gone after a challenge delete.
- [x] Tests: 6 added — challenge delete cascades its options, delete without `X-User-Id` → 400, delete non-existent challenge → 404, unselected option delete → 204, non-existent option → 404, selected option → 409 with the option and `OptionSelected` status both intact.
- [x] Verified against a running instance, not only the test suite: `DELETE` returned 204, the follow-up `GET` 404, and a header-less `DELETE` 400.

### T3 — Update plan tracking

- [x] Added a status header to `docs/superpowers/plans/2026-07-29-backend-api.md` recording completion as of 2026-07-31 with 28/28 passing, plus the post-plan delete-endpoint addition. The ~60 per-step boxes are deliberately left unticked: the red-phase gates ("run test to verify it fails") and per-task commits cannot be reconstructed after the fact, and ticking them would record verification nobody observed. The header says so explicitly.

---

## Not gaps

Verified present and matching the spec — listed so future reviews skip re-checking:

- All 9 API Surface rows: `Controllers/ChallengesController.cs`, `Controllers/UsersController.cs`.
- Status transitions centralized in one `AllowedTransitions` dictionary in `Services/ChallengeService.cs`, matching the spec's 5 defined moves, single-caller enforced, with an `Enum.IsDefined` guard beyond what the plan asked for.
- Human-review gate intact: both draft endpoints (`ChallengesController.cs:53`, `:63`) return drafts without calling `SaveChangesAsync`, asserted by `DraftProblemStatement_returns_draft_without_persisting`.
- `RequireUserIdAttribute` on all five write endpoints, 400 on missing or unknown user id.
- Entities, FK cascade rules, and 5 seeded users match the spec; `.gitignore` excludes the SQLite files.
- CORS origin is correct: `AllowedOrigin` is `http://localhost:4200` in `appsettings.json:8`, and `Program.cs:15` falls back to the same value — both match Angular's default dev server origin. Checked because the Angular dev proxy (F2 in the Angular repo) masks CORS errors in dev, so a wrong value here would only surface on a direct-origin or deployed call. It is not wrong. Revisit only when a non-localhost frontend origin is deployed.
- Validation via data annotations on both DTO files.
