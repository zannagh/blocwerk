// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>The split of every photo in a download, the group it is in, and the groups whose stored splits differed.</summary>
public sealed record TrainingSplitPlan(
    IReadOnlyDictionary<Guid, string> Splits,
    IReadOnlyDictionary<Guid, string> Groups,
    IReadOnlyList<string> MergedGroups);
