// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// A report as an admin's queue shows it, with the wall's and the people's names. <c>ReporterId</c> and
/// <c>ReporterName</c> are filled in for app admins only; the rest mirrors <see cref="Entities.ContentReport"/>.
/// For a gym <c>WallId</c> is empty and <c>WallName</c> is the gym's name, so whoever only knows walls still shows it.
/// <c>InSection</c> says that the wall is a gym's section, where removing a boulder archives it.
/// </summary>
public sealed record ContentReportView(
    Guid Id,
    Guid WallId,
    string WallName,
    ReportTargetKind TargetKind,
    Guid TargetId,
    Guid? TargetUserId,
    string? TargetUserName,
    ReportReason Reason,
    string? Note,
    string? Snapshot,
    ReportStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? HandledAt,
    Guid? ReporterId,
    string? ReporterName,
    Guid? GymId = null,
    bool InSection = false);
