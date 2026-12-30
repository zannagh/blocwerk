// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallTraining;

/// <summary>Checks one editor save and applies it to a draft. The browser is not trusted for the shapes it sends.</summary>
public static class TrainingDraftEdit
{
    public const int MaxHolds = 3000;
    public const int MaxPoints = 256;
    public const int MaxHoles = 16;

    /// <summary>Copies of the added and changed holds, once every one of them is a sane shape on the photo: the editor may change its own during the save.</summary>
    public static IReadOnlyList<Hold> Validated(TrainingDraftChanges changes)
    {
        var edited = changes.Added.Concat(changes.Updated).Select(h => h.Clone()).ToList();
        if (edited.Count > MaxHolds || changes.Deleted.Count > MaxHolds)
        {
            throw new TrainingRefusedException("Too many holds in one save.");
        }

        foreach (var hold in edited)
        {
            if (!Sane(hold))
            {
                throw new TrainingRefusedException("A hold has a shape that cannot be saved. Undo the last change and try again.");
            }
        }

        return edited;
    }

    /// <summary>
    /// The draft after the save: changed holds replaced where they were, new ones appended, deleted ones gone. What the
    /// editor does not carry (the detector's box and volume call) stays with each hold.
    /// </summary>
    public static TrainingLabels Apply(TrainingLabels draft, IReadOnlyList<Hold> edited, IReadOnlyList<Guid> deleted)
    {
        var holds = draft.Holds.ToList();
        var at = holds.Select((h, i) => (h.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var touched = new List<IReadOnlyList<TrainingPoint>>();
        foreach (var hold in edited)
        {
            if (at.TryGetValue(hold.Id, out var index))
            {
                var before = holds[index];
                holds[index] = TrainingHoldMapper.ToLabel(hold, before);
                if (!TrainingHoldMapper.NothingButArrows(before, holds[index]))
                {
                    touched.Add(TrainingAreaRules.Outline(before));
                    touched.Add(TrainingAreaRules.Outline(holds[index]));
                }
            }
            else
            {
                at[hold.Id] = holds.Count;
                holds.Add(TrainingHoldMapper.ToLabel(hold, null));
                touched.Add(TrainingAreaRules.Outline(holds[^1]));
            }
        }

        var gone = deleted.ToHashSet();
        touched.AddRange(holds.Where(h => gone.Contains(h.Id)).Select(TrainingAreaRules.Outline));
        holds.RemoveAll(h => gone.Contains(h.Id));
        if (holds.Count > MaxHolds)
        {
            throw new TrainingRefusedException($"A photo can have at most {MaxHolds} holds.");
        }

        return TrainingAreaRules.AfterHoldEdits(draft with { Holds = holds }, touched);
    }

    /// <summary>The draft with one hold said to be right, or not any more. Its shape stays, so nothing has to be checked again.</summary>
    public static TrainingLabels SayRight(TrainingLabels draft, Guid holdId, bool right)
    {
        if (draft.Holds.All(h => h.Id != holdId))
        {
            throw new TrainingRefusedException("This hold is no longer there.");
        }

        return draft with { Holds = [.. draft.Holds.Select(h => h.Id == holdId ? h with { Vouched = right } : h)] };
    }

    /// <summary>The longest colour key a hold may carry (the palette's keys are a few letters).</summary>
    public const int MaxColorLength = 32;

    private static bool Sane(Hold hold) =>
        hold.Id != Guid.Empty
        && Finite(hold.X) && Finite(hold.Y) && Finite(hold.Radius)
        && hold.X is >= -1 and <= 2 && hold.Y is >= -1 and <= 2 && hold.Radius is > 0 and <= 1
        && Ring(hold.ShapePoints) && Ring(hold.ShapeControlPoints)
        && (hold.Name is null || hold.Name.Length <= 100)
        && (hold.Color is null || hold.Color.Length <= MaxColorLength)
        && Enum.IsDefined(hold.Category)
        && (hold.Material is not { } material || Enum.IsDefined(material))
        && (hold.HandType is not { } handType || Enum.IsDefined(handType))
        && Arrow(hold.PullDx, hold.PullDy) && Arrow(hold.SqueezeDx, hold.SqueezeDy)
        && (hold.ShapeHoles is null || (hold.ShapeHoles.Count <= MaxHoles && hold.ShapeHoles.All(Ring)));

    // None, or one that points somewhere.
    private static bool Arrow(double? dx, double? dy) =>
        dx is { } x && dy is { } y ? Hold.IsValidPull(new ShapePoint { Dx = x, Dy = y }) : dx is null && dy is null;

    private static bool Ring(List<ShapePoint>? points) =>
        points is null || (points.Count <= MaxPoints && points.All(p => Finite(p.Dx) && Finite(p.Dy)));

    private static bool Finite(double value) => double.IsFinite(value);
}
