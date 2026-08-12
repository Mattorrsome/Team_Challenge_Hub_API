using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Data.Entities;
using TeamChallengeHub.Api.DTOs;
using TeamChallengeHub.Api.Extensions;

namespace TeamChallengeHub.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _hasher;

    public AuthController(AppDbContext db, IPasswordHasher<User> hasher)
    {
        _db = db;
        _hasher = hasher;
    }

    [HttpPost("signup")]
    public async Task<ActionResult<AuthUserDto>> SignUp(SignUpRequest request)
    {
        // Normalize at the boundary: SQLite's default BINARY collation makes
        // "Alex.Kim" and "alex.kim" distinct rows otherwise.
        var username = request.Username.Trim().ToLowerInvariant();

        if (await _db.Users.AnyAsync(u => u.Username == username))
        {
            // 400 with a field error, matching the existing DTO validation
            // shape the frontend already parses — not 409 (see spec).
            ModelState.AddModelError(nameof(request.Username), "That username is already taken.");
            return ValidationProblem(ModelState);
        }

        var account = new User
        {
            Username = username,
            Name = string.IsNullOrWhiteSpace(request.Name)
                ? DisplayNameFrom(username)
                : request.Name.Trim(),
            Role = UserRole.Collaborator,
        };
        account.PasswordHash = _hasher.HashPassword(account, request.Password);

        _db.Users.Add(account);
        await _db.SaveChangesAsync();

        await IssueSessionAsync(account);
        return Ok(ToDto(account));
    }

    [HttpPost("signin")]
    public async Task<ActionResult<AuthUserDto>> SignIn(SignInRequest request)
    {
        var username = request.Username.Trim().ToLowerInvariant();
        var account = await _db.Users.FirstOrDefaultAsync(u => u.Username == username);

        // One generic message for both "no such user" and "wrong password", so
        // the response doesn't reveal which usernames exist.
        if (account is null ||
            _hasher.VerifyHashedPassword(account, account.PasswordHash, request.Password)
                == PasswordVerificationResult.Failed)
        {
            return Unauthorized(new { error = "Invalid username or password." });
        }

        await IssueSessionAsync(account);
        return Ok(ToDto(account));
    }

    [HttpPost("signout")]
    public async Task<IActionResult> SignOutUser()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<AuthUserDto>> Me()
    {
        var userId = User.GetUserId();
        var account = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        return account is null ? Unauthorized() : Ok(ToDto(account));
    }

    /// <summary>
    /// Turns "casey.nolan" into "Casey Nolan". A challenge response publishes the
    /// author's <see cref="User.Name"/> to every signed-in user, so storing the
    /// sign-in handle verbatim would publish a harvestable list of login handles —
    /// which is exactly what keeping Username off that endpoint is meant to prevent.
    /// This is a fallback, not a substitute for a real name: clients that collect
    /// one send it on the request.
    /// </summary>
    private static string DisplayNameFrom(string username) =>
        string.Join(' ', username
            .Split(new[] { '.', '_', '-' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    private Task IssueSessionAsync(User account)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new(ClaimTypes.Name, account.Username),
            new(ClaimTypes.Role, account.Role.ToString()),
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        return HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));
    }

    private static AuthUserDto ToDto(User account) => new(account.Id, account.Username, account.Role.ToString());
}
