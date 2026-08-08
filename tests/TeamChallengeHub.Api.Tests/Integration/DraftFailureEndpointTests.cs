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
