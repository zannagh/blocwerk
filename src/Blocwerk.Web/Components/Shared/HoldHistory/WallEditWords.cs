// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared.HoldHistory;

/// <summary>What a step of the wall editor's history was, in words: for the line that says what was undone.</summary>
internal static class WallEditWords
{
    // In the order in which they are said. Material before colour: wood brings a colour of its own.
    private static readonly (string Word, string[] Fields)[] Details =
    [
        ("name", [nameof(Hold.Name)]),
        ("material", [nameof(Hold.Material)]),
        ("colour", [nameof(Hold.Color)]),
        ("type", [nameof(Hold.Category)]),
        ("kickboard", [nameof(Hold.IsOnKickboard)]),
        ("grip type", [nameof(Hold.HandType)]),
        ("product", [nameof(Hold.HoldProductId)]),
        ("hold of the set", [nameof(Hold.SetMemberId)]),
        ("mount", [nameof(Hold.Mount)]),
        ("size", [nameof(Hold.Radius)]),
        ("pull direction", [nameof(Hold.PullDx), nameof(Hold.PullDy)]),
        ("turn", [nameof(Hold.TurnDeg), nameof(Hold.TurnFrameId)]),
        ("which hand", [nameof(Hold.ForHand)]),
        ("which arrow counts", [nameof(Hold.UseWallArrow)]),
        ("squeeze", [nameof(Hold.SqueezeDx), nameof(Hold.SqueezeDy)]),
        ("base", [nameof(Hold.StackedOnHoldId)]),
    ];

    private static readonly string[] Outline = [nameof(Hold.ShapePoints), nameof(Hold.ShapeControlPoints), nameof(Hold.ShapeHoles)];

    /// <summary>The step as "moving Big blue" or "changing the colour".</summary>
    public static string Of(WallEditStep step) => step.Changes switch
    {
        [] when step.After.Marked.Count > step.Before.Marked.Count => "marking a hold as changed",
        [] when step.After.Marked.Count < step.Before.Marked.Count => "taking back a mark",
        [] => "an edit",
        [{ Before: null, After: { } added }] => $"adding {NameOr(added, "a hold")}",
        [{ Before: { } removed, After: null }] => $"deleting {NameOr(removed, "a hold")}",
        [{ Before: { } from, After: { } to }] => OfOne(from, to),
        // What was put on a new hold is on the wall itself once that hold is deleted.
        _ when step.Changes.FirstOrDefault(c => c.After is null) is { Before: { } removed } => $"deleting {NameOr(removed, "a hold")}",
        _ when step.Changes.All(c => c is { Before: { } from, After: { } to } && KeepsPull(from, to)) => $"keeping {step.Changes.Count} suggested directions",
        _ => $"moving {step.Changes.Count} holds",
    };

    private static bool KeepsPull(Hold from, Hold to) => from.GetProposedPull() is not null && from.GetPull() is null && to.GetPull() is not null;

    private static string OfOne(Hold from, Hold to)
    {
        var fields = HoldFields.Differences(from, to);
        if (fields.Contains(nameof(Hold.X)) || fields.Contains(nameof(Hold.Y)))
        {
            return $"moving {NameOr(from, "a hold")}";
        }

        var words = Details.Where(d => d.Fields.Any(fields.Contains)).Select(d => d.Word).ToList();
        if (words.Count == 0)
        {
            words.Add(fields.Overlaps(Outline) ? "outline" : fields.Contains(nameof(Hold.ProposedColor)) ? "suggested colour"
                : fields.Contains(nameof(Hold.ProposedPullDx)) ? "suggested pull direction" : "details");
        }

        var what = words.Count > 2 ? "details" : string.Join(" and ", words);
        return $"changing the {what}" + (from.Name is { Length: > 0 } name ? $" of {name}" : string.Empty);
    }

    private static string NameOr(Hold hold, string otherwise) => hold.Name is { Length: > 0 } name ? name : otherwise;
}
