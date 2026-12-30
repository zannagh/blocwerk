// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Bundles;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The holds of a draft the checked rule does not cover yet (ignored parts left out): the owner's list of
/// what to look at. The ones the detector was unsure of come first, each part top to bottom then left to right.
/// </summary>
public static class TrainingUnchecked
{
    /// <summary>A detection below this confidence is one the detector was unsure of. It only decides what is asked first.</summary>
    public const double UnsureBelow = 0.45;

    /// <summary>Whether the detector was unsure of the hold; never one a person added.</summary>
    public static bool IsUnsure(TrainingHold hold) => hold.Confidence is > 0 and < UnsureBelow;

    public static IReadOnlyList<Guid> Of(TrainingLabels draft, TrainingLabels proposal, int width, int height)
    {
        var origins = new BundleOrigins(proposal, draft, new BundleGeometry(Math.Max(1, width), Math.Max(1, height)));
        var ignored = draft.Areas.Where(a => a.Kind == TrainingAreaKind.Ignore).ToList();
        return [.. draft.Holds
            .Where(h => !ignored.Any(a => TrainingAreaRules.Contains(a, new TrainingPoint(h.X, h.Y))))
            .Where(h => BundleCheckedRule.For(h, origins.Actions(h), draft) is null)
            .OrderBy(h => IsUnsure(h) ? 0 : 1)
            .ThenBy(h => Math.Round(h.Y, 2))
            .ThenBy(h => h.X)
            .Select(h => h.Id)];
    }
}
