// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Npgsql;

namespace Blocwerk.Core.Helpers;

/// <summary>
/// Postgres ends one side of two transactions that wait for each other's locks (40P01). Its work was rolled back, so the
/// side that was ended may simply run again.
/// </summary>
internal static class Deadlocks
{
    /// <summary>Whether <paramref name="ex"/> is Postgres ending this transaction for a deadlock, also wrapped by EF.</summary>
    /// <param name="ex">The exception.</param>
    /// <returns>True for a deadlock.</returns>
    public static bool IsDeadlock(Exception ex) =>
        (ex as PostgresException ?? ex.InnerException as PostgresException) is { SqlState: PostgresErrorCodes.DeadlockDetected };
}
