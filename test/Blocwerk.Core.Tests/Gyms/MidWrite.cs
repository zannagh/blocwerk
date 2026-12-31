// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// Runs something once, at the moment a writer that has done its first reads starts to write: before its transaction, or
/// before a save that has none. As a delete that got there first.
/// </summary>
internal sealed class MidWrite : DbTransactionInterceptor, ISaveChangesInterceptor
{
    private Func<Task>? then;

    /// <summary>Gets a value indicating whether what was asked for has run.</summary>
    public bool Ran { get; private set; }

    public void Arm(Func<Task> what) => then = what;

    public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
    {
        await RunAsync();
        return result;
    }

    public async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context?.Database.CurrentTransaction is null)
        {
            await RunAsync();
        }

        return result;
    }

    private async Task RunAsync()
    {
        if (Interlocked.Exchange(ref then, null) is { } what)
        {
            await what();
            Ran = true;
        }
    }
}
