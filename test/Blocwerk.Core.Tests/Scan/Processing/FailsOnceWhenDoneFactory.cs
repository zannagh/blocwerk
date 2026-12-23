// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>The database is away for one moment: the first read after the run <paramref name="runId"/> was saved as done.</summary>
internal sealed class FailsOnceWhenDoneFactory(RootDbContextFactory inner, Guid runId)
    : RootDbContextFactory(new DbContextOptionsBuilder<BlocwerkDbContext>().Options)
{
    public bool Failed { get; private set; }

    public override BlocwerkDbContext CreateDbContext()
    {
        var context = inner.CreateDbContext();
        if (!Failed && context.WallRefreshes.Any(r => r.Id == runId && r.Status == WallRefreshStatus.Done))
        {
            Failed = true;
            context.Dispose();
            throw new InvalidOperationException("the database did not answer");
        }

        return context;
    }
}
