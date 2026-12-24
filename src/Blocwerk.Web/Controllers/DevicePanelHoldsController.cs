// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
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
/// the batch updates or marks must be a live hold of this panel, checked before anything is written (400 otherwise); a
/// deleted id that no hold has any more is done already; one that is still another panel's or wall's hold is 400.
/// <para>
/// An update may carry the hold's <c>expectedRevision</c> (<see cref="DevicePanelHold.Revision"/>): a hold changed since is
/// not overwritten (409, see <see cref="StaleHolds"/>). The web editor's edit lease (<c>EditActivityRegistry</c>) is not
/// consulted: it is an in-memory "someone is editing" signal for the deploy gate, not a lock, and no device write reads
/// it. The revision is what keeps a device save from overwriting a web edit, whether or not the web editor is still open.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/panels/{panelId:guid}/holds")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed partial class DevicePanelHoldsController(
    IWallPanelService panels,
    IWallService walls,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ApiWriteAudit audit,
    DeviceWriteReceiptService receipts,
    ILogger<DevicePanelHoldsController> logger) : ControllerBase
{
    /// <summary>The refusal for a member who may not edit holds.</summary>
    public const string EditorsOnly = "Only the wall's admins and moderators can edit holds.";

    /// <summary>The change journal action a batch is audited as (<c>api:panel-holds.batch key:…</c>).</summary>
    public const string BatchAction = "panel-holds.batch";

    /// <summary>The receipt kind of an added hold: its clientId is the replay key, the saved hold its subject.</summary>
    public const string ReceiptKind = "panel-hold";

    /// <summary>The refusal for a batch that names a hold the panel does not have.</summary>
    public const string UnknownHold = "Every id in updated and markedChanged must be a live hold of this panel.";

    /// <summary>The refusal for a deleted id that is a hold, but no live hold of this panel.</summary>
    public const string NotThisPanels =
        "Every id in deleted must be a live hold of this panel, or one deleted already; this one is another panel's or wall's hold.";

    /// <summary>The answer when updates were not written because their holds changed since the app read them.</summary>
    public const string StaleHolds =
        "Some holds changed since the app read them and were not updated (saved.stale; their current state is in current). The rest of the batch was saved.";

    /// <summary>The reason of an update left out because it stacks its hold on an added one that was refused.</summary>
    public const string BaseRefused = "A hold mounted on one that was not saved was left out too.";

    /// <summary>What follows the reasons in the answer when holds were refused.</summary>
    public const string RestSaved = "Everything else was saved.";

    /// <summary>The answer when a hold in updated was deleted while the batch was saved (what was saved before it stays).</summary>
    public const string HoldGone = "A hold in updated was deleted while the batch was saved. Load the panel's holds again.";

    /// <summary>The service's refusal for a hold that is not there (any more).</summary>
    private const string HoldGoneMessage = "Hold not found";

    /// <summary>How often a saved hold's receipt is written before the save goes on without it.</summary>
    public const int CompleteAttempts = 3;

    /// <summary>The refusal for an added hold without its clientId.</summary>
    public const string MissingClientId = "Every added hold needs a clientId: the app's own id for it, kept for a resend.";

    /// <summary>The answer while an earlier send of the same added hold is still being saved.</summary>
    public const string StillSaving = "An earlier send of this batch is still saving one of its added holds. Send it again in a moment.";

    /// <summary>The answer for a clientId the app already used for another write.</summary>
    public const string ClientIdTaken = "A clientId of an added hold was already used for another write. Give the hold a new one.";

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

        return Ok(await ReadHoldsAsync(wallId, panelId));
    }

    /// <summary>
    /// Saves the editor's changes as one audited journal batch. Answers the new ids of the added holds (by the caller's
    /// <c>clientId</c>), the boulders the deletions retired, and the panel's holds after the save. The steps are the web's
    /// separate service calls, not one transaction: when one fails, the answer carries the refusal's status (500 for an
    /// unexpected failure) with what was saved before it. The same batch sent again (its answer lost to a timeout or a dropped
    /// connection) is safe as it is: an added hold whose clientId was saved gets its saved id back instead of a second hold,
    /// updates and marks write the same state again, and deleted ids that no hold has any more count as done. An update
    /// with an <c>expectedRevision</c> the hold has moved past is not written when it would change the hold: the rest of
    /// the batch is saved and the answer is 409 with those holds in <c>saved.stale</c> and their state in <c>current</c>
    /// (a resend of an update that landed changes nothing, so it is done, not stale). A hold whose name is too long is left
    /// out in the same way: the rest is saved, and the answer is 400 (409 when others were stale) with the reason in
    /// <c>message</c> and the hold in <c>saved.refused</c>.
    /// </summary>
    [HttpPost("batch")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DevicePanelHoldBatchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DevicePanelHoldBatchFailed>(StatusCodes.Status400BadRequest)]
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

        if (body.FieldProblem() is { } fields)
        {
            return BadRequest(new ApiErrorResponse(fields));
        }

        if ((body.Added ?? []).Any(h => h.ClientId == Guid.Empty))
        {
            return BadRequest(new ApiErrorResponse(MissingClientId));
        }

        var live = (await panels.GetPanelHoldEntitiesAsync(wallId, panelId)).Select(h => h.Id).ToHashSet();
        if (!body.NamedHoldIds().All(live.Contains))
        {
            return BadRequest(new ApiErrorResponse(UnknownHold));
        }

        // A deleted id that no hold has any more is done (the first send of this batch deleted it); one that is still a
        // hold, of another panel or wall or an older photo, is not this panel's to delete.
        if (await StillAHoldAsync((body.Deleted ?? []).Where(id => !live.Contains(id)).ToList(), ct))
        {
            return BadRequest(new ApiErrorResponse(NotThisPanels));
        }

        return await audit.RunAsync(User, wallId, BatchAction, () => SaveAsync(wallId, panelId, body, live));
    }

    private async Task<IActionResult> SaveAsync(Guid wallId, Guid panelId, DevicePanelHoldBatchRequest body, IReadOnlySet<Guid> live)
    {
        var done = new DevicePanelHoldBatchProgress();
        done.AlreadyGone.AddRange((body.Deleted ?? []).Where(id => !live.Contains(id)));
        try
        {
            var userId = (await currentUser.GetCurrentUserAsync()).Id;
            await ApplyAsync(wallId, panelId, userId, body, [.. (body.Deleted ?? []).Where(live.Contains)], done);
        }
        catch (Exception ex)
        {
            return Failed(ex, wallId, done);
        }

        var after = await ReadHoldsAsync(wallId, panelId);
        var reasons = string.Join(' ', done.Refused.Values.Distinct());
        return done switch
        {
            { Stale.Count: > 0 } => StatusCode(
                StatusCodes.Status409Conflict,
                new DevicePanelHoldBatchFailed($"{reasons} {StaleHolds}".TrimStart(), done, [.. after.Where(h => done.Stale.Contains(h.Id))])),
            { Refused.Count: > 0 } => BadRequest(new DevicePanelHoldBatchFailed($"{reasons} {RestSaved}", done)),
            _ => Ok(new DevicePanelHoldBatchResponse(done.SavedIds, done.Retired, after)),
        };
    }

    /// <summary>
    /// Adds the hold, once per clientId: its receipt is taken before the add and completed with the saved hold, so a
    /// resend of the same hold (its answer lost to a timeout) gets the saved id back instead of a second hold. A failed add
    /// releases the receipt, so its resend adds it.
    /// </summary>
    private async Task<Guid> AddOnceAsync(Guid wallId, Guid panelId, Guid userId, DevicePanelHoldAdd hold)
    {
        var claim = await receipts.ClaimAsync(userId, hold.ClientId, ReceiptKind, panelId, CancellationToken.None);
        switch (claim.State)
        {
            case DeviceWriteClaimState.Replay:
                return claim.SubjectId!.Value;
            case DeviceWriteClaimState.InFlight:
                throw new InvalidOperationException(StillSaving);
            case DeviceWriteClaimState.Mismatch:
                throw new InvalidOperationException(ClientIdTaken);
        }

        Guid saved;
        try
        {
            saved = await panels.AddPanelHoldAsync(
                wallId, panelId, hold.X, hold.Y, hold.Radius, hold.Color, hold.Category, hold.ShapePoints, hold.Material, hold.HandType,
                shapeControlPoints: hold.ShapeControlPoints,
                name: hold.Name,
                isOnKickboard: hold.IsOnKickboard ?? false);
        }
        catch
        {
            await receipts.ReleaseAsync(userId, hold.ClientId);
            throw;
        }

        await CompleteReceiptAsync(userId, hold.ClientId, saved);
        return saved;
    }

    /// <summary>
    /// Records the saved hold on its receipt, trying <see cref="CompleteAttempts"/> times. The hold is saved either way and
    /// its id is answered; a receipt that stays unfinished answers a resend 409 until it counts as abandoned.
    /// </summary>
    private async Task CompleteReceiptAsync(Guid userId, Guid clientId, Guid saved)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await receipts.CompleteAsync(userId, clientId, saved, CancellationToken.None);
                return;
            }
            catch (Exception ex) when (attempt < CompleteAttempts)
            {
                logger.LogWarning(ex, "Receipt of hold {HoldId} not written (attempt {Attempt}); trying again", saved, attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Receipt of hold {HoldId} not written after {Attempts} attempts; a resend waits for it", saved, attempt);
                return;
            }
        }
    }

    /// <summary>True when any of <paramref name="ids"/> is still a hold anywhere (an id nothing has is gone).</summary>
    private async Task<bool> StillAHoldAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return false;
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = Guid.Empty;
        return await db.Holds.IgnoreQueryFilters().AnyAsync(h => ids.Contains(h.Id), ct);
    }

    /// <summary>A step failed: its refusal (or a 500 for anything unexpected, logged and not echoed) with what was saved.</summary>
    private ObjectResult Failed(Exception ex, Guid wallId, DevicePanelHoldBatchProgress done)
    {
        var (status, message) = (ex, DeviceWallRefusal.FromService(ex)) switch
        {
            (InvalidOperationException { Message: StillSaving }, _) => (StatusCodes.Status409Conflict, StillSaving),
            (InvalidOperationException { Message: ClientIdTaken }, _) => (StatusCodes.Status400BadRequest, ClientIdTaken),
            (InvalidOperationException { Message: HoldGoneMessage }, _) => (StatusCodes.Status404NotFound, HoldGone),
            (_, ObjectResult { StatusCode: { } code, Value: ApiErrorResponse error }) => (code, error.Message),
            (_, NotFoundResult) => (StatusCodes.Status404NotFound, "Not found."),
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
