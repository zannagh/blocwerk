// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Attention;

/// <summary>The words of the entries that the services do not word themselves.</summary>
internal static class AttentionWords
{
    public static string Reported(ReportTargetKind kind) => kind switch
    {
        ReportTargetKind.Comment => "Comment",
        ReportTargetKind.BetaVideo => "Beta video",
        ReportTargetKind.GalleryImage => "Gallery photo",
        ReportTargetKind.Boulder => "Boulder",
        ReportTargetKind.Gym => "Gym",
        ReportTargetKind.DisputeMessage => "Grade discussion message",
        ReportTargetKind.AccessRequest => "Request to join",
        _ => "Person",
    };

    public static string Reason(ReportReason reason) => reason switch
    {
        ReportReason.Offensive => "offensive or harassment",
        ReportReason.Sexual => "sexual content",
        ReportReason.Violence => "violence or threat",
        ReportReason.Spam => "spam",
        ReportReason.PrivateData => "someone's private data",
        ReportReason.Blocked => "blocked",
        _ => "something else",
    };

    public static string Relation(GymRelation relation) => relation switch
    {
        GymRelation.Staff => "works there",
        GymRelation.Operator => "runs it",
        _ => "climbs there",
    };

    /// <summary>The word for the next wall: "third" for somebody who has two.</summary>
    public static string NextWall(int have) => have switch
    {
        0 => "a wall",
        1 => "a second wall",
        2 => "a third wall",
        3 => "a fourth wall",
        _ => "another wall",
    };

    public static string Age(int days) => days switch
    {
        < 1 => "account new today",
        < 31 => days == 1 ? "account 1 day old" : $"account {days} days old",
        < 365 => days / 30 == 1 ? "account 1 month old" : $"account {days / 30} months old",
        _ => days / 365 == 1 ? "account 1 year old" : $"account {days / 365} years old",
    };
}
