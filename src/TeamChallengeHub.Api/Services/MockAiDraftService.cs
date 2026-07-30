namespace TeamChallengeHub.Api.Services;

public class MockAiDraftService : IAiDraftService
{
    public Task<string> DraftProblemStatementAsync(string rawNotes)
    {
        var sentences = rawNotes
            .Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        string Pick(int index) => index < sentences.Count ? sentences[index] : "Not specified";

        var draft = $"Problem: {Pick(0)}.\nImpact: {Pick(1)}.\nContext: {Pick(2)}.";

        return Task.FromResult(draft);
    }

    public Task<IReadOnlyList<string>> DraftSolutionOptionsAsync(string problemStatement)
    {
        IReadOnlyList<string> options = new List<string>
        {
            $"Option A: Resolve directly — {problemStatement}",
            $"Option B: Mitigate the impact of — {problemStatement}",
            $"Option C: Redesign the process behind — {problemStatement}"
        };

        return Task.FromResult(options);
    }
}
