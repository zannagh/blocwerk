// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>The checks at confirm: the source statement, something checked, outlines on the photo; and the warnings.</summary>
public static class TrainingConfirmGates
{
    public const double BlurryBelow = 40;

    public const string Blurred = "The photo looks blurred; it may not be used for training.";

    public const string NothingChecked =
        "Say what you checked: tick \"Whole image checked\", draw a checked area, or fix the holds you looked at.";

    public static TrainingConfirmCheck Check(TrainingProject project, TrainingLabels draft, BundleDocument bundle)
    {
        var blocks = new List<string>();
        if (TrainingRights.Of(project).Missing() is { } missing)
        {
            blocks.Add(missing);
        }

        var checkedHolds = bundle.Holds.Count(h => h.Checked);
        var checkedArea = draft.Areas.Any(a => a.Kind == TrainingAreaKind.Checked && !a.NeedsCheck);
        if (!draft.WholeImageChecked && !checkedArea && checkedHolds == 0)
        {
            blocks.Add(NothingChecked);
        }

        var off = bundle.Holds.Count(h => h.Outline.Length < 3 || h.Outline.Any(p => Off(p, bundle.Image)));
        if (off > 0)
        {
            blocks.Add($"{off} hold outline(s) are broken or lie off the photo. Fix or delete them.");
        }

        return new TrainingConfirmCheck(blocks, Warnings(project, draft, bundle), bundle.Holds.Count, checkedHolds, bundle.Rejected.Count);
    }

    private static List<string> Warnings(TrainingProject project, TrainingLabels draft, BundleDocument bundle)
    {
        var warnings = new List<string>();
        if (project.Sharpness < BlurryBelow)
        {
            warnings.Add(Blurred);
        }

        var takenBack = draft.Holds.Where(h => h.Vouched == false).Select(h => h.Id).ToHashSet();
        var untouched = bundle.Holds.Count(
            h => !h.Checked && (takenBack.Contains(h.Id) || h.Actions is [BundleOrigins.Accepted or BundleOrigins.FromWall]));
        if (untouched > 0)
        {
            warnings.Add($"{untouched} detected hold(s) were not checked; they will not be used as labels.");
        }

        if (!draft.WholeImageChecked && CheckedShare(draft) < 0.5)
        {
            warnings.Add("Less than half of the photo is marked as checked.");
        }

        return warnings;
    }

    private static double CheckedShare(TrainingLabels draft) =>
        Math.Min(1, draft.Areas.Where(a => a.Kind == TrainingAreaKind.Checked && !a.NeedsCheck).Sum(a => Math.Abs(Area(a.Points))));

    private static double Area(IReadOnlyList<TrainingPoint> ring) =>
        ring.Select((p, i) => (p.X * ring[(i + 1) % ring.Count].Y) - (ring[(i + 1) % ring.Count].X * p.Y)).Sum() / 2;

    // A point more than 1 % of the photo outside it.
    private static bool Off(double[] point, BundleImage image) =>
        !double.IsFinite(point[0]) || !double.IsFinite(point[1])
        || point[0] < -0.01 * image.Width || point[0] > 1.01 * image.Width
        || point[1] < -0.01 * image.Height || point[1] > 1.01 * image.Height;
}
