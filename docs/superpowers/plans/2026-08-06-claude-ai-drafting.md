# Claude API Drafting Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the template `MockAiDraftService` with a real Claude API implementation behind a configuration switch, keeping the mock as the default and as the test implementation.

**Architecture:** `IAiDraftService` is already the seam — `ChallengesController` cannot tell which implementation it holds. A config value (`AiDrafting:Provider`) picks `MockAiDraftService` (default) or the new `ClaudeAiDraftService`, which calls the Anthropic SDK twice: plain text for the problem statement, structured JSON output for the solution options. Provider failures become `AiDraftUnavailableException`, which the two controller actions translate to `503 { error }`.

**Tech Stack:** ASP.NET Core 8, EF Core 8 (SQLite), xUnit, `WebApplicationFactory<Program>`, the `Anthropic` .NET SDK.

**Spec:** `docs/specs/2026-08-06-claude-ai-drafting-design.md`
**Companion frontend plan:** `../../../Team_Challenge_Hub_Angular/docs/superpowers/plans/2026-08-06-ai-draft-error-messaging.md` — implement this plan first; the API ships independently.

## Global Constraints

- Target framework is `net8.0`. Do not upgrade it.
- The API key must never appear in a tracked file. `appsettings.json` and `appsettings.Development.json` are both tracked.
- `AiDrafting:Provider` stays `"mock"` in tracked config. A fresh clone must behave exactly as it does today.
- Provider values are `mock` and `claude`. Default model is `claude-opus-5`.
- `MaxTokens`: 8192 for the problem statement, 4096 for the options. Both are above what the text needs because `MaxTokens` caps thinking plus response text on Claude Opus 5, and adaptive thinking (no `Thinking` parameter is passed) draws from that same budget before any response text is written.
- `Effort.Low` on both calls. Do **not** pass a `Thinking` parameter — adaptive is the Claude Opus 5 default.
- Client `Timeout = TimeSpan.FromSeconds(30)`, `MaxRetries = 1`.
- Input cap is 4000 characters, applied both as DTO validation and as defensive truncation in the service.
- No EF migration. DTO-level validation only; entity columns are unchanged.
- Prompts live in code as constants, never in configuration.
- Never log `RawNotes` or `ProblemStatement` — both are business-sensitive per the parent spec.
- `MockAiDraftService`, `IAiDraftService`, and all existing tests keep working unchanged.
- Run all commands from the repo root (`Team_Challenge_Hub_API/`).

---

### Task 1: Configuration plumbing and provider branch

Adds the options class, the SDK package, and the `Program.cs` branch — with `mock` still selected, so behaviour is unchanged. Also pins the integration test factory to `mock` so no later task can accidentally introduce live calls.

**Files:**
- Create: `src/TeamChallengeHub.Api/Services/AiDraftingOptions.cs`
- Create: `tests/TeamChallengeHub.Api.Tests/Unit/AiDraftingOptionsTests.cs`
- Modify: `src/TeamChallengeHub.Api/TeamChallengeHub.Api.csproj`
- Modify: `src/TeamChallengeHub.Api/Program.cs:17`
- Modify: `src/TeamChallengeHub.Api/appsettings.json`
- Modify: `tests/TeamChallengeHub.Api.Tests/Integration/CustomWebApplicationFactory.cs:17`

**Interfaces:**
- Consumes: nothing.
- Produces: `AiDraftingProvider` enum (`Mock`, `Claude`); `AiDraftingOptions` with `AiDraftingProvider Provider`, `string? ApiKey`, `string Model`. `AnthropicClient` is registered as a singleton and `IOptions<AiDraftingOptions>` is available for injection when `Provider == Claude`.

- [ ] **Step 1: Write the failing test**

Create `tests/TeamChallengeHub.Api.Tests/Unit/AiDraftingOptionsTests.cs`:

```csharp
using Microsoft.Extensions.Configuration;
using TeamChallengeHub.Api.Services;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class AiDraftingOptionsTests
{
    [Fact]
    public void Defaults_to_the_mock_provider_and_opus_5()
    {
        var options = new AiDraftingOptions();

        Assert.Equal(AiDraftingProvider.Mock, options.Provider);
        Assert.Equal("claude-opus-5", options.Model);
        Assert.Null(options.ApiKey);
    }

    [Fact]
    public void Binds_provider_from_configuration_case_insensitively()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiDrafting:Provider"] = "claude",
                ["AiDrafting:ApiKey"] = "sk-test",
            })
            .Build();

        var options = config.GetSection("AiDrafting").Get<AiDraftingOptions>()!;

        Assert.Equal(AiDraftingProvider.Claude, options.Provider);
        Assert.Equal("sk-test", options.ApiKey);
        // Not present in configuration, so the property default survives binding.
        Assert.Equal("claude-opus-5", options.Model);
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test --filter FullyQualifiedName~AiDraftingOptionsTests`
Expected: FAIL — compile error, `AiDraftingOptions` and `AiDraftingProvider` do not exist.

