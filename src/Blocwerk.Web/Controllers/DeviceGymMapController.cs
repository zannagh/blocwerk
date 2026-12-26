// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>A gym's published map in the companion app: never a floor plan's picture, a draft or a version number.</summary>
/// <remarks>Key, limit and refusals as <see cref="DeviceGymSectionsController"/>.</remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/map")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymMapController(IGymService gyms, IGymMapService maps, ISectionBoulderService boulders) : ControllerBase
{
    /// <summary>The published map with its open sections, and the boulders standing in the gym.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGymMapResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid gymId, CancellationToken ct) =>
        GymAnswers.RunAsync(
            async () => await gyms.GetAsync(gymId, ct) is not { } gym || gym is { IsHidden: true, MyRole: null }
                ? DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, GymService.NotFoundMessage)
                : Ok(await maps.PublishedAsync(gymId, ct) is { } map
                    ? new DeviceGymMapResponse(map, (await boulders.OnMapAsync(gymId, ct)).Select(DeviceGymMapBoulder.From).ToList())
                    : new DeviceGymMapResponse(null, [])),
            GymAnswers.AccountRefused);
}
