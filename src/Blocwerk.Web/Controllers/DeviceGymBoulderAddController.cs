// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services.DeviceWrites;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Adding a boulder to a gym's section from the companion app, once per <c>clientRequestId</c>.</summary>
/// <remarks>
/// A linked device key only, never cached, counted in the key's write limit. <see cref="ISectionBoulderService"/> decides who
/// adds; refusals answer as <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/boulders")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeyWriteRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymBoulderAddController(
    ISectionBoulderService boulders, ICurrentUserService currentUser, DeviceWriteReceiptService receipts) : ControllerBase
{
    /// <summary>The receipt kind of an added boulder.</summary>
    public const string ReceiptKind = "section.boulder";

    /// <summary>The answer for a replay key the app already used for another write.</summary>
    public const string KeyTaken = "clientRequestId was already used for another write.";

    /// <summary>The answer when an earlier send of the same add has not finished in time.</summary>
    public const string StillAdding = "The same boulder is still being added. Retry shortly.";

    // How long a send waits for an earlier one of the same add: about five seconds.
    private const int Waits = 50;
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(100);

    /// <summary>Adds a boulder, or answers the one an earlier send of the same add made.</summary>
    [HttpPost]
    [ProducesResponseType<DeviceSectionBoulder>(StatusCodes.Status200OK)]
    public Task<IActionResult> Add(Guid gymId, Guid sectionId, [FromBody] DeviceSectionBoulderRequest? body, CancellationToken ct = default) =>
        body is null
            ? Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, SectionBoulderService.ColorMessage))
            : DeviceGymSectionCall.RunAsync(
                boulders, gymId, sectionId, SectionBoulderService.NotAllowed, _ => AddOnceAsync(sectionId, body, ct), ct);

    private async Task<IActionResult> AddOnceAsync(Guid sectionId, DeviceSectionBoulderRequest body, CancellationToken ct)
    {
        var userId = (await currentUser.GetCurrentUserAsync()).Id;
        var claim = await ClaimAsync(userId, body.ClientRequestId, sectionId, ct);
        switch (claim.State)
        {
            case DeviceWriteClaimState.Replay:
                return await AddedBeforeAsync(sectionId, claim.SubjectId!.Value, ct);
            case DeviceWriteClaimState.InFlight:
                return DeviceWallRefusal.Refused(StatusCodes.Status409Conflict, StillAdding);
            case DeviceWriteClaimState.Mismatch:
                return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, KeyTaken);
        }

        // With a key the add runs to its end: cut off while it saves, it would free the key of a boulder that is there.
        var untilSaved = body.ClientRequestId is null ? ct : CancellationToken.None;
        SectionBoulderView added;
        try
        {
            added = await boulders.AddAsync(sectionId, body.ToInput(), untilSaved);
        }
        catch
        {
            await receipts.ReleaseAsync(userId, body.ClientRequestId);
            throw;
        }

        // The boulder is saved: a caller who went away changes nothing about that.
        await receipts.CompleteAsync(userId, body.ClientRequestId, added.Id, CancellationToken.None);
        return Ok(DeviceSectionBoulder.From(added, null));
    }

    // Of two sends at once, the second waits for the first and is then its replay.
    private async Task<DeviceWriteClaim> ClaimAsync(Guid userId, Guid? clientRequestId, Guid sectionId, CancellationToken ct)
    {
        var claim = await receipts.ClaimAsync(userId, clientRequestId, ReceiptKind, sectionId, ct);
        for (var i = 0; i < Waits && claim.State == DeviceWriteClaimState.InFlight; i++)
        {
            await Task.Delay(Wait, ct);
            claim = await receipts.ClaimAsync(userId, clientRequestId, ReceiptKind, sectionId, ct);
        }

        return claim;
    }

    private async Task<IActionResult> AddedBeforeAsync(Guid sectionId, Guid boulderId, CancellationToken ct) =>
        await boulders.GetAsync(boulderId, ct) is { } found
            ? Ok(await DeviceSectionBoulderRow.ReadAsync(boulders, sectionId, found.Boulder, ct))
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, DeviceGymBoulderCall.NotFoundMessage);
}
