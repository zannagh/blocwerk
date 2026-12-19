// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Public;

/// <summary>A root context factory that fails on demand with an exception nobody expects, like a database that went away.</summary>
public sealed class SwitchableRootDbContextFactory(RootDbContextFactory working)
    : RootDbContextFactory(new DbContextOptionsBuilder<BlocwerkDbContext>().Options)
{
    /// <summary>Gets or sets a value indicating whether every context request throws.</summary>
    public volatile bool Failing;

    /// <inheritdoc />
    public override BlocwerkDbContext CreateDbContext() =>
        Failing ? throw new InvalidCastException("the database is gone") : working.CreateDbContext();
}
