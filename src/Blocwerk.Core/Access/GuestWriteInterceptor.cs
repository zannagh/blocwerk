// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Access;

/// <summary>
/// THE place a guest's writes are refused: every context runs it, whatever factory built it, so a web page, an API
/// route, an offline replay and a kiosk meet the same rule, as does any write added later. A save by a user who is a
/// guest somewhere fails when it touches a row of such a wall, except for <see cref="GuestWriteExemptions"/>. Any save on
/// a context stamped <see cref="BlocwerkDbContext.AnonymousRequest"/> fails. Other saves with no user (background work) pass. Bulk statements bypass it and use <see cref="GuestAccess.EnsureNotGuestAsync"/>.
/// </summary>
public sealed class GuestWriteInterceptor : SaveChangesInterceptor
{
    public static GuestWriteInterceptor Instance { get; } = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is BlocwerkDbContext db)
        {
            CheckAsync(db, CancellationToken.None).GetAwaiter().GetResult();
        }

        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is BlocwerkDbContext db)
        {
            await CheckAsync(db, cancellationToken);
        }

        return result;
    }

    private static async Task CheckAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        // An anonymous web request never writes: "no user" there is not background work.
        if (db.AnonymousRequest && db.ChangeTracker.HasChanges())
        {
            throw new AnonymousWriteException();
        }

        var actor = db.ActingUser?.Id ?? (db.CurrentUserId == Guid.Empty ? null : db.CurrentUserId);
        if (actor is not { } userId || db.GuestWritesAllowed)
        {
            return;
        }

        var changes = Changes(db, userId);
        if (changes.Count == 0)
        {
            return;
        }

        var guestWalls = (await GuestAccess.GuestWalls(db, userId).ToListAsync(ct)).ToHashSet();
        if (guestWalls.Count == 0)
        {
            return;
        }

        var resolver = new EntryWallResolver(db);
        foreach (var entry in changes)
        {
            // Fail closed: a row whose wall cannot be told may be a guest wall's.
            if (await resolver.WallsOfAsync(entry, ct) is not { } walls || walls.Overlaps(guestWalls))
            {
                throw new GuestReadOnlyException();
            }
        }
    }

    private static List<EntityEntry> Changes(BlocwerkDbContext db, Guid userId) =>
        db.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e => !GuestWriteExemptions.Allows(e, userId))
            .ToList();
}
