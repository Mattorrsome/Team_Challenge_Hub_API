using System.ComponentModel.DataAnnotations;

namespace TeamChallengeHub.Api.DTOs;

public record CreateChallengeRequest(
    [Required, MaxLength(200)] string Title,
    [Required, MaxLength(4000)] string RawNotes
);

public record UpdateChallengeRequest(
    [Required, MaxLength(200)] string Title,
    [MaxLength(4000)] string? ProblemStatement
);

public record StatusUpdateRequest(
    [Required] string Status
);

public record ChallengeDto(
    int Id,
    string Title,
    string RawNotes,
    string? ProblemStatement,
    string Status,
    int SubmittedByUserId,
    string SubmittedByName,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<SolutionOptionDto> Options
);

public record DraftProblemStatementResponse(string ProblemStatement);

public record DraftSolutionOptionsResponse(IReadOnlyList<string> Options);
