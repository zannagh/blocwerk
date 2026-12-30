// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Reading a gym's sections and their boulders in the companion app (<see cref="ISectionBoulderService"/>).
/// Writing is <see cref="DeviceGymSectionWritesController"/> and <see cref="DeviceGymBoulderAddController"/>.</summary>
/// <remarks>
/// A linked device key only, never cached, counted in the key's sync limit. The service decides who reads: everybody signed
/// in while the gym is not hidden, and always the people who run it. Refusals answer as <see cref="GymAnswers"/> says;
/// a 403 here is an account that is suspended or was deleted, or, for the closed sections, somebody who does not run the gym.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/sections")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymSectionsController(IGymService gyms, ISectionBoulderService boulders, IGradeDisputeReader disputes) : ControllerBase
{
    /// <summary>The message of a 404 for a section that is not there, is another gym's or is not for the caller: all alike.</summary>
    public const string NotFoundMessage = "Section not found.";

    /// <summary>The gym's open sections, by name; none is an empty list.</summary>
    /// <remarks>An app admin is shown a hidden gym, but reads its sections only with a role there: a 404 for them too, not a gym without sections.</remarks>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceGymSection>>(StatusCodes.Status200OK)]
    public Task<IActionResult> List(Guid gymId, CancellationToken ct) =>
        GymAnswers.RunAsync(
            async () => await gyms.GetAsync(gymId, ct) is not { } gym || gym is { IsHidden: true, MyRole: null }
                ? DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, GymService.NotFoundMessage)
                : Ok((await boulders.SectionsAsync(gymId, ct)).Select(DeviceGymSection.From)),
            GymAnswers.AccountRefused);

    /// <summary>A section and the boulders there now, or with <c>?archived=true</c> those that stood there before. A closed section answers only the gym's team and app administrators.</summary>
    [HttpGet("{sectionId:guid}/boulders")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceSectionBoulders>(StatusCodes.Status200OK)]
    public Task<IActionResult> Boulders(Guid gymId, Guid sectionId, [FromQuery] bool archived = false, CancellationToken ct = default) =>
        GymAnswers.RunAsync(
            async () => await boulders.ListAsync(sectionId, archived, ct) is { } section && section.GymId == gymId
                ? Ok(DeviceSectionBoulders.From(section))
                : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, NotFoundMessage),
            GymAnswers.AccountRefused);

    /// <summary>The gym's closed sections, by name, for the people who run it; anybody else is refused.</summary>
    [HttpGet("closed")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceSectionName>>(StatusCodes.Status200OK)]
    public Task<IActionResult> Closed(Guid gymId, [FromServices] IGymSectionService sections, CancellationToken ct = default) =>
        GymAnswers.RunAsync(
            async () => await gyms.GetAsync(gymId, ct) is not { } gym || gym is { IsHidden: true, MyRole: null }
                ? DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, GymService.NotFoundMessage)
                : Ok((await sections.ListAsync(gymId, ct)).Where(s => s.IsArchived).Select(s => new DeviceSectionName(s.Id, s.Name)).ToList()),
            GymSectionService.NotAllowed);

    /// <summary>Boulders there now that could be the one about to be added: the same colour, at most one grade away or of the same level.</summary>
    [HttpGet("{sectionId:guid}/boulders/similar")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceSectionBoulder>>(StatusCodes.Status200OK)]
    public Task<IActionResult> Similar(
        Guid gymId, Guid sectionId, [FromQuery] string? grade = null, [FromQuery] string? holdColor = null,
        [FromQuery] Guid? levelId = null, CancellationToken ct = default) =>
        DeviceGymSectionCall.RunAsync(
            boulders,
            gymId,
            sectionId,
            GymAnswers.AccountRefused,
            async section => Ok((await boulders.SimilarAsync(sectionId, grade ?? string.Empty, holdColor ?? string.Empty, levelId, ct))
                .Select(b => DeviceSectionBoulder.From(b, section.Mine.TryGetValue(b.Id, out var best) ? best : (AttemptType?)null))
                .ToList()),
            ct);

    /// <summary>
    /// The disputed grades of a section's boulders, those that stood there before included, for the same readers as the
    /// section's boulders. A wall has its own route.
    /// </summary>
    [HttpGet("{sectionId:guid}/grade-disputes")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGradeDisputes>(StatusCodes.Status200OK)]
    public Task<IActionResult> GradeDisputes(Guid gymId, Guid sectionId, CancellationToken ct) =>
        GymAnswers.RunAsync(
            async () => await boulders.ListAsync(sectionId, archived: false, ct) is { } section && section.GymId == gymId
                ? Ok(DeviceGradeDisputes.From(await disputes.ForWallAsync(sectionId, ct)))
                : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, NotFoundMessage),
            GymAnswers.AccountRefused);
}
