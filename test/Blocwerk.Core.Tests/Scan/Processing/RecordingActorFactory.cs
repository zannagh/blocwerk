// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Refresh;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>Hands out the given actors and records for whom they were asked.</summary>
internal sealed class RecordingActorFactory : IWallRefreshActorFactory
{
    public WallRefreshActors Actors { get; set; } = null!;

    public List<Guid> Users { get; } = [];

    public Task<WallRefreshActorScope> CreateAsync(Guid userId, CancellationToken ct)
    {
        Users.Add(userId);
        return Task.FromResult(new WallRefreshActorScope(Actors));
    }
}
