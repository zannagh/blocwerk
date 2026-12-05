// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Detection.Outlines;

namespace Blocwerk.Core.WallTraining;

/// <summary>What an area may be, and how hold edits and the detector's volume calls touch the areas.</summary>
public static class TrainingAreaRules
{
    public const int MaxAreas = 200;
    public const int MaxPoints = 64;

    /// <summary>The smallest area, as a share of the photo (a box of about 0.1 % by 0.1 %).</summary>
    public const double MinArea = 1e-6;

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
    public static TrainingLabels AfterHoldEdits(TrainingLabels draft, IReadOnlyCollection<IReadOnlyList<TrainingPoint>> touched)
    {
        if (touched.Count == 0)
        {
            return draft;
        }

        var areas = draft.Areas
            .Select(a => a.Kind == TrainingAreaKind.Checked && touched.Any(shape => Overlaps(a, shape)) ? a with { NeedsCheck = true } : a)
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
            Points = Simplified([.. Outline(v).Select(p => new TrainingPoint(Clamp(p.X), Clamp(p.Y)))]),
        });
        return proposal with
        {
            Model = null,
            Holds = [.. proposal.Holds.Where(h => !h.VolumeHint)],
            Areas = [.. proposal.Areas, .. areas],
        };
    }

    /// <summary>A hold's outline (or circle) in photo fractions.</summary>
    public static IReadOnlyList<TrainingPoint> Outline(TrainingHold hold) =>
        [.. HoldShapePolygon.Of(TrainingHoldMapper.ToHold(hold, Guid.Empty)).Select(p => new TrainingPoint(p.X, p.Y))];

    /// <summary>
    /// Whether a hold's outline touches the area: a point of either lies inside the other, or their edges cross (a long
    /// thin hold lying across an area has neither).
    /// </summary>
    public static bool Overlaps(TrainingArea area, IReadOnlyList<TrainingPoint> shape)
    {
        var ring = shape.Select(p => new P2(p.X, p.Y)).ToArray();
        return shape.Any(p => Contains(area, p))
            || (ring.Length >= 3 && area.Points.Any(p => ShapeGeometry.Contains(ring, new P2(p.X, p.Y))))
            || EdgesCross(area.Points, shape);
    }

    private static bool EdgesCross(IReadOnlyList<TrainingPoint> a, IReadOnlyList<TrainingPoint> b)
    {
        for (var i = 0; i < a.Count; i++)
        {
            var (p1, p2) = (a[i], a[(i + 1) % a.Count]);
            for (var j = 0; j < b.Count; j++)
            {
                if (Cross(p1, p2, b[j], b[(j + 1) % b.Count]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Proper crossing of the segments p1-p2 and q1-q2.
    private static bool Cross(TrainingPoint p1, TrainingPoint p2, TrainingPoint q1, TrainingPoint q2)
    {
        static double Side(TrainingPoint a, TrainingPoint b, TrainingPoint c) => ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        return Side(p1, p2, q1) * Side(p1, p2, q2) < 0 && Side(q1, q2, p1) * Side(q1, q2, p2) < 0;
    }

    // A detector outline may have more points than an area may (up to 96): every n-th point keeps its shape.
    private static List<TrainingPoint> Simplified(List<TrainingPoint> points)
    {
        if (points.Count <= MaxPoints)
        {
            return points;
        }

        var step = (int)Math.Ceiling(points.Count / (double)MaxPoints);
        return [.. points.Where((_, i) => i % step == 0)];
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

        if (Math.Abs(SignedArea(area.Points)) < MinArea)
        {
            throw new TrainingRefusedException("An area is too small. Draw it again.");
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

    private static double SignedArea(IReadOnlyList<TrainingPoint> ring) =>
        ring.Select((p, i) => (p.X * ring[(i + 1) % ring.Count].Y) - (ring[(i + 1) % ring.Count].X * p.Y)).Sum() / 2;
}
