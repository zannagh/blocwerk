// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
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
    public const string NoSuchAccount =
        "That account does not exist any more. If it was joined with another one, search for that one and try again.";

    private const int SearchLimit = 25;
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task<TrainingEntry> MineAsync(CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        try
        {
            var owner = await gate.OwnerAsync(db, ct);
            var enabled = await gate.MayWorkAsync(db, owner, ct);
            return new TrainingEntry(
                enabled,
                await db.TrainingProjects.OwnedBy(owner).AnyAsync(ct),
                enabled && !await gate.HasReadNoticeAsync(db, owner, ct),
                owner.IsGuest);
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
        var open = await gate.LevelAsync(db, ct) != TrainingAccessLevel.Named;
        var ids = users.Select(u => u.Id).ToList();
        var counts = await db.TrainingProjects.Where(p => p.OwnerUserId != null && ids.Contains(p.OwnerUserId.Value))
            .GroupBy(p => p.OwnerUserId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

        return users
            .Select(u => Row(db, u, answers.TryGetValue(u.Id, out var on) ? on : null, open, counts.GetValueOrDefault(u.Id)))
            .OrderByDescending(r => r.Enabled)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var admin = await gate.AdminAsync(db, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (GhostUser.Is(userId) || !await LockUserAsync(db, userId, ct))
        {
            throw new TrainingRefusedException(NoSuchAccount);
        }

        var row = await db.TrainingAccesses.FirstOrDefaultAsync(a => a.UserId == userId, ct);
        if (row is not null && (row.SwitchedOffAt is null) == enabled)
        {
            return;
        }

        var now = clock.GetUtcNow();
        if (row is null)
        {
            row = new TrainingAccess { UserId = userId, EnabledByUserId = admin.Id, EnabledAt = now };
            db.TrainingAccesses.Add(row);
        }
        else if (enabled)
        {
            (row.EnabledByUserId, row.EnabledAt) = (admin.Id, now);
        }

        row.SwitchedOffAt = enabled ? null : now;
        row.SwitchedOffByUserId = enabled ? null : admin.Id;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>
    /// A no-op write that holds the account's row until the commit; false when there is no such account. A merge holds both
    /// accounts the same way (AccountMergeService): it sees this answer, or this waits and finds the account gone. So
    /// switching somebody off is never lost without a word. Two administrators take turns too.
    /// </summary>
    private static async Task<bool> LockUserAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        await db.Users.Where(u => u.Id == userId && u.DeletedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.HealthSyncSince, u => u.HealthSyncSince), ct) == 1;

    private static TrainingUserRow Row(BlocwerkDbContext db, User user, bool? answer, bool open, int projects)
    {
        var hidden = db.IsListedAsHidden(user.Id);
        return new TrainingUserRow(user.Id, user.Name, answer ?? open, hidden, hidden ? 0 : projects, answer is not null);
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
