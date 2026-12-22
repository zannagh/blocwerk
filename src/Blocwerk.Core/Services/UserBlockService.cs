// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <inheritdoc />
public sealed class UserBlockService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IContentReportService reports,
    ILogger<UserBlockService> logger,
    IKioskContext? kiosk = null) : IUserBlockService
{
    /// <summary>The refusal of a person blocking themselves.</summary>
    public const string OwnBlockMessage = "You can't block yourself.";

    /// <inheritdoc />
    public async Task<IReadOnlyList<BlockedPerson>> ListAsync(CancellationToken ct = default)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        var rows = await db.UserBlocks.AsNoTracking()
            .Where(b => b.BlockerId == user.Id)
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => new { b.BlockedId, b.Blocked.CustomDisplayName, b.Blocked.DisplayName, b.CreatedAt })
            .ToListAsync(ct);
        return rows
            .Select(r => new BlockedPerson(r.BlockedId, string.IsNullOrWhiteSpace(r.CustomDisplayName) ? r.DisplayName : r.CustomDisplayName, r.CreatedAt))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<BlockedPerson> BlockAsync(Guid userId, CancellationToken ct = default)
    {
        EnsureNotKiosk();
        var user = await currentUser.GetCurrentUserAsync();
        if (userId == user.Id)
        {
            throw new UserFacingException(OwnBlockMessage);
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        var wallId = await SharedWallAsync(db, userId, ct) ?? throw new InvalidOperationException("User not found");

        var block = await db.UserBlocks.FirstOrDefaultAsync(b => b.BlockerId == user.Id && b.BlockedId == userId, ct);
        if (block is null)
        {
            block = new UserBlock { BlockerId = user.Id, BlockedId = userId };
            db.UserBlocks.Add(block);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("{UserId} blocked {BlockedId}", user.Id, userId);

            // The block is stored, and blocking again files nothing: the report must not go with the caller's connection.
            await reports.FileBlockAsync(userId, wallId, CancellationToken.None);
        }

        var blocked = await db.Users.IgnoreQueryFilters().AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        return new BlockedPerson(userId, blocked.Name, block.CreatedAt);
    }

    /// <inheritdoc />
    public async Task UnblockAsync(Guid userId, CancellationToken ct = default)
    {
        EnsureNotKiosk();
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        await db.UserBlocks.Where(b => b.BlockerId == user.Id && b.BlockedId == userId).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// A wall the caller and a live <paramref name="userId"/> are both on, oldest membership first, else one of the
    /// caller's that the person runs through its gym; or null.
    /// </summary>
    private static async Task<Guid?> SharedWallAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        await db.WithoutHidden(db.WallMembers)
            .Where(m => m.UserId == userId && m.User.DeletedAt == null && db.Walls.Any(w => w.Id == m.WallId))
            .OrderBy(m => m.JoinedAt)
            .Select(m => (Guid?)m.WallId)
            .FirstOrDefaultAsync(ct)
        ?? (db.IsListedAsHidden(userId)
            ? null
            : await db.Walls
                .Where(w => db.GymMembers.Any(m => m.GymId == w.GymId && m.UserId == userId && m.User.DeletedAt == null))
                .OrderBy(w => w.Id).Select(w => (Guid?)w.Id).FirstOrDefaultAsync(ct));

    private void EnsureNotKiosk()
    {
        if (kiosk is { IsKiosk: true })
        {
            throw new KioskRestrictedException("Blocking is not available from a kiosk tablet.");
        }
    }
}
