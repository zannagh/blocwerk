// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>What the companion app's user says a gym's boulder is like, and what of it the gym shows.</summary>
/// <remarks>A linked device key only, never cached. <see cref="ISectionStyleService"/> decides who votes and who hides.</remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/styles")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeyWriteRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymStylesController(ISectionBoulderService boulders, ISectionStyleService styles) : ControllerBase
{
    /// <summary>The message of a 400 for a body without both lists.</summary>
    public const string BothListsMessage = "Send both lists, styles and holdTypes; an empty one hides none.";

    /// <summary>
    /// Sets the caller's whole vote; empty lists take it back. That works also where the caller no longer reads the boulder,
    /// and is then answered alike whether there was a vote, a boulder or nothing.
    /// </summary>
    [HttpPut]
    [ProducesResponseType<DeviceStyleVoteResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Put(Guid gymId, Guid boulderId, [FromBody] DeviceStyleChoice? body, CancellationToken ct = default) =>
        body is null or { Styles: null or { Count: 0 }, HoldTypes: null or { Count: 0 } }
            ? GymAnswers.RunAsync(
                async () =>
                {
                    await styles.VoteAsync(boulderId, BoulderStyle.None, BoulderHoldType.None, ct);
                    return await AnswerAsync(gymId, boulderId, ct);
                },
                SectionBoulderService.NotAllowed)
            : DeviceGymBoulderCall.RunAsync(
                boulders,
                gymId,
                boulderId,
                async _ =>
                {
                    await styles.VoteAsync(
                        boulderId,
                        DeviceStyleChoice.ReadStyles(body.Styles) ?? BoulderStyle.None,
                        DeviceStyleChoice.ReadHoldTypes(body.HoldTypes) ?? BoulderHoldType.None,
                        ct);
                    return await AnswerAsync(gymId, boulderId, ct);
                },
                ct,
                SectionBoulderService.NotAllowed);

    /// <summary>Sets all that the gym does not show of what climbers named; empty lists show everything again. For the people who run the gym.</summary>
    [HttpPut("hidden")]
    [ProducesResponseType<DeviceHiddenStylesResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Hide(Guid gymId, Guid boulderId, [FromBody] DeviceStyleChoice? body, CancellationToken ct = default) =>
        body is not { Styles: { } hiddenStyles, HoldTypes: { } hiddenHoldTypes }
            ? Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, BothListsMessage))
            : DeviceGymBoulderCall.RunAsync(
                boulders,
                gymId,
                boulderId,
                async _ =>
                {
                    await styles.HideAsync(
                        boulderId,
                        DeviceStyleChoice.ReadStyles(hiddenStyles) ?? BoulderStyle.None,
                        DeviceStyleChoice.ReadHoldTypes(hiddenHoldTypes) ?? BoulderHoldType.None,
                        ct);
                    var now = await boulders.GetAsync(boulderId, ct);
                    return Ok(new DeviceHiddenStylesResponse(
                        DeviceSectionTags.From(now?.Boulder.Tags),
                        now?.HiddenStyles is { } hidden ? DeviceStyleChoice.From(hidden) : null));
                },
                ct,
                SectionBoulderService.NotAllowed);

    private async Task<IActionResult> AnswerAsync(Guid gymId, Guid boulderId, CancellationToken ct)
    {
        var found = await boulders.GetAsync(boulderId, ct);
        found = found?.GymId == gymId ? found : null;
        return Ok(new DeviceStyleVoteResponse(
            DeviceSectionTags.From(found?.Boulder.Tags),
            found?.MyStyles is { } mine ? DeviceStyleChoice.From(mine) : null));
    }
}
