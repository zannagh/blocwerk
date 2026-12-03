// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Health;

/// <summary>The activities a phone compares with Health. Complete is false when older ones were left out.</summary>
public sealed record HealthSyncPage(IReadOnlyList<HealthSyncActivity> Activities, bool Complete);
