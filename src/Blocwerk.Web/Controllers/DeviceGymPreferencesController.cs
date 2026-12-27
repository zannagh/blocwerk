// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The caller's own settings of a gym in the companion app: the star, and the filter left on its map (<see cref="IGymPreferenceService"/>).
/// </summary>
/// <remarks>
/// A linked device key only, never cached; a tablet is refused. Nobody else's star or filter is ever read or written here. Refusals as
/// <see cref="GymAnswers"/>: 404 for a gym the caller may not read when starring it or saving a filter; taking either back always works.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
[Tags("DeviceGyms")]
public sealed class DeviceGymPreferencesController(IGymPreferenceService preferences) : ControllerBase
{
    /// <summary>Stars the gym or takes the star back: <c>{ "favourite": true }</c>. Saying what already is changes nothing.</summary>
    [HttpPut("favourite")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGymFavourite>(StatusCodes.Status200OK)]
    public Task<IActionResult> SetFavourite(Guid gymId, [FromBody] DeviceGymFavouriteRequest? body, CancellationToken ct) =>
        body?.Favourite is not { } on
            ? Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "favourite must be true or false."))
            : GymAnswers.RunOwnAsync(async () =>
            {
                await preferences.SetFavouriteAsync(gymId, on, ct);
                return Ok(new DeviceGymFavourite(gymId, on));
            });

    /// <summary>The filter the caller left on the gym's map; 204 when none is kept.</summary>
    [HttpGet("map-filter")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGymMapFilter>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> GetFilter(Guid gymId, CancellationToken ct) =>
        GymAnswers.RunOwnAsync(async () => await preferences.FilterAsync(gymId, ct) is { } filter
            ? Ok(DeviceGymMapFilter.Of(filter))
            : NoContent());

    /// <summary>Keeps the caller's filter on the gym's map, replacing the one before; an empty one takes it away, as does DELETE.</summary>
    [HttpPut("map-filter")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGymMapFilter>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> SaveFilter(Guid gymId, [FromBody] DeviceGymMapFilter? body, CancellationToken ct) =>
        GymAnswers.RunOwnAsync(async () =>
        {
            await preferences.SaveFilterAsync(gymId, body?.ToMemory(), ct);
            return await preferences.FilterAsync(gymId, ct) is { } kept ? Ok(DeviceGymMapFilter.Of(kept)) : NoContent();
        });

    /// <summary>Takes the caller's filter on the gym's map away, also where the gym is no longer readable to them.</summary>
    [HttpDelete("map-filter")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> ClearFilter(Guid gymId, CancellationToken ct) =>
        GymAnswers.RunOwnAsync(async () =>
        {
            await preferences.SaveFilterAsync(gymId, null, ct);
            return NoContent();
        });
}
