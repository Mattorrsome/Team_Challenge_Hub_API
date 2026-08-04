using System.Security.Claims;
using TeamChallengeHub.Api.Extensions;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class ClaimsPrincipalExtensionsTests
{
    private static ClaimsPrincipal PrincipalFor(int userId, string role) =>
        new(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Role, role),
        }, "TestScheme"));

    [Fact]
    public void GetUserId_reads_the_name_identifier_claim()
    {
        Assert.Equal(7, PrincipalFor(7, "Collaborator").GetUserId());
    }

    [Fact]
    public void IsInRole_Admin_is_true_only_for_the_admin_role()
    {
        Assert.True(PrincipalFor(1, "Admin").IsInRole("Admin"));
        Assert.False(PrincipalFor(2, "Collaborator").IsInRole("Admin"));
    }
}
