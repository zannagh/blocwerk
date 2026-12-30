// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Changing a boulder of a gym's section from the companion app, marking it gone and bringing it back.</summary>
/// <remarks>
/// A linked device key only, never cached, counted in the key's write limit. <see cref="ISectionBoulderService"/> decides who may;
/// refusals answer as <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeyWriteRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymBoulderWritesController(ISectionBoulderService boulders) : ControllerBase
{
    /// <summary>Changes the boulder. A name, day or rule left out is cleared; a grade left out stays.</summary>
    [HttpPut]
    [ProducesResponseType<DeviceSectionBoulder>(StatusCodes.Status200OK)]
    public Task<IActionResult> Edit(Guid gymId, Guid boulderId, [FromBody] DeviceSectionBoulderRequest? body, CancellationToken ct = default) =>
        body is null
            ? Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, SectionBoulderService.ColorMessage))
            : RunAsync(
                gymId,
                boulderId,
                async found =>
                {
                    var changed = await boulders.EditAsync(boulderId, body.ToInput(), ct);
                    return Ok(await DeviceSectionBoulderRow.ReadAsync(boulders, found.SectionId, changed, ct));
                },
                ct);

    /// <summary>Marks the boulder as gone.</summary>
    [HttpPost("archive")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Archive(Guid gymId, Guid boulderId, CancellationToken ct = default) =>
        RunAsync(
            gymId,
            boulderId,
            async _ =>
            {
                await boulders.ArchiveAsync(boulderId, ct);
                return NoContent();
            },
            ct);

    /// <summary>Brings the boulder back from the archive.</summary>
    [HttpPost("bring-back")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> BringBack(Guid gymId, Guid boulderId, CancellationToken ct = default) =>
        RunAsync(
            gymId,
            boulderId,
            async _ =>
            {
                await boulders.BringBackAsync(boulderId, ct);
                return NoContent();
            },
            ct);

    /// <summary>Brings back all that is gone because of whoever marked this one as gone.</summary>
    [HttpPost("bring-back-all")]
    [ProducesResponseType<SectionBringBack>(StatusCodes.Status200OK)]
    public Task<IActionResult> BringBackAll(Guid gymId, Guid boulderId, CancellationToken ct = default) =>
        RunAsync(gymId, boulderId, async _ => Ok(await boulders.BringBackAllAsync(boulderId, ct)), ct);

    private Task<IActionResult> RunAsync(
        Guid gymId, Guid boulderId, Func<SectionBoulderDetail, Task<IActionResult>> action, CancellationToken ct) =>
        DeviceGymBoulderCall.RunAsync(boulders, gymId, boulderId, action, ct, SectionBoulderService.NotAllowed);
}
