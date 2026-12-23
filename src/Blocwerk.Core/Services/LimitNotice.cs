// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// The log line for a limit on tries that was reached, for an alert: at most one a minute per limit, and never with the
/// address, the account or what was entered.
/// </summary>
public static class LimitNotice
{
    private static readonly ConcurrentDictionary<string, long> Written = new();

    /// <summary>Writes the line, unless this limit wrote one within the last minute.</summary>
    public static void Reached(ILogger logger, string limit)
    {
        var now = Environment.TickCount64;
        var last = Written.GetOrAdd(limit, long.MinValue / 2);
        if (now - last >= 60_000 && Written.TryUpdate(limit, now, last))
        {
            logger.LogWarning("Limit on tries reached: {Limit}", limit);
        }
    }
}
