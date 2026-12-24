// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>What the companion app's calls on one section of a gym share: it is the route's gym's, and the caller reads it.</summary>
internal static class DeviceGymSectionCall
{
    /// <summary>Runs <paramref name="action"/> for a section the caller reads in that gym; anything else is a 404.</summary>
    /// <param name="boulders">Decides who reads; it answers closed sections too.</param>
    /// <param name="gymId">The gym of the route.</param>
    /// <param name="sectionId">The section of the route.</param>
    /// <param name="refusal">The message of a 403.</param>
    /// <param name="action">The call itself, with the section as the caller sees it.</param>
    /// <param name="ct">Cancels the call.</param>
    public static Task<IActionResult> RunAsync(
        ISectionBoulderService boulders,
        Guid gymId,
        Guid sectionId,
        string refusal,
        Func<SectionBoulderList, Task<IActionResult>> action,
        CancellationToken ct) =>
        GymAnswers.RunAsync(
            async () => await boulders.ListAsync(sectionId, archived: false, ct) is { } section && section.GymId == gymId
                ? await action(section)
                : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, DeviceGymSectionsController.NotFoundMessage),
            refusal);
}
