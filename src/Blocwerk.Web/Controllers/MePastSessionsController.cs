// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>A session of the caller added afterwards, in a gym or in none.</summary>
/// <remarks>
/// A linked device key, or a personal key its owner allowed to log climbs; never cached. Takes the key's write limit and
/// adds to the caller's own history only; refusals answer as <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/me/sessions")]
[Authorize(Policy = BlocwerkPolicies.LoggingApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[LoggingKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
[Tags("MeGradeSessions")]
public sealed class MePastSessionsController(ISessionService sessions, IProgressionService progression) : ControllerBase
{
    /// <summary>Adds a session that is over, in a gym or in none; the same <c>clientRequestId</c> again answers the session it made.</summary>
    [HttpPost("past")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<PastSessionResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> AddPast([FromBody] PastSessionRequest? body)
    {
        if (body is null || !body.TryStart(out var start))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, PastSessionRequest.StartMessage));
        }

        if (body.WallId is not null)
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, PastSessionRequest.WallOnlyOpenMessage));
        }

        if (body.Minutes is not { } minutes)
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, PastSessionRequest.MinutesMessage));
        }

        if (!body.TryBoulders(out var boulders, out var refusal))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, refusal!));
        }

        return GymAnswers.RunOwnAsync(async () =>
        {
            var session = await sessions.AddPastSessionAsync(body.GymId, start, minutes, body.ClientRequestId, boulders);
            var activity = session.ActivityId is { } activityId ? await progression.GetActivityAsync(activityId) : null;
            return Ok(new PastSessionResponse(session.ToPlacedResponse(), activity?.ToResponse()));
        });
    }
}
