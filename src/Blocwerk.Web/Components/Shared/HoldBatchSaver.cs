// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared.HoldTools;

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

    // Copies: the holds of the batch are the editor's own, which may be changed while the ones before them are saved.
    private readonly Dictionary<Hold, Hold> asSent = new(ReferenceEqualityComparer.Instance);

    /// <summary>Saves the batch; the outcome is also set on it.</summary>
    public async Task<HoldBatchOutcome> SaveAsync(WallPhotoEditor.BatchChanges changes)
    {
        foreach (var hold in changes.Added.Concat(changes.Updated))
        {
            asSent[hold] = hold.Clone();
        }

        foreach (var hold in changes.Added)
        {
            var id = hold.Id;
            await TryAsync(id, outcome.NotAdded, async () =>
            {
                hold.Id = savedIds[id] = await add(asSent[hold]);
                outcome.Saved++;
            });
        }

        await SaveBasesOfAddedAsync(changes);
        foreach (var hold in changes.Updated)
        {
            await TryAsync(hold.Id, outcome.NotUpdated, async () =>
            {
                await walls.UpdateHoldAsync(hold.Id, EditOf(asSent[hold], changes));
                outcome.Saved++;
            });
        }

        await MarkAsync(changes);
        outcome.GoneWithChange.UnionWith(outcome.Gone);
        foreach (var id in changes.Deleted.Where(id => !outcome.Gone.Contains(id)))
        {
            await TryAsync(id, outcome.NotDeleted, async () =>
            {
                outcome.Retired.AddRange(await walls.DeleteHoldRetiringAsync(id));
                outcome.Saved++;
            });
        }

        // Every hold sits on its new base under the id that base has now, also what is still to be saved.
        foreach (var hold in changes.Added.Concat(changes.Updated))
        {
            hold.StackedOnHoldId = Saved(hold.StackedOnHoldId);
        }

        changes.Outcome = outcome;
        return outcome;
    }

    /// <summary>
    /// What a new hold was put on here, or that it was left on the wall. After all new holds: its base may be one of them,
    /// and each of them stacks what lies on it by the rule. Those on the wall first, or such a stack could close a loop.
    /// </summary>
    private async Task SaveBasesOfAddedAsync(WallPhotoEditor.BatchChanges changes)
    {
        var chosen = changes.Restacked.Where(savedIds.ContainsKey).Select(id => savedIds[id]).ToHashSet();
        foreach (var hold in changes.Added.Where(h => chosen.Contains(h.Id)).OrderBy(h => asSent[h].StackedOnHoldId is not null))
        {
            var sent = asSent[hold];
            await TryAsync(hold.Id, outcome.NotUpdated, () => walls.UpdateHoldAsync(hold.Id, new HoldEdit
            {
                X = sent.X,
                Y = sent.Y,
                Radius = sent.Radius,
                KeepGeometry = true,
                StackedOn = FieldUpdate<Guid?>.Set(Saved(sent.StackedOnHoldId)),
            }));
        }
    }

    /// <summary>
    /// The marks, which arrive only here, come after the geometry: the flag describes the hold as saved. The first mark
    /// forgets the pull, squeeze and product, so what was set on the hold here is written again; not for a hold whose own save
    /// failed, which keeps it to be saved.
    /// </summary>
    private async Task MarkAsync(WallPhotoEditor.BatchChanges changes)
    {
        // A new hold is marked under the id it got; one that was not added keeps its mark in the editor.
        foreach (var id in changes.MarkedChanged.Where(id => !outcome.NotAdded.Contains(id)))
        {
            var holdId = savedIds.GetValueOrDefault(id, id);
            if (outcome.Gone.Contains(holdId))
            {
                continue;
            }

            var again = changes.AfterMark.GetValueOrDefault(id);
            await TryAsync(holdId, outcome.NotMarked, async () =>
            {
                var marked = outcome.StoredByMark[holdId] = await walls.MarkHoldModifiedAsync(holdId);
                outcome.Marked[holdId] = again = AfterMark(again, marked);
            });
            if (again is not null && outcome.Marked.ContainsKey(holdId) && !outcome.NotUpdated.Contains(holdId))
            {
                await TryAsync(holdId, outcome.NotUpdated, () => walls.UpdateHoldAsync(holdId, again));
            }
        }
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
    private HoldEdit EditOf(Hold hold, WallPhotoEditor.BatchChanges changes)
    {
        var whole = WholeOf(hold, changes);
        if (!changes.Before.TryGetValue(hold.Id, out var before))
        {
            return whole;
        }

        var changed = HoldFields.Differences(before, hold);
        changed.UnionWith(changes.Chosen.GetValueOrDefault(hold.Id) ?? []);

        // "Reset shape to circle" says so outright, whatever this editor showed before.
        if (changes.ResetToCircle.Contains(hold.Id))
        {
            changed.Add(nameof(Hold.ShapePoints));
        }

        return WithSuggestion(OnlyChanged(whole, changed), before, hold);
    }

    // A suggested pull direction is never sent as such: only that it was kept as it is, or that it is gone.
    private static HoldEdit WithSuggestion(HoldEdit edit, Hold before, Hold hold) =>
        before.GetProposedPull() is not null && hold.GetProposedPull() is null
            ? edit with { DropProposedPull = true, PullWasSuggested = HoldPullSuggestion.WasKept(before, hold) }
            : edit;

    // The first mark leaves no direction, so a kept suggestion is written again. One that is still there after the mark is
    // what the save has just written, or what somebody set meanwhile: a guess does not replace that.
    private static HoldEdit? AfterMark(HoldEdit? again, Hold marked) => again is not { PullWasSuggested: true }
        ? again
        : again with { PullWasSuggested = false, Pull = marked.GetPull() is null ? again.Pull : FieldUpdate<ShapePoint?>.Keep };

    private HoldEdit WholeOf(Hold hold, WallPhotoEditor.BatchChanges changes) => HoldEdit.FromEditorState(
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
        squeeze: FieldUpdate<ShapePoint?>.Set(hold.GetSqueeze())) with
    {
        // Only when the hold says something or said it before: a clearing is sent, a hold without stays untouched.
        SetMember = hold.SetMemberId is not null || changes.Before.GetValueOrDefault(hold.Id)?.SetMemberId is not null
            ? FieldUpdate<Guid?>.Set(hold.SetMemberId)
            : FieldUpdate<Guid?>.Keep,
        Mount = hold.Mount is not null || changes.Before.GetValueOrDefault(hold.Id)?.Mount is not null
            ? FieldUpdate<HoldMounts?>.Set(hold.Mount)
            : FieldUpdate<HoldMounts?>.Keep,
    };

    // What was not changed here is left as it is stored, which may be newer than what this editor shows.
    private static HoldEdit OnlyChanged(HoldEdit whole, HashSet<string> changed)
    {
        FieldUpdate<T> If<T>(FieldUpdate<T> update, params string[] fields) =>
            fields.Any(changed.Contains) ? update : FieldUpdate<T>.Keep;

        // Colour and material only together: apart they can make a pair the palette refuses. The same when a
        // suggested colour was only confirmed.
        string[] paint = [nameof(Hold.Color), nameof(Hold.Material), nameof(Hold.ProposedColor)];

        return whole with
        {
            KeepGeometry = !changed.Overlaps([nameof(Hold.X), nameof(Hold.Y), nameof(Hold.Radius)]),

            Color = If(whole.Color, paint),
            Material = If(whole.Material, paint),
            HandType = If(whole.HandType, nameof(Hold.HandType)),
            Category = If(whole.Category, nameof(Hold.Category)),
            IsOnKickboard = If(whole.IsOnKickboard, nameof(Hold.IsOnKickboard)),
            Name = If(whole.Name, nameof(Hold.Name)),
            ShapePoints = If(whole.ShapePoints, nameof(Hold.ShapePoints), nameof(Hold.ShapeControlPoints)),
            Pull = If(whole.Pull, nameof(Hold.PullDx), nameof(Hold.PullDy)),
            Squeeze = If(whole.Squeeze, nameof(Hold.SqueezeDx), nameof(Hold.SqueezeDy)),
            Product = If(whole.Product, nameof(Hold.HoldProductId)),
            SetMember = If(whole.SetMember, nameof(Hold.SetMemberId)),
            Mount = If(whole.Mount, nameof(Hold.Mount)),
        };
    }

    /// <summary>A base that was added in the same batch, under the id it was saved with.</summary>
    private Guid? Saved(Guid? baseId) => baseId is { } on && savedIds.TryGetValue(on, out var saved) ? saved : baseId;
}
