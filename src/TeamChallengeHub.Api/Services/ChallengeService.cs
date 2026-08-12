using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Data.Entities;

namespace TeamChallengeHub.Api.Services;

public class ChallengeService : IChallengeService
{
    private static readonly Dictionary<ChallengeStatus, ChallengeStatus[]> AllowedTransitions = new()
    {
        [ChallengeStatus.Submitted] = new[] { ChallengeStatus.ProblemStatementDrafted },
        [ChallengeStatus.ProblemStatementDrafted] = new[] { ChallengeStatus.OptionsDrafted },
        [ChallengeStatus.OptionsDrafted] = new[] { ChallengeStatus.OptionSelected },
        [ChallengeStatus.OptionSelected] = new[] { ChallengeStatus.InReview },
        [ChallengeStatus.InReview] = new[] { ChallengeStatus.Approved, ChallengeStatus.Rejected },
    };

    // Deletion rules, kept next to AllowedTransitions so all state rules live together:
    //
    // - A challenge can be deleted from any status. Its options go with it via the
    //   FK cascade configured in the InitialCreate migration.
    // - The *selected* option cannot be deleted (409). The alternative — clearing the
    //   selection and reverting to OptionsDrafted — would be the only backwards move in
    //   AllowedTransitions, which models forward transitions exclusively. Callers select
    //   a different option first, which deselects this one, then delete it.

    private readonly AppDbContext _db;

    public ChallengeService(AppDbContext db) => _db = db;

    public bool TransitionStatus(Challenge challenge, ChallengeStatus newStatus)
    {
        if (!AllowedTransitions.TryGetValue(challenge.Status, out var allowed) || !allowed.Contains(newStatus))
            return false;

        challenge.Status = newStatus;
        challenge.UpdatedAt = DateTime.UtcNow;
        return true;
    }

    public async Task<Challenge> CreateAsync(string title, string rawNotes, int submittedByUserId)
    {
        var challenge = new Challenge
        {
            Title = title,
            RawNotes = rawNotes,
            SubmittedByUserId = submittedByUserId,
            Status = ChallengeStatus.Submitted,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _db.Challenges.Add(challenge);
        await _db.SaveChangesAsync();

        // The entity was built in memory, so its author navigation property is
        // not populated — but the 201 body is a ChallengeDto like any other and
        // has to carry the name.
        await _db.Entry(challenge).Reference(c => c.SubmittedByUser).LoadAsync();

        return challenge;
    }

    public Task<Challenge?> GetByIdAsync(int id) =>
        _db.Challenges
            .Include(c => c.Options)
            .Include(c => c.SubmittedByUser)
            .FirstOrDefaultAsync(c => c.Id == id);

    public async Task<List<Challenge>> GetAllAsync(ChallengeStatus? status, int? userId)
    {
        var query = _db.Challenges
            .Include(c => c.Options)
            .Include(c => c.SubmittedByUser)
            .AsQueryable();
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);
        if (userId.HasValue) query = query.Where(c => c.SubmittedByUserId == userId.Value);
        return await query.ToListAsync();
    }

    public async Task<Challenge?> UpdateAsync(int id, string title, string? problemStatement)
    {
        var challenge = await _db.Challenges
            .Include(c => c.Options)
            .Include(c => c.SubmittedByUser)
            .FirstOrDefaultAsync(c => c.Id == id);
        if (challenge is null) return null;

        challenge.Title = title;

        var isNewProblemStatement = problemStatement is not null && challenge.ProblemStatement != problemStatement;
        if (problemStatement is not null) challenge.ProblemStatement = problemStatement;

        if (isNewProblemStatement && challenge.Status == ChallengeStatus.Submitted)
            TransitionStatus(challenge, ChallengeStatus.ProblemStatementDrafted);

        challenge.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return challenge;
    }

    public async Task<(SolutionOption? Option, string? Error)> AddOptionAsync(int challengeId, string text)
    {
        var challenge = await _db.Challenges.Include(c => c.Options)
            .FirstOrDefaultAsync(c => c.Id == challengeId);
        if (challenge is null) return (null, "Challenge not found");

        if (challenge.Status != ChallengeStatus.ProblemStatementDrafted && challenge.Status != ChallengeStatus.OptionsDrafted)
            return (null, $"Cannot add an option while challenge is {challenge.Status}");

        var option = new SolutionOption { ChallengeId = challengeId, Text = text, CreatedAt = DateTime.UtcNow };
        challenge.Options.Add(option);

        if (challenge.Status == ChallengeStatus.ProblemStatementDrafted)
            TransitionStatus(challenge, ChallengeStatus.OptionsDrafted);

        await _db.SaveChangesAsync();
        return (option, null);
    }

    public async Task<(bool Success, string? Error)> SelectOptionAsync(int challengeId, int optionId)
    {
        var challenge = await _db.Challenges.Include(c => c.Options)
            .FirstOrDefaultAsync(c => c.Id == challengeId);
        if (challenge is null) return (false, "Challenge not found");

        var option = challenge.Options.FirstOrDefault(o => o.Id == optionId);
        if (option is null) return (false, "Option not found");

        if (challenge.Status != ChallengeStatus.OptionsDrafted && challenge.Status != ChallengeStatus.OptionSelected)
            return (false, $"Cannot select an option while challenge is {challenge.Status}");

        foreach (var o in challenge.Options) o.IsSelected = o.Id == optionId;

        if (challenge.Status == ChallengeStatus.OptionsDrafted)
            TransitionStatus(challenge, ChallengeStatus.OptionSelected);

        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> DeleteAsync(int challengeId)
    {
        var challenge = await _db.Challenges.FindAsync(challengeId);
        if (challenge is null) return (false, "Challenge not found");

        _db.Challenges.Remove(challenge);
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> DeleteOptionAsync(int challengeId, int optionId)
    {
        var challenge = await _db.Challenges.Include(c => c.Options)
            .FirstOrDefaultAsync(c => c.Id == challengeId);
        if (challenge is null) return (false, "Challenge not found");

        var option = challenge.Options.FirstOrDefault(o => o.Id == optionId);
        if (option is null) return (false, "Option not found");

        if (option.IsSelected)
            return (false, "Cannot delete the selected option; select a different option first");

        _db.Options.Remove(option);
        challenge.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> UpdateStatusAsync(int challengeId, ChallengeStatus newStatus)
    {
        var challenge = await _db.Challenges.FindAsync(challengeId);
        if (challenge is null) return (false, "Challenge not found");

        if (!TransitionStatus(challenge, newStatus))
            return (false, $"Cannot transition from {challenge.Status} to {newStatus}");

        await _db.SaveChangesAsync();
        return (true, null);
    }
}
