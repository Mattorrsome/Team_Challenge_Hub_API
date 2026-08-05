# Team Challenge Hub — Challenge Ownership (Backend)

**Date:** 2026-08-05
**Status:** Approved
**Base specs:** `2026-07-27-backend-design.md`, `2026-08-03-auth-roles-backend.md`
**Companion spec:**
`../../../Team_Challenge_Hub_Angular/docs/specs/2026-08-05-challenge-ownership-frontend.md`

## Problem Statement

Any signed-in user can currently edit or delete any challenge, including
someone else's. The `X-User-Id` filter never checked ownership either, so this
predates the auth work — but `2026-08-03-auth-roles-backend.md` describes the
collaborator surface as "create/edit/delete **own** challenges", a rule that
has never actually existed. Now that identity is real and unforgeable, this
closes that gap.

This spec **supersedes** the Role Rules bullet in
`2026-08-03-auth-roles-backend.md` that says everything outside the three
admin endpoints "is identical for both roles".

## Scope

In scope:
- Owner-or-admin enforcement on the five challenge/option **content** write
  endpoints
- `403` for a non-owner non-admin on an existing challenge

Out of scope:
- Ownership on status transitions — the workflow stays shared (see Role Rules)
- Transferring ownership of a challenge
- Any change to `GET /api/challenges`'s existing `userId` filter
- Co-owners, teams, or per-challenge permission grants

## Role Rules

A challenge's **content** is owned; its **workflow** is shared.

- A request may mutate a challenge's content when the acting user is `Admin`
  **or** when `challenge.SubmittedByUserId` equals the acting user's id.
- Status transitions (`PUT /api/challenges/{id}/status`) remain open to any
  signed-in user. Gating them would mean an owner advances their own challenge
  from `InReview` to `Approved` — self-approval, which makes the review step a
  formality. Someone other than the owner must be able to review.
- The read endpoints stay open to any signed-in user, unchanged.

## API Surface (changes)

No routes are added or removed. Five existing endpoints gain the check:

| Method | Route | New failure |
|---|---|---|
| PUT | `/api/challenges/{id}` | 403 if not owner and not admin |
| DELETE | `/api/challenges/{id}` | 403 if not owner and not admin |
| POST | `/api/challenges/{id}/options` | 403 if not owner and not admin |
| DELETE | `/api/challenges/{id}/options/{optionId}` | 403 if not owner and not admin |
| PUT | `/api/challenges/{id}/options/{optionId}/select` | 403 if not owner and not admin |

Unchanged: `GET /api/challenges`, `GET /api/challenges/{id}`,
`POST /api/challenges/{id}/draft-problem-statement`,
`POST /api/challenges/{id}/draft-solution-options`,
`PUT /api/challenges/{id}/status`.

### Status code order

Existence is checked before ownership: a missing challenge returns **404**, an
existing challenge belonging to someone else returns **403**. This does reveal
to a non-owner that a given challenge id exists. That is an accepted trade at
trusted-team scale — collapsing both cases to 404 would hide the distinction
from legitimate users debugging a broken link, and challenge ids are already
enumerable through the shared review workflow.

## Implementation Notes

Enforcement lives in `ChallengesController`, which already resolves the acting
user via `User.GetUserId()`. One private helper, checked at the five call
sites.

Deliberately **not** an action filter: that is the shape of the
`RequireUserIdAttribute` deleted in `2026-08-03-auth-roles-backend.md`, and a
filter would have to load the challenge that the action then loads again.

## Testing

- **Integration** (`WebApplicationFactory`):
  - the owner edits their own challenge successfully
  - a non-owner collaborator gets 403 on `PUT /api/challenges/{id}`
  - an admin edits another user's challenge successfully
  - a non-owner collaborator can still advance status (the workflow stays
    shared)
  - a missing challenge id still returns 404, not 403
- **No new unit tests.** The check is a two-line predicate with no branching
  worth isolating, and the integration tests exercise it through the real
  authentication pipeline.

## Security & Privacy

- Closes a real gap: before this, any authenticated user could delete another
  user's challenge. The client never enforced it either, so it was reachable
  with nothing more than a URL.
- The acting user's identity comes from the session cookie's claims, so it
  cannot be spoofed by the caller (unlike the `X-User-Id` header this replaced).
- 403 responses carry no detail about the owner — no username, no user id.

## Assumptions

- Content is owned but workflow is shared — confirmed during design discussion
  (2026-08-05).
- Admins override ownership on all five gated endpoints, matching their
  existing override on user management — confirmed during design discussion
  (2026-08-05).

## Open Questions

None — all decisions confirmed during design discussion (2026-08-05).
