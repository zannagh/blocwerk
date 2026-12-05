// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>How many confirmed versions wait, were approved, were not used, and were withdrawn.</summary>
public sealed record TrainingReviewCounts(int Waiting, int Approved, int Rejected, int Withdrawn);
