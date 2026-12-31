// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.OwnRunners;

/// <summary>
/// The scope of a path that sends nothing to the recognition queue for a wall without the switch: the queue's own scope for
/// a wall with it, else only the gate's (<see cref="ServerReadScope"/>).
/// </summary>
internal static class OwnRunnersOnlyScope
{
    /// <summary>Opens the scope. Not async: an ambient value set inside an async method does not reach its caller.</summary>
    public static IDisposable Open(IDbContextFactory<BlocwerkDbContext> factory, Guid wallId)
    {
        using var db = factory.CreateDbContext();
        return OwnRunnersOnlyWalls.In(db).Any(id => id == wallId)
            ? RecognitionWallScope.Begin(wallId)
            : ServerReadScope.Begin(wallId);
    }
}
