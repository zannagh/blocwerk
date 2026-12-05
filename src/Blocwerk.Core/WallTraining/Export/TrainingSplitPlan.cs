// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>
/// The split and group of every photo a download carries, which of them are new (their split is stored afterwards), and
/// the photos left out because they resemble photos already in different splits.
/// </summary>
public sealed record TrainingSplitPlan(
    IReadOnlyDictionary<Guid, string> Splits,
    IReadOnlyDictionary<Guid, string> Groups,
    IReadOnlySet<Guid> New,
    IReadOnlyList<Guid> LeftOut);
