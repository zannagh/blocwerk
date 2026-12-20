// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Logging by grade in a gym for the companion app (<see cref="IGymAscentService"/>): the caller's own climbs there, and
/// a session in the gym (<see cref="ISessionService"/>).
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Reads take the key's sync limit, writes its write limit. Every route reads
/// and changes the caller's own rows only; refusals answer as <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymAscentsController(IGymAscentService ascents, ISessionService sessions, IProgressionService progression) : ControllerBase
{
    /// <summary>One page of the caller's climbs in the gym, newest first: <c>?page=0&amp;limit=20</c> (at most 50 a page, 20 pages).</summary>
    [HttpGet("ascents")]
    [DeviceKeySyncRateLimit]
    public Task<IActionResult> List(Guid gymId, [FromQuery] int page = 0, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        GymAnswers.RunAsync(async () =>
        {
            var result = await ascents.ListMineAsync(gymId, page, limit, ct);
            return Ok(new { ascents = result.Ascents.Select(DeviceGymAscent.From), nextPage = result.NextPage });
        });

    /// <summary>Logs a climb by its grade; the same <c>clientRequestId</c> again answers the climb it made.</summary>
    [HttpPost("ascents")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Log(Guid gymId, [FromBody] DeviceGymAscentRequest? body, CancellationToken ct)
    {
        if (!Enum.TryParse<AttemptType>(body?.Type, ignoreCase: true, out var type) || int.TryParse(body?.Type, out _))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "type must be Attempt, Send or Flash."));
        }

        return GymAnswers.RunAsync(async () =>
            Ok(DeviceGymAscent.From(await ascents.LogAsync(gymId, body!.Grade, type, body.LoggedAt, body.ClientRequestId, ct))));
    }

    /// <summary>Deletes one of the caller's climbs in the gym.</summary>
    [HttpDelete("ascents/{ascentId:guid}")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Delete(Guid gymId, Guid ascentId, CancellationToken ct) =>
        GymAnswers.RunAsync(async () => await ascents.DeleteMineAsync(gymId, ascentId, ct)
            ? NoContent()
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Climb not found."));

    /// <summary>Starts a session in the gym, ending any session that was still open.</summary>
    [HttpPost("sessions")]
    [DeviceKeyWriteRateLimit]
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
