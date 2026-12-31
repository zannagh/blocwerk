// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>The way out of a gym for a wall, from the companion app: for the wall's owner and the gym's admins.</summary>
/// <remarks>
/// A linked device key only, never cached. <see cref="IGymWallService"/> decides who may. Nobody else learns from an answer whether
/// there is such a wall or which gym it is in. An existing wall never moves into a gym.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/gym")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceWallGymController(IGymWallService gymWalls) : ControllerBase
{
    /// <summary>The gym the caller may take the wall out of; 204 when there is none, or not for them.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceWallGym>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Get(Guid wallId, CancellationToken ct) =>
        await gymWalls.StateAsync(wallId, ct) is { } state ? Ok(DeviceWallGym.From(state)) : NoContent();

    /// <summary>Takes the wall out of its gym: a private home wall again, for good. 204 also when it is in none.</summary>
    [HttpDelete]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> TakeOut(Guid wallId, CancellationToken ct)
    {
        try
        {
            await gymWalls.TakeOutAsync(wallId, ct);
            return NoContent();
        }
        catch (KioskRestrictedException ex)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, ex.Message);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException { Message: "Wall not found" })
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, GymWallService.NotAllowed);
        }
        catch (UserFacingException ex)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status409Conflict, ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message == GymWallService.ChangedMessage)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status409Conflict, ex.Message);
        }
    }
}
