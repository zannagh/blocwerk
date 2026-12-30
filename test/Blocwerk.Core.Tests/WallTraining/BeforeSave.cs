// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Runs something once, right before the given save (the first by default), and keeps what a failed save threw.</summary>
internal sealed class BeforeSave(Func<Task> act, int onSave = 1) : SaveChangesInterceptor
{
    private int saves;

    public bool Ran { get; private set; }

    public Exception? Failure { get; private set; }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Failure ??= eventData.Exception;
        return Task.CompletedTask;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (!Ran && ++saves == onSave)
        {
            Ran = true;
            await act();
        }

        return result;
    }
}
