// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>What hung in a gym on a day, for the app to add a session that is over.</summary>
/// <remarks>Key, limit and refusals as <see cref="DeviceGymSectionsController"/>.</remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/day")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymDayController(IGymService gyms, ISectionBoulderService boulders) : ControllerBase
{
    /// <summary>The refusal of a day that is none.</summary>
    public const string DayMessage = "day must be a date like 2026-12-19.";

    /// <summary>The boulders that hung in the gym's open sections on <c>day</c>, with the caller's own result of that day.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<GymDay>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid gymId, [FromQuery] string? day, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, DayMessage));
        }

        return GymAnswers.RunAsync(
            async () => await gyms.GetAsync(gymId, ct) is not { } gym || gym is { IsHidden: true, MyRole: null }
                ? DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, GymService.NotFoundMessage)
                : Ok(await boulders.OnDayAsync(gymId, on, ct)),
            GymAnswers.AccountRefused);
    }
}