- [ ] **Step 3: Create the options class**

Create `src/TeamChallengeHub.Api/Services/AiDraftingOptions.cs`:

```csharp
namespace TeamChallengeHub.Api.Services;

public enum AiDraftingProvider
{
    Mock,
    Claude,
}

/// <summary>
/// Bound from the "AiDrafting" configuration section. The API key is expected
/// from user-secrets (local) or the AiDrafting__ApiKey environment variable
/// (deployed) — never from a tracked appsettings file.
/// </summary>
public class AiDraftingOptions
{
    public AiDraftingProvider Provider { get; set; } = AiDraftingProvider.Mock;

    public string? ApiKey { get; set; }

    public string Model { get; set; } = "claude-opus-5";
}
```

- [ ] **Step 4: Run the test to verify it passes**

Run: `dotnet test --filter FullyQualifiedName~AiDraftingOptionsTests`
Expected: PASS, 2 tests.

- [ ] **Step 5: Add the SDK package**

Run: `dotnet add src/TeamChallengeHub.Api/TeamChallengeHub.Api.csproj package Anthropic`

Do not hand-write a version — use whatever `dotnet add package` resolves. Confirm a `<PackageReference Include="Anthropic" Version="..." />` line appeared in `src/TeamChallengeHub.Api/TeamChallengeHub.Api.csproj`.

- [ ] **Step 6: Add the provider branch to Program.cs**

In `src/TeamChallengeHub.Api/Program.cs`, add to the using block at the top:

```csharp
using Anthropic;
using TeamChallengeHub.Api.Services;
```

(`TeamChallengeHub.Api.Services` is already imported — do not duplicate it.)

Replace line 17 (`builder.Services.AddScoped<IAiDraftService, MockAiDraftService>();`) with:

```csharp
builder.Services.Configure<AiDraftingOptions>(builder.Configuration.GetSection("AiDrafting"));
var aiOptions = builder.Configuration.GetSection("AiDrafting").Get<AiDraftingOptions>() ?? new();

if (aiOptions.Provider == AiDraftingProvider.Claude)
{
    // Fail at startup rather than on the first user click.
    if (string.IsNullOrWhiteSpace(aiOptions.ApiKey))
        throw new InvalidOperationException(
            "AiDrafting:Provider is 'claude' but AiDrafting:ApiKey is not set. " +
            "Use 'dotnet user-secrets set AiDrafting:ApiKey <key>' locally.");

    // Singleton: the client owns an HttpClient. The SDK's default timeout is
    // 10 minutes, which is unusable behind a UI click; with one retry the
    // worst case is ~60s instead of ~30 minutes.
    builder.Services.AddSingleton(new AnthropicClient
    {
        ApiKey = aiOptions.ApiKey,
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

`ClaudeAiDraftService` does not exist yet — this will not compile until Task 2. That is expected; Step 8 below only runs the options tests. If you prefer a compiling tree at every step, temporarily register `MockAiDraftService` in the `Claude` branch and switch it in Task 2 Step 6.

If the compiler rejects `Timeout` or `MaxRetries` as property names, find the real ones instead of guessing:
`strings ~/.nuget/packages/anthropic/*/lib/*/Anthropic.dll | grep -iE "timeout|retr"` (on Windows, use Git Bash or `Select-String` over the same path). Do not remove the settings — the 10-minute default is a real problem.

- [ ] **Step 7: Add the config section and pin the test factory**

In `src/TeamChallengeHub.Api/appsettings.json`, add a top-level `AiDrafting` section (no key — this file is tracked):

```json
  "AiDrafting": {
    "Provider": "mock",
    "Model": "claude-opus-5"
  }
```

In `tests/TeamChallengeHub.Api.Tests/Integration/CustomWebApplicationFactory.cs`, add one line directly after `builder.UseEnvironment("Testing");` (line 17):

```csharp
        // Never construct a real AnthropicClient under test: no key on CI, no
        // network call, deterministic draft output.
        builder.UseSetting("AiDrafting:Provider", "mock");
