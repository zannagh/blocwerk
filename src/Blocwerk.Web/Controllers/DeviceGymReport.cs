// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>A report from a gym's sections as the companion app reads it. It does not say who reported or whose content it is.</summary>
/// <param name="Id">The report.</param>
/// <param name="SectionName">The section's name.</param>
/// <param name="Kind">Comment, BetaVideo, Boulder or DisputeMessage.</param>
/// <param name="TargetId">The comment, clip, boulder or message.</param>
/// <param name="Reason">Offensive, Sexual, Violence, Spam, PrivateData or Other.</param>
/// <param name="Note">What the reporter wrote, or null.</param>
/// <param name="Text">The comment, or the boulder's name and rule, without names; null for a clip, a closed report and a comment that is gone.</param>
/// <param name="Status">Open, Dismissed or Removed.</param>
/// <param name="CreatedAt">When it was filed.</param>
/// <param name="HandledAt">When it was closed, or null.</param>
public sealed record DeviceGymReport(
    Guid Id, string SectionName, string Kind, Guid TargetId, string Reason, string? Note, string? Text, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? HandledAt)
{
    /// <summary>The app's shape of <paramref name="view"/>.</summary>
    public static DeviceGymReport From(GymReportView view) => new(
        view.Id, view.SectionName, view.TargetKind.ToString(), view.TargetId, view.Reason.ToString(), view.Note, view.Text,
        view.Status.ToString(), view.CreatedAt, view.HandledAt);
}
