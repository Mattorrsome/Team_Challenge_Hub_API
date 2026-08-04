using System.Net.Http.Json;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.DTOs;

namespace TeamChallengeHub.Api.Tests.Integration;

/// <summary>
/// Signs a test HttpClient in. WebApplicationFactory clients keep cookies by
/// default, so every later request on the same client carries the session.
/// </summary>
internal static class AuthTestClient
{
    public const string AdminUsername = "alex.kim";
    public const string CollaboratorUsername = "jordan.patel";

    public static async Task SignInAsync(
        HttpClient client,
        string username,
        string password = DbSeeder.DefaultSeedPassword)
    {
        var response = await client.PostAsJsonAsync("/api/auth/signin",
            new SignInRequest(username, password));
        response.EnsureSuccessStatusCode();
    }
}
