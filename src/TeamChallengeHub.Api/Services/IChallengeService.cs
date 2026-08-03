using TeamChallengeHub.Api.Data.Entities;

namespace TeamChallengeHub.Api.Services;

public interface IChallengeService
{
    Task<Challenge> CreateAsync(string title, string rawNotes, int submittedByUserId);
    Task<Challenge?> GetByIdAsync(int id);
    Task<List<Challenge>> GetAllAsync(ChallengeStatus? status, int? userId);
    Task<Challenge?> UpdateAsync(int id, string title, string? problemStatement);
    Task<(SolutionOption? Option, string? Error)> AddOptionAsync(int challengeId, string text);
    Task<(bool Success, string? Error)> SelectOptionAsync(int challengeId, int optionId);
    Task<(bool Success, string? Error)> UpdateStatusAsync(int challengeId, ChallengeStatus newStatus);
    Task<(bool Success, string? Error)> DeleteAsync(int id);
    Task<(bool Success, string? Error)> DeleteOptionAsync(int challengeId, int optionId);
    bool TransitionStatus(Challenge challenge, ChallengeStatus newStatus);
}
