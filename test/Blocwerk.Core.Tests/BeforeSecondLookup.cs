// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests;

/// <summary>Contexts that let <paramref name="other"/> run to its end once, between the first and the second read of a table.</summary>
/// <param name="connectionString">The database.</param>
/// <param name="table">The table.</param>
/// <param name="other">What another request does meanwhile, through contexts of its own.</param>
internal sealed class BeforeSecondLookup(string connectionString, string table, Func<Task> other)
    : DbCommandInterceptor, IDbContextFactory<BlocwerkDbContext>
{
    private int reads;

    /// <summary>Whether the other request ran.</summary>
    public bool Ran { get; private set; }

    public BlocwerkDbContext CreateDbContext() => TestDb.Create(connectionString, this);

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains($"FROM \"{table}\"", StringComparison.Ordinal) && ++reads == 2)
        {
            await other();
            Ran = true;
        }

        return result;
    }
}
