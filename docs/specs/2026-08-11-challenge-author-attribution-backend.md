# Team Challenge Hub — Challenge Author Attribution (Backend)

**Date:** 2026-08-11
**Status:** Approved
**Base specs:** `2026-07-27-backend-design.md`, `2026-08-05-challenge-ownership-backend.md`
**Companion spec:**
`../../../Team_Challenge_Hub_Angular/docs/specs/2026-08-11-challenge-delete-and-author-attribution-frontend.md`
(frontend-side, the only consumer of this field)

## Problem Statement

`ChallengeDto` identifies a challenge's author only as `SubmittedByUserId`, a
number. The frontend needs to *name* the author on any challenge that isn't the
viewer's own — an admin browsing the unscoped list has no way to tell whose
challenge is whose, and the detail page has the same gap.

The number cannot be resolved client-side in the general case. `GET /api/users`
is `[Authorize(Roles = "Admin")]`, so a collaborator has no endpoint that maps
an id to a name — and a collaborator *can* reach another user's challenge,
because `GET /api/challenges/{id}` deliberately has no ownership check (the
shared review workflow depends on that, per `2026-08-05`'s Role Rules).

## Scope

In scope:
- One new read-only field on `ChallengeDto` carrying the author's display name
- Loading the `SubmittedByUser` navigation property on every query that feeds a
  `ChallengeDto`

Out of scope:
- Exposing `Username` (the login handle) on any challenge response — see
  Security & Privacy
- Exposing the author's role, id-beyond-what-exists, or any other user field
- Any schema change, migration, or new endpoint
- Any change to authorization on any endpoint
- Filtering or sorting challenges by author

## API Surface (changes)

No routes are added, removed, or re-authorized. One field is added to a response
shape shared by six endpoints:

```csharp
public record ChallengeDto(
    int Id,
    string Title,
    string RawNotes,
    string? ProblemStatement,
    string Status,
    int SubmittedByUserId,
    string SubmittedByName,   // new
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<SolutionOptionDto> Options
);
```

Endpoints whose response body gains the field: `GET /api/challenges`,
`GET /api/challenges/{id}`, `POST /api/challenges`, `PUT /api/challenges/{id}`,
`PUT /api/challenges/{id}/options/{optionId}/select`,
`PUT /api/challenges/{id}/status`.

`POST /api/challenges/{id}/options` is unaffected — it returns a
`SolutionOptionDto`, not a challenge. So are both `draft-*` endpoints and both
`DELETE` endpoints.

This is an additive field on a response record. Existing clients that ignore it
are unaffected; the companion frontend spec adds it to the mirrored TypeScript
interface in the same change.

### Why a display name and not a username

`User` carries both `Name` ("Alex Kim") and `Username` ("alex.kim"). This field
carries `Name`. The distinction matters: `Username` is the sign-in identifier,
and putting it on an endpoint any signed-in user can call for any challenge id
would publish a harvestable list of valid login handles. `Name` is a label.

`Name` is never empty. Seeded users get a real name, and `AuthController`'s
sign-up path sets `Name = username` for accounts created through the API — so a
signed-up user's card reads `alex.kim` rather than a blank. That fallback is
pre-existing behaviour this spec relies on but does not introduce.

## Implementation Notes

`Challenge.SubmittedByUser` already exists as a navigation property and the FK
is already configured. EF Core does not populate a navigation property unless
asked, so every query that ends in a `ToDto` call needs the `Include`:

| Method | Change |
|---|---|
| `ChallengeService.GetByIdAsync` | add `.Include(c => c.SubmittedByUser)` |
| `ChallengeService.GetAllAsync` | add `.Include(c => c.SubmittedByUser)` |
| `ChallengeService.UpdateAsync` | add `.Include(c => c.SubmittedByUser)` |
| `ChallengeService.CreateAsync` | load the reference after `SaveChangesAsync` |
| `ChallengesController.ToDto` | map `challenge.SubmittedByUser?.Name ?? string.Empty` |

`SelectOptionAsync` and `UpdateStatusAsync` need no change: their controller
actions already re-fetch through `GetByIdAsync` before mapping, so they inherit
the `Include`.

`CreateAsync` is the one path that doesn't come from a query. It builds a
`Challenge` in memory and saves it, so the navigation property is null when the
controller maps the 201 body. It loads the reference explicitly after the save:

```csharp
_db.Challenges.Add(challenge);
await _db.SaveChangesAsync();
// The entity was built in memory, so the author navigation property is not
// populated — but the 201 body is a ChallengeDto like any other and has to
// carry the name.
await _db.Entry(challenge).Reference(c => c.SubmittedByUser).LoadAsync();
return challenge;
```

The `?? string.Empty` in `ToDto` satisfies the nullable navigation property. It
is not a reachable state after this change — every call site now routes through
a query or load that populates it — and the tests below exist to keep it that
way rather than to exercise it.

### Cost

`GetAllAsync` gains a join against `Users` on a list that already joins
`Options`. At this scale (a small team's challenges, no pagination by design)
that is not worth avoiding. If it ever shows up in a trace, the fix is a
projection to `ChallengeDto` in the query rather than `Include` + map.

## Testing

- **Integration** (`ChallengesEndpointTests.cs`) — one assertion per path that
  constructs a `ChallengeDto`, because a missing `Include` fails silently as an
  empty string rather than an error:
  - `GET /api/challenges/{id}` returns the author's name
  - `GET /api/challenges` returns the author's name on each item
  - `POST /api/challenges` returns the author's name in the 201 body (the
    `CreateAsync` path, the one that is not a query)
  - `PUT /api/challenges/{id}` returns the author's name in the updated body
  - a challenge authored by another user reports *that* user's name, not the
    caller's — the case the frontend actually renders
- **No new unit tests.** `ChallengeServiceTests` covers transition rules; this
  change adds no branching to test, and an `Include` is only observable through
  a real query.

## Security & Privacy

- The field publishes an author's **display name** to any signed-in user who can
  fetch a challenge. Given `GET /api/challenges/{id}` has no ownership check by
  design, that means any signed-in user can enumerate the display names of
  everyone who has authored a challenge. Accepted at trusted-team scale, and the
  frontend only renders the name it was going to show anyway.
- `Username` is deliberately **not** exposed here. It stays behind
  `GET /api/users`, which remains admin-only. A login handle on an
  unownership-checked endpoint would be a credential-stuffing aid; a display
  name is not.
- `PasswordHash`, `Role`, and the author's `Username` are not serialized —
  `ToDto` maps one property off the navigation, never the `User` object.
- No authorization change. This spec does not alter who may read or write
  anything.

## Assumptions

- The display name (`Name`), not the login handle (`Username`), is what the UI
  shows — confirmed during design discussion (2026-08-11).
- Putting the name on `ChallengeDto` is preferred to having the frontend resolve
  it against `GET /api/users`, because that endpoint is admin-only and could not
  serve a collaborator viewing a peer's challenge — confirmed during design
  discussion (2026-08-11).

## Open Questions

None — all decisions confirmed during design discussion (2026-08-11).
