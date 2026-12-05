// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Detection.Outlines;

namespace Blocwerk.Core.WallTraining;

/// <summary>What an area may be, and how hold edits and the detector's volume calls touch the areas.</summary>
public static class TrainingAreaRules
{
    public const int MaxAreas = 200;
    public const int MaxPoints = 64;

    /// <summary>The areas, once each is a closed shape on the photo; points are kept inside the photo.</summary>
    public static List<TrainingArea> Validated(IReadOnlyList<TrainingArea> areas)
    {
        if (areas.Count > MaxAreas)
        {
            throw new TrainingRefusedException($"A photo can have at most {MaxAreas} areas.");
        }

        return [.. areas.Select(Validated)];
    }

    /// <summary>
    /// The draft after holds changed at these spots: a checked area one of them falls into must be checked again, and
    /// "whole image checked" no longer holds.
    /// </summary>
    public static TrainingLabels AfterHoldEdits(TrainingLabels draft, IReadOnlyCollection<TrainingPoint> touched)
    {
        if (touched.Count == 0)
        {
            return draft;
        }

        var areas = draft.Areas
            .Select(a => a.Kind == TrainingAreaKind.Checked && touched.Any(p => Contains(a, p)) ? a with { NeedsCheck = true } : a)
            .ToList();
        return draft with { Areas = areas, WholeImageChecked = false };
    }

    /// <summary>
    /// The first draft from the proposal: what the detector called a volume becomes a volume area, the rest stay holds.
    /// </summary>
    public static TrainingLabels FirstDraft(TrainingLabels proposal)
    {
        var volumes = proposal.Holds.Where(h => h.VolumeHint).ToList();
        var areas = volumes.Select(v => new TrainingArea
        {
            Id = v.Id,
            Kind = TrainingAreaKind.Volume,
            Points = [.. HoldShapePolygon.Of(TrainingHoldMapper.ToHold(v, Guid.Empty)).Select(p => new TrainingPoint(Clamp(p.X), Clamp(p.Y)))],
        });
        return proposal with
        {
            Model = null,
            Holds = [.. proposal.Holds.Where(h => !h.VolumeHint)],
            Areas = [.. proposal.Areas, .. areas],
        };
    }

    public static bool Contains(TrainingArea area, TrainingPoint point) =>
        ShapeGeometry.Contains([.. area.Points.Select(p => new P2(p.X, p.Y))], new P2(point.X, point.Y));

    private static TrainingArea Validated(TrainingArea area)
    {
        if (area.Id == Guid.Empty || area.Points.Count is < 3 or > MaxPoints
            || area.Points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y))
            || !Enum.IsDefined(area.Kind))
        {
            throw new TrainingRefusedException("An area has a shape that cannot be saved. Draw it again.");
        }

        if (area.Kind == TrainingAreaKind.Ignore && (area.Reason is null || !Enum.IsDefined(area.Reason.Value)))
        {
            throw new TrainingRefusedException("Say why the area is ignored.");
        }

        return area with
        {
            Reason = area.Kind == TrainingAreaKind.Ignore ? area.Reason : null,
            Points = [.. area.Points.Select(p => new TrainingPoint(Clamp(p.X), Clamp(p.Y)))],
        };
    }

    private static double Clamp(double value) => Math.Clamp(value, 0, 1);
}
