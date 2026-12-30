// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// Between the draft's labels and the <see cref="Hold"/> objects the wall editor works on. Those holds live only in the
/// page's memory: their <see cref="Hold.WallId"/> carries the project id and they are never added to a database.
/// </summary>
public static class TrainingHoldMapper
{
    public static Hold ToHold(TrainingHold label, Guid projectId) => new()
    {
        Id = label.Id,
        WallId = projectId,
        X = label.X,
        Y = label.Y,
        Radius = label.Radius,
        ShapePoints = Copy(label.Shape),
        ShapeControlPoints = Copy(label.ShapeControls),
        Name = label.Name,
        IsOnKickboard = label.OnKickboard,
        ShapeHoles = ShapePoint.CloneRings(label.Holes),
        OutlineSource = label.OutlineSource,
        Color = label.Color,
        Category = label.Category,
        Material = label.Material,
        HandType = label.HandType,
        StackedOnHoldId = label.StackedOnId,
        PullDx = label.Pull?.Dx,
        PullDy = label.Pull?.Dy,
        SqueezeDx = label.Squeeze?.Dx,
        SqueezeDy = label.Squeeze?.Dy,
        Confidence = label.Confidence,
        IsAutoDetected = label.Confidence > 0,
    };

    /// <summary>
    /// The label for an edited hold. What the editor does not show (the detector's box and volume call) is kept from
    /// <paramref name="before"/>, the same hold's label as it was. Whoever changes the label of a hold somebody was unsure of
    /// vouches for it, and a wall's hold is then no longer as it came; a save that leaves the label as it was (another name,
    /// the app sending every hold) says nothing, and neither does an arrow: it is no word on the outline.
    /// </summary>
    public static TrainingHold ToLabel(Hold hold, TrainingHold? before)
    {
        var label = new TrainingHold
        {
            Id = hold.Id,
            X = hold.X,
            Y = hold.Y,
            Radius = hold.Radius,
            Shape = Copy(hold.ShapePoints),
            ShapeControls = Copy(hold.ShapeControlPoints),
            Name = string.IsNullOrWhiteSpace(hold.Name) ? null : hold.Name.Trim(),
            OnKickboard = hold.IsOnKickboard,
            Holes = ShapePoint.CloneRings(hold.ShapeHoles),
            OutlineSource = hold.OutlineSource,
            Color = string.IsNullOrWhiteSpace(hold.Color) ? null : hold.Color,
            Category = hold.Category,
            Material = hold.Material,
            HandType = hold.HandType,
            StackedOnId = hold.StackedOnHoldId,
            Pull = hold.GetPull(),
            Squeeze = hold.GetSqueeze(),
            Confidence = before?.Confidence ?? 0,
            BoxWidth = before?.BoxWidth,
            BoxHeight = before?.BoxHeight,
            VolumeHint = before?.VolumeHint ?? false,
            Origins = before?.Origins,
            Vouched = before?.Vouched,
        };
        return before is null || !SameLabel(label, before)
            ? Changed(label)
            : label with { FromWall = before.FromWall };
    }

    /// <summary>The label after a person's change to it: theirs now, wherever it came from.</summary>
    public static TrainingHold Changed(TrainingHold label) =>
        label with { FromWall = null, Vouched = label.Vouched is null ? null : true };

    /// <summary>
    /// Whether a save changed nothing about a hold but at most its arrows, so that what was checked there stays checked. An
    /// arrow drawn and cleared again before the save is sent too, and is no change at all.
    /// </summary>
    public static bool NothingButArrows(TrainingHold before, TrainingHold after) =>
        SameLabel(before, after) && (before.Name, before.OnKickboard, before.StackedOnId) == (after.Name, after.OnKickboard, after.StackedOnId);

    /// <summary>
    /// Whether two labels say the same of a hold: where it is, its outline, colour and kind. The arrows are left out, as
    /// whoever draws one has not looked at the rest.
    /// </summary>
    private static bool SameLabel(TrainingHold a, TrainingHold b) =>
        (a.X, a.Y, a.Radius, a.Color, a.Category, a.Material, a.HandType) == (b.X, b.Y, b.Radius, b.Color, b.Category, b.Material, b.HandType)
        && SameRing(a.Shape, b.Shape)
        && (a.Holes?.Count ?? 0) == (b.Holes?.Count ?? 0)
        && (a.Holes ?? []).Zip(b.Holes ?? []).All(p => SameRing(p.First, p.Second));

    private static bool SameRing(List<ShapePoint>? a, List<ShapePoint>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) && (a ?? []).Zip(b ?? []).All(p => p.First.Dx == p.Second.Dx && p.First.Dy == p.Second.Dy);

    private static List<ShapePoint>? Copy(List<ShapePoint>? points) =>
        points?.Select(p => new ShapePoint { Dx = p.Dx, Dy = p.Dy }).ToList();
}
