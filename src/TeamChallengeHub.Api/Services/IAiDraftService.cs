namespace TeamChallengeHub.Api.Services;

public interface IAiDraftService
{
    Task<string> DraftProblemStatementAsync(string rawNotes);
    Task<IReadOnlyList<string>> DraftSolutionOptionsAsync(string problemStatement);
}
