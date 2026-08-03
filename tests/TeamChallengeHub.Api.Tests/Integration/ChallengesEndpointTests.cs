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

        var approveResponse = await _client.PutAsJsonAsync($"/api/challenges/{created.Id}/status",
            new StatusUpdateRequest("Approved"));
        approveResponse.EnsureSuccessStatusCode();
        var afterApprove = await approveResponse.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("Approved", afterApprove!.Status);
    }

    [Fact]
    public async Task InReview_challenge_can_transition_to_Rejected()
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

        var rejectResponse = await _client.PutAsJsonAsync($"/api/challenges/{created.Id}/status",
            new StatusUpdateRequest("Rejected"));
        rejectResponse.EnsureSuccessStatusCode();
        var afterReject = await rejectResponse.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("Rejected", afterReject!.Status);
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

    [Fact]
    public async Task AddOption_while_challenge_is_still_Submitted_returns_409()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("Submitted", created!.Status);

        var response = await _client.PostAsJsonAsync($"/api/challenges/{created.Id}/options",
            new CreateSolutionOptionRequest("Option A"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task AddOption_after_challenge_is_in_review_returns_409()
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

        var response = await _client.PostAsJsonAsync($"/api/challenges/{created.Id}/options",
            new CreateSolutionOptionRequest("Option B: too late."));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task UpdateStatus_with_out_of_range_numeric_status_returns_400()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var response = await _client.PutAsJsonAsync($"/api/challenges/{created!.Id}/status",
            new StatusUpdateRequest("99"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_filters_by_status_and_unfiltered_returns_all()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var submittedResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Submitted challenge", "Notes A."));
        var submitted = await submittedResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var draftedResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Drafted challenge", "Notes B."));
        var drafted = await draftedResponse.Content.ReadFromJsonAsync<ChallengeDto>();
        await _client.PutAsJsonAsync($"/api/challenges/{drafted!.Id}",
            new UpdateChallengeRequest("Drafted challenge", "Problem: notes B drafted."));

        var filteredResponse = (await _client.GetFromJsonAsync<List<ChallengeDto>>("/api/challenges?status=Submitted"))!;
        Assert.Contains(filteredResponse, c => c.Id == submitted!.Id);
        Assert.DoesNotContain(filteredResponse, c => c.Id == drafted.Id);

        var allResponse = (await _client.GetFromJsonAsync<List<ChallengeDto>>("/api/challenges"))!;
        Assert.Contains(allResponse, c => c.Id == submitted!.Id);
        Assert.Contains(allResponse, c => c.Id == drafted.Id);
    }

    [Fact]
    public async Task GetAll_filters_by_userId_combined_with_status()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var mineResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Mine", "Notes A."));
        var mine = await mineResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "2");

        var theirsResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Theirs", "Notes B."));
        var theirs = await theirsResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var filtered = (await _client.GetFromJsonAsync<List<ChallengeDto>>(
            "/api/challenges?userId=1"))!;

        Assert.Contains(filtered, c => c.Id == mine!.Id);
        Assert.DoesNotContain(filtered, c => c.Id == theirs!.Id);
    }

    [Fact]
    public async Task DeleteChallenge_removes_it_and_cascades_its_options()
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

        var deleteResponse = await _client.DeleteAsync($"/api/challenges/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var getResponse = await _client.GetAsync($"/api/challenges/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Null(await db.Options.FindAsync(option!.Id));
    }

    [Fact]
    public async Task DeleteChallenge_without_user_header_returns_400()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        _client.DefaultRequestHeaders.Remove("X-User-Id");
        var response = await _client.DeleteAsync($"/api/challenges/{created!.Id}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DeleteChallenge_that_does_not_exist_returns_404()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var response = await _client.DeleteAsync("/api/challenges/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteOption_removes_an_unselected_option()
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

        var deleteResponse = await _client.DeleteAsync($"/api/challenges/{created.Id}/options/{option!.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var after = await _client.GetFromJsonAsync<ChallengeDto>($"/api/challenges/{created.Id}");
        Assert.DoesNotContain(after!.Options, o => o.Id == option.Id);
    }

    [Fact]
    public async Task DeleteOption_that_does_not_exist_returns_404()
    {
        _client.DefaultRequestHeaders.Remove("X-User-Id");
        _client.DefaultRequestHeaders.Add("X-User-Id", "1");

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var response = await _client.DeleteAsync($"/api/challenges/{created!.Id}/options/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteOption_that_is_selected_returns_409()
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

        var response = await _client.DeleteAsync($"/api/challenges/{created.Id}/options/{option.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var after = await _client.GetFromJsonAsync<ChallengeDto>($"/api/challenges/{created.Id}");
        Assert.Contains(after!.Options, o => o.Id == option.Id);
        Assert.Equal("OptionSelected", after.Status);
    }
}
