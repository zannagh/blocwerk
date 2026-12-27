// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests;

/// <summary>Fails the first <paramref name="times"/> saves as if another save had changed a row meanwhile.</summary>
/// <param name="times">How many saves fail.</param>
internal sealed class ConflictingSaves(int times) : SaveChangesInterceptor
{
    private int left = times;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Decrement(ref left) >= 0)
        {
            throw new DbUpdateConcurrencyException("Changed meanwhile (test).");
        }

        return ValueTask.FromResult(result);
    }
}
