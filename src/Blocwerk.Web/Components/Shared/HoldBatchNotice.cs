// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>What the page says after a save of the wall editor. The words about removed holds are the app's.</summary>
internal static class HoldBatchNotice
{
    /// <summary>The whole text; <paramref name="names"/> has the names of the holds that have one.</summary>
    public static string Text(HoldBatchOutcome outcome, IReadOnlyDictionary<Guid, string> names)
    {
        var parts = new List<string>();
        if (outcome.Complete || outcome.Saved > 0)
        {
            parts.Add($"Saved {outcome.Saved} changes" + (outcome.Complete ? string.Empty : "."));
        }

        if (outcome.Gone.Count > 0)
        {
            parts.Add(Gone(outcome, names));
        }

        if (outcome.Left > 0)
        {
            parts.Add((outcome.Left == 1 ? "1 change could not be saved and is still here. " : $"{outcome.Left} changes could not be saved and are still here. ")
                + (outcome.Reason ?? "Please try again."));
        }

        return string.Join(' ', parts);
    }

    private static string Gone(HoldBatchOutcome outcome, IReadOnlyDictionary<Guid, string> names)
    {
        var list = outcome.Gone.Where(names.ContainsKey).Select(id => names[id]).ToList();
        var unnamed = outcome.Gone.Count - list.Count;
        if (unnamed > 0)
        {
            list.Add(unnamed == 1 ? "1 hold without a name" : $"{unnamed} holds without a name");
        }

        var who = list.Count == 1 ? list[0] : $"{string.Join(", ", list.SkipLast(1))} and {list[^1]}";
        var changes = outcome.GoneWithChange.Count switch
        {
            0 => ".",
            1 when outcome.Gone.Count == 1 => ", so your change to it is gone.",
            _ => ", so your changes to them are gone.",
        };
        return $"{who} {(outcome.Gone.Count == 1 ? "was" : "were")} removed by someone else meanwhile{changes}";
    }
}
