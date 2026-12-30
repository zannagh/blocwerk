// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Finding a gym (<see cref="IGymService"/>): the list, the search by name, one gym and those the caller climbs in.</summary>
/// <remarks>
/// A linked device key, or a personal key its owner allowed to log climbs; never cached. Reads take the key's sync limit.
/// </remarks>
[ApiController]
[Route("api/v1/gyms")]
[Authorize(Policy = BlocwerkPolicies.LoggingApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[LoggingKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
[Tags("DeviceGyms")]
public sealed class GymReadsController(IGymService gyms, IGymPreferenceService preferences) : ControllerBase
{
    /// <summary>One page of the gyms, by name: <c>?page=0&amp;limit=20</c> (at most 50 a page, 20 pages).</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGymListPage>(StatusCodes.Status200OK)]
    public Task<IActionResult> List([FromQuery] int page = 0, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        GymAnswers.RunAsync(async () =>
        {
            var result = await gyms.ListAsync(page, limit, ct);
            var stars = await DeviceGymStars.OfAsync(preferences, ct);
            return Ok(new DeviceGymListPage(result.Gyms.Select(g => DeviceGym.From(g, stars)), result.NextPage));
        });

    /// <summary>The duplicate check before adding a gym: <c>?name=</c> (two characters or more) and optionally <c>&amp;town=</c>.</summary>
    [HttpGet("search")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceGym>>(StatusCodes.Status200OK)]
    public Task<IActionResult> Search([FromQuery] string? name, [FromQuery] string? town, CancellationToken ct) =>
        GymAnswers.RunAsync(async () =>
        {
            var found = await gyms.SearchAsync(name, town, ct);
            var stars = await DeviceGymStars.OfAsync(preferences, ct);
            return Ok(found.Select(g => DeviceGym.From(g, stars)));
        });

    /// <summary>The gyms the caller climbs in, by their own climbs, the latest first: <c>?limit=5</c> (1 to 50).</summary>
    [HttpGet("climbed-in")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGymList>(StatusCodes.Status200OK)]
    public Task<IActionResult> ClimbedIn([FromQuery] int limit = 5, CancellationToken ct = default) =>
        GymAnswers.RunAsync(async () =>
        {
            var found = await gyms.ClimbedInAsync(limit, ct);
            var stars = await DeviceGymStars.OfAsync(preferences, ct);
            return Ok(new DeviceGymList(found.Select(g => DeviceGym.From(g, stars))));
        });

    /// <summary>One gym.</summary>
    [HttpGet("{gymId:guid}")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGym>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid gymId, CancellationToken ct) =>
        GymAnswers.RunAsync(async () => await gyms.GetAsync(gymId, ct) is { } gym
            ? Ok(DeviceGym.From(gym, await DeviceGymStars.OfAsync(preferences, ct)))
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, GymService.NotFoundMessage));
}
