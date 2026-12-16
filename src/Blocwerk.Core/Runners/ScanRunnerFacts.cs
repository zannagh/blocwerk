// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>What <see cref="ScanRunnerAvailability.Evaluate"/> needs of one runner of a wall's scans.</summary>
/// <param name="Id">The runner.</param>
/// <param name="Capabilities">Its stored capability list.</param>
/// <param name="Paused">Its owner paused it.</param>
/// <param name="LastSeenAt">When it last called, or null.</param>
/// <param name="Busy">It holds another job now (claimed or running).</param>
internal sealed record ScanRunnerFacts(Guid Id, string? Capabilities, bool Paused, DateTimeOffset? LastSeenAt, bool Busy = false);
