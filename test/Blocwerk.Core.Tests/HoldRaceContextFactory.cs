// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Hands out <paramref name="inner"/>'s contexts, and runs <paramref name="race"/> inside the first <paramref name="times"/>
/// save attempts that write a hold: after the attempt has read its revision and before it reaches the database, as a
/// concurrent writer would.
/// </summary>
internal sealed class HoldRaceContextFactory(IDbContextFactory<BlocwerkDbContext> inner, Func<Task> race, int times = 1)
    : IDbContextFactory<BlocwerkDbContext>
{
    private int raced;

    public BlocwerkDbContext CreateDbContext()
    {
        var db = inner.CreateDbContext();
        db.SavingChanges += (_, _) =>
        {
            if (raced >= times || !db.ChangeTracker.Entries<Hold>().Any(e => e.State == EntityState.Modified))
            {
                return;
            }

            raced++;
            race().GetAwaiter().GetResult();
        };
        return db;
    }

    public Task<BlocwerkDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateDbContext());
}
