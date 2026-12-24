// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>Saves what the editor of this wall hands over: of the wall's one photo, or of the panel that is edited.</summary>
public partial class WallDetail
{
    // Long enough to read which holds are gone. Not awaited: the save is over, and the editor may save again.
    private const int LongToast = 9000;

    private async Task OnBatchSave(WallPhotoEditor.BatchChanges changes)
    {
        var outcome = await SaveBatchAsync(changes, async hold => (await WallService.AddHoldAsync(
            WallId,
            hold.X,
            hold.Y,
            hold.Radius,
            hold.Color,
            hold.Category,
            hold.ShapePoints,
            material: hold.Material,
            handType: hold.HandType,
            pull: hold.GetPull(),
            productId: hold.HoldProductId,
            squeeze: hold.GetSqueeze(),
            shapeControlPoints: HoldOutlineSpline.CurrentControlPoints(hold),
            name: hold.Name,
            isOnKickboard: hold.IsOnKickboard)).Id);
        if (!outcome.Complete)
        {
            await ReadAgainAsync(async () =>
            {
                if (await Cache.GetWallAsync(WallId) is { } wall)
                {
                    _holds = outcome.Merge(_holds, wall.Holds.Select(h => h.Clone()));
                }
            });
        }

        await TellAsync(outcome, changes);
    }

    /// <summary>Like <see cref="OnBatchSave"/>, but new holds go to the edited panel, and its holds are read again.</summary>
    private async Task OnPanelBatchSave(WallPhotoEditor.BatchChanges changes)
    {
        if (_editingPanel is not { } panel)
        {
            return;
        }

        var outcome = await SaveBatchAsync(changes, hold => WallPanelService.AddPanelHoldAsync(
            WallId,
            panel.Id,
            hold.X,
            hold.Y,
            hold.Radius,
            hold.Color,
            hold.Category,
            hold.ShapePoints,
            hold.Material,
            hold.HandType,
            hold.GetPull(),
            hold.HoldProductId,
            hold.GetSqueeze(),
            shapeControlPoints: HoldOutlineSpline.CurrentControlPoints(hold),
            name: hold.Name,
            isOnKickboard: hold.IsOnKickboard));
        await ReadAgainAsync(async () =>
        {
            var edited = _editingPanelHolds;
            await LoadEditingPanelHolds();
            if (outcome.Left > 0)
            {
                _editingPanelHolds = outcome.Merge(edited, _editingPanelHolds);
            }
        });
        await TellAsync(outcome, changes);
    }

    private async Task<HoldBatchOutcome> SaveBatchAsync(WallPhotoEditor.BatchChanges changes, Func<Hold, Task<Guid>> add)
    {
        var outcome = await new HoldBatchSaver(WallService, add, Logger).SaveAsync(changes);
        _lastBatchRetired.AddRange(outcome.Retired);
        return outcome;
    }

    /// <summary>Reads the holds after a save. When that fails, the editor keeps the ones it has: what is not saved yet is in them.</summary>
    private async Task ReadAgainAsync(Func<Task> read)
    {
        try
        {
            await read();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogError(ex, "The holds of wall {WallId} could not be read again after a save", WallId);
        }
    }

    private Task TellAsync(HoldBatchOutcome outcome, WallPhotoEditor.BatchChanges changes)
    {
        var text = HoldBatchNotice.Text(outcome, changes.Names);
        if (outcome.Complete)
        {
            return ShowToast(text);
        }

        _ = ShowToast(text, LongToast);
        return Task.CompletedTask;
    }
}
