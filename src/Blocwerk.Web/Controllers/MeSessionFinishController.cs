// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Ending one particular session and learning which history entry it became, for the companion app.</summary>
/// <remarks>A linked device key only, never cached, under the per-key write limit.</remarks>
[ApiController]
[Route("api/v1/me/sessions")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeSessionFinishController : ControllerBase
{
    private readonly ISessionService sessions;
    private readonly IProgressionService progression;

    public MeSessionFinishController(ISessionService sessions, IProgressionService progression)
    {
        this.sessions = sessions;
        this.progression = progression;
    }

    /// <summary>Ends this session; a repeat answers the same again.</summary>
    [HttpPost("{sessionId:guid}/finish")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<SessionFinishResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Finish(Guid sessionId)
    {
        if (await sessions.FinishSessionAsync(sessionId) is not { } session)
        {
            return NotFound(new ApiErrorResponse("Session not found."));
        }

        var activity = session.ActivityId is { } activityId ? await progression.GetActivityAsync(activityId) : null;
        return Ok(new SessionFinishResponse(session.ToResponse(), session.AutoClosed, activity?.ToResponse()));
    }
}
