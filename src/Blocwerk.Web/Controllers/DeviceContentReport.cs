// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// A report as the app's admin queues show it: <see cref="ContentReportView"/> with its kind, reason and status as names.
/// <c>reporterId</c> and <c>reporterName</c> are filled in for app admins only. For a gym <c>gymId</c> is set, <c>wallId</c> is all zeros and <c>wallName</c> is the gym's name.
/// </summary>
public sealed record DeviceContentReport(
    Guid Id,
    Guid WallId,
    string WallName,
    string Kind,
    Guid TargetId,
    Guid? TargetUserId,
    string? TargetUserName,
    string Reason,
    string? Note,
    string? Snapshot,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? HandledAt,
    Guid? ReporterId,
    string? ReporterName,
    Guid? GymId)
{
    /// <summary>The wire shape of <paramref name="view"/>.</summary>
    public static DeviceContentReport From(ContentReportView view) => new(
        view.Id,
        view.WallId,
        view.WallName,
        view.TargetKind.ToString(),
        view.TargetId,
        view.TargetUserId,
        view.TargetUserName,
        view.Reason.ToString(),
        view.Note,
        view.Snapshot,
        view.Status.ToString(),
        view.CreatedAt,
        view.HandledAt,
        view.ReporterId,
        view.ReporterName,
        view.GymId);
}
