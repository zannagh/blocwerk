// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Refresh;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>Hands out the given actors and records for whom they were asked.</summary>
internal sealed class RecordingActorFactory : IWallRefreshActorFactory
{
    public WallRefreshActors Actors { get; set; } = null!;

    public List<Guid> Users { get; } = [];

    /// <summary>Runs when the import asks for its actors: in the middle of the import, under the scan's lock.</summary>
    public Func<Task>? During { get; set; }

    public async Task<WallRefreshActorScope> CreateAsync(Guid userId, CancellationToken ct)
    {
        Users.Add(userId);
        if (During is not null)
        {
            await During();
        }

        return new WallRefreshActorScope(Actors);
    }
}
