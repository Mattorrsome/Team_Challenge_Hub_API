# Auth & Roles (Backend) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the unverified `X-User-Id` header with real credential
sign-up/sign-in, an HttpOnly cookie session, and a Collaborator/Admin role
split with admin-only user management.

**Architecture:** ASP.NET Core cookie authentication (no full Identity — only
`PasswordHasher<User>` from `Microsoft.Extensions.Identity.Core`). The `User`
entity gains `Username`, `PasswordHash`, `Role`. A new `AuthController` issues
and clears the session cookie; `[Authorize]` on `ChallengesController` and
`[Authorize(Roles = "Admin")]` on `UsersController` replace the
`RequireUserIdAttribute` action filter, which is deleted. Acting-user identity
comes from the `ClaimTypes.NameIdentifier` claim.

**Tech Stack:** ASP.NET Core 8 (controller-based Web API), EF Core 8 + SQLite,
cookie authentication, `PasswordHasher<User>`, xUnit +
`WebApplicationFactory<Program>`.

## Global Constraints

- Repo: `C:\Projects\Team_Challenge_Hub_Planning\Team_Challenge_Hub_API`.
  Currently on `main` with a clean tree. Create and work on branch
  `feat/auth-roles` (`git checkout -b feat/auth-roles`).
- **This plan lands before the companion frontend plan**
  (`../../../Team_Challenge_Hub_Angular/docs/superpowers/plans/2026-08-04-auth-roles-frontend.md`).
  The Angular app is broken between the two — expected, don't try to keep
  `X-User-Id` working as a fallback (the spec explicitly removes it).
- `net8.0`, `Nullable` enabled, `ImplicitUsings` enabled. Keep NuGet versions
  on the existing `8.0.11` line.
