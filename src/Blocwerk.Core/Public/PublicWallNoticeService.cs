// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <inheritdoc />
public sealed class PublicWallNoticeService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    PublicWallsSwitch publicWalls,
    IKioskContext kiosk) : IPublicWallNoticeService
{
    /// <inheritdoc />
    public async Task<PublicWallNotice?> CurrentAsync(CancellationToken ct = default)
    {
        if (!publicWalls.Enabled || kiosk.IsKiosk || await UserIdAsync() is not { } userId)
        {
            return null;
        }

        var now = DateTimeOffset.UtcNow;
        await using var db = await contexts.CreateDbContextAsync(ct);
        var walls = await db.Walls.AsNoTracking().OnlyPublic()
            .Where(w => w.OwnerId == userId || w.Members.Any(m => m.UserId == userId))
            .Select(w => new { w.Id, w.Name, Joined = w.Members.Where(m => m.UserId == userId).Select(m => (DateTimeOffset?)m.JoinedAt).FirstOrDefault() })
            .ToListAsync(ct);
        if (walls.Count == 0)
        {
            return null;
        }

        var person = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => new { u.PublicWallNoticeSeenAt }).FirstOrDefaultAsync(ct);
        if (person is null)
        {
            return null;
        }

        if (person.PublicWallNoticeSeenAt is { } seen)
        {
            var ids = walls.ConvertAll(w => w.Id);
            var opened = await db.ActivityLog.AsNoTracking()
                .Where(a => ids.Contains(a.WallId) && a.Type == ActivityType.WallMadePublic && a.Timestamp > seen)
                .Select(a => a.WallId).Distinct().ToListAsync(ct);
            walls = walls.FindAll(w => w.Joined > seen || opened.Contains(w.Id));
        }

        return walls.Count == 0
            ? null
            : new PublicWallNotice(
                walls.Select(w => w.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToList(),
                await PublicSharingConsent.Sharing(db, db.Users.AsNoTracking().Where(u => u.Id == userId)).AnyAsync(ct),
                now);
    }

    /// <inheritdoc />
    public async Task CloseAsync(PublicWallNotice notice, CancellationToken ct = default)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Closing a notice");
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        await db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PublicWallNoticeSeenAt, notice.AsOf), ct);
    }

    private async Task<Guid?> UserIdAsync()
    {
        try
        {
            return (await currentUser.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
