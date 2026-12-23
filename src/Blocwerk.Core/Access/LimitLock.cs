// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Blocwerk.Core.Access;

/// <summary>
/// Makes "count, compare, add" hold for several requests at once: whoever comes second waits until the first has saved, and
/// counts that too. SQLite (tests only) has a single writer anyway.
/// </summary>
public static class LimitLock
{
    /// <summary>
    /// Holds the person's row until the context's transaction ends. <c>NO KEY</c> keeps foreign-key checks of other writes that
    /// point at them unblocked.
    /// </summary>
    /// <param name="db">A context with a transaction.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancels the wait.</param>
    public static async Task LockPersonAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct = default)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Users\" WHERE \"Id\" = {userId} FOR NO KEY UPDATE", ct);
        }
    }

    /// <summary>Begins a transaction that holds the person's row, for the caller to commit and dispose of. Keep it short.</summary>
    /// <param name="db">A context without a transaction.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <returns>The open transaction.</returns>
    public static Task<IDbContextTransaction> HoldPersonAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct = default) =>
        BeginAsync(db, () => LockPersonAsync(db, userId, ct), ct);

    /// <summary>As <see cref="HoldPersonAsync"/>, for a limit that belongs to no account: holds a name instead of a row.</summary>
    /// <param name="db">A context without a transaction.</param>
    /// <param name="name">What is limited, the same text for everything that counts together.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <returns>The open transaction.</returns>
    public static Task<IDbContextTransaction> HoldNameAsync(BlocwerkDbContext db, string name, CancellationToken ct = default) =>
        BeginAsync(
            db,
            () => db.Database.IsNpgsql()
                ? db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({name}, 0))", ct)
                : Task.CompletedTask,
            ct);

    private static async Task<IDbContextTransaction> BeginAsync(BlocwerkDbContext db, Func<Task> hold, CancellationToken ct)
    {
        var held = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await hold();
            return held;
        }
        catch
        {
            await held.DisposeAsync();
            throw;
        }
    }
}
