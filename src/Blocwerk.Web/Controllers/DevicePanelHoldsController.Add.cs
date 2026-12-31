// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Controllers;

/// <summary>Adding a batch's new holds.</summary>
public sealed partial class DevicePanelHoldsController
{
    /// <summary>
    /// Adds the new holds, each after the one it sits on. One with too long a name, or a pull or squeeze without a
    /// direction, is recorded as refused, and so is what was to sit on it: without its base it would be saved as something
    /// else than was sent.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="panelId">The panel.</param>
    /// <param name="userId">Whose receipts the adds are.</param>
    /// <param name="added">The new holds.</param>
    /// <param name="live">The panel's holds before the batch.</param>
    /// <param name="done">Gets each step.</param>
    private async Task AddAllAsync(
        Guid wallId, Guid panelId, Guid userId, IReadOnlyList<DevicePanelHoldAdd> added, IReadOnlySet<Guid> live, DevicePanelHoldBatchProgress done)
    {
        var there = live.ToHashSet();
        foreach (var hold in DevicePanelHoldAddOrder.BasesFirst(added) ?? [])
        {
            if (hold.ChosenBase is { } on && done.Refused.ContainsKey(on))
            {
                done.Refused[hold.ClientId] = BaseRefused;
                continue;
            }

            // The service throws an ArgumentException for these, which would answer 500.
            if (hold.DirectionProblem() is { } direction)
            {
                done.Refused[hold.ClientId] = direction;
                continue;
            }

            try
            {
                done.SavedIds[hold.ClientId] = await AddOnceAsync(wallId, panelId, userId, hold, done, there);
            }
            catch (HoldNameTooLongException refused)
            {
                done.Refused[hold.ClientId] = refused.Message;
            }
        }

        foreach (var hold in added.Where(h => h.Unstack && done.SavedIds.ContainsKey(h.ClientId)))
        {
            await LeaveOnTheWallAsync(done.SavedIds[hold.ClientId], hold);
        }
    }

    /// <summary>
    /// Takes the hold off what the server's rule put it on. After all new holds: each of them takes what lies on it. One
    /// that somebody deleted since an earlier send of this batch has nothing left to do.
    /// </summary>
    private async Task LeaveOnTheWallAsync(Guid holdId, DevicePanelHoldAdd hold)
    {
        try
        {
            await walls.UpdateHoldAsync(holdId, new HoldEdit
            {
                X = hold.X,
                Y = hold.Y,
                Radius = hold.Radius,
                KeepGeometry = true,
                StackedOn = FieldUpdate<Guid?>.Set(null),
            });
        }
        catch (HoldGoneException gone)
        {
            logger.LogInformation("Hold {HoldId} was deleted since it was added", gone.HoldId);
        }
    }

    /// <summary>The saved id of the hold's chosen base; null without one, and when the base is not there any more.</summary>
    private static Guid? SavedBase(DevicePanelHoldAdd hold, DevicePanelHoldBatchProgress done, HashSet<Guid> there) =>
        hold.ChosenBase is { } on && done.SavedIds.GetValueOrDefault(on, on) is var saved && there.Contains(saved) ? saved : null;

    /// <summary>
    /// Adds the hold, once per clientId: its receipt is taken before the add and completed with the saved hold, so a
    /// resend of the same hold (its answer lost to a timeout) gets the saved id back instead of a second hold. A failed add
    /// releases the receipt, so its resend adds it.
    /// </summary>
    private async Task<Guid> AddOnceAsync(
        Guid wallId, Guid panelId, Guid userId, DevicePanelHoldAdd hold, DevicePanelHoldBatchProgress done, HashSet<Guid> there)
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
                pull: hold.Pull,
                productId: hold.ProductId,
                place: new HoldSetPlace(hold.SetMemberId, HoldMountNames.Parse(hold.Mount)),
                squeeze: hold.Squeeze,
                shapeControlPoints: hold.ShapeControlPoints,
                name: hold.Name,
                isOnKickboard: hold.IsOnKickboard ?? false,
                stackedOnHoldId: SavedBase(hold, done, there));
        }
        catch
        {
            await receipts.ReleaseAsync(userId, hold.ClientId);
            throw;
        }

        there.Add(saved);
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
}
