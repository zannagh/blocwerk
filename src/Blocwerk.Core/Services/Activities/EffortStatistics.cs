// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.Activities;

/// <summary>
/// The caller's own effort over the window of their Activity page. Load is effort times minutes, summed. What is not rated is
/// left out and counted in <see cref="Activities"/> only, never taken for 0.
/// </summary>
public sealed record EffortStatistics(
    int WindowDays,
    ProgressionGroupBy GroupBy,
    double? AverageEffort,
    int? Load,
    int Rated,
    int Activities,
    int HealthRatingsLeftOut,
    IReadOnlyList<EffortPeriod> Periods);
