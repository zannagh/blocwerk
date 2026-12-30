// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining.Bundles;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The words about a training version, for the administrator who decides and the owner who reads why not.</summary>
public static class TrainingReviewText
{
    public static string Source(TrainingReviewItem item) => item.Source switch
    {
        "OwnPhoto" => "Taken by the sender",
        "Permission" => $"With permission: {item.Detail}",
        "OpenLicence" => $"{item.LicenceName}, credit: {item.AuthorCredit}",
        "Other" => $"Other: {item.Detail}",
        _ => item.Source,
    };

    public static string Checked(TrainingReviewShapes shapes)
    {
        if (shapes.WholeImageChecked)
        {
            return "Every hold outlined";
        }

        var holds = shapes.Holds.Count(h => h.Checked);
        return $"{holds} checked {(holds == 1 ? "hold" : "holds")}, {shapes.CheckedAreas} checked {(shapes.CheckedAreas == 1 ? "area" : "areas")}";
    }

    /// <summary>What to look at twice before approving; null when nothing stands out.</summary>
    public static string? Remark(TrainingReviewItem item)
    {
        if (item.Shapes is null)
        {
            return "The photo cannot be read";
        }

        if (item.Blurred)
        {
            return "Looks blurred";
        }

        return item.Source switch
        {
            "OpenLicence" => "Open licence, check the credit",
            "Permission" or "Other" => "Somebody else took it",
            _ => item.Shapes is { WholeImageChecked: false, CheckedAreas: 0 } ? "Most of it will be painted grey" : null,
        };
    }

    /// <summary>Where a version stands, as its owner reads it. A newer one replaces an undecided one.</summary>
    public static string Status(TrainingBundleItem version, IEnumerable<TrainingBundleItem> all) => version switch
    {
        { Withdrawn: true } => "withdrawn",
        { Approved: true } => "approved for training",
        { Rejected: true } => "not used for training",
        _ when all.Any(n => n.Version > version.Version && !n.Withdrawn) => "replaced by a newer version",
        _ => "waiting for an administrator",
    };

    public static string Label(TrainingRejectReason? reason) => reason switch
    {
        TrainingRejectReason.Blurred => "Blurred",
        TrainingRejectReason.OutlinesDoNotFit => "Outlines do not fit",
        TrainingRejectReason.PersonVisible => "A person is visible",
        TrainingRejectReason.RightsUnclear => "Rights unclear",
        TrainingRejectReason.NoClimbingWall => "No climbing wall",
        _ => "No reason",
    };

    /// <summary>The reason as the owner reads it; empty when none was given.</summary>
    public static string ForOwner(TrainingRejectReason? reason) => reason switch
    {
        TrainingRejectReason.Blurred => "The photo is blurred. A sharper one of the same wall is welcome.",
        TrainingRejectReason.OutlinesDoNotFit => "The outlines do not fit the holds.",
        TrainingRejectReason.PersonVisible => "A person can still be seen in the photo.",
        TrainingRejectReason.RightsUnclear => "It is not clear that this photo may be used.",
        TrainingRejectReason.NoClimbingWall => "The photo does not show a climbing wall.",
        _ => string.Empty,
    };
}
