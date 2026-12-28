// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The words for a request for a gym: for the person who asked and for the app admins.</summary>
internal static class GymRequestText
{
    public static string Mine(GymRelation relation) => relation switch
    {
        GymRelation.Staff => "I work there",
        GymRelation.Operator => "I run it",
        _ => "I climb there",
    };

    public static string Theirs(GymRelation relation) => relation switch
    {
        GymRelation.Staff => "works there",
        GymRelation.Operator => "runs it",
        _ => "climbs there",
    };

    public static string Claim(GymRequestStatus status) => status switch
    {
        GymRequestStatus.Approved => "Approved",
        GymRequestStatus.Declined => "Declined",
        GymRequestStatus.Withdrawn => "Taken back",
        _ => "Waiting for an answer",
    };

    public static string Status(GymRequestStatus status) => status switch
    {
        GymRequestStatus.Approved => "Added",
        GymRequestStatus.Declined => "Not added",
        GymRequestStatus.Withdrawn => "Taken back",
        _ => "Waiting for an answer",
    };
}
