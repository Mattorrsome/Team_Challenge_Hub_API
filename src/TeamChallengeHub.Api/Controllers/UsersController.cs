using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Data.Entities;
using TeamChallengeHub.Api.DTOs;

namespace TeamChallengeHub.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/users")]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;

    public UsersController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<List<UserDto>>> GetUsers()
    {
        var users = await _db.Users
            .Select(u => new UserDto(u.Id, u.Name, u.Username, u.Role.ToString()))
            .ToListAsync();

        return Ok(users);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteUser(int id)
    {
        var account = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (account is null) return NotFound();

        // No cascade and no reassignment endpoint in this scope: the admin has
        // to get the challenges removed first.
        if (await _db.Challenges.AnyAsync(c => c.SubmittedByUserId == id))
            return Conflict(new { error = "That user still owns challenges. Remove those first." });

        _db.Users.Remove(account);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPut("{id}/role")]
    public async Task<ActionResult<UserDto>> UpdateRole(int id, UpdateRoleRequest request)
    {
        if (!Enum.TryParse<UserRole>(request.Role, out var role) || !Enum.IsDefined(role))
            return BadRequest(new { error = $"Unknown role: {request.Role}" });

        var account = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (account is null) return NotFound();

        // Self-demotion is allowed on purpose (small trusted team) — see the
        // spec's Role Rules section.
        account.Role = role;
        await _db.SaveChangesAsync();

        return Ok(new UserDto(account.Id, account.Name, account.Username, account.Role.ToString()));
    }
}
