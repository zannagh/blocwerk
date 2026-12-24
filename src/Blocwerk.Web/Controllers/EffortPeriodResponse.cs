// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>One period of the effort statistics; averageEffort and load are null when nothing in it is rated.</summary>
public sealed record EffortPeriodResponse(DateOnly Start, DateOnly End, string Label, double? AverageEffort, int? Load, int Rated, int Activities);
