// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>One confirmed version as its owner sees it.</summary>
public sealed record TrainingBundleItem(Guid Id, int Version, DateTimeOffset ConfirmedAt, bool Approved, bool Rejected, bool Withdrawn, TrainingRejectReason? Reason = null);
