// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services.Activities;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Blocwerk.Web.Controllers;

/// <summary>The caller's own effort statistics, for a linked phone only: they can hold ratings from Apple Health.</summary>
[ApiController]
[Route("api/v1/me/effort-statistics")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeEffortStatisticsController(IEffortStatisticsService statistics) : ControllerBase
{
    /// <summary>Average effort and load over the caller's saved progression window and grouping.</summary>
    [HttpGet]
    [EnableRateLimiting(FeedEndpoints.RateLimitPolicy)]
    [ProducesResponseType<EffortStatisticsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get()
    {
        var found = await statistics.GetAsync();
        return Ok(new EffortStatisticsResponse(
            found.WindowDays,
            found.GroupBy.ToString(),
            found.AverageEffort,
            found.Load,
            found.Rated,
            found.Activities,
            found.HealthRatingsLeftOut,
            found.Periods.Select(p => new EffortPeriodResponse(p.Start, p.End, p.Label, p.AverageEffort, p.Load, p.Rated, p.Activities)).ToList()));
    }
}
