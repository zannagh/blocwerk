// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Sessions by grade for the companion app: a live one in no place, one added afterwards (in a gym or in none), and the
/// caller's live session wherever it is.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. The read takes the key's sync limit, writes its write limit. Every route
/// reads and changes the caller's own rows only; refusals answer as <see cref="GymAnswers"/> says. A live session in no
/// place is kept and ended on <c>/api/v1/me/sessions/{id}/keep</c> and <c>/finish</c>.
/// </remarks>
[ApiController]
[Route("api/v1/me/sessions")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeGradeSessionsController(ISessionService sessions, IProgressionService progression) : ControllerBase
{
    /// <summary>Starts a session in no place (no wall, no gym), ending any session that was still open.</summary>
    [HttpPost("grades")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> StartByGrade([FromBody] DeviceGymSessionRequest? body) =>
        GymAnswers.RunOwnAsync(async () => Ok((await sessions.StartGradeSessionAsync(body?.ClientRequestId)).ToPlacedResponse()));

    /// <summary>Adds a session that is over, in a gym or in none; the same <c>clientRequestId</c> again answers the session it made.</summary>
    [HttpPost("past")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> AddPast([FromBody] PastSessionRequest? body)
    {
        if (body is null || !body.TryStart(out var start))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, PastSessionRequest.StartMessage));
        }

        if (body.Minutes is not { } minutes)
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, PastSessionRequest.MinutesMessage));
        }

        return GymAnswers.RunOwnAsync(async () =>
        {
            var session = await sessions.AddPastSessionAsync(body.GymId, start, minutes, body.ClientRequestId);
            var activity = session.ActivityId is { } activityId ? await progression.GetActivityAsync(activityId) : null;
            return Ok(new PastSessionResponse(session.ToPlacedResponse(), activity?.ToResponse()));
        });
    }

    /// <summary>The caller's live session wherever it is, with its kind of place; 404 when none is open.</summary>
    [HttpGet("/api/v1/sessions/active")]
    [DeviceKeySyncRateLimit]
    public Task<IActionResult> Active() =>
        GymAnswers.RunOwnAsync(async () => await sessions.GetActiveSessionAsync() is { } session
            ? Ok(session.ToPlacedResponse())
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "No session is currently open."));
}
