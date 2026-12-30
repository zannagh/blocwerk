// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Today's project and "still climbing" of the caller's own live session, for the companion app.</summary>
/// <remarks>A linked device key only, never cached, under the per-key write limit.</remarks>
[ApiController]
[Route("api/v1/me/sessions")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeSessionEditController : ControllerBase
{
    private readonly ISessionService sessions;

    public MeSessionEditController(ISessionService sessions)
    {
        this.sessions = sessions;
    }

    /// <summary>Sets, replaces or clears (<c>boulderId: null</c>) the session's project.</summary>
    [HttpPut("{sessionId:guid}/project")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetProject(Guid sessionId, [FromBody] SessionProjectRequest request) =>
        Answer(await sessions.SetProjectAsync(sessionId, request.BoulderId));

    /// <summary>"Still climbing": inactivity counts from now.</summary>
    [HttpPost("{sessionId:guid}/keep")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Keep(Guid sessionId) => Answer(await sessions.KeepSessionAsync(sessionId));

    private IActionResult Answer(SessionEdit edit) => edit switch
    {
        { Session: { } session } => Ok(session.ToResponse()),
        { Refusal: { } refusal } => Conflict(new ApiErrorResponse(refusal)),
        _ => NotFound(new ApiErrorResponse("Session not found.")),
    };
}
