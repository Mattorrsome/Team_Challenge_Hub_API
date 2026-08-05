using System.ComponentModel.DataAnnotations;

namespace TeamChallengeHub.Api.DTOs;

public record SignUpRequest(
    [Required, MaxLength(50)] string Username,
    [Required, MinLength(8)] string Password
);

public record SignInRequest(
    [Required] string Username,
    [Required] string Password
);

public record AuthUserDto(int Id, string Username, string Role);
