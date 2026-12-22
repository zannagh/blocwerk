using Blocwerk.Core.Access;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Serilog;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// REST surface for the two boulder mutations the client-side offline queue can replay: create
/// and revise. Both are reachable without a live Blazor circuit, so a queued submit still lands
/// after the SignalR connection has dropped.
/// <para>
/// Idempotency mirrors <see cref="OfflineActionsController"/> but keys off the boulder id rather
/// than a per-row client request id. The client mints the boulder <see cref="Boulder.Id"/>, so a
/// replayed create is an upsert on that id and a replayed revise re-applies the same holds and
/// fields (a no-op). Neither can ever produce a duplicate, so both answer 200 on replay and never
/// 409.
/// </para>
/// </summary>
[ApiController]
[Route("api/offline/boulders")]
[Authorize]
[RequireClientHeader]
[Produces("application/json")]
public sealed class OfflineBouldersController : ControllerBase
{
    // Verbatim domain-guard messages the Core service throws. Only these are treated as permanent;
    // anything else surfacing as InvalidOperationException is infrastructure and stays retryable,
    // because EF Core and Npgsql also raise it for transient connection failures.
    internal static readonly Dictionary<string, int> PermanentGuards = new(StringComparer.Ordinal)
    {
        ["Boulder not found"] = StatusCodes.Status404NotFound,
        ["Wall not found"] = StatusCodes.Status404NotFound,
        [BoulderService.CreatorOrAdminRevisionMessage] = StatusCodes.Status403Forbidden,
        [BoulderService.SentByOthersRevisionMessage] = StatusCodes.Status403Forbidden,
        ["Select at least one hold"] = StatusCodes.Status400BadRequest,
        [BoulderService.WallChangedMessage] = StatusCodes.Status400BadRequest,
        [BoulderService.UnconfirmedHoldMessage] = StatusCodes.Status400BadRequest,
        [BoulderService.HoldOtherWallMessage] = StatusCodes.Status400BadRequest,
        [BoulderService.IdOnOtherWallMessage] = StatusCodes.Status409Conflict,
        [BoulderService.VariantOtherWallMessage] = StatusCodes.Status400BadRequest,
    };

    private readonly IBoulderService boulderService;
    private readonly ICurrentUserService currentUser;
    private readonly IWallHoldTypeService wallHoldTypes;

    public OfflineBouldersController(IBoulderService boulderService, ICurrentUserService currentUser, IWallHoldTypeService wallHoldTypes)
    {
        this.boulderService = boulderService;
        this.currentUser = currentUser;
        this.wallHoldTypes = wallHoldTypes;
    }

    /// <summary>
    /// Creates (or, on replay, returns) the boulder the client minted the id for. Returns the
    /// canonical boulder so the client can reconcile its optimistic state with server truth.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create([FromBody] CreateBoulderRequest request)
    {
        if (request.Id == Guid.Empty || request.WallId == Guid.Empty)
        {
            return Task.FromResult<IActionResult>(Permanent("A boulder id and wall id are required."));
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Task.FromResult<IActionResult>(Permanent("A boulder name is required."));
        }

        return ExecuteAsync(request.ClientRequestId, request.QueuedForUserId, async () =>
        {
            var boulder = await boulderService.CreateBoulderAsync(
                request.WallId,
                request.Name,
                request.Grade,
                request.ToInputs(),
                request.IsDraft,
                request.KickboardFootholdsOn,
                request.HandsFollowFeet,
                request.FootColorOnly,
                request.Id,
                request.NoMatch,
                request.Setters,
                request.CustomRule,
                (BoulderStyle)request.Styles,
                request.VariantOfBoulderId,
                keepOnOldWall: true,
                lapGrades: request.LapGrades,
                filledInEarlier: true);

            return Canonical(boulder, BoulderService.LoweredNote(boulder, request.Grade, request.LapGrades));
        });
    }

