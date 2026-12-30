// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.WallTraining;

/// <summary>The outline maths of the training merge and split, shared with the wall's tools.</summary>
public sealed partial class TrainingMergeSplitService
{
    private static TrainingHold Find(TrainingLabels labels, Guid id) =>
        labels.Holds.FirstOrDefault(h => h.Id == id) ?? throw new UserFacingException("That hold is no longer there. Reload the page.");

    private static Hold Hold(TrainingHold label) => TrainingHoldMapper.ToHold(label, Guid.Empty);

    // As on a wall: an arrow the hold that stays has not comes from the other one.
    private static void FillArrows(Hold kept, TrainingHold removed)
    {
        (kept.PullDx, kept.PullDy) = kept.GetPull() is null ? (removed.Pull?.Dx, removed.Pull?.Dy) : (kept.PullDx, kept.PullDy);
        (kept.SqueezeDx, kept.SqueezeDy) = kept.GetSqueeze() is null
            ? (removed.Squeeze?.Dx, removed.Squeeze?.Dy)
            : (kept.SqueezeDx, kept.SqueezeDy);
    }

    // Only proposed holds count as origins: a hold a person added has none.
    private static List<Guid> Origins(TrainingHold label, IReadOnlySet<Guid> proposed) =>
        [.. (label.Origins ?? [label.Id]).Where(proposed.Contains)];

    // A gap up to one and a half times the larger hold's size is bridged, as on a wall.
    private static HoldOutlineMerge Merged(TrainingHold a, TrainingHold b, Guid firstId, Guid secondId, double aspect)
    {
        if (firstId == secondId)
        {
            throw new UserFacingException("Pick two different holds to merge.");
        }

        var (ra, rb) = (OutlineRings.Of(Hold(a)), OutlineRings.Of(Hold(b)));
        double size = Math.Sqrt(Math.Max(ra.Area, rb.Area) * aspect / Math.PI);
        double maxGap = Math.Max(0.01, 1.5 * size);
        if (HoldOutlineBoolean.Gap(ra, rb, aspect) > maxGap)
        {
            throw new UserFacingException("These holds are too far apart to be one hold.");
        }

        return HoldOutlineBoolean.Merge(ra, rb, aspect, maxGap)
            ?? throw new UserFacingException("The two outlines could not be joined into one shape. Reshape one of them so they touch, then merge.");
    }

    private static TrainingLabels Touched(TrainingLabels labels, params TrainingHold[] holds) =>
        TrainingAreaRules.AfterHoldEdits(labels, [.. holds.Select(TrainingAreaRules.Outline)]);

    private static List<P2> Stroke(IReadOnlyList<NormalizedPoint> stroke) => [.. stroke.Select(p => new P2(p.X, p.Y))];

    private static HoldToolOutline Outline(OutlineRings rings) =>
        new([.. rings.Outer.Select(Point)], [.. rings.Holes.Select(h => (IReadOnlyList<NormalizedPoint>)[.. h.Select(Point)])]);

    private static NormalizedPoint Point(P2 p) => new(Math.Round(p.X, 5), Math.Round(p.Y, 5));
}
