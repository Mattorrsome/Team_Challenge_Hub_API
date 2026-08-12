using System.ComponentModel.DataAnnotations;

namespace TeamChallengeHub.Api.DTOs;

public record SignUpRequest(
    [Required, MaxLength(50)] string Username,
    [Required, MinLength(8)] string Password,
    // Optional so existing clients keep working: when it is absent the server
    // derives a display name from the username rather than storing the handle
    // itself, which challenge responses publish to every signed-in user.
    [MaxLength(100)] string? Name = null
);

public record SignInRequest(
    [Required] string Username,
    [Required] string Password
);

public record AuthUserDto(int Id, string Username, string Role);
