// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Runners;

/// <summary>
/// One runner that serves one wall (<see cref="GpuJobQueue.ServingRunners(Data.BlocwerkDbContext)"/>). A class with
/// settable members, not a positional record, so the database query can keep filtering on it.
/// </summary>
internal sealed class ServingRunner
{
    /// <summary>Gets the wall served.</summary>
    public Guid WallId { get; init; }

    /// <summary>Gets the runner's id.</summary>
    public Guid RunnerId { get; init; }

    /// <summary>Gets the runner that serves it.</summary>
    public GpuRunner Runner { get; init; } = null!;
}
