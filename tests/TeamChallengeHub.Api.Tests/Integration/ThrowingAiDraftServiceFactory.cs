using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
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
