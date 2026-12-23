// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Answer of <c>GET /api/v1/me/effort-statistics</c>. Unrated activities are left out of <c>averageEffort</c> and
/// <c>load</c> (effort times minutes); <c>healthRatingsLeftOut</c> are the ratings from Apple Health that wait for a yes.
/// </summary>
public sealed record EffortStatisticsResponse(
    int WindowDays,
    string GroupBy,
    double? AverageEffort,
    int? Load,
    int Rated,
    int Activities,
    int HealthRatingsLeftOut,
    IReadOnlyList<EffortPeriodResponse> Periods);
