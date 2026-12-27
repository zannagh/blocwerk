// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services.Activities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// All of the caller's climbs logged by grade, whichever gym: also those of a gym that was deleted since, which no gym
/// route reaches any more.
/// </summary>
/// <remarks>A linked device key, or a personal key its owner allowed to log climbs; never cached. The read takes the key's sync limit, the delete its write limit.</remarks>
[ApiController]
[Route("api/v1/me/gym-ascents")]
[Authorize(Policy = BlocwerkPolicies.LoggingApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[LoggingKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeGymAscentsController(IGymAscentService ascents) : ControllerBase
{
    /// <summary>One page of the caller's climbs, newest first: <c>?page=0&amp;limit=20</c> (at most 50 a page, 20 pages). <c>gymId</c> is null once the gym was deleted.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    public Task<IActionResult> List([FromQuery] int page = 0, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        GymAnswers.RunAsync(async () =>
        {
            var result = await ascents.ListMineAsync(null, page, limit, ct);
            return Ok(new { ascents = result.Ascents.Select(DeviceGymAscent.From), nextPage = result.NextPage });
        });

    /// <summary>Deletes one of the caller's climbs, whichever gym it was logged in.</summary>
    /// <summary>Moves one of the caller's climbs to another day or time; Undo is the same call with the answer's old time.</summary>
    [HttpPut("{ascentId:guid}/time")]
    [ProducesResponseType<MovedLogResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Move(Guid ascentId, [FromBody] MoveLogRequest request, [FromServices] ILogMoveService moves, CancellationToken ct) =>
        LogMoveAnswers.RunAsync(request, to => moves.MoveAscentAsync(ascentId, to, ct));

    [HttpDelete("{ascentId:guid}")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Delete(Guid ascentId, CancellationToken ct) =>
        GymAnswers.RunAsync(async () => await ascents.DeleteMineAsync(null, ascentId, ct)
            ? NoContent()
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Climb not found."));
}
