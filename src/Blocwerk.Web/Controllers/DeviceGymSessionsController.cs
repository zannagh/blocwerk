// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>The caller's session in a gym, for the companion app (<see cref="ISessionService"/>).</summary>
/// <remarks>
/// A linked device key only, never cached. The read takes the key's sync limit, writes its write limit. Every route reads
/// and changes the caller's own session only; refusals answer as <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
[Tags("DeviceGymAscents")]
public sealed class DeviceGymSessionsController(ISessionService sessions, IProgressionService progression) : ControllerBase
{
    /// <summary>Starts a session in the gym, ending any session that was still open.</summary>
    [HttpPost("sessions")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> StartSession(Guid gymId, [FromBody] DeviceGymSessionRequest? body) =>
        GymAnswers.RunAsync(async () => Ok((await sessions.StartGymSessionAsync(gymId, body?.ClientRequestId)).ToResponse()));

    /// <summary>The caller's live session when it is in a gym, whichever gym; 404 when none is open or it is on a wall.</summary>
    [HttpGet("/api/v1/gyms/sessions/active")]
    [DeviceKeySyncRateLimit]
    public Task<IActionResult> ActiveSession() =>
        GymAnswers.RunAsync(async () => await sessions.GetActiveSessionAsync() is { GymId: not null } session
            ? Ok(session.ToResponse())
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "No gym session is currently open."));

    /// <summary>"Still climbing": inactivity of this session in the gym counts from now.</summary>
    [HttpPost("sessions/{sessionId:guid}/keep")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> KeepSession(Guid gymId, Guid sessionId) =>
        GymAnswers.RunAsync(async () => await sessions.KeepSessionAsync(sessionId, gymId) switch
        {
            { Session: { } session } => Ok(session.ToResponse()),
            { Refusal: { } refusal } => DeviceWallRefusal.Refused(StatusCodes.Status409Conflict, refusal),
            _ => DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Session not found."),
        });

    /// <summary>Ends this session of the caller in the gym; a repeat answers the same again.</summary>
    [HttpPost("sessions/{sessionId:guid}/finish")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<SessionFinishResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> FinishSession(Guid gymId, Guid sessionId) =>
        GymAnswers.RunAsync(async () =>
        {
            if (await sessions.FinishSessionAsync(sessionId, gymId) is not { } session)
            {
                return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Session not found.");
            }

            var activity = session.ActivityId is { } activityId ? await progression.GetActivityAsync(activityId) : null;
            return Ok(new SessionFinishResponse(session.ToResponse(), session.AutoClosed, activity?.ToResponse()));
        });
}
