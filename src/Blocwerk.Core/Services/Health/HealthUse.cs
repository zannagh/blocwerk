// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Health;

/// <summary>
/// Since when the caller has let their phone send Apple Health data, how many activities use any, and since when its
/// ratings may count in the effort statistics.
/// </summary>
public sealed record HealthUse(DateTimeOffset Since, int Activities, DateTimeOffset? RatingsCountSince = null);
