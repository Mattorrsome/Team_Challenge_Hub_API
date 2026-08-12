# Challenge Author Attribution (Backend) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a `SubmittedByName` field to `ChallengeDto` so the frontend can name a challenge's author without a second request.

**Architecture:** `Challenge.SubmittedByUser` already exists as an EF Core navigation property with its FK configured, but EF does not populate a navigation property unless asked. This plan adds one field to the response record, an `.Include(c => c.SubmittedByUser)` to each of the three service queries that feed a `ChallengeDto`, and an explicit reference load on the one code path (`CreateAsync`) that builds its entity in memory rather than reading it back. No schema change, no migration, no new endpoint, and no authorization change.

**Tech Stack:** .NET 8, ASP.NET Core Web API, EF Core 8 (Sqlite provider), xUnit + `WebApplicationFactory` integration tests.

**Spec:** `docs/specs/2026-08-11-challenge-author-attribution-backend.md`

**Companion plan (do this one first):** `../../../Team_Challenge_Hub_Angular/docs/superpowers/plans/2026-08-11-challenge-delete-and-author-attribution.md` — the Angular `Challenge` interface mirrors this DTO by hand, so this plan must ship before that one starts.

## Global Constraints

- **No schema change and no migration.** `Challenge.SubmittedByUser` and its FK already exist; this adds only a projection of an existing column.
- **Expose `User.Name`, never `User.Username`.** `Username` is the sign-in identifier and stays behind the admin-only `GET /api/users`. `ToDto` maps exactly one property off the navigation property — never the `User` object.
- **No authorization change.** Do not add, remove, or alter any `[Authorize]` attribute or any `DenyIfCannotEdit` call site.
- **Controllers never touch `AppDbContext`.** All querying stays in `ChallengeService`.
- **Entities are never returned from a controller.** Responses are DTOs only.
- Baseline before starting: `dotnet test` reports **90 passed, 0 failed**.

## File Structure

| File | Responsibility | Change |
|---|---|---|
| `src/TeamChallengeHub.Api/DTOs/ChallengeDtos.cs` | Wire shapes | Add `SubmittedByName` to the `ChallengeDto` record |
| `src/TeamChallengeHub.Api/Services/ChallengeService.cs` | Business logic + queries | `.Include` on 3 query methods; reference load in `CreateAsync` |
| `src/TeamChallengeHub.Api/Controllers/ChallengesController.cs` | HTTP + mapping | Map the new field in `ToDto` |
| `tests/TeamChallengeHub.Api.Tests/Integration/ChallengesEndpointTests.cs` | Endpoint behaviour | New tests for each path that builds a `ChallengeDto` |

Six endpoints return a `ChallengeDto` and therefore gain the field: `GET /api/challenges`, `GET /api/challenges/{id}`, `POST /api/challenges`, `PUT /api/challenges/{id}`, `PUT /api/challenges/{id}/options/{optionId}/select`, `PUT /api/challenges/{id}/status`. The last two need no code change of their own — their controller actions already re-fetch through `GetByIdAsync` before mapping, so they inherit the `Include` from Task 1.

## Reference: seeded test users

`AppDbContext.OnModelCreating` seeds these. Tests below depend on the exact ids and names.

| Id | Username | Name | Role | `AuthTestClient` constant |
|---|---|---|---|---|
| 1 | `alex.kim` | `Alex Kim` | Admin | `AuthTestClient.AdminUsername` |
| 2 | `jordan.patel` | `Jordan Patel` | Collaborator | `AuthTestClient.CollaboratorUsername` |
| 3 | `sam.rivera` | `Sam Rivera` | Collaborator | (string literal) |

Sign-in helper: `await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);`. `WebApplicationFactory` clients keep cookies, so every later request on the same client carries the session.

---

### Task 1: Populate the author name on every read path

Adds the field and fills it everywhere a `ChallengeDto` is built from a query. `CreateAsync` is deliberately left broken until Task 2 — it builds its entity in memory, so its 201 body will return an empty name until then. That gap is the subject of Task 2's failing test.

**Files:**
- Modify: `src/TeamChallengeHub.Api/DTOs/ChallengeDtos.cs:19-29`
- Modify: `src/TeamChallengeHub.Api/Services/ChallengeService.cs:58-59` (`GetByIdAsync`), `:61-67` (`GetAllAsync`), `:69-85` (`UpdateAsync`)
- Modify: `src/TeamChallengeHub.Api/Controllers/ChallengesController.cs:188-198` (`ToDto`)
- Test: `tests/TeamChallengeHub.Api.Tests/Integration/ChallengesEndpointTests.cs`

**Interfaces:**
- Consumes: nothing from earlier tasks.
- Produces: `ChallengeDto.SubmittedByName` (`string`, positional parameter 7 of 10, immediately after `SubmittedByUserId`). Task 2 relies on this field existing. The Angular plan mirrors it as `submittedByName: string` — System.Text.Json's default camelCase policy makes the JSON key `submittedByName`.

- [ ] **Step 1: Write the failing tests**

