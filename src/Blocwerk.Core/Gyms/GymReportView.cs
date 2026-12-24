// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>A report from a gym's sections, for the people who run the gym. It does not say who reported or whose content it is.</summary>
/// <param name="Id">The report.</param>
/// <param name="SectionName">The section.</param>
/// <param name="TargetKind">A comment, a clip or a boulder.</param>
/// <param name="TargetId">Which one; an admin can bar by it (<see cref="IGymBarService.BarAsync"/>).</param>
/// <param name="Reason">Why.</param>
/// <param name="Note">What the reporter wrote, as they wrote it.</param>
/// <param name="Text">The comment, or the boulder's name and rule, without names; null for a clip, a closed report and a comment that is gone.</param>
/// <param name="Status">Open, or how it was closed.</param>
/// <param name="CreatedAt">When it was filed.</param>
/// <param name="HandledAt">When it was closed.</param>
public sealed record GymReportView(
    Guid Id,
    string SectionName,
    ReportTargetKind TargetKind,
    Guid TargetId,
    ReportReason Reason,
    string? Note,
    string? Text,
    ReportStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? HandledAt);
