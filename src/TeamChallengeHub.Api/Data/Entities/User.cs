// src/TeamChallengeHub.Api/Data/Entities/User.cs
using System.ComponentModel.DataAnnotations;

namespace TeamChallengeHub.Api.Data.Entities;

public class User
{
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string PasswordHash { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.Collaborator;

    public string Name { get; set; } = string.Empty;
}
