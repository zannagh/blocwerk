// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// The mark a deleted training session leaves for its key. A phone sends all of a session after every set, so without the
/// mark its next set would bring the deleted session back. Swept with the other receipts after 30 days.
/// </summary>
internal static class ThrownAwayTraining
{
    private const string Kind = "training-thrown-away";

    /// <summary>Whether the session under <paramref name="key"/> was deleted.</summary>
    public static Task<bool> IsMarkedAsync(BlocwerkDbContext db, Guid userId, Guid key) =>
        db.DeviceWriteReceipts.AnyAsync(r => r.UserId == userId && r.ClientRequestId == key && r.Kind == Kind);

    /// <summary>
    /// Adds the marks to what <paramref name="db"/> saves next, so they come with the deletion or not at all. A key that has
    /// a receipt keeps it. One may still be written between this look and the save: <see cref="DeleteAsync"/>.
    /// </summary>
    public static async Task MarkAsync(BlocwerkDbContext db, Guid userId, IEnumerable<Guid?> keys, CancellationToken ct = default)
    {
        var wanted = keys.OfType<Guid>().Distinct().ToList();
        if (wanted.Count == 0)
        {
            return;
        }

        var held = await db.DeviceWriteReceipts
            .Where(r => r.UserId == userId && wanted.Contains(r.ClientRequestId)).Select(r => r.ClientRequestId).ToListAsync(ct);
        db.DeviceWriteReceipts.AddRange(wanted.Except(held).Select(key =>
            new DeviceWriteReceipt { UserId = userId, ClientRequestId = key, Kind = Kind, SubjectId = key }));
    }

    /// <summary>
    /// Runs a deletion with marks in its own transaction, and once more when somebody else wrote one of them first. The
    /// first run had found something to delete, and after the second it is gone, whoever did it: that is true, not "not found".
    /// </summary>
    public static async Task<bool> DeleteAsync(Func<Task<bool>> delete)
    {
        try
        {
            return await delete();
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        {
            await delete();
            return true;
        }
    }
}
