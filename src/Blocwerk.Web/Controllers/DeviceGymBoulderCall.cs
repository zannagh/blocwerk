// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>What every companion app call on one boulder of a gym's section shares: who may see it, as the web's page decides.</summary>
internal static class DeviceGymBoulderCall
{
    /// <summary>The message of a 404 for a boulder that is not there, is another gym's or is not for the caller: all alike.</summary>
    public const string NotFoundMessage = "Boulder not found";

    /// <summary>Runs <paramref name="action"/> for somebody who reads the boulder; anybody else gets 404.</summary>
    /// <param name="boulders">Decides who reads.</param>
    /// <param name="gymId">The gym of the route.</param>
    /// <param name="boulderId">The boulder of the route.</param>
    /// <param name="action">The call itself, with the boulder as the caller sees it.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <param name="refusal">The message of a 403.</param>
    public static Task<IActionResult> RunAsync(
        ISectionBoulderService boulders,
        Guid gymId,
        Guid boulderId,
        Func<SectionBoulderDetail, Task<IActionResult>> action,
        CancellationToken ct,
        string refusal = GymAnswers.AccountRefused) =>
        GymAnswers.RunAsync(
            async () => await boulders.GetAsync(boulderId, ct) is { } found && found.GymId == gymId
                ? await action(found)
                : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, NotFoundMessage),
            refusal);

    /// <summary>
    /// Takes back something of the caller's own. <paramref name="read"/> runs for somebody who reads the boulder, as
    /// <see cref="RunAsync"/> does; <paramref name="unread"/> for somebody who does not (any more), and must answer alike
    /// whether there is a boulder or nothing. The service it calls lets only one's own go there.
    /// </summary>
    /// <param name="boulders">Decides who reads.</param>
    /// <param name="gymId">The gym of the route.</param>
    /// <param name="boulderId">The boulder of the route.</param>
    /// <param name="read">The call for a reader.</param>
    /// <param name="unread">The call for anybody else.</param>
    /// <param name="ct">Cancels the call.</param>
    public static Task<IActionResult> TakeBackAsync(
        ISectionBoulderService boulders,
        Guid gymId,
        Guid boulderId,
        Func<Task<IActionResult>> read,
        Func<Task<IActionResult>> unread,
        CancellationToken ct) =>
        GymAnswers.RunAsync(
            async () => await boulders.GetAsync(boulderId, ct) switch
            {
                null => await unread(),
                { } found when found.GymId == gymId => await read(),
                _ => DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, NotFoundMessage),
            },
            GymAnswers.AccountRefused);
}
