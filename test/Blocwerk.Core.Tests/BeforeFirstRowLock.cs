// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests;

/// <summary>Runs <paramref name="before"/> once, just before this context takes its first row lock (FOR UPDATE).</summary>
internal sealed class BeforeFirstRowLock(Func<Task> before) : DbCommandInterceptor
{
    private int fired;

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal) && Interlocked.Exchange(ref fired, 1) == 0)
        {
            await before();
        }

        return result;
    }
}
