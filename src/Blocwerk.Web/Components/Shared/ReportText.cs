// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The words the report queues (<see cref="ReportQueue"/>) show for a report's kind, reason and state.</summary>
internal static class ReportText
{
    /// <summary>What was reported, as a short noun.</summary>
    internal static string Kind(ReportTargetKind kind) => kind switch
    {
        ReportTargetKind.Comment => "Comment",
        ReportTargetKind.BetaVideo => "Beta video",
        ReportTargetKind.GalleryImage => "Gallery photo",
        ReportTargetKind.Boulder => "Boulder",
        ReportTargetKind.Person => "Person",
        ReportTargetKind.Gym => "Gym",
        ReportTargetKind.DisputeMessage => "Grade discussion message",
        _ => kind.ToString(),
    };

    /// <summary>Why it was reported.</summary>
    internal static string Reason(ReportReason reason) => reason switch
    {
        ReportReason.Offensive => "Offensive or harassment",
        ReportReason.Sexual => "Sexual content",
        ReportReason.Violence => "Violence or threat",
        ReportReason.Spam => "Spam",
        ReportReason.PrivateData => "Someone's private data",
        ReportReason.Other => "Other",
        _ => reason.ToString(),
    };

    /// <summary>How a report was closed, or "Open".</summary>
    internal static string Status(ReportStatus status) => status switch
    {
        ReportStatus.Open => "Open",
        ReportStatus.Removed => "Removed",
        ReportStatus.Dismissed => "Dismissed",
        ReportStatus.Withdrawn => "Withdrawn",
        _ => status.ToString(),
    };

    /// <summary>
    /// The label of the button that closes a report as acted on: a comment, clip or photo is deleted; a boulder or a
    /// person is only marked handled, except a boulder in a gym's section, which is archived (the admin edits the boulder or removes the member themselves).
    /// </summary>
    internal static string RemoveLabel(ReportTargetKind kind, bool inSection = false) => kind switch
    {
        ReportTargetKind.Boulder when inSection => "Archive boulder",
        ReportTargetKind.Comment or ReportTargetKind.BetaVideo or ReportTargetKind.GalleryImage or ReportTargetKind.DisputeMessage => "Remove content",
        ReportTargetKind.Gym => "Hide the gym",
        _ => "Mark handled",
    };

    /// <summary>The open count for a card title or dashboard line: "3 open".</summary>
    internal static string OpenCount(int count) => $"{count} open";
}