Add these four tests to `ChallengesEndpointTests.cs`, immediately before the closing brace of the class (after `Update_on_a_missing_challenge_returns_404_not_403`, currently ending at line 613). They use only helpers that already exist in the file (`_client`, `AuthTestClient`, `CreateChallengeAsThen`).

```csharp
    [Fact]
    public async Task GetById_returns_the_authors_display_name()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

        var create = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Named author", "Notes."));
        create.EnsureSuccessStatusCode();
        var created = await create.Content.ReadFromJsonAsync<ChallengeDto>();

        var response = await _client.GetAsync($"/api/challenges/{created!.Id}");
        response.EnsureSuccessStatusCode();
        var fetched = await response.Content.ReadFromJsonAsync<ChallengeDto>();

        // alex.kim is seeded user id 1, display name "Alex Kim".
        Assert.Equal("Alex Kim", fetched!.SubmittedByName);
    }

    [Fact]
    public async Task GetAll_returns_the_authors_display_name_on_each_item()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

        var create = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Named author in the list", "Notes."));
        create.EnsureSuccessStatusCode();
        var created = await create.Content.ReadFromJsonAsync<ChallengeDto>();

        var response = await _client.GetAsync("/api/challenges");
        response.EnsureSuccessStatusCode();
        var all = await response.Content.ReadFromJsonAsync<List<ChallengeDto>>();

        var mine = all!.Single(c => c.Id == created!.Id);
        Assert.Equal("Alex Kim", mine.SubmittedByName);
    }

    [Fact]
    public async Task Update_returns_the_authors_display_name()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

        var create = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Author survives an update", "Notes."));
        create.EnsureSuccessStatusCode();
        var created = await create.Content.ReadFromJsonAsync<ChallengeDto>();

        var response = await _client.PutAsJsonAsync($"/api/challenges/{created!.Id}",
            new UpdateChallengeRequest("Author survives an edited update", null));
        response.EnsureSuccessStatusCode();
        var updated = await response.Content.ReadFromJsonAsync<ChallengeDto>();

        Assert.Equal("Alex Kim", updated!.SubmittedByName);
    }

    [Fact]
    public async Task GetById_on_another_users_challenge_names_that_user_not_the_caller()
    {
        // Owned by jordan.patel, then read as alex.kim — the case the frontend
        // byline actually renders. A ToDto that fell back to the caller's own
        // name would pass every other test in this file and fail this one.
        var id = await CreateChallengeAsThen(
            AuthTestClient.CollaboratorUsername, AuthTestClient.AdminUsername, "Someone else's");

        var response = await _client.GetAsync($"/api/challenges/{id}");
        response.EnsureSuccessStatusCode();
        var fetched = await response.Content.ReadFromJsonAsync<ChallengeDto>();

        Assert.Equal("Jordan Patel", fetched!.SubmittedByName);
        Assert.NotEqual("Alex Kim", fetched.SubmittedByName);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter "FullyQualifiedName~SubmittedByName|FullyQualifiedName~display_name|FullyQualifiedName~names_that_user"`

Expected: **compile error**, not a test failure — `ChallengeDto` has no member `SubmittedByName`. That is the correct failing state for this step. The error reads roughly:

```
error CS1061: 'ChallengeDto' does not contain a definition for 'SubmittedByName'
```

- [ ] **Step 3: Add the field to the DTO**

In `src/TeamChallengeHub.Api/DTOs/ChallengeDtos.cs`, replace the `ChallengeDto` record:

```csharp
public record ChallengeDto(
    int Id,
    string Title,
    string RawNotes,
    string? ProblemStatement,
    string Status,
    int SubmittedByUserId,
    string SubmittedByName,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<SolutionOptionDto> Options
);
```

- [ ] **Step 4: Include the navigation property in the three queries**

In `src/TeamChallengeHub.Api/Services/ChallengeService.cs`, add `.Include(c => c.SubmittedByUser)` to each query that feeds a `ChallengeDto`.

`GetByIdAsync`:

```csharp
    public Task<Challenge?> GetByIdAsync(int id) =>
        _db.Challenges
            .Include(c => c.Options)
            .Include(c => c.SubmittedByUser)
            .FirstOrDefaultAsync(c => c.Id == id);
```

`GetAllAsync` — only the first line changes:

```csharp
    public async Task<List<Challenge>> GetAllAsync(ChallengeStatus? status, int? userId)
    {
        var query = _db.Challenges
            .Include(c => c.Options)
            .Include(c => c.SubmittedByUser)
            .AsQueryable();
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);
        if (userId.HasValue) query = query.Where(c => c.SubmittedByUserId == userId.Value);
        return await query.ToListAsync();
    }
```

`UpdateAsync` — only the opening query changes; leave the rest of the method exactly as it is:

```csharp
        var challenge = await _db.Challenges
            .Include(c => c.Options)
            .Include(c => c.SubmittedByUser)
            .FirstOrDefaultAsync(c => c.Id == id);
        if (challenge is null) return null;
```

Do **not** touch `AddOptionAsync`, `SelectOptionAsync`, `DeleteAsync`, `DeleteOptionAsync`, or `UpdateStatusAsync`. None of them returns a `Challenge` that reaches `ToDto` — the two `PUT` actions that respond with a `ChallengeDto` re-fetch via `GetByIdAsync` first.