- Default seeded password: `ChangeMe123!` (exact string, documented in the
  spec's Security section). Seeded admin: `alex.kim` (user id 1). Other four
  seeded users are `Collaborator`.
- Seeded usernames, exact: `alex.kim`, `jordan.patel`, `sam.rivera`,
  `taylor.nguyen`, `morgan.chen` (ids 1-5, matching existing `Name` values).
- Roles are the exact strings `Collaborator` and `Admin` — the frontend's
  `role: 'Collaborator' | 'Admin'` union and `[Authorize(Roles = "Admin")]`
  both depend on this casing.
- Password minimum length: 8. Username max length: 50, unique.
- Test commands: `dotnet test` from the repo root; `dotnet test --filter
  <TestName>` for a single test. Build with `dotnet build`.
- EF migrations: `dotnet ef migrations add <Name> --project
  src/TeamChallengeHub.Api`. If `dotnet ef` is missing: `dotnet tool install
  --global dotnet-ef --version 8.*`.
- Never log or return a password or password hash.

---

### Task 1: User entity gains credentials and role

Adds `Username`, `PasswordHash`, `Role` to `User`, registers the password
hasher, and backfills the five seeded users with a default password at
startup. Runtime backfill (rather than a hash literal in `HasData`) is used
because `PasswordHasher` output is randomly salted and therefore not a stable
seed value.

**Files:**
- Create: `src/TeamChallengeHub.Api/Data/Entities/UserRole.cs`
- Create: `src/TeamChallengeHub.Api/Data/DbSeeder.cs`
- Modify: `src/TeamChallengeHub.Api/Data/Entities/User.cs`
- Modify: `src/TeamChallengeHub.Api/Data/AppDbContext.cs:15-33`
- Modify: `src/TeamChallengeHub.Api/TeamChallengeHub.Api.csproj:9-15`
- Modify: `src/TeamChallengeHub.Api/Program.cs:12-13,24-25`
- Create: `src/TeamChallengeHub.Api/Migrations/<timestamp>_AddUserCredentialsAndRoles.cs` (generated)
- Test: `tests/TeamChallengeHub.Api.Tests/Unit/PasswordHashingTests.cs`
- Test: `tests/TeamChallengeHub.Api.Tests/Unit/DbSeederTests.cs`

**Interfaces:**
- Produces: `UserRole` enum (`Collaborator = 0`, `Admin = 1`), stored as a
  string column via `HasConversion<string>()`.
- Produces: `User.Username` (string, required, unique, max 50),
  `User.PasswordHash` (string, required), `User.Role` (`UserRole`).
- Produces: `DbSeeder.EnsureSeededPasswords(AppDbContext db,
  IPasswordHasher<User> hasher)` — hashes `DbSeeder.DefaultSeedPassword` into
  every user row whose `PasswordHash` is empty. Idempotent.
- Produces: `DbSeeder.DefaultSeedPassword` = `"ChangeMe123!"` (used by
  integration tests in later tasks).
- Produces DI registration: `IPasswordHasher<User>` → `PasswordHasher<User>`.

- [ ] **Step 1: Add the password hasher package**

Add to the `ItemGroup` in `src/TeamChallengeHub.Api/TeamChallengeHub.Api.csproj`:

```xml
    <PackageReference Include="Microsoft.Extensions.Identity.Core" Version="8.0.11" />
```

Run: `dotnet restore`

This package is the hasher only — it does not pull in the full ASP.NET Core
Identity stores/UI, per the spec's "just the hasher".

- [ ] **Step 2: Write the failing unit tests**

Create `tests/TeamChallengeHub.Api.Tests/Unit/PasswordHashingTests.cs`:

```csharp
using Microsoft.AspNetCore.Identity;
using TeamChallengeHub.Api.Data.Entities;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class PasswordHashingTests
{
    private readonly IPasswordHasher<User> _hasher = new PasswordHasher<User>();

    [Fact]
    public void HashPassword_then_VerifyHashedPassword_round_trips()
    {
        var user = new User { Username = "alex.kim" };

        var hash = _hasher.HashPassword(user, "ChangeMe123!");

        Assert.NotEqual("ChangeMe123!", hash);
        Assert.Equal(
            PasswordVerificationResult.Success,
            _hasher.VerifyHashedPassword(user, hash, "ChangeMe123!"));
    }

    [Fact]
    public void VerifyHashedPassword_fails_for_a_wrong_password()
    {
        var user = new User { Username = "alex.kim" };
        var hash = _hasher.HashPassword(user, "ChangeMe123!");

        Assert.Equal(
            PasswordVerificationResult.Failed,
            _hasher.VerifyHashedPassword(user, hash, "WrongPassword1"));
    }
}
```

Create `tests/TeamChallengeHub.Api.Tests/Unit/DbSeederTests.cs`:

```csharp
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Data.Entities;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class DbSeederTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _hasher = new PasswordHasher<User>();

    public DbSeederTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection).Options);
        // EnsureCreated applies the model's HasData seed rows without migrations.
        _db.Database.EnsureCreated();
    }

    [Fact]
    public void Seeded_users_have_usernames_and_exactly_one_admin()
    {
        var users = _db.Users.OrderBy(u => u.Id).ToList();

        Assert.Equal(5, users.Count);
        Assert.Equal(
            new[] { "alex.kim", "jordan.patel", "sam.rivera", "taylor.nguyen", "morgan.chen" },
            users.Select(u => u.Username));
        Assert.Single(users, u => u.Role == UserRole.Admin);
        Assert.Equal("alex.kim", users.Single(u => u.Role == UserRole.Admin).Username);
    }

    [Fact]
    public void EnsureSeededPasswords_sets_a_verifiable_default_password()
    {
        DbSeeder.EnsureSeededPasswords(_db, _hasher);

        var admin = _db.Users.Single(u => u.Username == "alex.kim");
        Assert.NotEqual(string.Empty, admin.PasswordHash);
        Assert.Equal(
            PasswordVerificationResult.Success,
            _hasher.VerifyHashedPassword(admin, admin.PasswordHash, DbSeeder.DefaultSeedPassword));
    }

    [Fact]
    public void EnsureSeededPasswords_does_not_rehash_an_existing_password()
    {
        DbSeeder.EnsureSeededPasswords(_db, _hasher);
        var firstHash = _db.Users.Single(u => u.Username == "alex.kim").PasswordHash;

        DbSeeder.EnsureSeededPasswords(_db, _hasher);

        Assert.Equal(firstHash, _db.Users.Single(u => u.Username == "alex.kim").PasswordHash);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet test --filter "PasswordHashingTests|DbSeederTests"`
Expected: FAIL — build errors: `User` has no `Username`/`PasswordHash`/`Role`,
`UserRole` and `DbSeeder` do not exist.

- [ ] **Step 4: Add the `UserRole` enum**

Create `src/TeamChallengeHub.Api/Data/Entities/UserRole.cs`:

```csharp
// src/TeamChallengeHub.Api/Data/Entities/UserRole.cs
namespace TeamChallengeHub.Api.Data.Entities;

public enum UserRole
{
    Collaborator,
    Admin
}
```

- [ ] **Step 5: Extend the `User` entity**

Replace `src/TeamChallengeHub.Api/Data/Entities/User.cs`:

```csharp
// src/TeamChallengeHub.Api/Data/Entities/User.cs
using System.ComponentModel.DataAnnotations;

namespace TeamChallengeHub.Api.Data.Entities;

public class User
{
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string PasswordHash { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.Collaborator;

    public string Name { get; set; } = string.Empty;
}
```

- [ ] **Step 6: Configure the role conversion, unique index, and seed values**

In `src/TeamChallengeHub.Api/Data/AppDbContext.cs`, inside
`OnModelCreating`, add the role conversion and the unique index next to the
existing `Challenge` configuration:

```csharp
        modelBuilder.Entity<User>()
            .Property(u => u.Role)
            .HasConversion<string>();

        modelBuilder.Entity<User>()
            .HasIndex(u => u.Username)
            .IsUnique();
```

Then replace the existing `modelBuilder.Entity<User>().HasData(...)` block
with (note: `PasswordHash` is deliberately left empty — `DbSeeder` fills it
at startup, because hasher output is salted and not a stable seed value):

```csharp
        modelBuilder.Entity<User>().HasData(
            new User { Id = 1, Name = "Alex Kim", Username = "alex.kim", Role = UserRole.Admin },
            new User { Id = 2, Name = "Jordan Patel", Username = "jordan.patel", Role = UserRole.Collaborator },
            new User { Id = 3, Name = "Sam Rivera", Username = "sam.rivera", Role = UserRole.Collaborator },
            new User { Id = 4, Name = "Taylor Nguyen", Username = "taylor.nguyen", Role = UserRole.Collaborator },
            new User { Id = 5, Name = "Morgan Chen", Username = "morgan.chen", Role = UserRole.Collaborator }
        );
```

- [ ] **Step 7: Write the seeder**

Create `src/TeamChallengeHub.Api/Data/DbSeeder.cs`:

```csharp
// src/TeamChallengeHub.Api/Data/DbSeeder.cs
using Microsoft.AspNetCore.Identity;
using TeamChallengeHub.Api.Data.Entities;

namespace TeamChallengeHub.Api.Data;

public static class DbSeeder
{
    /// <summary>
    /// Password given to the seeded demo users. Documented in
    /// docs/specs/2026-08-03-auth-roles-backend.md — rotate before any
    /// non-local deployment.
    /// </summary>
    public const string DefaultSeedPassword = "ChangeMe123!";

    /// <summary>
    /// Fills in a default password for any user row that has none (the seeded
    /// demo users, whose hash can't live in HasData because it is salted).
    /// Idempotent: users with a hash are left untouched.
    /// </summary>
    public static void EnsureSeededPasswords(AppDbContext db, IPasswordHasher<User> hasher)
    {
        var pending = db.Users.Where(u => u.PasswordHash == string.Empty).ToList();
        if (pending.Count == 0) return;

        foreach (var user in pending)
            user.PasswordHash = hasher.HashPassword(user, DefaultSeedPassword);

        db.SaveChanges();
    }
}
```

- [ ] **Step 8: Register the hasher and run the seeder at startup**

In `src/TeamChallengeHub.Api/Program.cs`, add to the service registrations
(after the `IChallengeService` line):

```csharp
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
```

Replace the existing migrate block:

```csharp
using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
```

with:

```csharp
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    DbSeeder.EnsureSeededPasswords(db, scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>());
}
```

Add these usings at the top of `Program.cs`:

```csharp
using Microsoft.AspNetCore.Identity;
using TeamChallengeHub.Api.Data.Entities;
```

- [ ] **Step 9: Generate the migration**

Run: `dotnet ef migrations add AddUserCredentialsAndRoles --project src/TeamChallengeHub.Api`

- [ ] **Step 10: Fix the generated migration's operation order**

Open the generated
`src/TeamChallengeHub.Api/Migrations/<timestamp>_AddUserCredentialsAndRoles.cs`.
EF emits `CreateIndex` for the unique `Username` index before the `UpdateData`
calls that give the seeded rows their usernames — on an existing database all
five rows would briefly hold the `""` default and the unique index creation
would fail with `SQLite Error 19: 'UNIQUE constraint failed: Users.Username'`.

In `Up()`, move the `migrationBuilder.CreateIndex(name: "IX_Users_Username", ...)`
call so it comes **after** all five `migrationBuilder.UpdateData(...)` calls.
Also confirm the three `AddColumn` calls carry non-null defaults —
`defaultValue: ""` for `Username` and `PasswordHash`, `defaultValue: "Collaborator"`
for `Role`; add them if EF omitted them.

- [ ] **Step 11: Run the tests to verify they pass**

Run: `dotnet test --filter "PasswordHashingTests|DbSeederTests"`
Expected: PASS (5 tests).

- [ ] **Step 12: Verify the migration applies to the existing dev database**

Run: `dotnet run --project src/TeamChallengeHub.Api --launch-profile https`
Expected: starts without a migration error. Stop it with Ctrl+C.

Then confirm the whole suite still builds and passes:
Run: `dotnet test`
Expected: PASS — no regressions (the existing `X-User-Id` tests still pass;
they're replaced in Task 4).

- [ ] **Step 13: Commit**

```bash
git add src/TeamChallengeHub.Api tests/TeamChallengeHub.Api.Tests/Unit/PasswordHashingTests.cs tests/TeamChallengeHub.Api.Tests/Unit/DbSeederTests.cs
git commit -m "feat: add username, password hash, and role to User"
```

---

### Task 2: Cookie authentication wiring

Adds cookie authentication configured for an API client: 401/403 status codes
instead of HTML login redirects, and CORS that permits credentialed requests.

**Files:**
- Modify: `src/TeamChallengeHub.Api/Program.cs`
- Test: `tests/TeamChallengeHub.Api.Tests/Integration/AuthEndpointTests.cs` (create)

**Interfaces:**
- Produces: cookie auth scheme `CookieAuthenticationDefaults.AuthenticationScheme`
  with cookie name `tch_session`, `HttpOnly`, `SameSite=Lax`, 7-day sliding
  expiry. Later tasks call `HttpContext.SignInAsync`/`SignOutAsync` with this
  scheme.
- Produces: unauthenticated requests to `[Authorize]` endpoints return **401**
  (not a 302 redirect); authenticated-but-wrong-role requests return **403**.

- [ ] **Step 1: Write the failing integration test**

Create `tests/TeamChallengeHub.Api.Tests/Integration/AuthEndpointTests.cs`:

```csharp
using System.Net;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Integration;

public class AuthEndpointTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AuthEndpointTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Me_without_a_session_returns_401_not_a_redirect()
    {
        // AllowAutoRedirect defaults to true; turning it off proves the API
        // answers 401 rather than 302-ing to a login page.
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test --filter Me_without_a_session_returns_401_not_a_redirect`
Expected: FAIL — 404, `/api/auth/me` does not exist yet (the endpoint arrives
in Task 3; this test's value is pinning the 401-not-302 behavior configured
here).

- [ ] **Step 3: Configure cookie authentication**

In `src/TeamChallengeHub.Api/Program.cs`, add after the
`builder.Services.AddScoped<IPasswordHasher<User>, ...>()` line:

```csharp
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "tch_session";
        options.Cookie.HttpOnly = true;
        // Lax works because the Angular dev server proxies /api, making the
        // cookie first-party. A cross-site deploy topology needs
        // SameSite=None + Secure (and an HTTPS frontend).
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;

        // This is an API, not an MVC app: answer with status codes instead of
        // redirecting to a login page that doesn't exist.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization();
```

Add the using:

```csharp
using Microsoft.AspNetCore.Authentication.Cookies;
```

- [ ] **Step 4: Allow credentialed CORS requests**

In `src/TeamChallengeHub.Api/Program.cs`, replace the CORS policy body:

```csharp
    options.AddPolicy("AllowFrontend", policy =>
        policy.WithOrigins(allowedOrigin).AllowAnyHeader().AllowAnyMethod());
```

with:

```csharp
    options.AddPolicy("AllowFrontend", policy =>
        policy.WithOrigins(allowedOrigin)
            .AllowAnyHeader()
            .AllowAnyMethod()
            // Required for the session cookie on cross-origin requests. An
            // origin wildcard is incompatible with this, hence WithOrigins.
            .AllowCredentials());
```

- [ ] **Step 5: Add the middleware to the pipeline**

In `src/TeamChallengeHub.Api/Program.cs`, replace:

```csharp
app.UseHttpsRedirection();
app.UseCors("AllowFrontend");
app.MapControllers();
```

with (order matters — CORS before auth, auth before authorization):

```csharp
app.UseHttpsRedirection();
app.UseCors("AllowFrontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
```

- [ ] **Step 6: Build**

Run: `dotnet build`
Expected: succeeds. The test from Step 1 still fails with 404 until Task 3
adds the endpoint — that's expected; do not chase it here.

- [ ] **Step 7: Commit**

```bash
git add src/TeamChallengeHub.Api/Program.cs tests/TeamChallengeHub.Api.Tests/Integration/AuthEndpointTests.cs
git commit -m "feat: configure cookie authentication and credentialed CORS"
```

---

### Task 3: Auth endpoints (signup, signin, signout, me)

**Files:**
- Create: `src/TeamChallengeHub.Api/DTOs/AuthDtos.cs`
- Create: `src/TeamChallengeHub.Api/Extensions/ClaimsPrincipalExtensions.cs`
- Create: `src/TeamChallengeHub.Api/Controllers/AuthController.cs`
- Modify: `tests/TeamChallengeHub.Api.Tests/Integration/AuthEndpointTests.cs`
- Create: `tests/TeamChallengeHub.Api.Tests/Integration/AuthTestClient.cs`
- Test: `tests/TeamChallengeHub.Api.Tests/Unit/ClaimsPrincipalExtensionsTests.cs`

**Interfaces:**
- Consumes: `User.Username`/`PasswordHash`/`Role` and
  `DbSeeder.DefaultSeedPassword` (Task 1); the cookie scheme (Task 2).
- Produces: `record SignUpRequest([Required, MaxLength(50)] string Username,
  [Required, MinLength(8)] string Password)`.
- Produces: `record SignInRequest([Required] string Username, [Required] string Password)`.
- Produces: `record AuthUserDto(int Id, string Username, string Role)` — the
  body of `POST /api/auth/signup`, `POST /api/auth/signin`, and
  `GET /api/auth/me`. `Role` is `"Collaborator"` or `"Admin"`.
- Produces: `ClaimsPrincipal.GetUserId()` → `int` — reads
  `ClaimTypes.NameIdentifier`. Used by `ChallengesController` in Task 4.
- Produces: `AuthTestClient.SignInAsync(HttpClient, string username, string
  password = DbSeeder.DefaultSeedPassword)` and the constants
  `AuthTestClient.AdminUsername` (`"alex.kim"`) /
  `AuthTestClient.CollaboratorUsername` (`"jordan.patel"`) for later test tasks.

- [ ] **Step 1: Write the failing unit test for the claim helper**

Create `tests/TeamChallengeHub.Api.Tests/Unit/ClaimsPrincipalExtensionsTests.cs`:

```csharp
using System.Security.Claims;
using TeamChallengeHub.Api.Extensions;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class ClaimsPrincipalExtensionsTests
{
    private static ClaimsPrincipal PrincipalFor(int userId, string role) =>
        new(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Role, role),
        }, "TestScheme"));

    [Fact]
    public void GetUserId_reads_the_name_identifier_claim()
    {
        Assert.Equal(7, PrincipalFor(7, "Collaborator").GetUserId());
    }

    [Fact]
    public void IsInRole_Admin_is_true_only_for_the_admin_role()
    {
        Assert.True(PrincipalFor(1, "Admin").IsInRole("Admin"));
        Assert.False(PrincipalFor(2, "Collaborator").IsInRole("Admin"));
    }
}
```

- [ ] **Step 2: Write the failing integration tests**

Replace the body of `tests/TeamChallengeHub.Api.Tests/Integration/AuthEndpointTests.cs`
with (keeping the 401 test from Task 2):

```csharp
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TeamChallengeHub.Api.DTOs;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Integration;

public class AuthEndpointTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AuthEndpointTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Me_without_a_session_returns_401_not_a_redirect()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SignIn_as_a_seeded_user_then_Me_returns_that_user()
    {
        var client = _factory.CreateClient();

        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);
        var me = await client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");

        Assert.Equal(AuthTestClient.AdminUsername, me!.Username);
        Assert.Equal("Admin", me.Role);
    }

    [Fact]
    public async Task SignIn_with_a_wrong_password_returns_401()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signin",
            new SignInRequest(AuthTestClient.AdminUsername, "NotThePassword1"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SignIn_with_an_unknown_username_returns_401()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signin",
            new SignInRequest("nobody.here", "ChangeMe123!"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SignUp_creates_a_collaborator_and_signs_them_in()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("new.collaborator", "SuperSecret1"));
        response.EnsureSuccessStatusCode();
        var created = await response.Content.ReadFromJsonAsync<AuthUserDto>();

        Assert.Equal("Collaborator", created!.Role);

        // No explicit sign-in: signup already issued the session cookie.
        var me = await client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");
        Assert.Equal("new.collaborator", me!.Username);
    }

    [Fact]
    public async Task SignUp_with_a_taken_username_returns_400_with_a_field_error()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest(AuthTestClient.AdminUsername, "SuperSecret1"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Username", body);
    }

    [Fact]
    public async Task SignUp_with_a_short_password_returns_400()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("short.password", "abc123"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SignOut_clears_the_session()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);

        var signOut = await client.PostAsync("/api/auth/signout", null);
        signOut.EnsureSuccessStatusCode();

        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }
}
```

Create `tests/TeamChallengeHub.Api.Tests/Integration/AuthTestClient.cs`:

```csharp
using System.Net.Http.Json;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.DTOs;

namespace TeamChallengeHub.Api.Tests.Integration;

/// <summary>
/// Signs a test HttpClient in. WebApplicationFactory clients keep cookies by
/// default, so every later request on the same client carries the session.
/// </summary>
internal static class AuthTestClient
{
    public const string AdminUsername = "alex.kim";
    public const string CollaboratorUsername = "jordan.patel";

    public static async Task SignInAsync(
        HttpClient client,
        string username,
        string password = DbSeeder.DefaultSeedPassword)
    {
        var response = await client.PostAsJsonAsync("/api/auth/signin",
            new SignInRequest(username, password));
        response.EnsureSuccessStatusCode();
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet test --filter "AuthEndpointTests|ClaimsPrincipalExtensionsTests"`
Expected: FAIL — build errors: `SignInRequest`, `SignUpRequest`,
`AuthUserDto`, and the `GetUserId` extension do not exist.

- [ ] **Step 4: Add the auth DTOs**

Create `src/TeamChallengeHub.Api/DTOs/AuthDtos.cs`:

```csharp
using System.ComponentModel.DataAnnotations;

namespace TeamChallengeHub.Api.DTOs;

public record SignUpRequest(
    [Required, MaxLength(50)] string Username,
    [Required, MinLength(8)] string Password
);

public record SignInRequest(
    [Required] string Username,
    [Required] string Password
);

public record AuthUserDto(int Id, string Username, string Role);
```

- [ ] **Step 5: Add the claims helper**

Create `src/TeamChallengeHub.Api/Extensions/ClaimsPrincipalExtensions.cs`:

```csharp
using System.Security.Claims;

namespace TeamChallengeHub.Api.Extensions;

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// The signed-in user's id. Only valid on an [Authorize]d endpoint, where
    /// the cookie middleware has already established the identity.
    /// </summary>
    public static int GetUserId(this ClaimsPrincipal principal) =>
        int.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
```

- [ ] **Step 6: Add the auth controller**

Create `src/TeamChallengeHub.Api/Controllers/AuthController.cs`:

```csharp
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Data.Entities;
using TeamChallengeHub.Api.DTOs;
using TeamChallengeHub.Api.Extensions;

namespace TeamChallengeHub.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _hasher;

    public AuthController(AppDbContext db, IPasswordHasher<User> hasher)
    {
        _db = db;
        _hasher = hasher;
    }

    [HttpPost("signup")]
    public async Task<ActionResult<AuthUserDto>> SignUp(SignUpRequest request)
    {
        if (await _db.Users.AnyAsync(u => u.Username == request.Username))
        {
            // 400 with a field error, matching the existing DTO validation
            // shape the frontend already parses — not 409 (see spec).
            ModelState.AddModelError(nameof(request.Username), "That username is already taken.");
            return ValidationProblem(ModelState);
        }

        var account = new User
        {
            Username = request.Username,
            Name = request.Username,
            Role = UserRole.Collaborator,
        };
        account.PasswordHash = _hasher.HashPassword(account, request.Password);

        _db.Users.Add(account);
        await _db.SaveChangesAsync();

        await IssueSessionAsync(account);
        return Ok(ToDto(account));
    }

    [HttpPost("signin")]
    public async Task<ActionResult<AuthUserDto>> SignIn(SignInRequest request)
    {
        var account = await _db.Users.FirstOrDefaultAsync(u => u.Username == request.Username);

        // One generic message for both "no such user" and "wrong password", so
        // the response doesn't reveal which usernames exist.
        if (account is null ||
            _hasher.VerifyHashedPassword(account, account.PasswordHash, request.Password)
                == PasswordVerificationResult.Failed)
        {
            return Unauthorized(new { error = "Invalid username or password." });
        }

        await IssueSessionAsync(account);
        return Ok(ToDto(account));
    }

    [HttpPost("signout")]
    public async Task<IActionResult> SignOutUser()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<AuthUserDto>> Me()
    {
        var userId = User.GetUserId();
        var account = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        return account is null ? Unauthorized() : Ok(ToDto(account));
    }

    private Task IssueSessionAsync(User account)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new(ClaimTypes.Name, account.Username),
            new(ClaimTypes.Role, account.Role.ToString()),
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        return HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));
    }

    private static AuthUserDto ToDto(User account) => new(account.Id, account.Username, account.Role.ToString());
}
```

Note the local variables are named `account`, not `user` — `ControllerBase.User`
is the `ClaimsPrincipal`, and `User.GetUserId()` in `Me()` must resolve to it.

- [ ] **Step 7: Run the tests to verify they pass**

Run: `dotnet test --filter "AuthEndpointTests|ClaimsPrincipalExtensionsTests"`
Expected: PASS (10 tests).

- [ ] **Step 8: Commit**

```bash
git add src/TeamChallengeHub.Api tests/TeamChallengeHub.Api.Tests
git commit -m "feat: add signup, signin, signout, and me endpoints"
```

---

### Task 4: Replace `X-User-Id` with `[Authorize]` on challenges

Deletes the `RequireUserIdAttribute` filter entirely (no fallback) and takes
the acting user from the session instead.

**Files:**
- Delete: `src/TeamChallengeHub.Api/Filters/RequireUserIdAttribute.cs`
- Modify: `src/TeamChallengeHub.Api/Controllers/ChallengesController.cs`
- Modify: `tests/TeamChallengeHub.Api.Tests/Integration/ChallengesEndpointTests.cs`

**Interfaces:**
- Consumes: `ClaimsPrincipal.GetUserId()` (Task 3), the cookie scheme (Task 2),
  `AuthTestClient` (Task 3).
- Produces: every route under `/api/challenges` requires a session. Reads
  included — the spec's Auth Mechanics section says "`[Authorize]` on all
  challenge/option controllers", and the frontend guards every route anyway,
  so the attribute goes on the controller rather than per-action.

- [ ] **Step 1: Rewrite the affected integration tests**

In `tests/TeamChallengeHub.Api.Tests/Integration/ChallengesEndpointTests.cs`,
replace the first two tests (`PostChallenge_without_user_header_returns_400`
and `PostChallenge_with_unknown_user_header_returns_400`) with:

```csharp
    [Fact]
    public async Task PostChallenge_without_a_session_returns_401()
    {
        var anonymous = _factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetChallenges_without_a_session_returns_401()
    {
        var anonymous = _factory.CreateClient();

        var response = await anonymous.GetAsync("/api/challenges");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreatedChallenge_is_owned_by_the_signed_in_user()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);

        var response = await client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Owned by session", "Notes."));
        response.EnsureSuccessStatusCode();
        var created = await response.Content.ReadFromJsonAsync<ChallengeDto>();

        // jordan.patel is seeded user id 2.
        Assert.Equal(2, created!.SubmittedByUserId);
    }
```

Then, in **every remaining test in the file**, replace the two-line header
setup:

```csharp
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");
```

with:

```csharp
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);
```

`AuthTestClient.SignInAsync` is idempotent from the caller's side — calling it
in several tests that share `_client` just re-issues the cookie. Tests that
must be unauthenticated create their own client via `_factory.CreateClient()`,
as the first two tests above do.

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter ChallengesEndpointTests`
Expected: FAIL — `PostChallenge_without_a_session_returns_401` gets 400 (the
old filter still rejects the missing header) and the signed-in tests get 400
too, since the controller still demands `X-User-Id`.

- [ ] **Step 3: Authorize the challenges controller**

In `src/TeamChallengeHub.Api/Controllers/ChallengesController.cs`:

Replace the using of the filters namespace:

```csharp
using TeamChallengeHub.Api.Filters;
```

with:

```csharp
using Microsoft.AspNetCore.Authorization;
using TeamChallengeHub.Api.Extensions;
```

Add `[Authorize]` to the class and delete every `[RequireUserId]` attribute
(there are seven, on `Create`, `Update`, `AddOption`, `SelectOption`,
`UpdateStatus`, `Delete`, `DeleteOption`):

```csharp
[ApiController]
[Authorize]
[Route("api/challenges")]
public class ChallengesController : ControllerBase
```

In `Create`, replace the `HttpContext.Items` lookup:

```csharp
        var userId = (int)HttpContext.Items["UserId"]!;
```

with:

```csharp
        var userId = User.GetUserId();
```

- [ ] **Step 4: Delete the filter**

```bash
git rm src/TeamChallengeHub.Api/Filters/RequireUserIdAttribute.cs
```

The `Filters/` directory is now empty and can go with it.

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test`
Expected: PASS — full suite, including the rewritten
`ChallengesEndpointTests`. If a test still fails with 400, it kept an
`X-User-Id` header line; search the file for `X-User-Id` and remove the
remaining occurrences.

- [ ] **Step 6: Commit**

```bash
git add -A src/TeamChallengeHub.Api tests/TeamChallengeHub.Api.Tests
git commit -m "feat: authorize challenge endpoints via the session cookie"
```

---

### Task 5: Admin-only user management

**Files:**
- Modify: `src/TeamChallengeHub.Api/DTOs/UserDto.cs`
- Modify: `src/TeamChallengeHub.Api/Controllers/UsersController.cs`
- Modify: `tests/TeamChallengeHub.Api.Tests/Integration/UsersEndpointTests.cs`

**Interfaces:**
- Consumes: `UserRole` (Task 1), the cookie scheme (Task 2), `AuthTestClient`
  (Task 3).
- Produces: `record UserDto(int Id, string Name, string Username, string Role)`
  — the shape `GET /api/users` and `PUT /api/users/{id}/role` return. The
  frontend's `User` model mirrors it.
- Produces: `record UpdateRoleRequest([Required] string Role)`.
- Produces: `GET /api/users` (admin, 200), `DELETE /api/users/{id}` (admin,
  204 / 404 / 409 when the user owns challenges), `PUT /api/users/{id}/role`
  (admin, 200 / 400 on an unknown role / 404).

- [ ] **Step 1: Write the failing integration tests**

Replace `tests/TeamChallengeHub.Api.Tests/Integration/UsersEndpointTests.cs`:

```csharp
using System.Net;
using System.Net.Http.Json;
using TeamChallengeHub.Api.DTOs;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Integration;

public class UsersEndpointTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public UsersEndpointTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task GetUsers_without_a_session_returns_401()
    {
        var response = await _factory.CreateClient().GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetUsers_as_a_collaborator_returns_403()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetUsers_as_an_admin_returns_users_with_roles()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        var users = await client.GetFromJsonAsync<List<UserDto>>("/api/users");

        Assert.NotNull(users);
        Assert.Contains(users!, u => u.Username == AuthTestClient.AdminUsername && u.Role == "Admin");
        Assert.Contains(users!, u => u.Username == AuthTestClient.CollaboratorUsername && u.Role == "Collaborator");
    }

    [Fact]
    public async Task DeleteUser_who_owns_challenges_returns_409()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        // The admin (seeded id 1) now owns a challenge.
        var create = await client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Admin owned", "Notes."));
        create.EnsureSuccessStatusCode();

        var response = await client.DeleteAsync("/api/users/1");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task DeleteUser_without_challenges_returns_204()
    {
        var client = _factory.CreateClient();
        var signUp = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("delete.me", "SuperSecret1"));
        signUp.EnsureSuccessStatusCode();
        var created = await signUp.Content.ReadFromJsonAsync<AuthUserDto>();

        // Signing in as the admin replaces the fresh account's session cookie.
        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        var response = await client.DeleteAsync($"/api/users/{created!.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task DeleteUser_that_does_not_exist_returns_404()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        var response = await client.DeleteAsync("/api/users/9999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UpdateRole_promotes_a_collaborator_to_admin()
    {
        var client = _factory.CreateClient();
        var signUp = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("promote.me", "SuperSecret1"));
        signUp.EnsureSuccessStatusCode();
        var created = await signUp.Content.ReadFromJsonAsync<AuthUserDto>();

        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        var response = await client.PutAsJsonAsync($"/api/users/{created!.Id}/role",
            new UpdateRoleRequest("Admin"));
        response.EnsureSuccessStatusCode();
        var updated = await response.Content.ReadFromJsonAsync<UserDto>();

        Assert.Equal("Admin", updated!.Role);
    }

    [Fact]
    public async Task UpdateRole_with_an_unknown_role_returns_400()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        var response = await client.PutAsJsonAsync("/api/users/2/role",
            new UpdateRoleRequest("Overlord"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpdateRole_as_a_collaborator_returns_403()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);

        var response = await client.PutAsJsonAsync("/api/users/2/role",
            new UpdateRoleRequest("Admin"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter UsersEndpointTests`
Expected: FAIL — build error: `UpdateRoleRequest` does not exist, and
`UserDto` has no `Username`/`Role`.

- [ ] **Step 3: Extend the user DTOs**

Replace `src/TeamChallengeHub.Api/DTOs/UserDto.cs`:

```csharp
using System.ComponentModel.DataAnnotations;

namespace TeamChallengeHub.Api.DTOs;

public record UserDto(int Id, string Name, string Username, string Role);

public record UpdateRoleRequest(
    [Required] string Role
);
```

- [ ] **Step 4: Implement the admin endpoints**

Replace `src/TeamChallengeHub.Api/Controllers/UsersController.cs`:

```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Data.Entities;
using TeamChallengeHub.Api.DTOs;

namespace TeamChallengeHub.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/users")]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;

    public UsersController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<List<UserDto>>> GetUsers()
    {
        var users = await _db.Users
            .Select(u => new UserDto(u.Id, u.Name, u.Username, u.Role.ToString()))
            .ToListAsync();

        return Ok(users);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteUser(int id)
    {
        var account = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (account is null) return NotFound();

        // No cascade and no reassignment endpoint in this scope: the admin has
        // to get the challenges removed first.
        if (await _db.Challenges.AnyAsync(c => c.SubmittedByUserId == id))
            return Conflict(new { error = "That user still owns challenges. Remove those first." });

        _db.Users.Remove(account);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPut("{id}/role")]
    public async Task<ActionResult<UserDto>> UpdateRole(int id, UpdateRoleRequest request)
    {
        if (!Enum.TryParse<UserRole>(request.Role, out var role) || !Enum.IsDefined(role))
            return BadRequest(new { error = $"Unknown role: {request.Role}" });

        var account = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (account is null) return NotFound();

        // Self-demotion is allowed on purpose (small trusted team) — see the
        // spec's Role Rules section.
        account.Role = role;
        await _db.SaveChangesAsync();

        return Ok(new UserDto(account.Id, account.Name, account.Username, account.Role.ToString()));
    }
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test`
Expected: PASS — full suite.

- [ ] **Step 6: Commit**

```bash
git add src/TeamChallengeHub.Api tests/TeamChallengeHub.Api.Tests
git commit -m "feat: add admin-only user management endpoints"
```

---

### Task 6: Document the new auth model

**Files:**
- Modify: `README.md`

**Interfaces:**
- Consumes: everything above. No code changes.

- [ ] **Step 1: Update the README**

In `README.md`, find the section describing identity (the `X-User-Id` header)
and replace it with:

```markdown
## Authentication

Cookie-based sessions. `POST /api/auth/signup` and `POST /api/auth/signin`
issue an HttpOnly signed session cookie (`tch_session`); `POST
/api/auth/signout` clears it and `GET /api/auth/me` returns the current
session's user. The `X-User-Id` header is gone — every `/api/challenges` route
requires a session, and identity comes from the session's claims.

Two roles: `Collaborator` (default for new sign-ups) and `Admin`. Only the
`/api/users` endpoints (list, delete, change role) are role-gated.

The five seeded demo users have usernames `alex.kim`, `jordan.patel`,
`sam.rivera`, `taylor.nguyen`, `morgan.chen` and the default password
`ChangeMe123!` (`alex.kim` is the admin). Rotate these before exposing the app
beyond a local demo.

Known gaps, accepted at demo scale: no password reset, no email verification,
no MFA, and no rate limiting or lockout on repeated failed sign-ins.
```

Also grep the README for any remaining `X-User-Id` mention and remove it:
Run: `grep -rn "X-User-Id" README.md docs/`
Fix any hit outside `docs/specs/` (the specs are historical records — leave
them alone).

- [ ] **Step 2: Verify the whole suite once more**

Run: `dotnet test`
Expected: PASS.

- [ ] **Step 3: Commit**

```bash
git add README.md
git commit -m "docs: describe cookie auth and roles"
```

---

## Deferred / accepted gaps

Carried over from the spec, deliberately not built here: no rate limiting or
lockout on failed sign-ins, no password reset, no email verification, no MFA,
no multi-session management, no guard against an admin demoting themselves,
and no cascade or reassignment when deleting a user who owns challenges (409
instead).
