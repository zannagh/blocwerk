// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Attention;

/// <summary>Which group a kind stands in, and what the group is called.</summary>
public static class AttentionGroups
{
    public static AttentionGroup Of(AttentionKind kind) => kind switch
    {
        AttentionKind.Report => AttentionGroup.Reports,
        AttentionKind.AccessRequest or AttentionKind.GymSuggestion or AttentionKind.WallRequest or AttentionKind.GymClaim => AttentionGroup.PeopleAsking,
        AttentionKind.WallUpdate or AttentionKind.DisputedGrade => AttentionGroup.WallsAndBoulders,
        AttentionKind.HoldProduct or AttentionKind.TrainingPhotos => AttentionGroup.Approvals,
        _ => AttentionGroup.NewGyms,
    };

    public static string Title(AttentionGroup group) => group switch
    {
        AttentionGroup.Reports => "Reports",
        AttentionGroup.PeopleAsking => "People asking",
        AttentionGroup.WallsAndBoulders => "Your walls and boulders",
        AttentionGroup.Approvals => "Photos and products to approve",
        _ => "New gyms",
    };
}
