// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests;

/// <summary>Counts the transactions of the contexts that carry it that have begun and are not committed or rolled back.</summary>
internal sealed class OpenTransactions : DbTransactionInterceptor
{
    private int open;
    private int begun;

    public int Now => Volatile.Read(ref open);

    /// <summary>Gets how many began at all, so a test can tell that it looked at one.</summary>
    public int Begun => Volatile.Read(ref begun);

    public override ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref open);
        Interlocked.Increment(ref begun);
        return base.TransactionStartedAsync(connection, eventData, result, cancellationToken);
    }

    public override Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Interlocked.Decrement(ref open);
        return Task.CompletedTask;
    }

    public override Task TransactionRolledBackAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Interlocked.Decrement(ref open);
        return Task.CompletedTask;
    }
}
