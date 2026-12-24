// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Reading a gym's sections and their boulders in the companion app (<see cref="ISectionBoulderService"/>).</summary>
/// <remarks>
/// A linked device key only, never cached, counted in the key's sync limit. The service decides who reads: everybody signed
/// in while the gym is not hidden, and always the people who run it. Refusals answer as <see cref="GymAnswers"/> says;
/// a 403 here is an account that is suspended or was deleted.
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
    public Task<IActionResult> List(Guid gymId, CancellationToken ct) =>
        GymAnswers.RunAsync(
            async () => await gyms.GetAsync(gymId, ct) is not { } gym || gym is { IsHidden: true, MyRole: null }
                ? DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, GymService.NotFoundMessage)
                : Ok((await boulders.SectionsAsync(gymId, ct)).Select(DeviceGymSection.From)),
            GymAnswers.AccountRefused);

    /// <summary>A section and the boulders there now, or with <c>?archived=true</c> those that stood there before. A closed section answers too.</summary>
    [HttpGet("{sectionId:guid}/boulders")]
    [DeviceKeySyncRateLimit]
    public Task<IActionResult> Boulders(Guid gymId, Guid sectionId, [FromQuery] bool archived = false, CancellationToken ct = default) =>
        GymAnswers.RunAsync(
            async () => await boulders.ListAsync(sectionId, archived, ct) is { } section && section.GymId == gymId
                ? Ok(DeviceSectionBoulders.From(section))
                : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, NotFoundMessage),
            GymAnswers.AccountRefused);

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
