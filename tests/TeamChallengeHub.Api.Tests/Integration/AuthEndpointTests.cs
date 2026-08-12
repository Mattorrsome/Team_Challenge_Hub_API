using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TeamChallengeHub.Api.DTOs;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Integration;

public class AuthEndpointTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AuthEndpointTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Me_without_a_session_returns_401_not_a_redirect()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SignIn_as_a_seeded_user_then_Me_returns_that_user()
    {
        var client = _factory.CreateClient();

        await AuthTestClient.SignInAsync(client, AuthTestClient.AdminUsername);
        var me = await client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");

        Assert.Equal(AuthTestClient.AdminUsername, me!.Username);
        Assert.Equal("Admin", me.Role);
    }

    [Fact]
    public async Task SignIn_with_a_wrong_password_returns_401()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signin",
            new SignInRequest(AuthTestClient.AdminUsername, "NotThePassword1"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SignIn_with_an_unknown_username_returns_401()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signin",
            new SignInRequest("nobody.here", "ChangeMe123!"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SignUp_creates_a_collaborator_and_signs_them_in()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("new.collaborator", "SuperSecret1"));
        response.EnsureSuccessStatusCode();
        var created = await response.Content.ReadFromJsonAsync<AuthUserDto>();

        Assert.Equal("Collaborator", created!.Role);

        // No explicit sign-in: signup already issued the session cookie.
        var me = await client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");
        Assert.Equal("new.collaborator", me!.Username);
    }

    [Fact]
    public async Task SignUp_uses_the_supplied_display_name_as_the_author_name()
    {
        var client = _factory.CreateClient();

        var signUp = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("robin.fields", "SuperSecret1", "Robin Fields"));
        signUp.EnsureSuccessStatusCode();

        var create = await client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Named by its author", "Notes."));
        create.EnsureSuccessStatusCode();
        var created = await create.Content.ReadFromJsonAsync<ChallengeDto>();

        Assert.Equal("Robin Fields", created!.SubmittedByName);
    }

    [Fact]
    public async Task SignUp_without_a_display_name_never_publishes_the_login_handle()
    {
        // The byline goes to every signed-in user on an endpoint with no ownership
        // check, so a Name that is verbatim the sign-in handle would publish a
        // harvestable login handle — the exposure the design rules out.
        var client = _factory.CreateClient();

        var signUp = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("casey.nolan", "SuperSecret1"));
        signUp.EnsureSuccessStatusCode();

        var create = await client.PostAsJsonAsync("/api/challenges",
            new CreateChallengeRequest("Named by derivation", "Notes."));
        create.EnsureSuccessStatusCode();
        var created = await create.Content.ReadFromJsonAsync<ChallengeDto>();

        Assert.Equal("Casey Nolan", created!.SubmittedByName);
        Assert.NotEqual("casey.nolan", created.SubmittedByName);
    }

    [Fact]
    public async Task SignUp_with_a_taken_username_returns_400_with_a_field_error()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest(AuthTestClient.AdminUsername, "SuperSecret1"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Username", body);
    }

    [Fact]
    public async Task SignUp_with_a_differently_cased_taken_username_returns_400()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("ALEX.KIM", "SuperSecret1"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SignIn_with_a_differently_cased_username_succeeds_and_normalizes()
    {
        var client = _factory.CreateClient();

        await AuthTestClient.SignInAsync(client, "ALEX.KIM");
        var me = await client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");

        Assert.Equal(AuthTestClient.AdminUsername, me!.Username);
    }

    [Fact]
    public async Task SignUp_with_a_username_over_50_characters_returns_400()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest(new string('a', 51), "SuperSecret1"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SignUp_with_a_short_password_returns_400()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest("short.password", "abc123"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SignOut_clears_the_session()
    {
        var client = _factory.CreateClient();
        await AuthTestClient.SignInAsync(client, AuthTestClient.CollaboratorUsername);

        var signOut = await client.PostAsync("/api/auth/signout", null);
        signOut.EnsureSuccessStatusCode();

        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }
}
