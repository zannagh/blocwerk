// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Activities;

/// <summary>One day, week or month: average and load are null when none of its activities is rated.</summary>
public sealed record EffortPeriod(DateOnly Start, DateOnly End, string Label, double? AverageEffort, int? Load, int Rated, int Activities);
