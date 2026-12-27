// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// A past session of the caller left open for logging: climbs sent with its id take its day until it is finished. One at a
/// time; while it is open no live session starts.
/// </summary>
/// <remarks>As <see cref="MePastSessionsController"/>: a key that may log climbs, never cached, the caller's own history only.</remarks>
[ApiController]
[Route("api/v1/me/sessions")]
[Authorize(Policy = BlocwerkPolicies.LoggingApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[LoggingKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
[Tags("MeGradeSessions")]
public sealed class MePastLoggingController(ISessionService sessions) : ControllerBase
{
    /// <summary>
    /// Adds a session that is over, on a home wall, in a gym or in none, and leaves it open for logging. An own session of
    /// the same place and overlapping time is opened instead. Refused while a session runs or another is open for logging.
    /// </summary>
    [HttpPost("past/open")]
    [ProducesResponseType<PlacedSessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Open([FromBody] PastSessionRequest? body)
    {
        var refusal = body is null || !body.TryStart(out _) ? PastSessionRequest.StartMessage
            : body.Minutes is null ? PastSessionRequest.MinutesMessage
            : body.Boulders is { Count: > 0 } ? PastSessionRequest.NoBouldersOnOpenMessage
            : null;
        if (refusal is not null)
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, refusal));
        }

        body!.TryStart(out var start);
        return GymAnswers.RunOwnAsync(async () =>
        {
            try
            {
                var session = await sessions.OpenPastSessionAsync(body.GymId, body.WallId, start, body.Minutes!.Value, body.ClientRequestId);
                return Ok(session.ToPlacedResponse());
            }
            catch (InvalidOperationException ex) when (ex.Message == SessionService.PastWallMessage)
            {
                return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, ex.Message);
            }
        });
    }

    /// <summary>The caller's past session open for logging; 404 when there is none.</summary>
    [HttpGet("logging")]
    [ProducesResponseType<PlacedSessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [DeviceKeySyncRateLimit]
    public Task<IActionResult> Logging() =>
        GymAnswers.RunOwnAsync(async () => await sessions.GetLoggingSessionAsync() is { } session
            ? Ok(session.ToPlacedResponse())
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "No past session is open for logging."));

    /// <summary>Finishes logging one of the caller's past sessions; safe to repeat. Climbs that name it are still taken.</summary>
    [HttpPost("{sessionId:guid}/finish-logging")]
    [ProducesResponseType<PlacedSessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> FinishLogging(Guid sessionId) =>
        GymAnswers.RunOwnAsync(async () => await sessions.FinishLoggingAsync(sessionId) is { } session
            ? Ok(session.ToPlacedResponse())
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Session not found."));

    /// <summary>
    /// Changes the day, start or length of one of the caller's sessions added afterwards; its climbs move with it. Undo is
    /// the same call with the answer's <c>from</c>, offered only when <c>canUndo</c>.
    /// </summary>
    [HttpPut("{sessionId:guid}/time")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<PastSessionTimeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> ChangeTime(
        Guid sessionId,
        [FromBody] PastSessionTimeRequest? body,
        [FromServices] IPastSessionChangeService changes,
        CancellationToken ct)
    {
        if ((body ?? new PastSessionTimeRequest()).Refusal(out var start) is { } refusal)
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, refusal));
        }

        return GymAnswers.RunOwnAsync(async () =>
        {
            try
            {
                return await changes.ChangeAsync(sessionId, start, body!.Minutes!.Value, ct) is { } changed
                    ? Ok(PastSessionTimeResponse.Of(changed))
                    : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Session not found.");
            }
            catch (PastSessionSectionClosedException ex)
            {
                return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, ex.Message);
            }
            catch (PastSessionConflictException ex)
            {
                return DeviceWallRefusal.Refused(StatusCodes.Status409Conflict, ex.Message);
            }
        });
    }
}
