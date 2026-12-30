// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>The holds, areas and rejected proposals of a bundle, from the confirmed draft and the model's proposal.</summary>
public static class BundleLabels
{
    public static (IReadOnlyList<BundleHold> Holds, IReadOnlyList<BundleArea> Areas, IReadOnlyList<BundleRejection> Rejected) Build(
        TrainingLabels draft, TrainingLabels proposal, BundleGeometry geometry)
    {
        var origins = new BundleOrigins(proposal, draft, geometry);
        var proposed = proposal.Holds.Select(h => h.Id).ToHashSet();
        var holds = draft.Holds.Select(h => Hold(h, origins, draft, geometry)).ToList();
        var areas = draft.Areas.Select(a => new BundleArea(
            a.Id,
            a.Kind.ToString(),
            a.Reason?.ToString(),
            geometry.Ring(a.Points),
            a.NeedsCheck,
            proposed.Contains(a.Id) ? a.Id : null)).ToList();
        var rejected = origins.Rejected()
            .Select(h => new BundleRejection(h.Id, BundleGeometry.Box(geometry.Outline(h))))
            .ToList();
        return (holds, areas, rejected);
    }

    private static BundleHold Hold(TrainingHold hold, BundleOrigins origins, TrainingLabels draft, BundleGeometry geometry)
    {
        var outline = geometry.Outline(hold);
        var actions = origins.Actions(hold);
        var checkedBy = BundleCheckedRule.For(hold, actions, draft);
        return new BundleHold(
            hold.Id,
            BundleGeometry.Box(outline),
            outline,
            geometry.Holes(hold),
            (hold.OutlineSource ?? Enums.HoldOutlineSource.Manual).ToString(),
            hold.Color,
            hold.Category.ToString(),
            hold.Material?.ToString(),
            hold.HandType?.ToString(),
            hold.StackedOnId,
            origins.Of(hold),
            actions,
            checkedBy is not null,
            checkedBy)
        {
            Pull = geometry.Direction(hold.Pull),
            Squeeze = geometry.Direction(hold.Squeeze),
        };
    }
}
