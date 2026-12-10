// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// Turns the rare clash of two catalogue writes into a plain "Try again". The locks are taken in one order, but a merge
/// and a create following a merge chain can still meet in the other: Postgres then ends one side with a deadlock
/// (40P01) or a serialization failure (40001), which reached the admin as a raw error.
/// </summary>
internal static class HoldProductRaces
{
    public const string TryAgain = "Somebody else changed the hold products at the same moment. Try again.";

    public static async Task<T> RetryableAsync<T>(Func<Task<T>> write)
    {
        try
        {
            return await write();
        }
        catch (Exception ex) when (IsClash(ex))
        {
            throw new UserFacingException(TryAgain);
        }
    }

    public static Task RetryableAsync(Func<Task> write) => RetryableAsync(async () =>
    {
        await write();
        return true;
    });

    // A concurrency token that moved (an approval decided meanwhile) is a clash too, where nobody retries it.
    private static bool IsClash(Exception ex) => ex is DbUpdateConcurrencyException ||
        (ex as PostgresException ?? ex.InnerException as PostgresException) is { SqlState: "40P01" or "40001" }
        || (ex is DbUpdateException { InnerException: PostgresException { SqlState: "40P01" or "40001" } });
}
