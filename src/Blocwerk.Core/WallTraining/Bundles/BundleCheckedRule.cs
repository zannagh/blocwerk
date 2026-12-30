// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>
/// Which labels a person vouched for. Whole image checked: every hold outside the ignored parts. A hold in a checked
/// area (one not changed since): yes. A hold the person edited or added, or said to be right: that hold. An untouched
/// detection with nothing said: no. A hold in an ignored part is never checked.
/// </summary>
public static class BundleCheckedRule
{
    public const string WholeImage = "whole-image";
    public const string Area = "area";
    public const string Edited = "edited";

    /// <summary>An untouched detection the person looked at and said to be right.</summary>
    public const string Right = "right";

    /// <summary>Whether the rule speaks for the one hold only, not for the photo around it.</summary>
    public static bool IsOfOneHold(string? rule) => rule is Edited or Right;

    /// <summary>The rule that makes the hold checked, or null.</summary>
    public static string? For(TrainingHold hold, IReadOnlyList<string> actions, TrainingLabels draft)
    {
        var at = new TrainingPoint(hold.X, hold.Y);
        if (draft.Areas.Any(a => a.Kind == TrainingAreaKind.Ignore && TrainingAreaRules.Contains(a, at)))
        {
            return null;
        }

        if (draft.WholeImageChecked)
        {
            return WholeImage;
        }

        if (draft.Areas.Any(a => a.Kind == TrainingAreaKind.Checked && !a.NeedsCheck && TrainingAreaRules.Contains(a, at)))
        {
            return Area;
        }

        if (!actions.SequenceEqual([BundleOrigins.Accepted]))
        {
            return Edited;
        }

        return hold.SaidRight ? Right : null;
    }
}
