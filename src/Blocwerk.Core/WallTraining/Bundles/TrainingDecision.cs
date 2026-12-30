// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>What one decision changed, so that it can be taken back right after.</summary>
/// <param name="At">The time written on every version it decided.</param>
/// <param name="Approve">Approved, or not used.</param>
/// <param name="BundleIds">The versions it decided.</param>
/// <param name="Skipped">How many asked for had changed meanwhile and were left as they are.</param>
public sealed record TrainingDecision(DateTimeOffset At, bool Approve, IReadOnlyList<Guid> BundleIds, int Skipped);
