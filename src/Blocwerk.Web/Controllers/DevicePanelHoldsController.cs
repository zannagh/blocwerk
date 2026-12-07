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
/// The per-panel hold editor for the companion app: the panel's editable holds
/// (<see cref="IWallPanelService.GetPanelHoldEntitiesAsync"/>), and saving the editor's changes in the web's order and
/// with its calls (<c>WallDetail.OnPanelBatchSave</c>): added holds through <see cref="IWallPanelService.AddPanelHoldAsync"/>,
/// changed ones through <see cref="IWallService.UpdateHoldAsync"/> (a move never flags boulders here, as on the web),
/// then "Mark changed" (<see cref="IWallService.MarkHoldModifiedAsync"/>), then deletions
/// (<see cref="IWallService.DeleteHoldRetiringAsync"/>).
/// </summary>
/// <remarks>
/// A linked device key only, never cached. The hold editors (owner, wall admins and moderators), as on the web: anyone who
/// is not a member (and an unknown wall) gets a bare 404, a member without the role 403 <c>{ message }</c>. Every hold
/// the batch names must be a live hold of this panel, checked before anything is written (400 otherwise).
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/panels/{panelId:guid}/holds")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DevicePanelHoldsController(
    IWallPanelService panels,
    IWallService walls,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>The refusal for a member who may not edit holds.</summary>
    public const string EditorsOnly = "Only the wall's admins and moderators can edit holds.";

    /// <summary>The refusal for a batch that names a hold the panel does not have.</summary>
    public const string UnknownHold = "Every id in updated, markedChanged and deleted must be a live hold of this panel.";

    /// <summary>The panel's live holds, as the editor loads them.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DevicePanelHold>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<DevicePanelHold>>> List(Guid wallId, Guid panelId, CancellationToken ct)
    {
        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        var holds = await panels.GetPanelHoldEntitiesAsync(wallId, panelId);
        return Ok(holds.Select(DevicePanelHold.From).ToList());
    }

    /// <summary>
    /// Saves the editor's changes. Answers the new ids of the added holds (by the caller's <c>clientId</c>), the boulders
    /// the deletions retired, and the panel's holds after the save.
    /// </summary>
    [HttpPost("batch")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DevicePanelHoldBatchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DevicePanelHoldBatchResponse>> Save(
        Guid wallId, Guid panelId, [FromBody] DevicePanelHoldBatchRequest? body, CancellationToken ct)
    {
        if (body is null)
        {
            return BadRequest(new ApiErrorResponse("Send { added, updated, markedChanged, deleted }."));
        }

        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        var live = (await panels.GetPanelHoldEntitiesAsync(wallId, panelId)).Select(h => h.Id).ToHashSet();
        if (!body.NamedHoldIds().All(live.Contains))
        {
            return BadRequest(new ApiErrorResponse(UnknownHold));
        }

        try
        {
            var (saved, retired) = await SaveAsync(wallId, panelId, body);
            var after = await panels.GetPanelHoldEntitiesAsync(wallId, panelId);
            return Ok(new DevicePanelHoldBatchResponse(saved, retired, after.Select(DevicePanelHold.From).ToList()));
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } answer)
        {
            return (ActionResult)answer;
        }
    }

    private async Task<(Dictionary<Guid, Guid> Saved, List<RetiredBoulder> Retired)> SaveAsync(
        Guid wallId, Guid panelId, DevicePanelHoldBatchRequest body)
    {
        var saved = new Dictionary<Guid, Guid>();
        foreach (var hold in body.Added ?? [])
        {
            saved[hold.ClientId] = await panels.AddPanelHoldAsync(
                wallId, panelId, hold.X, hold.Y, hold.Radius, hold.Color, hold.Category, hold.ShapePoints, hold.Material, hold.HandType);
        }

        foreach (var hold in body.Updated ?? [])
        {
            await walls.UpdateHoldAsync(hold.Id, hold.ToEdit(saved));
        }

        foreach (var holdId in body.MarkedChanged ?? [])
        {
            await walls.MarkHoldModifiedAsync(holdId);
        }

        var retired = new List<RetiredBoulder>();
        foreach (var holdId in body.Deleted ?? [])
        {
            retired.AddRange(await walls.DeleteHoldRetiringAsync(holdId));
        }

        return (saved, retired);
    }

    /// <summary>404 for anyone who is not a member, 403 for a member who may not edit holds; null for an editor.</summary>
    private async Task<ActionResult?> RefusalAsync(Guid wallId, CancellationToken ct)
    {
        var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        if (caller is not { IsMember: true })
        {
            return NotFound();
        }

        return caller.CanEditHolds ? null : StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(EditorsOnly));
    }
}
