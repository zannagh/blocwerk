// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>A root context factory that must not be used: any attempt to open a context throws.</summary>
internal sealed class ThrowingRootDbContextFactory() : RootDbContextFactory(new DbContextOptionsBuilder<BlocwerkDbContext>().Options)
{
    /// <inheritdoc />
    public override BlocwerkDbContext CreateDbContext() => throw new InvalidOperationException("This context must not be opened.");
}
