// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Health;

/// <summary>Since when the caller has let their phone send Apple Health data, and how many activities use any.</summary>
public sealed record HealthUse(DateTimeOffset Since, int Activities);
