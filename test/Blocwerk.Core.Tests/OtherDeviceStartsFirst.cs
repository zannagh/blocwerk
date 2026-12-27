// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Runs another device's start once, the moment this context has read the day's sessions and goes on to pick or save its
/// key: a lookup of a key, or the insert of a session.
/// </summary>
internal sealed class OtherDeviceStartsFirst(Func<Task> otherDevice) : DbCommandInterceptor
{
    private int fired;

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await MaybeAsync(command);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await MaybeAsync(command);
        return result;
    }

    public override async ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        await MaybeAsync(command);
        return result;
    }

    private async Task MaybeAsync(DbCommand command)
    {
        var text = command.CommandText;
        var picksOrSavesKey = text.Contains("INSERT INTO \"ClimbingSessions\"", StringComparison.Ordinal)
            || (text.Contains("\"ClimbingSessions\"", StringComparison.Ordinal) && text.Contains("\"ClientRequestId\" = ", StringComparison.Ordinal));
        if (picksOrSavesKey && Interlocked.Exchange(ref fired, 1) == 0)
        {
            await otherDevice();
        }
    }
}
