// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

public sealed partial class TrainingAccessService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    TrainingGate gate,
    TimeProvider? time = null) : ITrainingAccessService
{
    private const int SearchLimit = 25;
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task<TrainingEntry> MineAsync(CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        try
        {
            var user = await gate.OwnerAsync(db);
            var enabled = await gate.IsEnabledAsync(db, user.Id, ct);
            return new TrainingEntry(
                enabled,
                await db.TrainingProjects.AnyAsync(p => p.OwnerUserId == user.Id, ct),
                enabled && !await TrainingGate.HasReadNoticeAsync(db, user.Id, ct));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or KioskRestrictedException
            or ApiKeySessionRestrictedException or UserFacingException)
        {
            return default;
        }
    }

    public async Task<IReadOnlyList<TrainingUserRow>> ListUsersAsync(string? search, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);

        // A hidden account is listed, or nobody could switch it on; it is marked, and its projects count nowhere.
        var enabled = await db.TrainingAccesses.AsNoTracking().Select(a => a.UserId).ToListAsync(ct);
        var users = await db.Users.AsNoTracking().Where(u => enabled.Contains(u.Id) && u.DeletedAt == null).ToListAsync(ct);
        users.AddRange(await MatchesAsync(db, search, enabled, ct));
        var ids = users.Select(u => u.Id).ToList();
        var counts = await db.TrainingProjects.Where(p => ids.Contains(p.OwnerUserId))
            .GroupBy(p => p.OwnerUserId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

        return users
            .Select(u => Row(db, u, enabled.Contains(u.Id), counts.GetValueOrDefault(u.Id)))
            .OrderByDescending(r => r.Enabled)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var admin = await gate.AdminAsync(db, ct);
        var row = await db.TrainingAccesses.FirstOrDefaultAsync(a => a.UserId == userId, ct);
        if (!enabled && row is not null)
        {
            db.TrainingAccesses.Remove(row);
        }
        else if (enabled && row is null)
        {
            if (GhostUser.Is(userId) || !await db.Users.AnyAsync(u => u.Id == userId && u.DeletedAt == null, ct))
            {
                throw new TrainingRefusedException("That account does not exist.");
            }

            db.TrainingAccesses.Add(new TrainingAccess { UserId = userId, EnabledByUserId = admin.Id, EnabledAt = clock.GetUtcNow() });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (enabled)
        {
            // Another administrator may have switched the same user on a moment earlier: that is what was asked for.
            if (!await IsEnabledAsync(userId, ct))
            {
                throw;
            }
        }
    }

    private async Task<bool> IsEnabledAsync(Guid userId, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        return await db.TrainingAccesses.AnyAsync(a => a.UserId == userId, ct);
    }

    private static TrainingUserRow Row(BlocwerkDbContext db, User user, bool enabled, int projects)
    {
        var hidden = db.IsListedAsHidden(user.Id);
        return new TrainingUserRow(user.Id, user.Name, enabled, hidden, hidden ? 0 : projects);
    }

    private static async Task<List<User>> MatchesAsync(BlocwerkDbContext db, string? search, List<Guid> skip, CancellationToken ct)
    {
        var term = search?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(term) || term.Length < 2)
        {
            return [];
        }

        return await db.Users.AsNoTracking()
            .Where(u => u.DeletedAt == null && u.Id != GhostUser.Id && !skip.Contains(u.Id)
                && ((u.CustomDisplayName != null && u.CustomDisplayName.ToLower().Contains(term))
                    || u.DisplayName.ToLower().Contains(term)))
            .OrderBy(u => u.DisplayName)
            .Take(SearchLimit)
            .ToListAsync(ct);
    }
}
