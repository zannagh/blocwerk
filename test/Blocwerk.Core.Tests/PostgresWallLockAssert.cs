// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallUndo;

namespace Blocwerk.Core.Tests;

/// <summary>Checks on a real PostgreSQL that a write waits while another transaction holds a wall's row.</summary>
internal static class PostgresWallLockAssert
{
    /// <summary>Runs <paramref name="run"/> while the wall row is locked: it must still run a second later, and finish once the lock goes.</summary>
    public static async Task WaitsForTheWallAsync(WallTestHarness h, Guid wallId, Func<Task> run)
    {
        await using var holder = h.CreateContext();
        await using var transaction = await holder.Database.BeginTransactionAsync();
        await WallVersionLock.TakeAsync(holder, wallId, default);

        var running = Task.Run(run);
        var first = await Task.WhenAny(running, Task.Delay(TimeSpan.FromSeconds(1)));
        if (first == running)
        {
            await running;
        }

        Assert.NotSame(running, first);
        await transaction.CommitAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
