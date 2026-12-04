// <copyright file="LookOverCopy.Groups.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Web.Components.Shared.LookOver;

/// <summary>The words of the grouped questions about holds the update could not find.</summary>
internal static partial class LookOverCopy
{
    /// <summary>Said while it is still being worked out which holds look unchanged.</summary>
    public const string StillChecking =
        "Still checking which holds look unchanged. Until then they are asked one by one; reload in a minute to see them as one group.";

    /// <summary>What the group of unchanged-looking holds is.</summary>
    public const string UnchangedHint =
        "The old photo and the new one look the same at each of these spots. No boulder uses them. Open any one to answer it alone.";

    /// <summary>What a group of old holds on one new hold is.</summary>
    public const string OnOneHoldHint =
        "Usually one big new hold, such as a board or a volume, where there were several small ones. No boulder uses them. Open any one to answer it alone.";

    /// <summary>What open scan questions mean once the look-over is finished without them; null when none is open.</summary>
    public static string? ScanQuestionsLeft(int count) => count == 0
        ? null
        : $"{(count == 1 ? "1 scan question is" : $"{count} scan questions are")} still open. Until one is answered, its old hold stays on the wall "
            + "as it was, with its boulders, and the hold the scan guessed stays as a hold of its own: two holds where there may be one.";

    /// <summary>The title of the group of unchanged-looking holds.</summary>
    public static string UnchangedTitle(int count) => $"{PlainCopy.Plural(count, "hold")} that look unchanged";

    /// <summary>The one answer for that group.</summary>
    public static string UnchangedKeepLabel(int count) => $"Keep all {count}";

    /// <summary>Asked before that answer is given.</summary>
    public static string UnchangedKeepQuestion(int count) =>
        $"Keep {PlainCopy.Plural(count, "hold")} as they are? Each was checked by comparing the old and the new photo, not by a person. "
        + "Open any you are unsure of first: it then leaves this group.";

    /// <summary>The title of a group of old holds on one new hold.</summary>
    public static string OnOneHoldTitle(int count) => $"{count} old holds lie on one new hold";

    /// <summary>"Keep the old holds" for such a group.</summary>
    public static string OnOneHoldKeepLabel(int count) => $"Keep the {count} old holds";

    /// <summary>Asked before keeping them.</summary>
    public static string OnOneHoldKeepQuestion(int count) =>
        $"Keep all {count} old holds as well as the new one? Choose this when the small holds are still there on the new hold.";

    /// <summary>"Replace them" for such a group.</summary>
    public static string OnOneHoldRemoveLabel(int count) => $"Remove the {count} old holds";

    /// <summary>Asked before removing them.</summary>
    public static string OnOneHoldRemoveQuestion(int count) =>
        $"Remove the {count} old holds from the wall and keep only the new one? No boulder uses them. This cannot be undone here.";

    /// <summary>Said after a group was kept and some of it was answered meanwhile.</summary>
    public static string? GroupKept(Blocwerk.Core.LookOver.LookOverBulkResult result) => result.Settled >= result.Asked
        ? null
        : $"{result.Settled} of {result.Asked} holds kept; the others were answered meanwhile, or a boulder uses them by now.";
}
