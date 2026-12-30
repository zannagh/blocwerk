// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>The caller's climbs logged by grade in no gym: outdoors, in a gym the app does not list, anywhere.</summary>
/// <remarks>
/// A linked device key, or a personal key its owner allowed to log climbs; never cached. The read takes the key's sync
/// limit, writes its write limit. Every route reads and changes the caller's own rows only; refusals answer as <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/me/grade-ascents")]
[Authorize(Policy = BlocwerkPolicies.LoggingApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[LoggingKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeGradeAscentsController(IGymAscentService ascents) : ControllerBase
{
    /// <summary>One page of the caller's climbs logged without a gym, newest first: <c>?page=0&amp;limit=20</c> (at most 50 a page, 20 pages).</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGymAscentPage>(StatusCodes.Status200OK)]
    public Task<IActionResult> List([FromQuery] int page = 0, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        GymAnswers.RunOwnAsync(async () =>
        {
            var result = await ascents.ListWithoutGymAsync(page, limit, ct);
            return Ok(new DeviceGymAscentPage(result.Ascents.Select(DeviceGymAscent.From), result.NextPage));
        });

    /// <summary>Logs a climb by its grade, in no gym; the same <c>clientRequestId</c> again answers the climb it made.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGymAscent>(StatusCodes.Status200OK)]
    public Task<IActionResult> Log([FromBody] DeviceGymAscentRequest? body, CancellationToken ct)
    {
        if (!GymAnswers.IsType(body?.Type, out var type))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, GymAnswers.TypeMessage));
        }

        return GymAnswers.RunOwnAsync(async () =>
            Ok(DeviceGymAscent.From(await ascents.LogAsync(null, body!.Grade, type, body.LoggedAt, body.ClientRequestId, body.SessionId, ct))));
    }

    /// <summary>Deletes one of the caller's climbs logged without a gym.</summary>
    [HttpDelete("{ascentId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Delete(Guid ascentId, CancellationToken ct) =>
        GymAnswers.RunOwnAsync(async () => await ascents.DeleteWithoutGymAsync(ascentId, ct)
            ? NoContent()
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Climb not found."));
}
