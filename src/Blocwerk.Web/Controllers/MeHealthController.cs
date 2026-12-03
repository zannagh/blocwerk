// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services.Health;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The opt-in to Apple Health data and what the companion app stores under it: a workout's start, end and effort on one
/// of the caller's activities. Only ever the caller's own.
/// </summary>
/// <remarks>A linked device key only, never cached. The reads take the feed's rate limit, the edits the per-key write limit.</remarks>
[ApiController]
[Route("api/v1/me")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeHealthController : ControllerBase
{
    private readonly IHealthTimeService health;

    public MeHealthController(IHealthTimeService health)
    {
        this.health = health;
    }

    [HttpGet("health")]
    [EnableRateLimiting(FeedEndpoints.RateLimitPolicy)]
    public async Task<IActionResult> GetOptIn() => Ok(OptIn(await health.GetOptInAsync()));

    /// <summary>Opts in or out; opting out deletes the stored Health times and ratings.</summary>
    [HttpPut("health")]
    [DeviceKeyWriteRateLimit]
    public async Task<IActionResult> SetOptIn([FromBody] HealthOptInRequest request) =>
        Ok(OptIn(await health.SetOptInAsync(request.Enabled)));

    /// <summary>Stores a workout's times on an activity.</summary>
    [HttpPut("activities/{activityId:guid}/time")]
    [DeviceKeyWriteRateLimit]
    public async Task<IActionResult> SetTime(Guid activityId, [FromBody] HealthTimeRequest request)
    {
        var outcome = await health.SetTimeAsync(
            activityId, new HealthTimeSubmission(request.Revision, request.Start, request.End, request.Effort));
        return outcome switch
        {
            HealthTimeOutcome.Saved => NoContent(),
            HealthTimeOutcome.NotFound => NotFound(new ApiErrorResponse("Activity not found.")),
            HealthTimeOutcome.NotEnabled => Refuse("notEnabled", "Apple Health is not switched on for this account."),
            HealthTimeOutcome.TypedLength => Refuse("typed", "The length of this activity was typed in."),
            HealthTimeOutcome.Stale => Refuse("stale", "The activity has changed; read it again."),
            HealthTimeOutcome.Overlap => Refuse("overlap", "Another activity already has these times."),
            _ => BadRequest(new ApiErrorResponse(
                "start and end must be 1 minute to 24 hours apart, not in the future and within a day of the activity; effort 1 to 10 or absent.")),
        };
    }

    /// <summary>Undo: removes an activity's Health times and Health rating. Safe to repeat.</summary>
    [HttpDelete("activities/{activityId:guid}/time")]
    [DeviceKeyWriteRateLimit]
    public async Task<IActionResult> ClearTime(Guid activityId) =>
        await health.ClearTimeAsync(activityId) ? NoContent() : NotFound(new ApiErrorResponse("Activity not found."));

    /// <summary>The caller's activities from <paramref name="since"/> on, with what a phone needs to match workouts.</summary>
    [HttpGet("activities/sync")]
    [EnableRateLimiting(FeedEndpoints.RateLimitPolicy)]
    public async Task<IActionResult> Sync([FromQuery] DateTimeOffset? since)
    {
        if (since is not { } from)
        {
            return BadRequest(new ApiErrorResponse("since is required."));
        }

        return Ok((await health.GetActivitiesAsync(from)).ToResponse());
    }

    private static HealthOptInResponse OptIn(DateTimeOffset? since) => new(since is not null, since);

    private ConflictObjectResult Refuse(string reason, string message) => Conflict(new HealthRefusalResponse(message, reason));
}
