// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>
/// Every stored field of a <see cref="Hold"/> (no navigation properties), to compare two holds and to write one back into
/// the other: the wall editor's undo and redo. A new field belongs here and in <see cref="Hold.Clone"/>.
/// </summary>
public static class HoldFields
{
    private static readonly (string Name, Func<Hold, Hold, bool> Same, Action<Hold, Hold> Write)[] All =
    [
        Field(nameof(Hold.Id), h => h.Id, (h, v) => h.Id = v),
        Field(nameof(Hold.Revision), h => h.Revision, (h, v) => h.Revision = v),
        Field(nameof(Hold.WallId), h => h.WallId, (h, v) => h.WallId = v),
        Field(nameof(Hold.WallPanelId), h => h.WallPanelId, (h, v) => h.WallPanelId = v),
        Field(nameof(Hold.X), h => h.X, (h, v) => h.X = v),
        Field(nameof(Hold.Y), h => h.Y, (h, v) => h.Y = v),
        Field(nameof(Hold.Radius), h => h.Radius, (h, v) => h.Radius = v),
        Field(nameof(Hold.ShapePoints), h => h.ShapePoints, (h, v) => h.ShapePoints = v, SameRing, CopyRing),
        Field(nameof(Hold.ShapeControlPoints), h => h.ShapeControlPoints, (h, v) => h.ShapeControlPoints = v, SameRing, CopyRing),
        Field(nameof(Hold.ShapeHoles), h => h.ShapeHoles, (h, v) => h.ShapeHoles = v, SameRings, ShapePoint.CloneRings),
        Field(nameof(Hold.Name), h => h.Name, (h, v) => h.Name = v),
        Field(nameof(Hold.Color), h => h.Color, (h, v) => h.Color = v),
        Field(nameof(Hold.ProposedColor), h => h.ProposedColor, (h, v) => h.ProposedColor = v),
        Field(nameof(Hold.Material), h => h.Material, (h, v) => h.Material = v),
        Field(nameof(Hold.Category), h => h.Category, (h, v) => h.Category = v),
        Field(nameof(Hold.HandType), h => h.HandType, (h, v) => h.HandType = v),
        Field(nameof(Hold.IsOnKickboard), h => h.IsOnKickboard, (h, v) => h.IsOnKickboard = v),
        Field(nameof(Hold.IsAutoDetected), h => h.IsAutoDetected, (h, v) => h.IsAutoDetected = v),
        Field(nameof(Hold.Confidence), h => h.Confidence, (h, v) => h.Confidence = v),
        Field(nameof(Hold.DiscardReason), h => h.DiscardReason, (h, v) => h.DiscardReason = v),
        Field(nameof(Hold.Generation), h => h.Generation, (h, v) => h.Generation = v),
        Field(nameof(Hold.NeedsReview), h => h.NeedsReview, (h, v) => h.NeedsReview = v),
        Field(nameof(Hold.MarkedChanged), h => h.MarkedChanged, (h, v) => h.MarkedChanged = v),
        Field(nameof(Hold.IsVirtual), h => h.IsVirtual, (h, v) => h.IsVirtual = v),
        Field(nameof(Hold.KeptUnconfirmedGeneration), h => h.KeptUnconfirmedGeneration, (h, v) => h.KeptUnconfirmedGeneration = v),
        Field(nameof(Hold.AlignmentSourceHoldId), h => h.AlignmentSourceHoldId, (h, v) => h.AlignmentSourceHoldId = v),
        Field(nameof(Hold.StackedOnHoldId), h => h.StackedOnHoldId, (h, v) => h.StackedOnHoldId = v),
        Field(nameof(Hold.PullDx), h => h.PullDx, (h, v) => h.PullDx = v),
        Field(nameof(Hold.PullDy), h => h.PullDy, (h, v) => h.PullDy = v),
        Field(nameof(Hold.ProposedPullDx), h => h.ProposedPullDx, (h, v) => h.ProposedPullDx = v),
        Field(nameof(Hold.ProposedPullDy), h => h.ProposedPullDy, (h, v) => h.ProposedPullDy = v),
        Field(nameof(Hold.ProposedPullCertainty), h => h.ProposedPullCertainty, (h, v) => h.ProposedPullCertainty = v),
        Field(nameof(Hold.SqueezeDx), h => h.SqueezeDx, (h, v) => h.SqueezeDx = v),
        Field(nameof(Hold.SqueezeDy), h => h.SqueezeDy, (h, v) => h.SqueezeDy = v),
        Field(nameof(Hold.TurnDeg), h => h.TurnDeg, (h, v) => h.TurnDeg = v),
        Field(nameof(Hold.TurnFrameId), h => h.TurnFrameId, (h, v) => h.TurnFrameId = v),
        Field(nameof(Hold.ForHand), h => h.ForHand, (h, v) => h.ForHand = v),
        Field(nameof(Hold.UseWallArrow), h => h.UseWallArrow, (h, v) => h.UseWallArrow = v),
        Field(nameof(Hold.HoldProductId), h => h.HoldProductId, (h, v) => h.HoldProductId = v),
        Field(nameof(Hold.SetMemberId), h => h.SetMemberId, (h, v) => h.SetMemberId = v),
        Field(nameof(Hold.Mount), h => h.Mount, (h, v) => h.Mount = v),
        Field(nameof(Hold.WidthMm), h => h.WidthMm, (h, v) => h.WidthMm = v),
        Field(nameof(Hold.HeightMm), h => h.HeightMm, (h, v) => h.HeightMm = v),
        Field(nameof(Hold.AreaMm2), h => h.AreaMm2, (h, v) => h.AreaMm2 = v),
        Field(nameof(Hold.FacetId), h => h.FacetId, (h, v) => h.FacetId = v),
        Field(nameof(Hold.PlaneAMm), h => h.PlaneAMm, (h, v) => h.PlaneAMm = v),
        Field(nameof(Hold.PlaneBMm), h => h.PlaneBMm, (h, v) => h.PlaneBMm = v),
        Field(nameof(Hold.FingerprintJson), h => h.FingerprintJson, (h, v) => h.FingerprintJson = v),
        Field(nameof(Hold.OutlineSource), h => h.OutlineSource, (h, v) => h.OutlineSource = v),
        Field(nameof(Hold.OutlineConfidence), h => h.OutlineConfidence, (h, v) => h.OutlineConfidence = v),
        Field(nameof(Hold.MetricSource), h => h.MetricSource, (h, v) => h.MetricSource = v),
        Field(nameof(Hold.FootprintMm), h => h.FootprintMm, (h, v) => h.FootprintMm = v),
        Field(nameof(Hold.ProtrusionMm), h => h.ProtrusionMm, (h, v) => h.ProtrusionMm = v),
        Field(nameof(Hold.VolumePlacementJson), h => h.VolumePlacementJson, (h, v) => h.VolumePlacementJson = v),
    ];

