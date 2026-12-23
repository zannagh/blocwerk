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
    IKioskContext kiosk,
    IApiKeySessionContext apiKeySession) : IPublicWallNoticeService
{
    /// <inheritdoc />
    public async Task<PublicWallNotice?> CurrentAsync(CancellationToken ct = default)
    {
        if (!publicWalls.Enabled || kiosk.IsKiosk || apiKeySession.IsApiKeySession || await UserIdAsync() is not { } userId)
        {
            return null;
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        return await ReadAsync(db, userId, ct);
    }

    /// <inheritdoc />
    public async Task CloseAsync(DateTimeOffset asOf, CancellationToken ct = default)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Closing a notice");

        // A script that drives the page has read nothing for the person, and the moment never moves back.
        ApiKeySessionGuard.EnsureNotApiKeySession(apiKeySession);
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);

        // Nobody is told about nothing: without a notice to close, no moment is stored from which comments are readable.
        if (!publicWalls.Enabled || await ReadAsync(db, user.Id, ct) is null)
        {
            return;
        }

        // The moment of the press by this server, not of the page: what was written while it stood open stays.
        var now = DateTimeOffset.UtcNow;
        await db.Users.Where(u => u.Id == user.Id && u.PublicWallNoticeFirstSeenAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PublicWallNoticeFirstSeenAt, now), ct);

        // An old tab never takes it back.
        var known = asOf < now ? asOf.ToUniversalTime() : now;
        await db.Users.Where(u => u.Id == user.Id && (u.PublicWallNoticeSeenAt == null || u.PublicWallNoticeSeenAt < known))
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PublicWallNoticeSeenAt, known), ct);
    }

    private static async Task<PublicWallNotice?> ReadAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var unnamed = db.Users.Where(PublicSharingConsent.MayBeUnnamed).Select(u => u.Id);
        var person = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { Seen = u.PublicWallNoticeSeenAt, First = u.PublicWallNoticeFirstSeenAt, MayBeUnnamed = unnamed.Contains(u.Id) })
            .FirstOrDefaultAsync(ct);
        var walls = await db.Walls.AsNoTracking().MadePublic()
            .Where(w => w.OwnerId == userId || w.Members.Any(m => m.UserId == userId))
            .Select(w => new { w.Id, w.Name, Joined = w.Members.Where(m => m.UserId == userId).Select(m => (DateTimeOffset?)m.JoinedAt).FirstOrDefault() })
            .ToListAsync(ct);
        if (person is { Seen: { } seen, First: not null })
        {
            var ids = walls.ConvertAll(w => w.Id);
            var opened = await db.ActivityLog.AsNoTracking()
                .Where(a => ids.Contains(a.WallId) && a.Type == ActivityType.WallMadePublic && a.Timestamp > seen)
                .Select(a => a.WallId).Distinct().ToListAsync(ct);
            walls = walls.FindAll(w => w.Joined > seen || opened.Contains(w.Id));
        }

        if (person is null || walls.Count == 0)
        {
            return null;
        }

        var shares = await PublicSharingConsent.Sharing(db, db.Users.AsNoTracking().Where(u => u.Id == userId)).AnyAsync(ct);
        return new PublicWallNotice(
            walls.Select(w => w.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToList(),
            shares,
            !person.MayBeUnnamed && !shares,
            person.First is { } first ? await SinceAsync(db, first, walls.ConvertAll(w => w.Id), ct) : null,
            now);
    }

    // The earliest moment from which one of the walls shows this person's comments.
    private static async Task<DateTimeOffset> SinceAsync(BlocwerkDbContext db, DateTimeOffset first, List<Guid> walls, CancellationToken ct)
    {
        var earliest = DateTimeOffset.MaxValue;
        foreach (var wall in walls)
        {
            var from = await GuestStartQuery.ForCommentsAsync(db, wall, ct);
            var since = from > first ? from : first;
            earliest = since < earliest ? since : earliest;
        }

        return earliest;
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
