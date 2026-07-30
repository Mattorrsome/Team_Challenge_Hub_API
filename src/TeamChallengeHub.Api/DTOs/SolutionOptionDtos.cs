using System.ComponentModel.DataAnnotations;

namespace TeamChallengeHub.Api.DTOs;

public record SolutionOptionDto(int Id, string Text, bool IsSelected, DateTime CreatedAt);

public record CreateSolutionOptionRequest(
    [property: Required] string Text
);
