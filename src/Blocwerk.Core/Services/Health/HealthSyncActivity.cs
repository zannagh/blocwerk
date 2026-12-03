// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.Health;

/// <summary>One activity with its length and the number of things logged in it.</summary>
public sealed record HealthSyncActivity(Activity Activity, int DurationMinutes, int BoulderCount, int HangboardCount, int PullupCount);
