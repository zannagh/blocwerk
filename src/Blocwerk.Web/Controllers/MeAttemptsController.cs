using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Access;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Activities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>The caller's boulder attempts.</summary>
/// <remarks>
/// Antiforgery does not apply: the <c>[Authorize]</c> below pins the API-key scheme and nothing
/// else, so a browser cookie can never authorize these routes and there is no ambient credential to
/// forge with. <c>[IgnoreAntiforgeryToken]</c> states that in code rather than in a comment.
/// </remarks>
[ApiController]
[Route("api/v1/me/attempts")]
[Authorize(Policy = BlocwerkPolicies.UserApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[Produces("application/json")]
[IgnoreAntiforgeryToken]
public sealed class MeAttemptsController : ControllerBase
{
    /// <summary>Verbatim message the Core service uses for its membership guard.</summary>
    private const string NotAWallMember = "Only wall members can do this";

    /// <summary>The refusal of a climb sent with a past session and a time of its own.</summary>
    public const string PastWithTimeMessage = "A climb in a past session takes its time from the session; send no timestamp.";

    private readonly IAttemptService attemptService;

    public MeAttemptsController(IAttemptService attemptService)
    {
        this.attemptService = attemptService;
    }

    /// <summary>All of the caller's attempts, optionally narrowed to one wall.</summary>
    [HttpGet]
    public async Task<IActionResult> GetMine([FromQuery] Guid? wallId)
    {
        var attempts = await attemptService.GetMyAttemptsAsync(wallId);
        return Ok(attempts.Select(a => a.ToResponse()).ToList());
    }

    /// <summary>
    /// Logs an attempt. Repeating a call with the same <c>clientRequestId</c> returns the stored
    /// attempt rather than creating a second one, so a retry after a timeout is safe.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<AttemptResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Log([FromBody] LogAttemptApiRequest request)
    {
        if (request.BoulderId == Guid.Empty)
        {
            return BadRequest(new ApiErrorResponse("A boulderId is required."));
        }

        var pickedTime = request.TimeIsWallClock == true;
        if (pickedTime && request.Timestamp is null)
        {
            return BadRequest(new ApiErrorResponse("A timestamp is required for a picked climb date."));
        }

        if (request.PastSessionId is not null && request.Timestamp is not null)
        {
            return BadRequest(new ApiErrorResponse(PastWithTimeMessage));
        }

        try
        {
            var attempt = request.PastSessionId is { } pastSessionId
                ? await attemptService.LogPastAttemptAsync(request.BoulderId, request.Type, pastSessionId, request.ClientRequestId, request.Laps)
                : await attemptService.LogAttemptAsync(
                    request.BoulderId,
                    request.Type,
                    request.Notes,
                    request.ClientRequestId,
                    request.Timestamp,
                    startsSession: !pickedTime,
                    timeIsWallClock: pickedTime,
                    laps: request.Laps);

            return Ok(attempt.ToResponse());
        }
        catch (TermsNotAcceptedException)
        {
            return OfflineActionRunner.TermsRefusal();
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse("Not allowed on this boulder."));
        }
        catch (ArgumentOutOfRangeException ex)
        {
            // An empty clientRequestId, or laps out of range.
            return BadRequest(new ApiErrorResponse(ex.Message));
        }
        catch (InvalidOperationException ex) when (ex.Message is NotAWallMember or GymClimberAccess.NotNow)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(ex.Message));
        }
        catch (InvalidOperationException ex) when (ex.Message == AttemptService.DraftNotLoggableMessage)
        {
            // A draft is not climbable until it is published.
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(ex.Message));
        }
        catch (UserFacingException ex)
        {
            // A boulder that was not where the past session was.
            return BadRequest(new ApiErrorResponse(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            // "Boulder not found", "Past session not found.".
            return NotFound(new ApiErrorResponse(ex.Message));
        }
    }

    /// <summary>Moves one of the caller's ticks to another day or time; Undo is the same call with the answer's old time.</summary>
    [HttpPut("{id:guid}/time")]
    [ProducesResponseType<MovedLogResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Move(Guid id, [FromBody] MoveLogRequest request, [FromServices] ILogMoveService moves, CancellationToken ct) =>
        LogMoveAnswers.RunAsync(request, to => moves.MoveAttemptAsync(id, to, ct));

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id)
    {
        try
        {
            await attemptService.DeleteAttemptAsync(id);
            return NoContent();
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse("Not your attempt."));
        }
        catch (InvalidOperationException ex)
        {
            return NotFound(new ApiErrorResponse(ex.Message));
        }
    }
}