    /// <summary>Whether all fields are equal, outlines point by point.</summary>
    public static bool Same(Hold a, Hold b)
    {
        foreach (var field in All)
        {
            if (!field.Same(a, b))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The names of the fields that differ.</summary>
    public static HashSet<string> Differences(Hold a, Hold b) => [.. All.Where(f => !f.Same(a, b)).Select(f => f.Name)];

    /// <summary>Writes all fields of <paramref name="from"/> into <paramref name="to"/>; outlines as copies of their own.</summary>
    public static void Write(Hold from, Hold to)
    {
        foreach (var field in All)
        {
            field.Write(from, to);
        }
    }

    /// <summary>Writes into <paramref name="to"/> only what differs between <paramref name="before"/> and <paramref name="now"/>, as it is now.</summary>
    public static void WriteChanges(Hold before, Hold now, Hold to)
    {
        foreach (var field in All.Where(f => !f.Same(before, now)))
        {
            field.Write(now, to);
        }
    }

    private static (string, Func<Hold, Hold, bool>, Action<Hold, Hold>) Field<T>(
        string name,
        Func<Hold, T> get,
        Action<Hold, T> set,
        Func<T, T, bool>? same = null,
        Func<T, T>? copy = null)
    {
        same ??= EqualityComparer<T>.Default.Equals;
        return (name, (a, b) => same(get(a), get(b)), (from, to) => set(to, copy is null ? get(from) : copy(get(from))));
    }

    private static List<ShapePoint>? CopyRing(List<ShapePoint>? ring) => ring?.Select(p => new ShapePoint { Dx = p.Dx, Dy = p.Dy }).ToList();

    private static bool SameRing(List<ShapePoint>? a, List<ShapePoint>? b)
    {
        if (a is null || b is null || a.Count != b.Count)
        {
            return a is null && b is null;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (a[i].Dx != b[i].Dx || a[i].Dy != b[i].Dy)
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameRings(List<List<ShapePoint>>? a, List<List<ShapePoint>>? b) =>
        a is null || b is null ? a is null && b is null : a.Count == b.Count && a.Zip(b).All(r => SameRing(r.First, r.Second));
}
