using Microsoft.AspNetCore.Identity;
using TeamChallengeHub.Api.Data.Entities;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class PasswordHashingTests
{
    private readonly IPasswordHasher<User> _hasher = new PasswordHasher<User>();

    [Fact]
    public void HashPassword_then_VerifyHashedPassword_round_trips()
    {
        var user = new User { Username = "alex.kim" };

        var hash = _hasher.HashPassword(user, "ChangeMe123!");

        Assert.NotEqual("ChangeMe123!", hash);
        Assert.Equal(
            PasswordVerificationResult.Success,
            _hasher.VerifyHashedPassword(user, hash, "ChangeMe123!"));
    }

    [Fact]
    public void VerifyHashedPassword_fails_for_a_wrong_password()
    {
        var user = new User { Username = "alex.kim" };
        var hash = _hasher.HashPassword(user, "ChangeMe123!");

        Assert.Equal(
            PasswordVerificationResult.Failed,
            _hasher.VerifyHashedPassword(user, hash, "WrongPassword1"));
    }
}
