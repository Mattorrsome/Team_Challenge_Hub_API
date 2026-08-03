using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Data.Entities;
using TeamChallengeHub.Api.Services;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class ChallengeServiceTests
{
    private static ChallengeService CreateService()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={Path.Combine(Path.GetTempPath(), $"svc-test-{Guid.NewGuid()}.db")}")
            .Options;
        var db = new AppDbContext(options);
        db.Database.Migrate();
        return new ChallengeService(db);
    }

    [Fact]
    public void TransitionStatus_allows_defined_move()
    {
        var service = CreateService();
        var challenge = new Challenge { Status = ChallengeStatus.Submitted };

        var result = service.TransitionStatus(challenge, ChallengeStatus.ProblemStatementDrafted);

        Assert.True(result);
        Assert.Equal(ChallengeStatus.ProblemStatementDrafted, challenge.Status);
    }

    [Fact]
    public void TransitionStatus_rejects_undefined_move()
    {
        var service = CreateService();
        var challenge = new Challenge { Status = ChallengeStatus.Submitted };

        var result = service.TransitionStatus(challenge, ChallengeStatus.Approved);

        Assert.False(result);
        Assert.Equal(ChallengeStatus.Submitted, challenge.Status);
    }

    [Fact]
    public async Task GetAllAsync_filters_by_userId()
    {
        var service = CreateService();
        // CreateAsync persists via the real DbContext the service holds.
        var mine = await service.CreateAsync("Mine", "Notes", submittedByUserId: 1);
        var theirs = await service.CreateAsync("Theirs", "Notes", submittedByUserId: 2);

        var result = await service.GetAllAsync(status: null, userId: 1);

        Assert.Contains(result, c => c.Id == mine.Id);
        Assert.DoesNotContain(result, c => c.Id == theirs.Id);
    }
}