```

- [ ] **Step 8: Run the options tests**

Run: `dotnet test --filter FullyQualifiedName~AiDraftingOptionsTests`
Expected: PASS. (The full suite will not build until Task 2 adds `ClaudeAiDraftService`.)

- [ ] **Step 9: Commit**

```bash
git add src/TeamChallengeHub.Api/Services/AiDraftingOptions.cs \
        tests/TeamChallengeHub.Api.Tests/Unit/AiDraftingOptionsTests.cs \
        src/TeamChallengeHub.Api/TeamChallengeHub.Api.csproj \
        src/TeamChallengeHub.Api/Program.cs \
        src/TeamChallengeHub.Api/appsettings.json \
        tests/TeamChallengeHub.Api.Tests/Integration/CustomWebApplicationFactory.cs
git commit -m "feat: add AI drafting provider configuration

Adds AiDraftingOptions plus the Program.cs branch that selects the mock or
the Claude provider. Mock stays the default, and the integration test
factory now pins the provider explicitly so tests never construct a real
client."
```

---

### Task 2: ClaudeAiDraftService

**Files:**
- Create: `src/TeamChallengeHub.Api/Services/AiDraftUnavailableException.cs`
- Create: `src/TeamChallengeHub.Api/Services/ClaudeAiDraftService.cs`
- Create: `tests/TeamChallengeHub.Api.Tests/Unit/ClaudeAiDraftServiceTests.cs`
- Modify: `src/TeamChallengeHub.Api/TeamChallengeHub.Api.csproj`

**Interfaces:**
- Consumes: `AiDraftingOptions`, `AiDraftingProvider` (Task 1).
- Produces: `AiDraftUnavailableException(string message)` and `AiDraftUnavailableException(string message, Exception inner)`; `ClaudeAiDraftService : IAiDraftService` with constructor `(AnthropicClient client, IOptions<AiDraftingOptions> options, ILogger<ClaudeAiDraftService> logger)`; `internal static IReadOnlyList<string> ClaudeAiDraftService.ParseOptions(string json)`; `internal static string ClaudeAiDraftService.Truncate(string text)`.

- [ ] **Step 1: Write the failing tests**

Create `tests/TeamChallengeHub.Api.Tests/Unit/ClaudeAiDraftServiceTests.cs`:

```csharp
using TeamChallengeHub.Api.Services;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

/// <summary>
/// Covers the two pure helpers. The HTTP path is SDK code and is verified
/// manually — see the spec's "Manual verification" section.
/// </summary>
public class ClaudeAiDraftServiceTests
{
    [Fact]
    public void ParseOptions_returns_the_options_in_order()
    {
        var result = ClaudeAiDraftService.ParseOptions(
            """{"options":["Automate the gates.","Split the pipeline."]}""");

        Assert.Equal(new[] { "Automate the gates.", "Split the pipeline." }, result);
    }

    [Fact]
    public void ParseOptions_keeps_at_most_three_options()
    {
        var result = ClaudeAiDraftService.ParseOptions(
            """{"options":["One","Two","Three","Four"]}""");

        Assert.Equal(new[] { "One", "Two", "Three" }, result);
    }

    [Fact]
    public void ParseOptions_throws_when_the_options_array_is_empty()
    {
        var ex = Assert.Throws<AiDraftUnavailableException>(
            () => ClaudeAiDraftService.ParseOptions("""{"options":[]}"""));

        Assert.Contains("no solution options", ex.Message);
    }

