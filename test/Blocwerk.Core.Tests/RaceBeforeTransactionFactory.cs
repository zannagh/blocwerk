// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Runs <paramref name="competitor"/> in a context of its own right before the first transaction of a context from this
/// factory begins: the other writer who gets there between a service's reads and its transactional save. On SQLite a
/// write cannot land while that transaction is open, so <see cref="RacingDbContextFactory"/> (which races at the save)
/// cannot stage it there.
/// </summary>
internal sealed class RaceBeforeTransactionFactory(string connectionString, Action<BlocwerkDbContext> competitor)
    : DbTransactionInterceptor, IDbContextFactory<BlocwerkDbContext>
{
    private bool raced;

    public BlocwerkDbContext CreateDbContext() => TestDb.Create(connectionString, this);

    public override InterceptionResult<DbTransaction> TransactionStarting(
        DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result)
    {
        Race();
        return result;
    }

    public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
    {
        Race();
        return ValueTask.FromResult(result);
    }

    private void Race()
    {
        if (raced)
        {
            return;
        }

        raced = true;
        using var other = TestDb.Create(connectionString);
        competitor(other);
        other.SaveChanges();
    }
}
