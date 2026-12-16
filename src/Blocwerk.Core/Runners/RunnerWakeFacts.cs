// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>What the wake needs to know of the installation's scan computer on each sweep.</summary>
/// <param name="SeenAt">When a runner of the installation that a waking job may go to last called, or null.</param>
/// <param name="Waiting">Queued jobs of a waking kind it may take.</param>
/// <param name="Busy">It holds a claimed or running job.</param>
public sealed record RunnerWakeFacts(DateTimeOffset? SeenAt, int Waiting, bool Busy)
{
    /// <summary>Nothing is queued for it and it holds nothing.</summary>
    public bool Idle => Waiting == 0 && !Busy;
}
