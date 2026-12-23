// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Npgsql;

namespace Blocwerk.Core.Tests;

/// <summary>Waits until a statement in a test's own database waits for a lock.</summary>
internal static class PostgresLockWait
{
    /// <summary>On a connection of its own: inside a transaction PostgreSQL keeps the first reading of its statistics. Counts this
    /// test's database only, as tests beside it wait for locks too. Also returns once <paramref name="work"/> is over.</summary>
    public static async Task UntilAsync(string connectionString, Task work)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        for (var i = 0; i < 600; i++)
        {
            await using var count = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'", connection);
            if (work.IsCompleted || (long)(await count.ExecuteScalarAsync())! > 0)
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("Nothing waited for a lock, and the work did not end.");
    }
}
