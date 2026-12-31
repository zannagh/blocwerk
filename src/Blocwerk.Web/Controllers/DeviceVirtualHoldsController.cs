// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The hold editor's virtual hold tools for the companion app, through the editor's own calls on
/// <see cref="IWallService"/>: make a virtual hold actual (as it is, or onto a detected hold) and join two virtual holds
/// that stand for one.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. The hold editors (owner, wall admins and moderators): anyone who is not a
/// member (and an unknown wall) gets a bare 404, a member without the role 403 <c>{ message }</c>. Both holds must be live
/// holds of this wall, and a refusal of the service is 400 <c>{ message }</c>. A resend whose work is done answers 200.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/holds")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeyWriteRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceVirtualHoldsController(
    IWallService walls,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ApiWriteAudit audit) : ControllerBase
{
    /// <summary>The refusal for a member who may not edit holds.</summary>
    public const string EditorsOnly = "Only the wall's admins and moderators can edit holds.";

    /// <summary>The refusal for a hold that is not a live hold of this wall.</summary>
    public const string NotThisWalls = "That hold is not on this wall's live photos. Reload the wall.";

    /// <summary>The refusal for a virtual hold named as the detected one.</summary>
    public const string DetectedIsVirtual = "The detected hold is virtual too. Join two virtual holds instead.";

    /// <summary>The refusal for a detected hold that is on another photo than the virtual one.</summary>
    public const string OnDifferentPhotos = "These holds are on different photos, so they cannot be merged.";

    /// <summary>The refusal for a join without both holds.</summary>
    public const string JoinShape = "Send firstId (the hold that stays) and secondId (the hold joined into it).";

    /// <summary>The change journal action of making a virtual hold actual.</summary>
    public const string MakeActualAction = "virtual-holds.make-actual";

    /// <summary>The change journal action of a join.</summary>
    public const string JoinAction = "virtual-holds.join";

    /// <summary>The service's refusals a caller may read; any other failure stays a 500.</summary>
    private static readonly HashSet<string> Refusals =
    [
        "A hold cannot be merged into itself",
        "Selected hold is not virtual",
        "Both holds must be virtual",
        "Holds belong to different walls",
        "Holds belong to different generations",
        "Virtual hold not found",
        "Target hold not found",
        "Hold to keep not found",
        "Duplicate hold not found",
    ];

    /// <summary>
    /// Makes the virtual hold actual. With <c>detectedHoldId</c> it takes over that hold's place and look, and the
    /// detected one goes.
    /// </summary>
    [HttpPost("{holdId:guid}/make-actual")]
    [ProducesResponseType<DeviceVirtualHoldResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MakeActual(Guid wallId, Guid holdId, [FromBody] DeviceMakeActualRequest? body, CancellationToken ct)
    {
        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        var detected = body?.DetectedHoldId;
        var live = await LiveAsync(wallId, ct);
        if (!live.TryGetValue(holdId, out var hold))
        {
            return Bad(NotThisWalls);
        }

        // Sent again after a lost answer: the hold is actual and the detected one is gone.
        if (!hold.IsVirtual && (detected is null || !await ExistsAsync(detected.Value, ct)))
        {
            return Ok(new DeviceVirtualHoldResult(holdId));
        }

        if (detected is { } other && other != holdId)
        {
            if (!live.TryGetValue(other, out var target))
            {
                return Bad(NotThisWalls);
            }

            if (target.IsVirtual)
            {
                return Bad(DetectedIsVirtual);
            }

            if (hold.IsVirtual && hold.PanelId != target.PanelId)
            {
                return Bad(OnDifferentPhotos);
            }
        }

        return await WriteAsync(wallId, holdId, MakeActualAction, () => detected is { } target
            ? walls.MergeVirtualHoldAsync(holdId, target, ct)
            : walls.PromoteVirtualHoldAsync(holdId, ct));
    }

    /// <summary>Joins the virtual hold <c>secondId</c> into the virtual hold <c>firstId</c>, which stays.</summary>
    [HttpPost("join-virtual")]
    [ProducesResponseType<DeviceVirtualHoldResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Join(Guid wallId, [FromBody] DeviceHoldPairRequest? body, CancellationToken ct)
    {
        if (body is not { FirstId: { } first, SecondId: { } second })
        {
            return Bad(JoinShape);
        }

        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        var live = await LiveAsync(wallId, ct);
        if (!live.ContainsKey(first))
        {
            return Bad(NotThisWalls);
        }

        if (!live.ContainsKey(second))
        {
            // A second hold that no hold has any more was joined already (the answer was lost).
            return await ExistsAsync(second, ct) ? Bad(NotThisWalls) : Ok(new DeviceVirtualHoldResult(first));
        }

        return await WriteAsync(wallId, first, JoinAction, () => walls.MergeDuplicateVirtualHoldsAsync(first, second, ct));
    }

    private BadRequestObjectResult Bad(string message) => BadRequest(new ApiErrorResponse(message));

    private Task<IActionResult> WriteAsync(Guid wallId, Guid left, string action, Func<Task> write) =>
        audit.RunAsync(User, wallId, action, async () =>
        {
            try
            {
                await write();
                return Ok(new DeviceVirtualHoldResult(left));
            }
            catch (InvalidOperationException ex) when (Refusals.Contains(ex.Message))
            {
                return Bad($"{ex.Message}.");
            }
            catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } answer)
            {
                return answer;
            }
        });

    /// <summary>404 for anyone who is not a member, 403 for a member who may not edit holds; null for an editor.</summary>
    private async Task<IActionResult?> RefusalAsync(Guid wallId, CancellationToken ct)
    {
        var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        if (caller is not { IsMember: true })
        {
            return NotFound();
        }

        return caller.CanEditHolds ? null : DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, EditorsOnly);
    }

    /// <summary>The wall's live holds, with their virtual flag and photo. Legacy unstamped holds use the center photo.</summary>
    private async Task<Dictionary<Guid, (bool IsVirtual, Guid? PanelId)>> LiveAsync(Guid wallId, CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        var holds = await LiveWallHolds.QueryAsync(db, wallId, ct);
        return await holds.AsNoTracking()
            .Select(h => new
            {
                h.Id,
                h.IsVirtual,
                PanelId = h.WallPanel != null && h.WallPanel.Col == 0 && h.WallPanel.Row == 0 ? null : h.WallPanelId,
            })
            .ToDictionaryAsync(h => h.Id, h => (h.IsVirtual, h.PanelId), ct);
    }

    /// <summary>True when <paramref name="id"/> is still a hold anywhere.</summary>
    private async Task<bool> ExistsAsync(Guid id, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = Guid.Empty;
        return await db.Holds.IgnoreQueryFilters().AnyAsync(h => h.Id == id, ct);
    }
}
