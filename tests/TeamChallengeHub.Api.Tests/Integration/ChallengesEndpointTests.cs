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

    [Fact]
    public async Task DraftProblemStatement_returns_draft_without_persisting()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long. This blocks hotfixes."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var draftResponse = await _client.PostAsync($"/api/challenges/{created!.Id}/draft-problem-statement", null);
        draftResponse.EnsureSuccessStatusCode();
        var draft = await draftResponse.Content.ReadFromJsonAsync<DraftProblemStatementResponse>();

        Assert.Contains("Problem:", draft!.ProblemStatement);

        var refetched = await _client.GetFromJsonAsync<ChallengeDto>($"/api/challenges/{created.Id}");
        Assert.Null(refetched!.ProblemStatement);
        Assert.Equal("Submitted", refetched.Status);
    }

    [Fact]
    public async Task DraftSolutionOptions_returns_two_to_three_options()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var updateResponse = await _client.PutAsJsonAsync($"/api/challenges/{created!.Id}",
            new UpdateChallengeRequest("Slow deploys", "Problem: Slow deployments impact team productivity."));
        updateResponse.EnsureSuccessStatusCode();

        var draftResponse = await _client.PostAsync($"/api/challenges/{created.Id}/draft-solution-options", null);
        draftResponse.EnsureSuccessStatusCode();
        var draft = await draftResponse.Content.ReadFromJsonAsync<DraftSolutionOptionsResponse>();

        Assert.InRange(draft!.Options.Count, 2, 3);
    }

    [Fact]
    public async Task DraftSolutionOptions_without_problem_statement_returns_400()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var draftResponse = await _client.PostAsync($"/api/challenges/{created!.Id}/draft-solution-options", null);
        Assert.Equal(HttpStatusCode.BadRequest, draftResponse.StatusCode);
    }

    [Fact]
    public async Task Full_flow_add_option_select_it_then_transition_through_review()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        await _client.PutAsJsonAsync($"/api/challenges/{created!.Id}",
            new UpdateChallengeRequest("Slow deploys", "Problem: Deploys take too long."));

        var optionResponse = await _client.PostAsJsonAsync($"/api/challenges/{created.Id}/options",
            new CreateSolutionOptionRequest("Option A: add caching."));
        optionResponse.EnsureSuccessStatusCode();
        var option = await optionResponse.Content.ReadFromJsonAsync<SolutionOptionDto>();

        var afterOption = await _client.GetFromJsonAsync<ChallengeDto>($"/api/challenges/{created.Id}");
        Assert.Equal("OptionsDrafted", afterOption!.Status);

        var selectResponse = await _client.PutAsync($"/api/challenges/{created.Id}/options/{option!.Id}/select", null);
        selectResponse.EnsureSuccessStatusCode();
        var afterSelect = await selectResponse.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("OptionSelected", afterSelect!.Status);
        Assert.True(afterSelect.Options.Single(o => o.Id == option.Id).IsSelected);

        var reviewResponse = await _client.PutAsJsonAsync($"/api/challenges/{created.Id}/status",
            new StatusUpdateRequest("InReview"));
        reviewResponse.EnsureSuccessStatusCode();
        var afterReview = await reviewResponse.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("InReview", afterReview!.Status);
    }

    [Fact]
    public async Task Status_transition_to_disallowed_state_returns_409()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var response = await _client.PutAsJsonAsync($"/api/challenges/{created!.Id}/status",
            new StatusUpdateRequest("Approved"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Selecting_option_after_challenge_is_in_review_returns_409()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        await _client.PutAsJsonAsync($"/api/challenges/{created!.Id}",
            new UpdateChallengeRequest("Slow deploys", "Problem: Deploys take too long."));

        var optionResponse = await _client.PostAsJsonAsync($"/api/challenges/{created.Id}/options",
            new CreateSolutionOptionRequest("Option A: add caching."));
        var option = await optionResponse.Content.ReadFromJsonAsync<SolutionOptionDto>();

        await _client.PutAsync($"/api/challenges/{created.Id}/options/{option!.Id}/select", null);
        await _client.PutAsJsonAsync($"/api/challenges/{created.Id}/status", new StatusUpdateRequest("InReview"));

        var response = await _client.PutAsync($"/api/challenges/{created.Id}/options/{option.Id}/select", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task AddOption_without_user_header_returns_400()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");

        var response = await _client.PostAsJsonAsync("/api/challenges/1/options",
            new CreateSolutionOptionRequest("Option A"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
