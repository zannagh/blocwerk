// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.Health;

/// <summary>
/// One activity with its length, the number of things logged in it, and where each of its sessions ended: one entry for
/// each, by its start, null where that is not known.
/// </summary>
public sealed record HealthSyncActivity(
    Activity Activity,
    int DurationMinutes,
    int BoulderCount,
    int HangboardCount,
    int PullupCount,
    int AttemptCount,
    IReadOnlyList<SessionSide?> SessionEnds);
