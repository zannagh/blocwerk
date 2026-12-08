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
    ICurrentUserService currentUser,
    ApiWriteAudit audit,
    ILogger<DevicePanelHoldsController> logger) : ControllerBase
{
    /// <summary>The refusal for a member who may not edit holds.</summary>
    public const string EditorsOnly = "Only the wall's admins and moderators can edit holds.";

    /// <summary>The change journal action a batch is audited as (<c>api:panel-holds.batch key:…</c>).</summary>
    public const string BatchAction = "panel-holds.batch";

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
    /// Saves the editor's changes as one audited journal batch. Answers the new ids of the added holds (by the caller's
    /// <c>clientId</c>), the boulders the deletions retired, and the panel's holds after the save. The steps are the web's
    /// separate service calls, not one transaction: when one fails, the answer carries the refusal's status (500 for an
    /// unexpected failure) with what was saved before it, so a retry sends only the rest and adds nothing twice.
    /// </summary>
    [HttpPost("batch")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DevicePanelHoldBatchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<DevicePanelHoldBatchFailed>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<DevicePanelHoldBatchFailed>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<DevicePanelHoldBatchFailed>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Save(Guid wallId, Guid panelId, [FromBody] DevicePanelHoldBatchRequest? body, CancellationToken ct)
    {
        if (body is null)
        {
            return BadRequest(new ApiErrorResponse("Send { added, updated, markedChanged, deleted }."));
        }

        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        if (body.DuplicateProblem() is { } duplicate)
        {
            return BadRequest(new ApiErrorResponse(duplicate));
        }

        var live = (await panels.GetPanelHoldEntitiesAsync(wallId, panelId)).Select(h => h.Id).ToHashSet();
        if (!body.NamedHoldIds().All(live.Contains))
        {
            return BadRequest(new ApiErrorResponse(UnknownHold));
        }

        return await audit.RunAsync(User, wallId, BatchAction, () => SaveAsync(wallId, panelId, body));
    }

    private async Task<IActionResult> SaveAsync(Guid wallId, Guid panelId, DevicePanelHoldBatchRequest body)
    {
        var done = new DevicePanelHoldBatchProgress();
        try
        {
            await ApplyAsync(wallId, panelId, body, done);
        }
        catch (Exception ex)
        {
            return Failed(ex, wallId, done);
        }

        var after = await panels.GetPanelHoldEntitiesAsync(wallId, panelId);
        return Ok(new DevicePanelHoldBatchResponse(done.SavedIds, done.Retired, after.Select(DevicePanelHold.From).ToList()));
    }

    /// <summary>The web's calls in the web's order, recording each step in <paramref name="done"/> as it lands.</summary>
    private async Task ApplyAsync(Guid wallId, Guid panelId, DevicePanelHoldBatchRequest body, DevicePanelHoldBatchProgress done)
    {
        foreach (var hold in body.Added ?? [])
        {
            done.SavedIds[hold.ClientId] = await panels.AddPanelHoldAsync(
                wallId, panelId, hold.X, hold.Y, hold.Radius, hold.Color, hold.Category, hold.ShapePoints, hold.Material, hold.HandType);
        }

        foreach (var hold in body.Updated ?? [])
        {
            await walls.UpdateHoldAsync(hold.Id, hold.ToEdit(done.SavedIds));
            done.Updated.Add(hold.Id);
        }

        foreach (var holdId in body.MarkedChanged ?? [])
        {
            await walls.MarkHoldModifiedAsync(holdId);
            done.MarkedChanged.Add(holdId);
        }

        foreach (var holdId in body.Deleted ?? [])
        {
            done.Retired.AddRange(await walls.DeleteHoldRetiringAsync(holdId));
            done.Deleted.Add(holdId);
        }
    }

    /// <summary>A step failed: its refusal (or a 500 for anything unexpected, logged and not echoed) with what was saved.</summary>
    private ObjectResult Failed(Exception ex, Guid wallId, DevicePanelHoldBatchProgress done)
    {
        var (status, message) = DeviceWallRefusal.FromService(ex) switch
        {
            ObjectResult { StatusCode: { } code, Value: ApiErrorResponse error } => (code, error.Message),
            NotFoundResult => (StatusCodes.Status404NotFound, "Not found."),
            _ => (StatusCodes.Status500InternalServerError, UserFacingException.GenericMessage),
        };
        if (status == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(ex, "Panel hold batch on wall {WallId} failed after {Saved} additions", wallId, done.SavedIds.Count);
        }

        return StatusCode(status, new DevicePanelHoldBatchFailed(message, done));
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
