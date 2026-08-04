using System.ComponentModel.DataAnnotations;

namespace TeamChallengeHub.Api.DTOs;

public record UserDto(int Id, string Name, string Username, string Role);

public record UpdateRoleRequest(
    [Required] string Role
);
