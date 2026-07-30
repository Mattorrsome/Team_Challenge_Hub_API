// src/TeamChallengeHub.Api/Data/Entities/Challenge.cs
namespace TeamChallengeHub.Api.Data.Entities;

public class Challenge
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string RawNotes { get; set; } = string.Empty;
    public string? ProblemStatement { get; set; }
    public ChallengeStatus Status { get; set; } = ChallengeStatus.Submitted;
    public int SubmittedByUserId { get; set; }
    public User? SubmittedByUser { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<SolutionOption> Options { get; set; } = new();
}