    [Fact]
    public void ParseOptions_throws_on_malformed_json()
    {
        var ex = Assert.Throws<AiDraftUnavailableException>(
            () => ClaudeAiDraftService.ParseOptions("not json at all"));

        Assert.Contains("unexpected response", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Truncate_leaves_short_text_untouched()
    {
        Assert.Equal("Deploys are slow.", ClaudeAiDraftService.Truncate("Deploys are slow."));
    }

    [Fact]
    public void Truncate_caps_long_text_at_the_limit()
    {
        var result = ClaudeAiDraftService.Truncate(new string('x', 5000));

        Assert.Equal(4000, result.Length);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter FullyQualifiedName~ClaudeAiDraftServiceTests`
Expected: FAIL — compile error, `ClaudeAiDraftService` and `AiDraftUnavailableException` do not exist.

- [ ] **Step 3: Create the exception**

Create `src/TeamChallengeHub.Api/Services/AiDraftUnavailableException.cs`:

```csharp
namespace TeamChallengeHub.Api.Services;

/// <summary>
/// The AI provider could not produce a draft. The message is user-facing: the
/// controller returns it as the body of a 503, and the frontend shows it inline
/// next to the draft button.
/// </summary>
public class AiDraftUnavailableException : Exception
{
    public AiDraftUnavailableException(string message) : base(message) { }

    public AiDraftUnavailableException(string message, Exception innerException)
        : base(message, innerException) { }
}
```

- [ ] **Step 4: Create the service**

Create `src/TeamChallengeHub.Api/Services/ClaudeAiDraftService.cs`:

```csharp
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using Microsoft.Extensions.Options;

namespace TeamChallengeHub.Api.Services;

public class ClaudeAiDraftService : IAiDraftService
{
    /// <summary>
    /// Prompt input cap. Also enforced as DTO validation on new input; this is
    /// the backstop for rows created before that validation existed.
    /// </summary>
    private const int MaxPromptCharacters = 4000;

    private const string ProblemStatementSystemPrompt =
        "You turn rough delivery-challenge notes into a concise problem statement " +
        "for a team review. Output exactly three labelled sections: 'Problem:', " +
        "'Impact:', 'Context:' — one short paragraph each. Use only information " +
        "present in the notes; if the notes don't cover impact or context, write " +
        "'Not specified'. Output the statement only: no preamble, no markdown.";

    private const string SolutionOptionsSystemPrompt =
        "You propose distinct solution options for a delivery challenge. Return " +
        "2-3 options. Each is one self-contained paragraph naming the approach and " +
        "its main trade-off. Options must be materially different from one another, " +
        "not rewordings. Base them only on the problem statement.";

    private const string UnavailableMessage =
        "AI drafting is unavailable right now. Please try again.";

    private const string UnexpectedResponseMessage =
        "The AI returned an unexpected response. Please try again.";

    private const string RefusedMessage =
        "The AI declined to draft this content. Try rewording the notes.";

    private readonly AnthropicClient _client;
    private readonly AiDraftingOptions _options;
    private readonly ILogger<ClaudeAiDraftService> _logger;

    public ClaudeAiDraftService(
        AnthropicClient client,
        IOptions<AiDraftingOptions> options,
        ILogger<ClaudeAiDraftService> logger)
    {
        _client = client;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<string> DraftProblemStatementAsync(string rawNotes)
    {
        var response = await SendAsync(
            operation: nameof(DraftProblemStatementAsync),
            systemPrompt: ProblemStatementSystemPrompt,
            userContent: Truncate(rawNotes),
            maxTokens: 8192,
            format: null);

        var text = ReadText(response);
        return text.Trim();
    }

    public async Task<IReadOnlyList<string>> DraftSolutionOptionsAsync(string problemStatement)
    {
        var response = await SendAsync(
            operation: nameof(DraftSolutionOptionsAsync),
            systemPrompt: SolutionOptionsSystemPrompt,
            userContent: Truncate(problemStatement),
            maxTokens: 4096,
            format: OptionsFormat());

        return ParseOptions(ReadText(response));
    }

    private async Task<Message> SendAsync(
        string operation,
        string systemPrompt,
        string userContent,
        long maxTokens,
        JsonOutputFormat? format)
    {
        var outputConfig = new OutputConfig { Effort = Effort.Low };
        if (format is not null) outputConfig.Format = format;

        try
        {
            // No Thinking parameter: adaptive is the Claude Opus 5 default.
            return await _client.Messages.Create(new MessageCreateParams
            {
                Model = _options.Model,
                MaxTokens = maxTokens,
                System = systemPrompt,
                OutputConfig = outputConfig,
                Messages = [new() { Role = Role.User, Content = userContent }],
            });
        }
        catch (AnthropicApiException ex)
        {
            // Never log prompt content — RawNotes/ProblemStatement are
            // business-sensitive per the design spec.
            _logger.LogError(ex, "Claude drafting call failed during {Operation}.", operation);
            throw new AiDraftUnavailableException(UnavailableMessage, ex);
        }
        catch (AnthropicIOException ex)
        {
            _logger.LogError(ex, "Claude drafting call failed during {Operation}.", operation);
            throw new AiDraftUnavailableException(UnavailableMessage, ex);
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "Claude drafting call timed out during {Operation}.", operation);
            throw new AiDraftUnavailableException(UnavailableMessage, ex);
        }
    }

    private string ReadText(Message response)
    {
        if (response.StopReason == "refusal")
        {
            _logger.LogWarning(
                "Claude declined a drafting request. Category: {Category}.",
                response.StopDetails?.Category);
            throw new AiDraftUnavailableException(RefusedMessage);
        }

        var text = string.Concat(response.Content
            .Select(block => block.Value)
            .OfType<TextBlock>()
            .Select(block => block.Text));

        if (string.IsNullOrWhiteSpace(text))
        {
            _logger.LogError(
                "Claude returned no text content. StopReason: {StopReason}.",
                response.StopReason);
            throw new AiDraftUnavailableException(UnexpectedResponseMessage);
        }

        return text;
    }

    /// <summary>
    /// Structured output: guarantees a { "options": [...] } payload so no prose
    /// parsing is needed. The 2-3 count lives in the prompt, not here —
    /// structured outputs ignore array constraints such as minItems.
    /// </summary>
    private static JsonOutputFormat OptionsFormat() => new()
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
    };

    private sealed record OptionsPayload(List<string> Options);

    internal static IReadOnlyList<string> ParseOptions(string json)
    {
        OptionsPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<OptionsPayload>(
                json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException ex)
        {
            throw new AiDraftUnavailableException(UnexpectedResponseMessage, ex);
        }

        if (payload?.Options is null || payload.Options.Count == 0)
            throw new AiDraftUnavailableException(
                "The AI returned no solution options. Please try again.");

        // Hold the documented 2-3 contract even if the model returns more.
        return payload.Options.Take(3).ToList();
    }

    internal static string Truncate(string text) =>
        text.Length <= MaxPromptCharacters ? text : text[..MaxPromptCharacters];
}
```

If the compiler rejects a type or member name here, do not invent an alternative — locate the real one with
`strings ~/.nuget/packages/anthropic/*/lib/*/Anthropic.dll | grep -i <term>`
and fix from the compiler error. Likely candidates for drift: the exception type names in `Anthropic.Exceptions`, and whether `System` accepts a bare string (it is a string-or-list union, so a plain string should convert implicitly).

- [ ] **Step 5: Expose internals to the test project**

In `src/TeamChallengeHub.Api/TeamChallengeHub.Api.csproj`, add inside the existing `<ItemGroup>` that holds the `PackageReference` entries:

```xml
    <InternalsVisibleTo Include="TeamChallengeHub.Api.Tests" />
```

This keeps `ParseOptions` and `Truncate` off the public surface while remaining unit-testable.

- [ ] **Step 6: Point the Claude branch at the real service**

If you used the temporary `MockAiDraftService` registration in Task 1 Step 6, change the `Claude` branch back to:

```csharp
    builder.Services.AddScoped<IAiDraftService, ClaudeAiDraftService>();
```

- [ ] **Step 7: Run the full suite**

Run: `dotnet test`
Expected: PASS — the 6 new `ClaudeAiDraftServiceTests`, the 2 from Task 1, and every pre-existing test. No network access occurs: the factory pins `Provider=mock`.

- [ ] **Step 8: Commit**

```bash
git add src/TeamChallengeHub.Api/Services/AiDraftUnavailableException.cs \
        src/TeamChallengeHub.Api/Services/ClaudeAiDraftService.cs \
        src/TeamChallengeHub.Api/TeamChallengeHub.Api.csproj \
        src/TeamChallengeHub.Api/Program.cs \
        tests/TeamChallengeHub.Api.Tests/Unit/ClaudeAiDraftServiceTests.cs
git commit -m "feat: add ClaudeAiDraftService

Real Claude API implementation of IAiDraftService: plain text for the
problem statement, structured JSON output for the solution options. Provider
failures, refusals, and empty responses become AiDraftUnavailableException.
Unit tests cover the two pure helpers; the HTTP path is verified manually."
```

---

### Task 3: 503 contract on the draft endpoints

**Files:**
- Modify: `src/TeamChallengeHub.Api/Controllers/ChallengesController.cs:56-75`
- Create: `tests/TeamChallengeHub.Api.Tests/Integration/ThrowingAiDraftServiceFactory.cs`
- Create: `tests/TeamChallengeHub.Api.Tests/Integration/DraftFailureEndpointTests.cs`

**Interfaces:**
- Consumes: `AiDraftUnavailableException` (Task 2).
- Produces: both draft endpoints answer `503` with body `{ "error": "<message>" }` when drafting fails. `ThrowingAiDraftServiceFactory` is a `WebApplicationFactory<Program>` whose `IAiDraftService` always throws.

- [ ] **Step 1: Write the failing tests**

Create `tests/TeamChallengeHub.Api.Tests/Integration/ThrowingAiDraftServiceFactory.cs`:

```csharp
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Services;

namespace TeamChallengeHub.Api.Tests.Integration;

/// <summary>
/// Same wiring as CustomWebApplicationFactory, but IAiDraftService always
/// fails. Covers the controller's 503 translation without a network call.
/// </summary>
public class ThrowingAiDraftServiceFactory : WebApplicationFactory<Program>
{
    public const string FailureMessage = "AI drafting is unavailable right now. Please try again.";

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"tch-test-{Guid.NewGuid()}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("AiDrafting:Provider", "mock");

        builder.ConfigureServices(services =>
        {
            var dbDescriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
            if (dbDescriptor is not null) services.Remove(dbDescriptor);

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite($"Data Source={_dbPath}"));

            var draftDescriptor = services.SingleOrDefault(d => d.ServiceType == typeof(IAiDraftService));
            if (draftDescriptor is not null) services.Remove(draftDescriptor);
            services.AddScoped<IAiDraftService, ThrowingAiDraftService>();

            using var scope = services.BuildServiceProvider().CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.Migrate();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    private sealed class ThrowingAiDraftService : IAiDraftService
    {
        public Task<string> DraftProblemStatementAsync(string rawNotes) =>
            throw new AiDraftUnavailableException(FailureMessage);

        public Task<IReadOnlyList<string>> DraftSolutionOptionsAsync(string problemStatement) =>
            throw new AiDraftUnavailableException(FailureMessage);
    }
}
```

Create `tests/TeamChallengeHub.Api.Tests/Integration/DraftFailureEndpointTests.cs`:

```csharp
using System.Net;
using System.Net.Http.Json;
using TeamChallengeHub.Api.DTOs;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Integration;

public class DraftFailureEndpointTests : IClassFixture<ThrowingAiDraftServiceFactory>
{
    private readonly ThrowingAiDraftServiceFactory _factory;

    public DraftFailureEndpointTests(ThrowingAiDraftServiceFactory factory) => _factory = factory;

    [Fact]
    public async Task Draft_problem_statement_returns_503_with_the_message()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);
        var challenge = await CreateChallengeAsync(client);

        var response = await client.PostAsync(
            $"/api/challenges/{challenge.Id}/draft-problem-statement", null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>();
        Assert.Equal(ThrowingAiDraftServiceFactory.FailureMessage, body!.Error);
    }

    [Fact]
    public async Task Draft_solution_options_returns_503_with_the_message()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);
        var challenge = await CreateChallengeAsync(client);

        // The endpoint 400s without an accepted problem statement, so set one first.
        var update = await client.PutAsJsonAsync($"/api/challenges/{challenge.Id}",
            new UpdateChallengeRequest("Improve deploys", "Problem: deploys are slow."));
        update.EnsureSuccessStatusCode();

        var response = await client.PostAsync(
            $"/api/challenges/{challenge.Id}/draft-solution-options", null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>();
        Assert.Equal(ThrowingAiDraftServiceFactory.FailureMessage, body!.Error);
    }

    private static async Task<ChallengeDto> CreateChallengeAsync(HttpClient client)
    {
        var created = await client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Improve deploys", "Deploys take 45 minutes."));
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<ChallengeDto>())!;
    }

    private sealed record ErrorBody(string Error);
}
```

The sign-in helper, the seeded username constants, and the request/response DTO
types are the ones the existing integration tests already use
(`AuthTestClient.SignInAsync`, `CreateChallengeRequest`, `UpdateChallengeRequest`,
`ChallengeDto`) — every draft endpoint is `[Authorize]`, so an unauthenticated
request returns 401 and the test would fail for the wrong reason.

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter FullyQualifiedName~DraftFailureEndpointTests`
Expected: FAIL — the requests return 500 (unhandled `AiDraftUnavailableException`), not 503.

- [ ] **Step 3: Add the catch blocks**

In `src/TeamChallengeHub.Api/Controllers/ChallengesController.cs`, replace the body of `DraftProblemStatement` (lines 56-64) with:

```csharp
    [HttpPost("{id}/draft-problem-statement")]
    public async Task<ActionResult<DraftProblemStatementResponse>> DraftProblemStatement(int id)
    {
        var challenge = await _challengeService.GetByIdAsync(id);
        if (challenge is null) return NotFound();

        try
        {
            var draft = await _aiDraftService.DraftProblemStatementAsync(challenge.RawNotes);
            return Ok(new DraftProblemStatementResponse(draft));
        }
        catch (AiDraftUnavailableException ex)
        {
            // Nothing is persisted by this endpoint, so a failure costs the user
            // one click and leaves no partial state. The message is user-facing.
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }
```

And the body of `DraftSolutionOptions` (lines 66-75) with:

```csharp
    [HttpPost("{id}/draft-solution-options")]
    public async Task<ActionResult<DraftSolutionOptionsResponse>> DraftSolutionOptions(int id)
    {
        var challenge = await _challengeService.GetByIdAsync(id);
        if (challenge is null) return NotFound();
        if (challenge.ProblemStatement is null) return BadRequest(new { error = "Challenge has no accepted problem statement yet." });

        try
        {
            var options = await _aiDraftService.DraftSolutionOptionsAsync(challenge.ProblemStatement);
            return Ok(new DraftSolutionOptionsResponse(options));
        }
        catch (AiDraftUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }
```

`TeamChallengeHub.Api.Services` is already in the file's using block, so `AiDraftUnavailableException` resolves without a new import.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter FullyQualifiedName~DraftFailureEndpointTests`
Expected: PASS, 2 tests.

- [ ] **Step 5: Run the full suite**

Run: `dotnet test`
Expected: PASS. The existing `ChallengesEndpointTests` draft assertions still hit `MockAiDraftService` and are unaffected.

- [ ] **Step 6: Commit**

```bash
git add src/TeamChallengeHub.Api/Controllers/ChallengesController.cs \
        tests/TeamChallengeHub.Api.Tests/Integration/ThrowingAiDraftServiceFactory.cs \
        tests/TeamChallengeHub.Api.Tests/Integration/DraftFailureEndpointTests.cs
git commit -m "feat: return 503 with a message when AI drafting fails

Both draft endpoints translate AiDraftUnavailableException into a 503 with a
user-facing body. Covered end-to-end by a factory whose IAiDraftService
always throws."
```

---

### Task 4: Input length caps

**Files:**
- Modify: `src/TeamChallengeHub.Api/DTOs/ChallengeDtos.cs:7,12`
- Create: `tests/TeamChallengeHub.Api.Tests/Integration/ChallengeInputCapTests.cs`

**Interfaces:**
- Consumes: nothing from earlier tasks. (`ClaudeAiDraftService.Truncate` from Task 2 is the service-side half and is already tested there.)
- Produces: `POST /api/challenges` and `PUT /api/challenges/{id}` reject over-4000-character `rawNotes` / `problemStatement` with 400.

- [ ] **Step 1: Write the failing tests**

Create `tests/TeamChallengeHub.Api.Tests/Integration/ChallengeInputCapTests.cs`:

```csharp
using System.Net;
using System.Net.Http.Json;
using TeamChallengeHub.Api.DTOs;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Integration;

public class ChallengeInputCapTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public ChallengeInputCapTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Rejects_raw_notes_over_the_cap()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);

        var response = await client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Improve deploys", new string('x', 4001)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Accepts_raw_notes_at_the_cap()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);

        var response = await client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Improve deploys", new string('x', 4000)));

        // Asserting success rather than a specific 2xx: the existing tests use
        // EnsureSuccessStatusCode here, so the exact code isn't pinned anywhere.
        Assert.True(response.IsSuccessStatusCode);
    }

    [Fact]
    public async Task Rejects_a_problem_statement_over_the_cap()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);

        var created = await client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Improve deploys", "Deploys take 45 minutes."));
        created.EnsureSuccessStatusCode();
        var challenge = (await created.Content.ReadFromJsonAsync<ChallengeDto>())!;

        var response = await client.PutAsJsonAsync($"/api/challenges/{challenge.Id}",
            new UpdateChallengeRequest("Improve deploys", new string('x', 4001)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter FullyQualifiedName~ChallengeInputCapTests`
Expected: the two "rejects" tests FAIL (they return 201/200 — no cap exists yet); the "accepts" test passes already.

- [ ] **Step 3: Add the caps**

In `src/TeamChallengeHub.Api/DTOs/ChallengeDtos.cs`, add `MaxLength` to the two fields that feed prompts:

```csharp
    [Required, MaxLength(4000)] string RawNotes
```

```csharp
    [MaxLength(4000)] string? ProblemStatement
```

Keep every other attribute as-is. This is DTO validation only — **do not** touch the entity or add a migration; the existing `ModelState` handling turns a violation into a 400 with field errors, which the frontend already displays inline.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter FullyQualifiedName~ChallengeInputCapTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Run the full suite**

Run: `dotnet test`
Expected: PASS. If a pre-existing test posts notes longer than 4000 characters it will now fail — shorten the fixture, do not raise the cap.

- [ ] **Step 6: Commit**

```bash
git add src/TeamChallengeHub.Api/DTOs/ChallengeDtos.cs \
        tests/TeamChallengeHub.Api.Tests/Integration/ChallengeInputCapTests.cs
git commit -m "feat: cap the two fields that feed AI prompts at 4000 chars

Unbounded RawNotes and ProblemStatement are a cost vector behind a billed
API. DTO validation only, so no migration; ClaudeAiDraftService already
truncates defensively for rows created before this cap."
```

---

### Task 5: Documentation and manual verification

**Files:**
- Modify: `README.md`
- Modify: `docs/specs/2026-07-27-backend-design.md` (the "Note" under Problem Statement)

**Interfaces:**
- Consumes: everything from Tasks 1-4.
- Produces: no code. Documented enable/disable procedure, and a recorded manual verification result.

- [ ] **Step 1: Document the provider in the README**

Add a section to `README.md` immediately after the `### Test` block (line 40) and before `## Authentication`:

```markdown
## AI Drafting

The two draft endpoints run through `IAiDraftService`, selected by
configuration:

| `AiDrafting:Provider` | Implementation | Behaviour |
|---|---|---|
| `mock` (default) | `MockAiDraftService` | Deterministic template transform, no external calls |
| `claude` | `ClaudeAiDraftService` | Real Claude API calls (`claude-opus-5` by default) |

A fresh clone runs on `mock`, so no key is needed to build, test, or demo.

To use the real provider locally:

```bash
dotnet user-secrets set AiDrafting:Provider claude --project src/TeamChallengeHub.Api
dotnet user-secrets set AiDrafting:ApiKey <your-key> --project src/TeamChallengeHub.Api
```

Both settings go in user-secrets deliberately: no tracked file should say
`claude` or hold a key. In a deployment, use the `AiDrafting__Provider` and
`AiDrafting__ApiKey` environment variables or a key vault. Startup fails with
an actionable message if the provider is `claude` and no key is configured.

`RawNotes` and `ProblemStatement` are sent to Anthropic when the provider is
`claude`, and both are capped at 4000 characters. See the design spec's
Security & Privacy section — a data-handling review is due before enabling
this outside a local demo.
```

- [ ] **Step 2: Update the mocked-status note in the parent spec**

In `docs/specs/2026-07-27-backend-design.md`, replace the `**Note:**` paragraph under Problem Statement with:

```markdown
**Note:** AI-assisted drafting has two implementations behind
`IAiDraftService`, selected by `AiDrafting:Provider`: `MockAiDraftService`
(default — deterministic template transform, no external calls) and
`ClaudeAiDraftService` (real Claude API). See
[AI Drafting Service](#ai-drafting-service) and
`2026-08-06-claude-ai-drafting-design.md`.
```

- [ ] **Step 3: Commit the docs**

```bash
git add README.md docs/specs/2026-07-27-backend-design.md
git commit -m "docs: document the AI drafting provider switch"
```

- [ ] **Step 4: Run the manual verification**

This replaces the automated coverage the design deliberately skipped. Needs a real API key.

```bash
dotnet user-secrets set AiDrafting:Provider claude --project src/TeamChallengeHub.Api
dotnet user-secrets set AiDrafting:ApiKey <your-key> --project src/TeamChallengeHub.Api
dotnet run --project src/TeamChallengeHub.Api --launch-profile http
```

Then, signed in as a seeded user (see the README's Authentication section), create a challenge and call both endpoints. Check:

1. The problem statement contains all three labels — `Problem:`, `Impact:`, `Context:`.
2. The options response holds 2-3 entries that are materially different, not rewordings.
3. Timing is tolerable for a UI click. If a first options call is noticeably slow, that is the one-time schema compilation; the second call should be faster.

- [ ] **Step 5: Verify the two failure paths**

1. `dotnet user-secrets set AiDrafting:ApiKey sk-deliberately-invalid --project src/TeamChallengeHub.Api`, restart, call a draft endpoint. Expected: **503** with a JSON `error` message — not a 500, and not a hang longer than ~60 seconds.
2. `dotnet user-secrets remove AiDrafting:ApiKey --project src/TeamChallengeHub.Api`, restart. Expected: startup throws `InvalidOperationException` naming `AiDrafting:ApiKey`.
3. `dotnet user-secrets clear --project src/TeamChallengeHub.Api`, then `dotnet test`. Expected: all green on the mock path.

- [ ] **Step 6: Record the result**

Append a short "Verified" note to the design spec's Manual verification section — the date, the model used, and anything surprising (prompt wording that needed adjusting, timings). If the prompts needed changes to produce usable output, commit those prompt edits with the note.

```bash
git add docs/specs/2026-08-06-claude-ai-drafting-design.md
git commit -m "docs: record manual verification of the Claude drafting path"
```

---

## After This Plan

The frontend half is a separate plan in the Angular repo:
`../../../Team_Challenge_Hub_Angular/docs/superpowers/plans/2026-08-06-ai-draft-error-messaging.md`.
Until it lands, a draft failure shows the existing generic "Something went
wrong" snackbar instead of an inline message — worse messaging, not a broken
state.
