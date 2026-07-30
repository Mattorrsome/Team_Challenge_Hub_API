using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Data.Entities;
using TeamChallengeHub.Api.DTOs;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Integration;

public class ChallengesEndpointTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public ChallengesEndpointTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task PostChallenge_without_user_header_returns_400()
    {
        var response = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostChallenge_with_unknown_user_header_returns_400()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "999");

        var response = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_then_update_persists_problem_statement_and_transitions_status()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long. This blocks hotfixes."));
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("Submitted", created!.Status);

        var updateResponse = await _client.PutAsJsonAsync($"/api/challenges/{created.Id}",
            new UpdateChallengeRequest("Slow deploys", "Problem: Deploys take too long.\nImpact: Blocks hotfixes.\nContext: Not specified."));
        updateResponse.EnsureSuccessStatusCode();
        var updated = await updateResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        Assert.Equal("ProblemStatementDrafted", updated!.Status);
        Assert.Contains("Deploys take too long", updated.ProblemStatement);
    }

    [Fact]
    public async Task Update_returns_persisted_options_instead_of_empty_list()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Options bug", "Some notes."));
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Options.Add(new SolutionOption { ChallengeId = created!.Id, Text = "Option A", CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        var updateResponse = await _client.PutAsJsonAsync($"/api/challenges/{created!.Id}",
            new UpdateChallengeRequest("Options bug", null));
        updateResponse.EnsureSuccessStatusCode();
        var updated = await updateResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var option = Assert.Single(updated!.Options);
        Assert.Equal("Option A", option.Text);
    }
}
