// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Adding, renaming, closing and resetting a gym's sections from the companion app, for the people who run the gym.</summary>
/// <remarks>
/// A linked device key only, never cached, counted in the key's write limit. The services decide who may; refusals answer as
/// <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/sections")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeyWriteRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymSectionWritesController(IGymSectionService sections, ISectionBoulderService boulders) : ControllerBase
{
    /// <summary>The message of a 400 for an undo that names no reset.</summary>
    public const string AtMessage = "at is required: the section's lastReset.at.";

    /// <summary>Adds a section.</summary>
    [HttpPost]
    [ProducesResponseType<DeviceSectionName>(StatusCodes.Status200OK)]
    public Task<IActionResult> Add(
        Guid gymId, [FromBody] DeviceSectionNameRequest? body, [FromServices] IGymService gyms, CancellationToken ct = default) =>
        GymAnswers.RunAsync(
            async () =>
            {
                if (await gyms.GetAsync(gymId, ct) is not { } gym || gym is { IsHidden: true, MyRole: null })
                {
                    return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, GymService.NotFoundMessage);
                }

                var added = await sections.AddAsync(gymId, body?.Name ?? string.Empty, ct);
                return Ok(new DeviceSectionName(added.Id, added.Name));
            },
            GymSectionService.NotAllowed);

    /// <summary>Renames the section.</summary>
    [HttpPut("{sectionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Rename(Guid gymId, Guid sectionId, [FromBody] DeviceSectionNameRequest? body, CancellationToken ct = default) =>
        ManageAsync(gymId, sectionId, () => sections.RenameAsync(sectionId, body?.Name ?? string.Empty, ct), ct);

    /// <summary>Closes the section: nothing new is added, and only the gym's team and app administrators still read it.</summary>
    [HttpPost("{sectionId:guid}/close")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Close(Guid gymId, Guid sectionId, CancellationToken ct = default) =>
        ManageAsync(gymId, sectionId, () => sections.SetArchivedAsync(sectionId, true, ct), ct);

    /// <summary>Opens a closed section again.</summary>
    [HttpPost("{sectionId:guid}/open")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Open(Guid gymId, Guid sectionId, CancellationToken ct = default) =>
        ManageAsync(gymId, sectionId, () => sections.SetArchivedAsync(sectionId, false, ct), ct);

    /// <summary>The section was set anew: archives every boulder there.</summary>
    [HttpPost("{sectionId:guid}/reset")]
    [ProducesResponseType<DeviceSectionReset>(StatusCodes.Status200OK)]
    public Task<IActionResult> Reset(Guid gymId, Guid sectionId, CancellationToken ct = default) =>
        DeviceGymSectionCall.RunAsync(
            boulders,
            gymId,
            sectionId,
            SectionBoulderService.NotAllowed,
            async _ => Ok(new DeviceSectionReset(await boulders.ResetAsync(sectionId, ct))),
            ct);

    /// <summary>Undoes a reset that was a mistake.</summary>
    [HttpPost("{sectionId:guid}/undo-reset")]
    [ProducesResponseType<SectionBringBack>(StatusCodes.Status200OK)]
    public Task<IActionResult> UndoReset(
        Guid gymId, Guid sectionId, [FromBody] DeviceSectionUndoResetRequest? body, CancellationToken ct = default) =>
        body?.At is not { } at
            ? Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, AtMessage))
            : DeviceGymSectionCall.RunAsync(
                boulders,
                gymId,
                sectionId,
                SectionBoulderService.NotAllowed,

                // The database takes a time in UTC only; the same moment written with another offset is the same reset.
                async _ => Ok(await boulders.UndoResetAsync(sectionId, at.ToUniversalTime(), ct)),
                ct);

    private Task<IActionResult> ManageAsync(Guid gymId, Guid sectionId, Func<Task> change, CancellationToken ct) =>
        DeviceGymSectionCall.RunAsync(
            boulders,
            gymId,
            sectionId,
            GymSectionService.NotAllowed,
            async _ =>
            {
                await change();
                return NoContent();
            },
            ct);
}
