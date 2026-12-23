// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests;

/// <summary>Contexts whose save waits until <see cref="Release"/>, so a test can act in the middle of a transaction.</summary>
internal sealed class PauseBeforeSave(string connectionString) : SaveChangesInterceptor, IDbContextFactory<BlocwerkDbContext>
{
    private readonly TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int refused;

    public Task Reached => reached.Task;

    /// <summary>How many saves the database refused.</summary>
    public int Refused => refused;

    public void Release() => released.TrySetResult();

    public BlocwerkDbContext CreateDbContext() => TestDb.Create(connectionString, this);

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        reached.TrySetResult();
        await released.Task.WaitAsync(cancellationToken);
        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref refused);
        return Task.CompletedTask;
    }
}
