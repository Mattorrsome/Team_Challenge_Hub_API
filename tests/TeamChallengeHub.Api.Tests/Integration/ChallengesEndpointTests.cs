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

    [Fact]
    public async Task Create_then_update_persists_problem_statement_and_transitions_status()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var draftResponse = await _client.PostAsync($"/api/challenges/{created!.Id}/draft-solution-options", null);
        Assert.Equal(HttpStatusCode.BadRequest, draftResponse.StatusCode);
    }

    [Fact]
    public async Task Full_flow_add_option_select_it_then_transition_through_review()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        // These two PUTs carry the author's name only because their actions discard
        // the entity their service method loaded and re-fetch through GetByIdAsync,
        // which is the query that Includes the author. Returning the service's own
        // entity instead — FindAsync populates no navigation — would blank the field
        // and break no other test in this file.
        Assert.Equal("Alex Kim", afterSelect.SubmittedByName);

        var reviewResponse = await _client.PutAsJsonAsync($"/api/challenges/{created.Id}/status",
            new StatusUpdateRequest("InReview"));
        reviewResponse.EnsureSuccessStatusCode();
        var afterReview = await reviewResponse.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("InReview", afterReview!.Status);
        Assert.Equal("Alex Kim", afterReview.SubmittedByName);

        var approveResponse = await _client.PutAsJsonAsync($"/api/challenges/{created.Id}/status",
            new StatusUpdateRequest("Approved"));
        approveResponse.EnsureSuccessStatusCode();
        var afterApprove = await approveResponse.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("Approved", afterApprove!.Status);
    }

    [Fact]
    public async Task InReview_challenge_can_transition_to_Rejected()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
    public async Task AddOption_without_a_session_returns_401()
    {
        var anonymous = _factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync("/api/challenges/1/options",
            new CreateSolutionOptionRequest("Option A"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AddOption_while_challenge_is_still_Submitted_returns_409()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

        var mineResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Mine", "Notes A."));
        var mine = await mineResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        await AuthTestClient.SignInAsync(_client, AuthTestClient.CollaboratorUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
    public async Task DeleteChallenge_without_a_session_returns_401()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var anonymous = _factory.CreateClient();
        var response = await anonymous.DeleteAsync($"/api/challenges/{created!.Id}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task DeleteChallenge_that_does_not_exist_returns_404()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

        var response = await _client.DeleteAsync("/api/challenges/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteOption_removes_an_unselected_option()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

        var createResponse = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Slow deploys", "Deploys take too long."));
        var created = await createResponse.Content.ReadFromJsonAsync<ChallengeDto>();

        var response = await _client.DeleteAsync($"/api/challenges/{created!.Id}/options/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteOption_that_is_selected_returns_409()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.AdminUsername);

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

    // Creates a challenge owned by `owner`, then leaves the client signed in as
    // `actor`. Returns the created challenge's id.
    private async Task<int> CreateChallengeAsThen(string owner, string actor, string title)
    {
        await AuthTestClient.SignInAsync(_client, owner);
        var create = await _client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest(title, "Notes."));
        create.EnsureSuccessStatusCode();
        var created = await create.Content.ReadFromJsonAsync<ChallengeDto>();

        await AuthTestClient.SignInAsync(_client, actor);
        return created!.Id;
    }

    [Fact]
    public async Task Update_by_the_owner_succeeds()
    {
        var id = await CreateChallengeAsThen(
            AuthTestClient.CollaboratorUsername, AuthTestClient.CollaboratorUsername, "Owner edits this");

        var response = await _client.PutAsJsonAsync($"/api/challenges/{id}",
            new UpdateChallengeRequest("Owner edited it", null));

        response.EnsureSuccessStatusCode();
        var updated = await response.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("Owner edited it", updated!.Title);
    }

    [Fact]
    public async Task Update_by_a_non_owner_collaborator_returns_403()
    {
        // jordan.patel owns it; sam.rivera is a collaborator, not an admin.
        var id = await CreateChallengeAsThen(
            AuthTestClient.CollaboratorUsername, "sam.rivera", "Someone else's challenge");

        var response = await _client.PutAsJsonAsync($"/api/challenges/{id}",
            new UpdateChallengeRequest("Hijacked", null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Update_by_an_admin_on_someone_elses_challenge_succeeds()
    {
        var id = await CreateChallengeAsThen(
            AuthTestClient.CollaboratorUsername, AuthTestClient.AdminUsername, "Admin overrides this");

        var response = await _client.PutAsJsonAsync($"/api/challenges/{id}",
            new UpdateChallengeRequest("Admin edited it", null));

        response.EnsureSuccessStatusCode();
        var updated = await response.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("Admin edited it", updated!.Title);
    }

    [Fact]
    public async Task AddOption_by_a_non_owner_collaborator_returns_403()
    {
        var id = await CreateChallengeAsThen(
            AuthTestClient.CollaboratorUsername, "sam.rivera", "Options are owned too");

        var response = await _client.PostAsJsonAsync($"/api/challenges/{id}/options",
            new CreateSolutionOptionRequest("An option from a stranger"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Delete_by_a_non_owner_collaborator_returns_403()
    {
        var id = await CreateChallengeAsThen(
            AuthTestClient.CollaboratorUsername, "sam.rivera", "Not yours to delete");

        var response = await _client.DeleteAsync($"/api/challenges/{id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdateStatus_by_a_non_owner_collaborator_succeeds()
    {
        // The workflow is deliberately shared: someone other than the owner has
        // to be able to review. A fresh challenge is Submitted, and
        // Submitted -> ProblemStatementDrafted is an allowed transition.
        var id = await CreateChallengeAsThen(
            AuthTestClient.CollaboratorUsername, "sam.rivera", "Reviewed by a peer");

        var response = await _client.PutAsJsonAsync($"/api/challenges/{id}/status",
            new StatusUpdateRequest("ProblemStatementDrafted"));

        response.EnsureSuccessStatusCode();
        var updated = await response.Content.ReadFromJsonAsync<ChallengeDto>();
        Assert.Equal("ProblemStatementDrafted", updated!.Status);
    }

    [Fact]
    public async Task SelectOption_by_a_non_owner_collaborator_returns_403()
    {
        var id = await CreateChallengeAsThen(
            AuthTestClient.CollaboratorUsername, "sam.rivera", "Not yours to select on");

        // 403 precedes the option-not-found check, so the option id needn't exist.
        var response = await _client.PutAsync($"/api/challenges/{id}/options/1/select", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeleteOption_by_a_non_owner_collaborator_returns_403()
    {
        var id = await CreateChallengeAsThen(
            AuthTestClient.CollaboratorUsername, "sam.rivera", "Not yours to delete from");

        var response = await _client.DeleteAsync($"/api/challenges/{id}/options/1");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Update_on_a_missing_challenge_returns_404_not_403()
    {
        await AuthTestClient.SignInAsync(_client, AuthTestClient.CollaboratorUsername);

        var response = await _client.PutAsJsonAsync("/api/challenges/9999",
            new UpdateChallengeRequest("Nothing here", null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetById_returns_the_authors_display_name()
    {
        // alex.kim is seeded user id 1, display name "Alex Kim".
        var id = await CreateChallengeAsThen(
            AuthTestClient.AdminUsername, AuthTestClient.AdminUsername, "Named author");

        var response = await _client.GetAsync($"/api/challenges/{id}");
        response.EnsureSuccessStatusCode();
        var fetched = await response.Content.ReadFromJsonAsync<ChallengeDto>();

        Assert.Equal("Alex Kim", fetched!.SubmittedByName);
    }

    [Fact]
    public async Task GetAll_returns_the_authors_display_name_on_each_item()
    {
        var id = await CreateChallengeAsThen(
            AuthTestClient.AdminUsername, AuthTestClient.AdminUsername, "Named author in the list");

        var response = await _client.GetAsync("/api/challenges");
        response.EnsureSuccessStatusCode();
        var all = await response.Content.ReadFromJsonAsync<List<ChallengeDto>>();

        Assert.Equal("Alex Kim", all!.Single(c => c.Id == id).SubmittedByName);
        // An admin's list is unscoped, and the class shares one database, so this
        // covers whatever other authors' challenges the class has created —
        // without depending on which tests ran first.
        Assert.All(all, c => Assert.NotEmpty(c.SubmittedByName));
    }

    [Fact]
    public async Task Update_returns_the_authors_display_name()
    {
        var id = await CreateChallengeAsThen(
            AuthTestClient.AdminUsername, AuthTestClient.AdminUsername, "Author survives an update");

        var response = await _client.PutAsJsonAsync($"/api/challenges/{id}",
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
}
