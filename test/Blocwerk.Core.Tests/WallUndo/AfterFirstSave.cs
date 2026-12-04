// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>Runs something once, right after the first save.</summary>
internal sealed class AfterFirstSave(Func<Task> run) : SaveChangesInterceptor
{
    private bool done;

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (!done)
        {
            done = true;
            await run();
        }

        return result;
    }
}
