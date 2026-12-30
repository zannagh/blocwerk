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
    TrainingQuota quota,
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

    public async Task<TrainingTotal> TotalAsync(CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);
        return await quota.TotalAsync(db, ct);
    }

    public async Task<IReadOnlyList<TrainingUserRow>> ListUsersAsync(string? search, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);

        // A hidden account is listed, or nobody could switch it on; it is marked, and its projects count nowhere.
        var answers = await db.TrainingAccesses.AsNoTracking().ToDictionaryAsync(a => a.UserId, a => a.SwitchedOffAt is null, ct);
        var answered = answers.Keys.ToList();
        var users = await db.Users.AsNoTracking().Where(u => answered.Contains(u.Id) && u.DeletedAt == null).ToListAsync(ct);
        users.AddRange(await MatchesAsync(db, search, answered, ct));
        var ids = users.Select(u => u.Id).ToList();
        var counts = await db.TrainingProjects.Where(p => ids.Contains(p.OwnerUserId))
            .GroupBy(p => p.OwnerUserId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

        return users
            .Select(u => Row(db, u, answers.TryGetValue(u.Id, out var on) ? on : null, counts.GetValueOrDefault(u.Id)))
            .OrderByDescending(r => r.Enabled)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var admin = await gate.AdminAsync(db, ct);
        var row = await db.TrainingAccesses.FirstOrDefaultAsync(a => a.UserId == userId, ct);
        if (row is not null && (row.SwitchedOffAt is null) == enabled)
        {
            return;
        }

        var now = clock.GetUtcNow();
        if (row is null)
        {
            if (GhostUser.Is(userId) || !await db.Users.AnyAsync(u => u.Id == userId && u.DeletedAt == null, ct))
            {
                throw new TrainingRefusedException("That account does not exist.");
            }

            row = new TrainingAccess { UserId = userId, EnabledByUserId = admin.Id, EnabledAt = now };
            db.TrainingAccesses.Add(row);
        }
        else if (enabled)
        {
            (row.EnabledByUserId, row.EnabledAt) = (admin.Id, now);
        }

        row.SwitchedOffAt = enabled ? null : now;
        row.SwitchedOffByUserId = enabled ? null : admin.Id;
        await SaveAnswerAsync(db, userId, enabled, ct);
    }

    private async Task SaveAnswerAsync(BlocwerkDbContext db, Guid userId, bool enabled, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another administrator may have given the same answer a moment earlier: that is what was asked for.
            await using var fresh = await dbContextFactory.CreateDbContextAsync(ct);
            if (await TrainingGate.AnswerAsync(fresh, userId, ct) != enabled)
            {
                throw;
            }
        }
    }

    private TrainingUserRow Row(BlocwerkDbContext db, User user, bool? answer, int projects)
    {
        var hidden = db.IsListedAsHidden(user.Id);
        return new TrainingUserRow(user.Id, user.Name, answer ?? gate.OpenToEverybody, hidden, hidden ? 0 : projects, answer is not null);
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
