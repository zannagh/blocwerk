// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>Keeps the column lists of every query.</summary>
internal sealed class SqlLog : DbCommandInterceptor
{
    public List<string> Columns { get; } = [];

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        // An existence check reads no columns, it only names them in its condition.
        if (!command.CommandText.StartsWith("SELECT EXISTS", StringComparison.Ordinal))
        {
            Columns.Add(command.CommandText.Split("\nFROM")[0]);
        }

        return ValueTask.FromResult(result);
    }
}
