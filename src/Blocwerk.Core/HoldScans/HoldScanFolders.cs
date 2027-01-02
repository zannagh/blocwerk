// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.HoldScans;

/// <summary>
/// Every write and removal of a scan's files, one at a time for each folder: a write that comes after a deletion finds
/// no row owning the folder and makes nothing. Whatever stores a file goes through here, never to the store itself.
/// </summary>
public sealed class HoldScanFolders(RootDbContextFactory dbContextFactory, IHoldScanStore store)
{
    private static readonly KeyedAsyncLocks<Guid> Locks = new();

    /// <summary>Stores a file while a row owns the folder.</summary>
    /// <returns>False when nothing was written: the folder is no longer a scan's.</returns>
    public Task<bool> PutAsync(Guid folder, HoldScanFile file, Stream content, CancellationToken ct) =>
        Locks.RunAsync(
            folder,
            async () =>
            {
                await using var db = dbContextFactory.CreateDbContext();
                var owned = await db.HoldScans.AnyAsync(
                    s => s.Folder == folder && s.Status != HoldScanStatus.Deleted
                        && db.Users.Any(u => u.Id == s.UserId && u.DeletedAt == null),
                    ct);
                if (owned)
                {
                    await store.PutAsync(folder, file, content, ct);
                }

                return owned;
            },
            ct);

    /// <summary>Removes the scan's folder.</summary>
    public Task RemoveAsync(Guid folder, CancellationToken ct) =>
        Locks.RunAsync(
            folder,
            async () =>
            {
                await store.DeleteAsync(folder, ct);
                return true;
            },
            ct);
}