- [ ] **Step 5: Map the field in ToDto**

In `src/TeamChallengeHub.Api/Controllers/ChallengesController.cs`, replace `ToDto`:

```csharp
    private static ChallengeDto ToDto(Challenge challenge) => new(
        challenge.Id,
        challenge.Title,
        challenge.RawNotes,
        challenge.ProblemStatement,
        challenge.Status.ToString(),
        challenge.SubmittedByUserId,
        // Every caller reaches this through a query that Includes the author, so
        // the fallback is the nullable-navigation compiler contract rather than a
        // reachable state. The integration tests are what keep it unreachable.
        challenge.SubmittedByUser?.Name ?? string.Empty,
        challenge.CreatedAt,
        challenge.UpdatedAt,
        challenge.Options.Select(o => new SolutionOptionDto(o.Id, o.Text, o.IsSelected, o.CreatedAt)).ToList()
    );
```

- [ ] **Step 6: Run the new tests to verify they pass**

Run: `dotnet test --filter "FullyQualifiedName~display_name|FullyQualifiedName~names_that_user"`

Expected: **4 passed, 0 failed**.

- [ ] **Step 7: Run the whole suite to verify nothing regressed**

Run: `dotnet test`

Expected: **94 passed, 0 failed** (90 baseline + 4 new).

- [ ] **Step 8: Commit**

```bash
git add src/TeamChallengeHub.Api/DTOs/ChallengeDtos.cs src/TeamChallengeHub.Api/Services/ChallengeService.cs src/TeamChallengeHub.Api/Controllers/ChallengesController.cs tests/TeamChallengeHub.Api.Tests/Integration/ChallengesEndpointTests.cs
git commit -m "feat: expose the challenge author's display name on read paths"
```

---

### Task 2: Populate the author name on the create path

`CreateAsync` builds a `Challenge` in memory and saves it, so `SubmittedByUser` is null when the controller maps the 201 body — after Task 1 the POST response carries an empty `SubmittedByName` while every other endpoint carries the real one. This task closes that.

**Files:**
- Modify: `src/TeamChallengeHub.Api/Services/ChallengeService.cs:41-56` (`CreateAsync`)
- Test: `tests/TeamChallengeHub.Api.Tests/Integration/ChallengesEndpointTests.cs`

**Interfaces:**
- Consumes: `ChallengeDto.SubmittedByName` from Task 1.
- Produces: nothing new. `CreateAsync`'s signature is unchanged — it still returns `Task<Challenge>`.

- [ ] **Step 1: Write the failing test**

Add to `ChallengesEndpointTests.cs`, alongside the tests from Task 1:

```csharp
    [Fact]
    public async Task PostChallenge_returns_the_authors_display_name_in_the_created_body()
    {
        // CreateAsync builds its entity in memory rather than reading it back, so
        // this is the one ChallengeDto path a missing Include does not cover.
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

        var response = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Named on creation", "Notes."));

        response.EnsureSuccessStatusCode();
        var created = await response.Content.ReadFromJsonAsync<ChallengeDto>();

        Assert.Equal("Alex Kim", created!.SubmittedByName);
    }
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test --filter "FullyQualifiedName~PostChallenge_returns_the_authors_display_name_in_the_created_body"`

Expected: **FAIL** — `Assert.Equal() Failure: Values differ / Expected: "Alex Kim" / Actual: ""`. An empty string rather than an exception is the point: without this task the field fails silently.

- [ ] **Step 3: Load the author reference after saving**

In `src/TeamChallengeHub.Api/Services/ChallengeService.cs`, replace the tail of `CreateAsync` (the three lines from `_db.Challenges.Add` to `return challenge;`):

```csharp
        _db.Challenges.Add(challenge);
        await _db.SaveChangesAsync();

        // The entity was built in memory, so its author navigation property is
        // not populated — but the 201 body is a ChallengeDto like any other and
        // has to carry the name.
        await _db.Entry(challenge).Reference(c => c.SubmittedByUser).LoadAsync();

        return challenge;
```

Leave the object initializer above it untouched.

- [ ] **Step 4: Run the test to verify it passes**

Run: `dotnet test --filter "FullyQualifiedName~PostChallenge_returns_the_authors_display_name_in_the_created_body"`

Expected: **1 passed, 0 failed**.

- [ ] **Step 5: Run the whole suite to verify nothing regressed**

Run: `dotnet test`

Expected: **95 passed, 0 failed** (90 baseline + 4 from Task 1 + 1 new).

- [ ] **Step 6: Commit**

```bash
git add src/TeamChallengeHub.Api/Services/ChallengeService.cs tests/TeamChallengeHub.Api.Tests/Integration/ChallengesEndpointTests.cs
git commit -m "feat: carry the author's display name in the create response"
```

---

## Done when

- `dotnet test` reports **95 passed, 0 failed**.
- All six `ChallengeDto`-returning endpoints include a non-empty `submittedByName` in their JSON.
- No migration file was added, and `git status` shows changes to exactly four files.
- The Angular plan is now unblocked.
