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
    /// <remarks>A range of the gym's levels is answered only with <c>levels=true</c>.</remarks>
    [HttpGet("map-filter")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGymMapFilter>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> GetFilter(Guid gymId, [FromQuery] bool levels = false, CancellationToken ct = default) =>
        GymAnswers.RunOwnAsync(() => KeptAsync(gymId, levels, ct));

    /// <summary>Keeps the caller's filter on the gym's map, replacing the one before; an empty one takes it away, as does DELETE.</summary>
    /// <remarks>Without <c>levels=true</c> or a level in the body, kept levels stay unless a grade replaces them.</remarks>
    [HttpPut("map-filter")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGymMapFilter>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> SaveFilter(
        Guid gymId, [FromBody] DeviceGymMapFilter? body, [FromQuery] bool levels = false, CancellationToken ct = default) =>
        GymAnswers.RunOwnAsync(async () =>
        {
            // A body that holds a level says it as well as the question does.
            var speaks = levels || body?.ToMemory().HasLevels == true;
            await preferences.SaveFilterAsync(gymId, await ToKeepAsync(gymId, body?.ToMemory(), speaks, ct), ct);
            return await KeptAsync(gymId, speaks, ct);
        });

    /// <summary>Takes the caller's filter on the gym's map away, also where the gym is no longer readable to them.</summary>
    /// <remarks>Without <c>levels=true</c> a kept range of levels stays while the gym is readable.</remarks>
    [HttpDelete("map-filter")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> ClearFilter(Guid gymId, [FromQuery] bool levels = false, CancellationToken ct = default) =>
        GymAnswers.RunOwnAsync(async () =>
        {
            await ForgetAsync(gymId, levels, ct);
            return NoContent();
        });

    // What is kept, as this app reads it: without the levels unless it speaks of them.
    private async Task<IActionResult> KeptAsync(Guid gymId, bool levels, CancellationToken ct)
    {
        var kept = await preferences.FilterAsync(gymId, ct);
        var shown = levels ? kept : kept?.WithoutLevels();
        return shown is { IsEmpty: false } ? Ok(DeviceGymMapFilter.Of(shown)) : NoContent();
    }

    // An app that does not speak of levels never saw the kept ones: without grades of its own it leaves them as they are.
    private async Task<GymFilterMemory?> ToKeepAsync(Guid gymId, GymFilterMemory? sent, bool levels, CancellationToken ct)
    {
        if (levels || !string.IsNullOrWhiteSpace(sent?.From) || !string.IsNullOrWhiteSpace(sent?.To))
        {
            return sent;
        }

        return await preferences.FilterAsync(gymId, ct) is { HasLevels: true } kept
            ? new GymFilterMemory(sent?.Colors ?? [], kept.From, kept.To, sent?.Like)
            : sent;
    }

    // Taking the filter away from such an app leaves the kept levels too, while the gym is still readable.
    private async Task ForgetAsync(Guid gymId, bool levels, CancellationToken ct)
    {
        if (!levels && await preferences.FilterAsync(gymId, ct) is { HasLevels: true } kept)
        {
            try
            {
                await preferences.SaveFilterAsync(gymId, new GymFilterMemory([], kept.From, kept.To, null), ct);
                return;
            }
            catch (InvalidOperationException ex) when (ex.Message == GymService.NotFoundMessage)
            {
                // A gym the caller can't read any more keeps nothing.
            }
        }

        await preferences.SaveFilterAsync(gymId, null, ct);
    }
}
