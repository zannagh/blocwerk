// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Saves what the wall editor hands over, hold by hold. A hold somebody else removed meanwhile is left out; one that
/// cannot be saved for another reason stays to be saved, and neither keeps the others from being saved.
/// </summary>
/// <param name="walls">Updates, marks and deletes.</param>
/// <param name="add">Saves a new hold and answers its id.</param>
/// <param name="logger">Gets every failure that is not a removed hold.</param>
internal sealed class HoldBatchSaver(IWallService walls, Func<Hold, Task<Guid>> add, ILogger logger)
{
    private readonly HoldBatchOutcome outcome = new();
    private readonly Dictionary<Guid, Guid> savedIds = [];

    /// <summary>Saves the batch; the outcome is also set on it.</summary>
    public async Task<HoldBatchOutcome> SaveAsync(WallPhotoEditor.BatchChanges changes)
    {
        foreach (var hold in changes.Added)
        {
            var id = hold.Id;
            await TryAsync(id, outcome.NotAdded, async () =>
            {
                hold.Id = savedIds[id] = await add(hold);
                outcome.Saved++;
            });
        }

        foreach (var hold in changes.Updated)
        {
            await TryAsync(hold.Id, outcome.NotUpdated, async () =>
            {
                await walls.UpdateHoldAsync(hold.Id, EditOf(hold, changes));
                outcome.Saved++;
            });
        }

        // The marks, which arrive only here, come after the geometry: the flag describes the hold as saved.
        foreach (var id in changes.MarkedChanged.Where(id => !outcome.Gone.Contains(id)))
        {
            await TryAsync(id, outcome.NotMarked, () => walls.MarkHoldModifiedAsync(id));
        }

        outcome.GoneWithChange.UnionWith(outcome.Gone);
        foreach (var id in changes.Deleted.Where(id => !outcome.Gone.Contains(id)))
        {
            await TryAsync(id, outcome.NotDeleted, async () =>
            {
                outcome.Retired.AddRange(await walls.DeleteHoldRetiringAsync(id));
                outcome.Saved++;
            });
        }

        // What is still to be saved sits on its new base under the id that base has now.
        foreach (var hold in changes.Updated.Where(h => outcome.NotUpdated.Contains(h.Id)))
        {
            hold.StackedOnHoldId = Saved(hold.StackedOnHoldId);
        }

        changes.Outcome = outcome;
        return outcome;
    }

    private async Task TryAsync(Guid id, HashSet<Guid> left, Func<Task> save)
    {
        try
        {
            await save();
        }
        catch (HoldGoneException gone) when (gone.HoldId == id)
        {
            outcome.Gone.Add(id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Told to the user by the page, and still in the editor to be saved again.
            logger.LogError(ex, "Hold {HoldId} of the wall editor's changes was not saved", id);
            left.Add(id);
            outcome.Reason ??= (ex as UserFacingException)?.Message;
        }
    }

    // A move or a resize is a correction of where we think the hold is, never a claim that it physically changed (between
    // panel photos it shifts by parallax alone), so it flags no boulders: "changed" is the mark, a decision of its own.
    private HoldEdit EditOf(Hold hold, WallPhotoEditor.BatchChanges changes) => HoldEdit.FromEditorState(
        hold.X,
        hold.Y,
        hold.Radius,
        hold.Color,
        hold.Category,
        hold.IsOnKickboard,
        hold.ShapePoints,
        hold.Name,
        hold.Material,
        hold.HandType,
        flagBouldersOnMove: false,
        colorStillProposed: hold.HasProposedColor,
        resetToCircle: changes.ResetToCircle.Contains(hold.Id),
        shapeControlPoints: HoldOutlineSpline.CurrentControlPoints(hold),
        stackedOn: changes.Restacked.Contains(hold.Id) ? FieldUpdate<Guid?>.Set(Saved(hold.StackedOnHoldId)) : FieldUpdate<Guid?>.Keep,
        pull: FieldUpdate<ShapePoint?>.Set(hold.GetPull()),
        product: FieldUpdate<Guid?>.Set(hold.HoldProductId),
        squeeze: FieldUpdate<ShapePoint?>.Set(hold.GetSqueeze()));

    /// <summary>A base that was added in the same batch, under the id it was saved with.</summary>
    private Guid? Saved(Guid? baseId) => baseId is { } on && savedIds.TryGetValue(on, out var saved) ? saved : baseId;
}
