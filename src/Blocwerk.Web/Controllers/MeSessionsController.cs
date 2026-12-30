using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The caller's climbing sessions. The domain services resolve "the caller" from the principal,
/// and an API-key principal carries the same identity claims as its owner's cookie principal, so
/// nothing here has to pass a user id.
/// </summary>
/// <remarks>
/// Antiforgery does not apply: the <c>[Authorize]</c> below pins the API-key scheme and nothing
/// else, so a browser cookie can never authorize these routes and there is no ambient credential to
/// forge with. <c>[IgnoreAntiforgeryToken]</c> states that in code rather than in a comment.
/// </remarks>
[ApiController]
[Route("api/v1/me/sessions")]
[Authorize(Policy = BlocwerkPolicies.UserApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[Produces("application/json")]
[IgnoreAntiforgeryToken]
public sealed class MeSessionsController : ControllerBase
{
    private readonly ISessionService sessionService;

    public MeSessionsController(ISessionService sessionService)
    {
        this.sessionService = sessionService;
    }

    /// <summary>
    /// The live wall session, or 404 when none is open. A session in a gym or in no place is not answered here: these
    /// routes always name a wall. Any session is read at <c>GET /api/v1/sessions/active</c>.
    /// </summary>
    [HttpGet("active")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActive()
    {
        var session = await sessionService.GetActiveSessionAsync();
        if (session is null or { WallId: null })
        {
            return NotFound(new ApiErrorResponse("No session is currently open."));
        }

        return Ok(session.ToResponse());
    }

    /// <summary>Starts a session on a wall, ending any session that was still open.</summary>
    [HttpPost]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Start([FromBody] StartSessionRequest request)
    {
        if (request.WallId == Guid.Empty)
        {
            return BadRequest(new ApiErrorResponse("A wallId is required."));
        }

        if (request.ClientRequestId == Guid.Empty)
        {
            return BadRequest(new ApiErrorResponse(ClientRequestIds.EmptyMessage));
        }

        try
        {
            var session = await sessionService.StartSessionAsync(request.WallId, request.ClientRequestId);
            return Ok(session.ToResponse());
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse("Not allowed on this wall."));
        }
        catch (ArgumentOutOfRangeException ex)
        {
            // A clientRequestId already used for another session.
            return BadRequest(new ApiErrorResponse(ex.Message));
        }
        catch (UserFacingException ex)
        {
            // A past session is still open for logging: the answer says where to finish it.
            return Conflict(new ApiErrorResponse(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            // "Wall not found" — also raised for a wall the caller cannot see, by design.
            return NotFound(new ApiErrorResponse(ex.Message));
        }
    }

    /// <summary>Ends the live session. Idempotent: ending nothing is still a success.</summary>
    [HttpPost("end")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> End()
    {
        await sessionService.EndSessionAsync();
        return NoContent();
    }
}
