// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;

namespace Blocwerk.Web.Components.Pages.WallTraining;

/// <summary>
/// What the labelling page makes of a draft save: whether the editor may forget the batch, the stamp for the next save
/// and what to tell the owner. A refused save keeps the page's own stamp, so its next save is refused too until the
/// newest labels are loaded.
/// </summary>
public sealed record TrainingSaveFeedback(bool Accepted, int Stamp, bool Stale, string? Message)
{
    public const string StaleMessage = "These labels were saved meanwhile from another page, so this change was not saved.";
    public const string GoneMessage = "This photo can no longer be changed.";

    public static TrainingSaveFeedback From(TrainingSaveResult result, int pageStamp) => result.Outcome switch
    {
        TrainingSaveOutcome.Saved => new(true, result.Stamp, false, null),
        TrainingSaveOutcome.Stale => new(false, pageStamp, true, StaleMessage),
        _ => new(false, pageStamp, false, GoneMessage),
    };

    public static TrainingSaveFeedback Refused(string message, int pageStamp) => new(false, pageStamp, false, message);

    /// <summary>
    /// The page's answer to the pre-deploy save. The page keeps nothing on the device, so deletions or marks the editor
    /// handed back to be kept there are changes that were not saved.
    /// </summary>
    public static EditFlushOutcome FlushOutcome(WallFlushResult result) =>
        result.KeepDeleted.Count > 0 || result.KeepMarked.Count > 0 ? EditFlushOutcome.NotSaved : result.Outcome;
}
