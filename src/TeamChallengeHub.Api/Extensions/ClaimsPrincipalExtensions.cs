using System.Security.Claims;

namespace TeamChallengeHub.Api.Extensions;

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// The signed-in user's id. Only valid on an [Authorize]d endpoint, where
    /// the cookie middleware has already established the identity.
    /// </summary>
    public static int GetUserId(this ClaimsPrincipal principal) =>
        int.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
