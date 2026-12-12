// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>What a person reports.</summary>
/// <param name="Kind">What kind of thing it is.</param>
/// <param name="TargetId">The comment, video, gallery image, boulder or person.</param>
/// <param name="WallId">The wall; required for a person (the wall the reporter shares with them), else ignored.</param>
/// <param name="Reason">Why.</param>
/// <param name="Note">An optional note, at most <see cref="Entities.ContentReport.NoteMaxLength"/> characters.</param>
public sealed record ContentReportRequest(ReportTargetKind Kind, Guid TargetId, Guid? WallId, ReportReason Reason, string? Note);
