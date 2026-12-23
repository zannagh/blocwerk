// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>PUT /api/v1/me/training/hangboard/by-key/{key}</c>: the session with all sets so far.</summary>
public sealed class HangboardTotalsRequest : TrainingTotalsRequest
{
    /// <summary>The edge of the whole session.</summary>
    public int EdgeSizeMm { get; set; }

    /// <summary>The seconds hung in all sets together, not per set; at most a day.</summary>
    public double DurationSeconds { get; set; }
}
