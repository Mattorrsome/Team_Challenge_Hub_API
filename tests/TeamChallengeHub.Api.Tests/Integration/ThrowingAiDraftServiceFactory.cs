using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using TeamChallengeHub.Api.Services;

namespace TeamChallengeHub.Api.Tests.Integration;

/// <summary>
/// Same wiring as CustomWebApplicationFactory, but IAiDraftService always
/// fails. Covers the controller's 503 translation without a network call.
/// </summary>
public class ThrowingAiDraftServiceFactory : SqliteWebApplicationFactory
{
    public const string FailureMessage = "AI drafting is unavailable right now. Please try again.";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureServices(services =>
        {
            var draftDescriptor = services.SingleOrDefault(d => d.ServiceType == typeof(IAiDraftService));
            if (draftDescriptor is not null) services.Remove(draftDescriptor);
            services.AddScoped<IAiDraftService, ThrowingAiDraftService>();
        });
    }

    private sealed class ThrowingAiDraftService : IAiDraftService
    {
        public Task<string> DraftProblemStatementAsync(string rawNotes) =>
            throw new AiDraftUnavailableException(FailureMessage);

        public Task<IReadOnlyList<string>> DraftSolutionOptionsAsync(string problemStatement) =>
            throw new AiDraftUnavailableException(FailureMessage);
    }
}
