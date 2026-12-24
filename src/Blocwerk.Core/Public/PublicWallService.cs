// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Public;

/// <inheritdoc cref="IPublicWallService"/>
/// <remarks>
/// Each change is written with its audit entry in one transaction (the wall's activity log: who, when, public or
/// private), so there is no change without its entry. A call that changes nothing writes nothing.
/// </remarks>
public sealed partial class PublicWallService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    PublicWallsSwitch publicWalls,
    DataDocumentStore documents,
    ILogger<PublicWallService> logger,
    IKioskContext? kiosk = null) : IPublicWallService
{
    /// <summary>The refusal for anybody but the owner.</summary>
    public const string OwnerOnly = "Only the wall's owner can make it public or private.";

    /// <summary>The refusal while the instance switch is off.</summary>
    public const string SwitchedOff = "Public walls are switched off on this server.";

    /// <summary>The refusal for the demo wall.</summary>
    public const string DemoRefusal = "The demo wall can't be made public.";

    /// <summary>The refusal of making a gym's wall private.</summary>
    public const string GymWallRefusal = "A gym's wall is always public. Take it out of the gym first.";

    /// <summary>The refusal for an incomplete checklist.</summary>
    public const string ChecklistRefusal = "Confirm every point of the checklist before making the wall public.";

    /// <inheritdoc />
    public async Task<PublicWallState> StateAsync(Guid wallId, CancellationToken ct = default)
    {
        if (kiosk is { IsKiosk: true } || await TryUserAsync() is not { } user)
        {
            return PublicWallState.Hidden;
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(w => w.Id == wallId, ct);
        // A gym's wall has no such setting: it is public through its gym.
        if (wall is null || wall.OwnerId != user.Id || wall.IsDemo || wall.GymId is not null)
        {
            return PublicWallState.Hidden;
        }

        // Switched off, the setting shows only for a wall still flagged from before, and only to make it private.
        var flagged = PublicWalls.IsFlagged(wall);
        return publicWalls.Enabled || flagged ? new PublicWallState(true, flagged, publicWalls.Enabled, flagged && PublicWalls.LeaderboardIsOn(wall)) : PublicWallState.Hidden;
    }

    /// <inheritdoc />
    public async Task<bool> MakePublicAsync(Guid wallId, PublicWallChecklist confirmed, CancellationToken ct = default)
    {
        if (!publicWalls.Enabled)
        {
            throw new UserFacingException(SwitchedOff);
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        var (wall, user) = await OwnedWallAsync(db, wallId, "Making a wall public", ct);
        if (wall.IsDemo)
        {
            throw new UserFacingException(DemoRefusal);
        }

        if (!confirmed.IsComplete)
        {
            throw new UserFacingException(ChecklistRefusal);
        }

        return await ChangeAsync(db, wall, user, true, ct);
    }

    /// <inheritdoc />
    public async Task<bool> MakePrivateAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var (wall, user) = await OwnedWallAsync(db, wallId, "Making a wall private", ct);
        if (wall.GymId is not null)
        {
            throw new UserFacingException(GymWallRefusal);
        }

        var changed = await ChangeAsync(db, wall, user, false, ct);

        // Also when nothing changed: a second replica's or an earlier, half-finished call's documents go either way.
        documents.Drop(wallId, DocumentAudience.Public);
        return changed;
    }

    // The flag and its audit entry in one transaction. The statement changes the row only where the value differs and
    // holds it until the commit, so overlapping calls run one after the other: each change has its entry, the entries'
    // times (taken after the statement) are in the order of the changes, and a call that changes nothing writes none.
    internal async Task<bool> ChangeAsync(BlocwerkDbContext db, Wall wall, User user, bool isPublic, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var changed = await PublicWalls.SetAsync(db, wall, user.Id, isPublic, logger, ct);
        if (changed)
        {
            var type = isPublic ? ActivityType.WallMadePublic : ActivityType.WallMadePrivate;
            db.ActivityLog.Add(new ActivityLogEntry { WallId = wall.Id, UserId = user.Id, Type = type, Timestamp = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Wall {WallId}: {Change} by its owner {UserId}", wall.Id, type, user.Id);
        }
        else
        {
            await EnsureAlreadySoAsync(db, wall.Id, user.Id, isPublic, ct);
        }

        await transaction.CommitAsync(ct);
        return changed;
    }

    // The statement changed nothing: that is the truth only when the flag already has the value asked for. If the wall
    // changed hands, became the demo or went away between the read and the statement, the call is refused, so making a
    // wall private never returns normally with the flag still set.
    private static async Task EnsureAlreadySoAsync(BlocwerkDbContext db, Guid wallId, Guid userId, bool isPublic, CancellationToken ct)
    {
        var stored = await PublicWalls.StoredAsync(db, wallId, ct) ?? throw new InvalidOperationException("Wall not found");
        if (stored.OwnerId != userId)
        {
            throw new UnauthorizedAccessException(OwnerOnly);
        }

        if (stored.Flagged != isPublic)
        {
            throw isPublic && stored.IsDemo
                ? new UserFacingException(DemoRefusal)
                : new InvalidOperationException("The wall's public setting could not be changed.");
        }
    }

    // The wall, past the membership filter (an owner needs no member row), only for its owner; never from a kiosk tablet.
    private async Task<(Wall Wall, User User)> OwnedWallAsync(BlocwerkDbContext db, Guid wallId, string action, CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, db, action);
        var user = await currentUser.GetCurrentUserAsync();
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(w => w.Id == wallId, ct)
            ?? throw new InvalidOperationException("Wall not found");
        if (wall.OwnerId != user.Id)
        {
            throw new UnauthorizedAccessException(OwnerOnly);
        }

        SectionGuard.EnsureNotSection(wall);

        return (wall, user);
    }

    private async Task<User?> TryUserAsync()
    {
        try
        {
            return await currentUser.GetCurrentUserAsync();
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
