// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Logging by grade in a gym (<see cref="IGymAscentService"/>): the caller's own climbs there. A session in the gym is
/// <see cref="DeviceGymSessionsController"/>.
/// </summary>
/// <remarks>
/// A linked device key, or a personal key its owner allowed to log climbs; never cached. Reads take the key's sync limit, writes its write limit. Every route reads
/// and changes the caller's own rows only; refusals answer as <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}")]
[Authorize(Policy = BlocwerkPolicies.LoggingApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[LoggingKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymAscentsController(IGymAscentService ascents) : ControllerBase
{
    /// <summary>One page of the caller's climbs in the gym, newest first: <c>?page=0&amp;limit=20</c> (at most 50 a page, 20 pages).</summary>
    [HttpGet("ascents")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGymAscentPage>(StatusCodes.Status200OK)]
    public Task<IActionResult> List(Guid gymId, [FromQuery] int page = 0, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        GymAnswers.RunAsync(async () =>
        {
            var result = await ascents.ListMineAsync(gymId, page, limit, ct);
            return Ok(new DeviceGymAscentPage(result.Ascents.Select(DeviceGymAscent.From), result.NextPage));
        });

    /// <summary>Logs a climb by its grade; the same <c>clientRequestId</c> again answers the climb it made.</summary>
    [HttpPost("ascents")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGymAscent>(StatusCodes.Status200OK)]
    public Task<IActionResult> Log(Guid gymId, [FromBody] DeviceGymAscentRequest? body, CancellationToken ct)
    {
        if (!GymAnswers.IsType(body?.Type, out var type))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, GymAnswers.TypeMessage));
        }

        return GymAnswers.RunAsync(async () =>
            Ok(DeviceGymAscent.From(await ascents.LogAsync(gymId, body!.Grade, type, body.LoggedAt, body.ClientRequestId, body.SessionId, ct))));
    }

    /// <summary>Deletes one of the caller's climbs in the gym.</summary>
    [HttpDelete("ascents/{ascentId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Delete(Guid gymId, Guid ascentId, CancellationToken ct) =>
        GymAnswers.RunAsync(async () => await ascents.DeleteMineAsync(gymId, ascentId, ct)
            ? NoContent()
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Climb not found."));
}
