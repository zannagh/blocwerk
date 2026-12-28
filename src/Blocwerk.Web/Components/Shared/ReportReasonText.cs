// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The reasons a person can pick in the report dialog, worded for them. <see cref="ReportReason.Blocked"/> is not one.</summary>
public static class ReportReasonText
{
    /// <summary>The reasons offered, in the order shown.</summary>
    public static IReadOnlyList<(ReportReason Reason, string Label)> Offered { get; } =
    [
        (ReportReason.Offensive, "Offensive or harassing"),
        (ReportReason.Sexual, "Sexual content"),
        (ReportReason.Violence, "Violence or a threat"),
        (ReportReason.Spam, "Spam"),
        (ReportReason.PrivateData, "Someone's private data"),
        (ReportReason.Other, "Something else"),
    ];

    /// <summary>What the dialog calls the reported thing in its title.</summary>
    public static string Noun(ReportTargetKind kind) => kind switch
    {
        ReportTargetKind.Comment => "comment",
        ReportTargetKind.BetaVideo => "beta video",
        ReportTargetKind.GalleryImage => "photo",
        ReportTargetKind.Boulder => "boulder",
        ReportTargetKind.AccessRequest => "request",
        ReportTargetKind.Gym => "gym",
        ReportTargetKind.DisputeMessage => "message",
        _ => "person",
    };
}
