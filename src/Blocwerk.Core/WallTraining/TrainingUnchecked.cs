// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Bundles;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The holds of a draft the checked rule does not cover yet (ignored parts left out), top to bottom then left to right:
/// the owner's list of what to look at.
/// </summary>
public static class TrainingUnchecked
{
    public static IReadOnlyList<Guid> Of(TrainingLabels draft, TrainingLabels proposal, int width, int height)
    {
        var origins = new BundleOrigins(proposal, draft, new BundleGeometry(Math.Max(1, width), Math.Max(1, height)));
        var ignored = draft.Areas.Where(a => a.Kind == TrainingAreaKind.Ignore).ToList();
        return [.. draft.Holds
            .Where(h => !ignored.Any(a => TrainingAreaRules.Contains(a, new TrainingPoint(h.X, h.Y))))
            .Where(h => BundleCheckedRule.For(h, origins.Actions(h), draft) is null)
            .OrderBy(h => Math.Round(h.Y, 2))
            .ThenBy(h => h.X)
            .Select(h => h.Id)];
    }
}
