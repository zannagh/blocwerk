// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>What the companion app's user says a gym's boulder is like.</summary>
/// <remarks>A linked device key only, never cached. <see cref="ISectionStyleService"/> decides who votes.</remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/styles")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeyWriteRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymStylesController(ISectionBoulderService boulders, ISectionStyleService styles) : ControllerBase
{
    /// <summary>Sets the caller's whole vote; empty lists take it back.</summary>
    [HttpPut]
    [ProducesResponseType<DeviceStyleVoteResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Put(Guid gymId, Guid boulderId, [FromBody] DeviceStyleChoice? body, CancellationToken ct = default) =>
        DeviceGymBoulderCall.RunAsync(
            boulders,
            gymId,
            boulderId,
            async _ =>
            {
                await styles.VoteAsync(
                    boulderId,
                    DeviceStyleChoice.ReadStyles(body?.Styles) ?? BoulderStyle.None,
                    DeviceStyleChoice.ReadHoldTypes(body?.HoldTypes) ?? BoulderHoldType.None,
                    ct);
                var found = await boulders.GetAsync(boulderId, ct);
                return Ok(new DeviceStyleVoteResponse(
                    DeviceSectionTags.From(found?.Boulder.Tags),
                    found?.MyStyles is { } mine ? DeviceStyleChoice.From(mine) : null));
            },
            ct,
            SectionBoulderService.NotAllowed);
}
