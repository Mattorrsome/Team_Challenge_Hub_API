# Deferred Review Findings — Challenge Author Attribution

**Date:** 2026-08-12
**Status:** Open — not fixed
**Source:** whole-change review of `c8d83ae..f3ef5b4`, after execution of
`../superpowers/plans/2026-08-11-challenge-author-attribution.md`
**Related:** `2026-08-11-challenge-author-attribution-backend.md`

Everything here was raised by a reviewer, verified real, and deliberately **not**
fixed on that change. Items the review found and that *were* fixed are absent —
they live in the git history. Nothing below blocks merge.

The review found **no correctness bug**. It specifically failed to break the
following, which are recorded so they are not re-raised:

- `ChallengesController.ToDto` is the only `ChallengeDto` construction site in the
  solution, and all four `IChallengeService` methods that hand a `Challenge` to a
  controller now populate `SubmittedByUser`.
- The `?? string.Empty` fallback in `ToDto` is genuinely unreachable.
  `SubmittedByUserId` is a non-nullable `int` behind
  `FK_Challenges_Users_SubmittedByUserId`, `UsersController.DeleteUser` 409s while
  a user still owns challenges (so no orphan FK, so no `LEFT JOIN` null), and
  `User.Name` is never empty — seeded via `HasData`, or set from the username by
  `AuthController.SignUp`.
- `GetAllAsync`'s trailing `.AsQueryable()` is **not** dead code. It is
  load-bearing for `var query`'s inferred type, because `Include` returns
  `IIncludableQueryable`. Do not "simplify" it.

## 1. The ownership check now materializes a full `User` on every write request

**Severity:** Minor — efficiency and a widened in-memory exposure surface, not a defect
**Where:** `ChallengesController.DenyIfCannotEdit` → `ChallengeService.GetByIdAsync`

`DenyIfCannotEdit` needs only `SubmittedByUserId`, a column already on the
`Challenges` row, but it reads through `GetByIdAsync` — which now carries
`.Include(c => c.SubmittedByUser)`. So `DELETE /api/challenges/{id}`,
`DELETE /api/challenges/{id}/options/{optionId}`, and
`POST /api/challenges/{id}/options` each join `Users` and materialize a tracked
`User` entity — `Username`, `Role`, and `PasswordHash` — that is then discarded.
None of those three endpoints builds a `ChallengeDto` at all. On
`PUT /api/challenges/{id}` and `PUT /api/challenges/{id}/options/{optionId}/select`
the `Users` join happens twice per request: once for the ownership check, once for
the read that actually needs it.

The design's Security section states that `PasswordHash` is never serialized, and
that remains true — nothing reaches the wire. What changed is that hashes are now
read into process memory on a wider set of requests than before.

**Why it stands:** at this scale the cost is a join and one discarded entity per
write. Fixing it properly means giving the ownership check its own service method
that projects just the owner id, which is a new seam on `IChallengeService` and
belongs in its own change.

**Fix sketch:** add `Task<int?> GetOwnerIdAsync(int id)` to `IChallengeService`
(`_db.Challenges.Where(c => c.Id == id).Select(c => (int?)c.SubmittedByUserId).FirstOrDefaultAsync()`),
and have `DenyIfCannotEdit` call that instead of `GetByIdAsync`. Note it must keep
distinguishing "no such challenge" (404) from "not yours" (403), which is why the
return type is nullable.

## 2. `GetAllAsync` repeats the author's columns once per option row

**Severity:** Minor, same root cause as item 1
**Where:** `ChallengeService.GetAllAsync`

The `SubmittedByUser` reference join sits in the *same* query as the `Options`
collection join, so EF Core's single-query strategy multiplies the author's
columns — `PasswordHash` among them — by the number of options on each challenge.
The design's Cost section priced "a join against `Users`" but not that row
multiplication.

**Why it stands:** the demo dataset is small and each challenge has a handful of
options at most.

**Fix sketch:** `.AsSplitQuery()` on that one query, which splits the collection
include into its own round trip. Worth doing only if a trace shows the payload
mattering — split queries trade one wide result for several round trips, so it is
not a free win.

## 3. Residual: a derived display name is still a function of the login handle

**Severity:** Minor, accepted — raised by the frontend review as a cross-repo finding
**Where:** `AuthController.SignUp` / `AuthController.DisplayNameFrom`

`SignUp` used to set `Name = username`, so the byline this change added published
the sign-in handle verbatim for every self-registered account — precisely the
exposure the design's Security & Privacy section rules out. That is fixed:
`SignUpRequest` now carries an optional `Name`, and when it is absent the server
derives one ("casey.nolan" becomes "Casey Nolan").

What remains: a derived name is still a reversible transformation of the handle,
so it narrows rather than closes the gap for accounts that do not supply a name.

**Why it stands:** closing it needs the sign-up form to collect a display name,
which is a frontend change in the companion repo — the API half is deliberately
backwards compatible so it could ship on its own. The seeded users are unaffected
(they carry real names via `HasData`).

**Fix sketch:** add a Display name field to the Angular sign-up form and pass it
through `AuthService.signUp`; the API accepts it today and needs no further
change. Until then, consider whether `GET /api/challenges/{id}` should be
ownership-checked at all, which is the other end of the same trade.