    /// <summary>
    /// Revises (remaps) the boulder addressed by <paramref name="id"/>. Replaying the same
    /// snapshot re-applies the same state and returns 200 rather than failing.
    /// </summary>
    [HttpPost("{id:guid}")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Revise(Guid id, [FromBody] ReviseBoulderRequest request)
    {
        if (id == Guid.Empty)
        {
            return Task.FromResult<IActionResult>(Permanent("A boulder id is required."));
        }

        return ExecuteAsync(request.ClientRequestId, request.QueuedForUserId, async () =>
        {
            var current = request.Styles is null && request.HoldTypes is null ? null : await boulderService.GetBoulderAsync(id);
            var boulder = await boulderService.ReviseBoulderAsync(
                id,
                request.ToInputs(),
                request.Name,
                request.Grade,
                request.KickboardFootholdsOn,
                request.HandsFollowFeet,
                request.FootColorOnly ?? string.Empty, // "" clears the foot colour server-side; null would mean "leave unchanged".
                request.NoMatch,
                request.Setters,
                request.CustomRule,
                StylesToStore(request, current),
                await HoldTypesToStoreAsync(request, current),
                request.LapGrades,
                filledInEarlier: true);

            return Canonical(boulder, BoulderService.LoweredNote(boulder, request.Grade, request.LapGrades));
        });
    }

    // A queued form may come from a page that did not know every style: those stay, as on the companion app's route.
    private static BoulderStyle? StylesToStore(ReviseBoulderRequest request, Boulder? current) =>
        request.Styles is { } sent
            ? BoulderStyles.KeepUnknown((BoulderStyle)sent, (BoulderStyle?)request.KnownStyles, current?.Styles ?? BoulderStyle.None)
            : null;

    // The names are the wall's; a queued form keeps the types it did not know (knownHoldTypes), as styles do.
    private async Task<BoulderHoldTypeChange?> HoldTypesToStoreAsync(ReviseBoulderRequest request, Boulder? current)
    {
        if (request.HoldTypes is null)
        {
            return BoulderHoldTypeChange.FromLegacy(request.HoldType);
        }

        var catalog = current is null ? BoulderHoldTypeCatalog.BuiltIn : await wallHoldTypes.GetCatalogAsync(current.WallId);
        return BoulderHoldTypeChange.FromNames(request.HoldTypes, catalog, (BoulderHoldType?)request.KnownHoldTypes);
    }

    /// <summary>The boulder as a create or revise answers it; shared with the companion app's setter routes.</summary>
    /// <param name="boulder">The stored boulder.</param>
    /// <param name="notice">What the setter should hear about it, shown by the offline queue until dismissed; usually null.</param>
    internal static object Canonical(Boulder boulder, string? notice = null) => new
    {
        boulderId = boulder.Id,
        wallId = boulder.WallId,
        name = boulder.Name,
        grade = boulder.Grade,
        isDraft = boulder.IsDraft,
        isHistoric = boulder.IsHistoric,
        holdCount = boulder.BoulderHolds.Count,
        notice,
    };

    /// <summary>
    /// Runs an action and maps domain exceptions onto the status codes the client queue branches
    /// on. A replayed-but-already-applied create/revise reaches the success path (the service
    /// returns the stored boulder rather than throwing), so it answers 200 and the queue clears
    /// the entry.
    /// </summary>
    private async Task<IActionResult> ExecuteAsync(
        Guid? clientRequestId,
        Guid? queuedForUserId,
        Func<Task<object>> action)
    {
        try
        {
            // See OfflineActionOwnership: never write a queued snapshot under whoever happens to be
            // signed in at replay time. 409 keeps the entry queued for its real owner.
            if (!await OfflineActionOwnership.MatchesCallerAsync(currentUser, queuedForUserId))
            {
                return StatusCode(
                    StatusCodes.Status409Conflict,
                    new OfflineActionError(OfflineActionOwnership.MismatchMessage, false));
            }

            var result = await action();
            return Ok(new OfflineActionResponse(true, clientRequestId, result));
        }
        catch (GuestReadOnlyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new OfflineActionError(ex.Message, true));
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(
                StatusCodes.Status401Unauthorized,
                new OfflineActionError("Your session has expired. Sign in to sync.", false));
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return Permanent(ex.Message);
        }
        catch (InvalidOperationException ex) when (PermanentGuards.TryGetValue(ex.Message, out var guardStatus))
        {
            return StatusCode(guardStatus, new OfflineActionError(ex.Message, true));
        }
        catch (UserFacingException ex)
        {
            // Written for the person (an unknown lap grade, for one): sending the same again can never succeed.
            return Permanent(ex.Message);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Offline boulder action failed");
            return StatusCode(
                StatusCodes.Status500InternalServerError,
                new OfflineActionError("The boulder could not be saved. It stays queued.", false));
        }
    }

    private ObjectResult Permanent(string message)
    {
        return StatusCode(
            StatusCodes.Status400BadRequest,
            new OfflineActionError(message, true));
    }
}
