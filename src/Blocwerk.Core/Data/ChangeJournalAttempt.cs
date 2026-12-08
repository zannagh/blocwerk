// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>
/// The journal rows one save attempt of a context added. A save that fails and is tried again (a lost race rebased by
/// <see cref="ActivityRevision"/>) still tracks them as Added; the next capture drops them first, so the retry journals
/// once, from its rebased originals, instead of twice with the first attempt's stale "before" values.
/// </summary>
internal sealed class ChangeJournalAttempt
{
    private static readonly ConditionalWeakTable<DbContext, ChangeJournalAttempt> Last = new();

    private readonly IReadOnlyList<object> added;
    private readonly ChangeJournalBatch? batchRow;
    private readonly ChangeJournalBatchScope? scope;

    private ChangeJournalAttempt(IReadOnlyList<object> added, ChangeJournalBatch? batchRow, ChangeJournalBatchScope? scope)
    {
        this.added = added;
        this.batchRow = batchRow;
        this.scope = scope;
    }

    /// <summary>Remembers what this attempt added (<paramref name="batchRow"/> when it created the batch's row).</summary>
    public static void Record(DbContext context, IReadOnlyList<object> added, ChangeJournalBatch? batchRow, ChangeJournalBatchScope? scope) =>
        Last.AddOrUpdate(context, new ChangeJournalAttempt(added, batchRow, scope));

    /// <summary>
    /// Detaches the rows of the context's last attempt that were never saved (it failed), and lets the scope create its
    /// batch row again when that row was one of them. Rows of a save that succeeded are no longer Added and stay.
    /// </summary>
    public static void DiscardUnsaved(DbContext context)
    {
        if (!Last.TryGetValue(context, out var attempt))
        {
            return;
        }

        Last.Remove(context);
        var batchRowDropped = false;
        foreach (var row in attempt.added)
        {
            var entry = context.Entry(row);
            if (entry.State == EntityState.Added)
            {
                entry.State = EntityState.Detached;
                batchRowDropped |= ReferenceEquals(row, attempt.batchRow);
            }
        }

        // Only a batch row this discard took away is made again; one that was saved (or never tracked here) stays as it is.
        if (batchRowDropped && attempt.scope is not null)
        {
            attempt.scope.BatchRowCreated = false;
        }
    }
}
