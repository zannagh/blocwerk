// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Hands out <paramref name="inner"/>'s contexts, and runs <paramref name="race"/> once, inside the first save that
/// writes a hold: after the save has read its revision and before it reaches the database, as a concurrent writer would.
/// </summary>
internal sealed class HoldRaceContextFactory(IDbContextFactory<BlocwerkDbContext> inner, Func<Task> race) : IDbContextFactory<BlocwerkDbContext>
{
    private bool raced;

    public BlocwerkDbContext CreateDbContext()
    {
        var db = inner.CreateDbContext();
        db.SavingChanges += (_, _) =>
        {
            if (raced || !db.ChangeTracker.Entries<Hold>().Any(e => e.State == EntityState.Modified))
            {
                return;
            }

            raced = true;
            race().GetAwaiter().GetResult();
        };
        return db;
    }

    public Task<BlocwerkDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateDbContext());
}
