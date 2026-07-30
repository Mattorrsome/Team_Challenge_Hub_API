using TeamChallengeHub.Api.Services;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class MockAiDraftServiceTests
{
    private readonly MockAiDraftService _service = new();

    [Fact]
    public async Task DraftProblemStatementAsync_produces_problem_impact_context_structure()
    {
        var result = await _service.DraftProblemStatementAsync(
            "Deploys take 45 minutes. This blocks hotfixes. Team lacks a rollback path.");

        Assert.Contains("Problem:", result);
        Assert.Contains("Impact:", result);
        Assert.Contains("Context:", result);
    }

    [Fact]
    public async Task DraftSolutionOptionsAsync_produces_two_to_three_options()
    {
        var result = await _service.DraftSolutionOptionsAsync("Deploys are too slow.");

        Assert.InRange(result.Count, 2, 3);
        Assert.All(result, option => Assert.Contains("Deploys are too slow.", option));
    }
}
