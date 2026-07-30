// src/TeamChallengeHub.Api/Data/Entities/ChallengeStatus.cs
namespace TeamChallengeHub.Api.Data.Entities;

public enum ChallengeStatus
{
    Submitted,
    ProblemStatementDrafted,
    OptionsDrafted,
    OptionSelected,
    InReview,
    Approved,
    Rejected
}
