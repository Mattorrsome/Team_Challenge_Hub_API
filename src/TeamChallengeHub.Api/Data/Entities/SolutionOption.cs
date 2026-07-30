// src/TeamChallengeHub.Api/Data/Entities/SolutionOption.cs
namespace TeamChallengeHub.Api.Data.Entities;

public class SolutionOption
{
    public int Id { get; set; }
    public int ChallengeId { get; set; }
    public Challenge? Challenge { get; set; }
    public string Text { get; set; } = string.Empty;
    public bool IsSelected { get; set; }
    public DateTime CreatedAt { get; set; }
}
