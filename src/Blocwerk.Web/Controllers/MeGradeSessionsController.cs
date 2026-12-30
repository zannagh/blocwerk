// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Sessions by grade for the companion app: a live one in no place, and the caller's live session wherever it is. One added
/// afterwards is <see cref="MePastSessionsController"/>.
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
public sealed class MeGradeSessionsController(ISessionService sessions) : ControllerBase
{
    /// <summary>Starts a session in no place (no wall, no gym), ending any session that was still open.</summary>
    [HttpPost("grades")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<PlacedSessionResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> StartByGrade([FromBody] DeviceGymSessionRequest? body) =>
        GymAnswers.RunOwnAsync(async () => Ok((await sessions.StartGradeSessionAsync(body?.ClientRequestId)).ToPlacedResponse()));

    /// <summary>The caller's live session wherever it is, with its kind of place; 404 when none is open.</summary>
    [HttpGet("/api/v1/sessions/active")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<PlacedSessionResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Active() =>
        GymAnswers.RunOwnAsync(async () => await sessions.GetActiveSessionAsync() is { } session
            ? Ok(session.ToPlacedResponse())
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "No session is currently open."));
}
