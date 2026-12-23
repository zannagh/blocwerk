// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>A revoked runner a site admin removed from the lists (<see cref="GpuRunnerOverview.Removed"/>).</summary>
/// <param name="Id">The runner.</param>
/// <param name="Name">Its name.</param>
/// <param name="OwnerName">Its owner's display name.</param>
/// <param name="RemovedAt">When it was removed.</param>
/// <param name="Failures">Its recent failed trainings.</param>
public sealed record GpuRunnerRemoved(Guid Id, string Name, string OwnerName, DateTimeOffset RemovedAt, GpuRunnerFailures Failures);
