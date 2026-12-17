// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Jobs;

/// <summary>The stage history and when it was read: swapped as a whole, so a reader never sees half of one.</summary>
/// <param name="At">When the history was read.</param>
/// <param name="History">The history.</param>
internal sealed record HistoryCache(DateTimeOffset At, JobStageHistory History);
