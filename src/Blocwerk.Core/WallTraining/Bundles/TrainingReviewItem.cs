// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>
/// A confirmed version as an administrator decides on it: the source statement and what was labelled. Nothing about
/// the person who uploaded it, and no draft.
/// </summary>
public sealed record TrainingReviewItem(
    Guid BundleId,
    int Version,
    DateTimeOffset ConfirmedAt,
    string Source,
    string? Detail,
    string? LicenceName,
    string? LicenceText,
    string? AuthorCredit,
    bool Approved,
    bool Rejected,
    TrainingRejectReason? Reason,
    bool Blurred,
    TrainingReviewShapes? Shapes,
    DateTimeOffset? DecidedAt = null);
