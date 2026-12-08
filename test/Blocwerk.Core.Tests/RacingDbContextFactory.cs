// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Runs <paramref name="competitor"/> in a context of its own right before the first save of a context from this factory:
/// the other writer who gets there between a service's read and its save.
/// </summary>
internal sealed class RacingDbContextFactory(IDbContextFactory<BlocwerkDbContext> inner, Action<BlocwerkDbContext> competitor)
    : IDbContextFactory<BlocwerkDbContext>
{
    private bool raced;

    public BlocwerkDbContext CreateDbContext()
    {
        var db = inner.CreateDbContext();
        db.SavingChanges += (_, _) =>
        {
            if (!raced)
            {
                raced = true;
                using var other = inner.CreateDbContext();
                competitor(other);
                other.SaveChanges();
            }
        };
        return db;
    }
}
