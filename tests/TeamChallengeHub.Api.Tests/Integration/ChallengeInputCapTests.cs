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
