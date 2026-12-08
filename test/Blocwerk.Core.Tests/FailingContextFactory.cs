// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>Hands out the real contexts, except that the calls numbered in <c>failing</c> (counted from 1) throw.</summary>
internal sealed class FailingContextFactory(IDbContextFactory<BlocwerkDbContext> inner, params int[] failing) : IDbContextFactory<BlocwerkDbContext>
{
    private int calls;

    public BlocwerkDbContext CreateDbContext() =>
        failing.Contains(Interlocked.Increment(ref calls))
            ? throw new InvalidOperationException("The database went away.")
            : inner.CreateDbContext();
}
