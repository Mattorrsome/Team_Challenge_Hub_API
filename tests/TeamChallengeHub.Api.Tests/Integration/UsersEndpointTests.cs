using System.Net;
using System.Net.Http.Json;
using TeamChallengeHub.Api.DTOs;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Integration;

public class UsersEndpointTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public UsersEndpointTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task GetUsers_without_a_session_returns_401()
    {
        var response = await _factory.CreateClient().GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetUsers_as_a_collaborator_returns_403()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetUsers_as_an_admin_returns_users_with_roles()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        var users = await client.GetFromJsonAsync<List<UserDto>>("/api/users");

        Assert.NotNull(users);
        Assert.Contains(users!, u => u.Username == AuthTestClient.AdminUsername && u.Role == "Admin");
        Assert.Contains(users!, u => u.Username == AuthTestClient.CollaboratorUsername && u.Role == "Collaborator");
    }

    [Fact]
    public async Task DeleteUser_who_owns_challenges_returns_409()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        // The admin (seeded id 1) now owns a challenge.
        var create = await client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Admin owned", "Notes."));
        create.EnsureSuccessStatusCode();

        var response = await client.DeleteAsync("/api/users/1");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task DeleteUser_without_challenges_returns_204()
    {
        var client = _factory.CreateClient();
        var signUp = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("delete.me", "SuperSecret1"));
        signUp.EnsureSuccessStatusCode();
        var created = await signUp.Content.ReadFromJsonAsync<AuthUserDto>();

        // Signing in as the admin replaces the fresh account's session cookie.
        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        var response = await client.DeleteAsync($"/api/users/{created!.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task DeleteUser_that_does_not_exist_returns_404()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        var response = await client.DeleteAsync("/api/users/9999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UpdateRole_promotes_a_collaborator_to_admin()
    {
        var client = _factory.CreateClient();
        var signUp = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("promote.me", "SuperSecret1"));
        signUp.EnsureSuccessStatusCode();
        var created = await signUp.Content.ReadFromJsonAsync<AuthUserDto>();

        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        var response = await client.PutAsJsonAsync($"/api/users/{created!.Id}/role",
            new UpdateRoleRequest("Admin"));
        response.EnsureSuccessStatusCode();
        var updated = await response.Content.ReadFromJsonAsync<UserDto>();

        Assert.Equal("Admin", updated!.Role);
    }

    [Fact]
    public async Task UpdateRole_with_an_unknown_role_returns_400()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);

        var response = await client.PutAsJsonAsync("/api/users/2/role",
            new UpdateRoleRequest("Overlord"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpdateRole_as_a_collaborator_returns_403()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);

        var response = await client.PutAsJsonAsync("/api/users/2/role",
            new UpdateRoleRequest("Admin"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdateRole_self_demotion_takes_effect_on_the_admins_existing_session()
    {
        // A throwaway promoted admin, not the seeded one: this test permanently
        // demotes whoever it targets, and the seeded admin is relied on (by its
        // fixed role) by other tests sharing this fixture's database.
        var promoterClient = _factory.CreateClient();
        await AuthTestClient.SignInAsync(promoterClient, AuthTestClient.AdminUsername);

        var signUp = await promoterClient.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("temp.admin", "SuperSecret1"));
        signUp.EnsureSuccessStatusCode();
        var created = await signUp.Content.ReadFromJsonAsync<AuthUserDto>();

        // Signup just overwrote promoterClient's cookie with the new user's
        // session: sign back in as the real admin to do the promotion.
        await AuthTestClient.SignInAsync(promoterClient, AuthTestClient.AdminUsername);
        var promote = await promoterClient.PutAsJsonAsync($"/api/users/{created!.Id}/role",
            new UpdateRoleRequest("Admin"));
        promote.EnsureSuccessStatusCode();

        var selfDemotingAdminClient = _factory.CreateClient();
        await AuthTestClient.SignInAsync(selfDemotingAdminClient, "temp.admin", "SuperSecret1");

        var demote = await selfDemotingAdminClient.PutAsJsonAsync($"/api/users/{created.Id}/role",
            new UpdateRoleRequest("Collaborator"));
        demote.EnsureSuccessStatusCode();

        // Same client, same cookie: the role change must be revalidated on
        // the very next request rather than only affecting future sessions.
        var response = await selfDemotingAdminClient.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeletedUsers_still_cookied_client_gets_401_not_500_from_challenges()
    {
        var doomedUserClient = _factory.CreateClient();
        var signUp = await doomedUserClient.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("soon.deleted", "SuperSecret1"));
        signUp.EnsureSuccessStatusCode();
        var created = await signUp.Content.ReadFromJsonAsync<AuthUserDto>();

        var adminClient = _factory.CreateClient();
        await AuthTestClient.SignInAsync(adminClient, AuthTestClient.AdminUsername);

        var delete = await adminClient.DeleteAsync($"/api/users/{created!.Id}");
        delete.EnsureSuccessStatusCode();

        var response = await doomedUserClient.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Should never be created", "Notes."));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
