// <copyright file="LookOverCopy.Missing.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.ScanCarry;

namespace Blocwerk.Web.Components.Shared.LookOver;

/// <summary>The words of "Holds the update could not find", and of findings the hold editor dealt with.</summary>
internal static partial class LookOverCopy
{
    /// <summary>The section's heading.</summary>
    public const string MissingTitle = "Holds the update could not find";

    /// <summary>What the section is, said once under its heading.</summary>
    public const string MissingHint =
        "These holds were on the wall before the update and were not found on the new photos. They are kept, but not drawn on the wall "
        + "and cannot be chosen for a boulder until somebody has said what became of them.";

    /// <summary>The question asked about each hold.</summary>
    public const string MissingQuestion = "The update could not find this hold on the new photo. Is it still on the wall? If so, where?";

    /// <summary>The question about a hold a scan update did not link: what the scan guesses, when it has a guess.</summary>
    public const string ScanGuessQuestion = "The scan's guess is the new hold marked green on the photo, but it is not sure. Is that this hold?";

    /// <summary>
    /// The question about a hold whose new photo shows a hold at the very same spot, of its size and colour, that the update
    /// did not link because boulders use the hold: offered plainly as the same hold.
    /// </summary>
    public const string FoundAgainQuestion =
        "This hold was found again at the same spot on the new photo: the hold marked green. Is it the same hold?";

    /// <summary>The same without a guess: another hold has it by now, or it was removed.</summary>
    public const string ScanNoGuessQuestion = "The scan could not tell which new hold this is. Which one is it, or is it gone?";

    /// <summary>Why a moderator is not offered "it is this hold".</summary>
    public const string ReassignNeedsAdmin =
        "Tap the wall where the hold is now. Saying that it is one of the holds on the new photo merges two holds, which only a wall admin can do.";

    /// <summary>How to say where the hold is, for somebody who may do both.</summary>
    public const string TapHint = "Tap the hold on the new photo that it is, or tap the bare wall where it is now. The dashed outline is where it was.";

    /// <summary>The question of a card about a hold that was not linked.</summary>
    public static string Question(LookOverFindingView f, bool hasGuess) =>
        f.Kind != LookOverFindingKind.ScanUnsure ? MissingQuestion
        : !hasGuess ? ScanNoGuessQuestion
        : FoundAgain(f) ? FoundAgainQuestion
        : ScanGuessQuestion;

    /// <summary>Which scan rule asked about a hold the scan did not link, said on its card; null for any other card.</summary>
    public static string? ScanRule(LookOverFindingView f) => f.Kind != LookOverFindingKind.ScanUnsure ? null : f.DiscardReason switch
    {
        nameof(ScanReason.PhotoUnsure) => "Why the scan asked: the photo matcher was not sure which hold it is.",
        nameof(ScanReason.Colour) => "Why the scan asked: the colour of the hold it picked does not fit.",
        nameof(ScanReason.SpotDiffers) => "Why the scan asked: the hold it picked is far from where this hold should be, and another hold is there.",
        nameof(ScanReason.Size) => "Why the scan asked: the hold it picked is a very different size.",
        nameof(ScanReason.PhotosDisagree) => "Why the scan asked: the two photos that show this hold put it at spots far apart.",
        _ => null,
    };

    /// <summary>Whether the card offers the hold found again at its spot (its guess was dropped as inside the kept hold).</summary>
    public static bool FoundAgain(LookOverFindingView f) =>
        f.Kind == LookOverFindingKind.ScanUnsure && f.DiscardReason == nameof(NewHoldDiscardReason.InsideCarriedHold);

    /// <summary>What "it is this hold" does, asked before it is done.</summary>
    public static string ReassignQuestion(LookOverFindingView f)
    {
        const string Rest = "It keeps its place and outline and takes the old hold's name and settings where it has none. "
            + "A wall admin can undo this under Wall settings, Possible duplicate holds.";
        var count = f.Boulders.Count;
        if (count == 0)
        {
            return $"Is the hold from before the update the one you tapped, outlined on the photo? The old hold is merged into it. {Rest}";
        }

        var s = count == 1 ? "s" : string.Empty;
        return $"Is the hold from before the update the one you tapped, outlined on the photo? The old hold is merged into it: {PlainCopy.Plural(count, "boulder")} "
            + $"({Names(f)}) use{s} the tapped hold from now on. {Rest}";
    }

    /// <summary>What "it is here" does, asked before it is done.</summary>
    public static string MoveQuestion(LookOverFindingView f)
    {
        var boulders = f.Boulders.Count == 0 ? string.Empty : $" and its {(f.Boulders.Count == 1 ? "boulder" : "boulders")}";
        return $"Is the hold at the spot you tapped now? It is moved there with its outline{boulders}, drawn on the wall again, "
            + "and marked for review so that the outline can be checked in the hold editor.";
    }

    /// <summary>The bulk removal's button, saying how many holds it removes and which.</summary>
    public static string BulkRemoveLabel(int count, bool onlyCovered) => onlyCovered
        ? $"Not there any more: the {PlainCopy.Plural(count, "hold")} under a new hold that no boulder uses"
        : $"Not there any more: all {PlainCopy.Plural(count, "hold")} that no boulder uses";

    /// <summary>What the bulk removal does, asked before it is done.</summary>
    public static string BulkRemoveQuestion(int count, bool onlyCovered)
    {
        var which = onlyCovered ? "lie under a hold the update found on the new photo and are used by no boulder" : "are used by no boulder";
        return $"Remove {PlainCopy.Plural(count, "hold")} from the wall without looking at each? They were not found by the update and {which}. "
            + "No boulder changes. This cannot be undone here.";
    }

    /// <summary>Said after a bulk removal.</summary>
    public static string BulkRemoved(LookOverBulkResult result) => result.Settled >= result.Asked
        ? $"{PlainCopy.Plural(result.Settled, "hold")} removed."
        : $"{result.Settled} of {result.Asked} holds removed; the others were answered meanwhile, or a boulder uses them by now.";

    /// <summary>What was done about a finding in the hold editor instead of here.</summary>
    public static string ClosedLabel(LookOverCloseReason? reason) => reason switch
    {
        LookOverCloseReason.RemovedInEditor => "Hold removed in the hold editor",
        LookOverCloseReason.MergedInEditor => "Hold merged in the duplicate review",
        LookOverCloseReason.HoldAddedHere => "A hold was added here in the hold editor",
        _ => "Hold checked in the hold editor",
    };
}
