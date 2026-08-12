using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TeamChallengeHub.Api.Data.Entities;
using TeamChallengeHub.Api.DTOs;
using TeamChallengeHub.Api.Extensions;
using TeamChallengeHub.Api.Services;

namespace TeamChallengeHub.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/challenges")]
public class ChallengesController : ControllerBase
{
    private readonly IChallengeService _challengeService;
    private readonly IAiDraftService _aiDraftService;

    public ChallengesController(IChallengeService challengeService, IAiDraftService aiDraftService)
    {
        _challengeService = challengeService;
        _aiDraftService = aiDraftService;
    }

    [HttpGet]
    public async Task<ActionResult<List<ChallengeDto>>> GetAll([FromQuery] ChallengeStatus? status, [FromQuery] int? userId)
    {
        var challenges = await _challengeService.GetAllAsync(status, userId);
        return Ok(challenges.Select(ToDto).ToList());
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<ChallengeDto>> GetById(int id)
    {
        var challenge = await _challengeService.GetByIdAsync(id);
        return challenge is null ? NotFound() : Ok(ToDto(challenge));
    }

    [HttpPost]
    public async Task<ActionResult<ChallengeDto>> Create(CreateChallengeRequest request)
    {
        var userId = User.GetUserId();
        var challenge = await _challengeService.CreateAsync(request.Title, request.RawNotes, userId);
        return CreatedAtAction(nameof(GetById), new { id = challenge.Id }, ToDto(challenge));
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<ChallengeDto>> Update(int id, UpdateChallengeRequest request)
    {
        var denied = await DenyIfCannotEdit(id);
        if (denied is not null) return denied;

        var challenge = await _challengeService.UpdateAsync(id, request.Title, request.ProblemStatement);
        return challenge is null ? NotFound() : Ok(ToDto(challenge));
    }

    [HttpPost("{id}/draft-problem-statement")]
    public async Task<ActionResult<DraftProblemStatementResponse>> DraftProblemStatement(int id)
    {
        var challenge = await _challengeService.GetByIdAsync(id);
        if (challenge is null) return NotFound();

        try
        {
            var draft = await _aiDraftService.DraftProblemStatementAsync(challenge.RawNotes);
            return Ok(new DraftProblemStatementResponse(draft));
        }
        catch (AiDraftUnavailableException ex)
        {
            // Nothing is persisted by this endpoint, so a failure costs the user
            // one click and leaves no partial state. The message is user-facing.
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }

    [HttpPost("{id}/draft-solution-options")]
    public async Task<ActionResult<DraftSolutionOptionsResponse>> DraftSolutionOptions(int id)
    {
        var challenge = await _challengeService.GetByIdAsync(id);
        if (challenge is null) return NotFound();
        if (challenge.ProblemStatement is null) return BadRequest(new { error = "Challenge has no accepted problem statement yet." });

        try
        {
            var options = await _aiDraftService.DraftSolutionOptionsAsync(challenge.ProblemStatement);
            return Ok(new DraftSolutionOptionsResponse(options));
        }
        catch (AiDraftUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }

    [HttpPost("{id}/options")]
    public async Task<ActionResult<SolutionOptionDto>> AddOption(int id, CreateSolutionOptionRequest request)
    {
        var denied = await DenyIfCannotEdit(id);
        if (denied is not null) return denied;

        var (option, error) = await _challengeService.AddOptionAsync(id, request.Text);
        if (option is null)
        {
            if (error == "Challenge not found") return NotFound();
            return Conflict(new { error });
        }

        return CreatedAtAction(nameof(GetById), new { id },
            new SolutionOptionDto(option.Id, option.Text, option.IsSelected, option.CreatedAt));
    }

    [HttpPut("{id}/options/{optionId}/select")]
    public async Task<ActionResult<ChallengeDto>> SelectOption(int id, int optionId)
    {
        var denied = await DenyIfCannotEdit(id);
        if (denied is not null) return denied;

        var (success, error) = await _challengeService.SelectOptionAsync(id, optionId);
        if (!success)
        {
            if (error is "Challenge not found" or "Option not found") return NotFound();
            return Conflict(new { error });
        }

        var challenge = await _challengeService.GetByIdAsync(id);
        return Ok(ToDto(challenge!));
    }

    [HttpPut("{id}/status")]
    public async Task<ActionResult<ChallengeDto>> UpdateStatus(int id, StatusUpdateRequest request)
    {
        if (!Enum.TryParse<ChallengeStatus>(request.Status, out var newStatus) || !Enum.IsDefined(newStatus))
            return BadRequest(new { error = $"Unknown status: {request.Status}" });

        var (success, error) = await _challengeService.UpdateStatusAsync(id, newStatus);
        if (!success)
        {
            if (error == "Challenge not found") return NotFound();
            return Conflict(new { error });
        }

        var challenge = await _challengeService.GetByIdAsync(id);
        return Ok(ToDto(challenge!));
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var denied = await DenyIfCannotEdit(id);
        if (denied is not null) return denied;

        var (success, _) = await _challengeService.DeleteAsync(id);
        return success ? NoContent() : NotFound();
    }

    [HttpDelete("{id}/options/{optionId}")]
    public async Task<IActionResult> DeleteOption(int id, int optionId)
    {
        var denied = await DenyIfCannotEdit(id);
        if (denied is not null) return denied;

        var (success, error) = await _challengeService.DeleteOptionAsync(id, optionId);
        if (!success)
        {
            if (error is "Challenge not found" or "Option not found") return NotFound();
            return Conflict(new { error });
        }

        return NoContent();
    }

    /// <summary>
    /// Content writes are owner-or-admin; the workflow (status transitions) is
    /// shared, so this is deliberately not called from UpdateStatus. Returns null
    /// when the caller may proceed, otherwise the result to return: 404 for a
    /// challenge that doesn't exist, 403 for one that belongs to someone else.
    /// </summary>
    // ponytail: costs a second read — the action then loads the challenge again
    // through the service. Fine at this scale; push the check into
    // IChallengeService if the extra query ever shows up in a trace.
    private async Task<ActionResult?> DenyIfCannotEdit(int challengeId)
    {
        var challenge = await _challengeService.GetByIdAsync(challengeId);
        if (challenge is null) return NotFound();
        if (User.IsInRole("Admin")) return null;

        return challenge.SubmittedByUserId == User.GetUserId() ? null : Forbid();
    }

    private static ChallengeDto ToDto(Challenge challenge) => new(
        challenge.Id,
        challenge.Title,
        challenge.RawNotes,
        challenge.ProblemStatement,
        challenge.Status.ToString(),
        challenge.SubmittedByUserId,
        // Every caller reaches this through a query that Includes the author, so
        // the fallback is the nullable-navigation compiler contract rather than a
        // reachable state. The integration tests are what keep it unreachable.
        challenge.SubmittedByUser?.Name ?? string.Empty,
        challenge.CreatedAt,
        challenge.UpdatedAt,
        challenge.Options.Select(o => new SolutionOptionDto(o.Id, o.Text, o.IsSelected, o.CreatedAt)).ToList()
    );
}
