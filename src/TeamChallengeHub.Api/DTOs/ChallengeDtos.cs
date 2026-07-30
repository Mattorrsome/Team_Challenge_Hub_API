using System.ComponentModel.DataAnnotations;

namespace TeamChallengeHub.Api.DTOs;

public record CreateChallengeRequest(
    [property: Required, MaxLength(200)] string Title,
    [property: Required] string RawNotes
);

public record UpdateChallengeRequest(
    [property: Required, MaxLength(200)] string Title,
    string? ProblemStatement
);

public record StatusUpdateRequest(
    [property: Required] string Status
);

public record ChallengeDto(
    int Id,
    string Title,
    string RawNotes,
    string? ProblemStatement,
    string Status,
    int SubmittedByUserId,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<SolutionOptionDto> Options
);

public record DraftProblemStatementResponse(string ProblemStatement);

public record DraftSolutionOptionsResponse(IReadOnlyList<string> Options);
