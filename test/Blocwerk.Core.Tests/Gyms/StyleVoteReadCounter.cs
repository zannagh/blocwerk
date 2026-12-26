// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Counts the reads of the votes on styles.</summary>
internal sealed class StyleVoteReadCounter : DbCommandInterceptor
{
    public int Count { get; private set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Count += command.CommandText.Contains("\"BoulderStyleVotes\"", StringComparison.Ordinal) ? 1 : 0;
        return ValueTask.FromResult(result);
    }
}
