// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// The rest of what names a person: setter credits, reports, runners, catalogue entries, devices, captures and wall updates. Every column
/// with a user id has a stated rule in the tests (<c>AccountMergeRules</c>); a new one fails there until it has one.
/// </summary>
public partial class AccountMergeService
{
    /// <summary>Refuses a merge with a suspended account. Read under the lock on both rows.</summary>
    private static async Task EnsureNeitherIsSuspendedAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        if (await db.Users.AnyAsync(u => (u.Id == sourceUserId || u.Id == targetUserId) && u.SuspendedAt != null))
        {
            throw new AccountMergeRefusedException();
        }
    }

    /// <summary>
    /// Refuses to dissolve an account whose owner would have to show more than one linked login: its password,
    /// two-factor and address would be gone, and a provider often signs in again without asking. Read under the lock.
    /// </summary>
    private static async Task EnsureSourceHasNothingToShowAsync(BlocwerkDbContext db, Guid sourceUserId)
    {
        var source = await db.Users.AsNoTracking().FirstAsync(u => u.Id == sourceUserId);
        if (source.HasTotp || OwnerProofRule.For(source) != OwnerProof.None)
        {
            throw new AccountMergeRefusedException(isProtected: true);
        }
    }

    private static async Task DedupBoulderSettersAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var sourceCredits = await db.BoulderSetters.Where(s => s.UserId == sourceUserId).ToListAsync();
        var credited = (await db.BoulderSetters.Where(s => s.UserId == targetUserId).Select(s => s.BoulderId).ToListAsync()).ToHashSet();

        db.BoulderSetters.RemoveRange(sourceCredits);
        db.BoulderSetters.AddRange(sourceCredits.Where(s => !credited.Contains(s.BoulderId)).Select(s =>
            new BoulderSetter { BoulderId = s.BoulderId, UserId = targetUserId, CreatedAt = s.CreatedAt }));
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Reports follow the person, as reporter, as the one reported and as the admin who handled them. An open one between
    /// the two accounts is closed as withdrawn first: afterwards both sides of it are the same person.
    /// </summary>
    private static async Task MoveReportsAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var now = DateTimeOffset.UtcNow;
        await db.ContentReports
            .Where(r => r.Status == ReportStatus.Open
                && ((r.ReporterId == sourceUserId && r.TargetUserId == targetUserId)
                    || (r.ReporterId == targetUserId && r.TargetUserId == sourceUserId)))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReportStatus.Withdrawn).SetProperty(r => r.HandledAt, now));

        await db.ContentReports.Where(r => r.ReporterId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ReporterId, targetUserId));
        await db.ContentReports.Where(r => r.TargetUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.TargetUserId, (Guid?)targetUserId));
        await db.ContentReports.Where(r => r.TargetKind == ReportTargetKind.Person && r.TargetId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.TargetId, targetUserId));
        await db.ContentReports.Where(r => r.HandledById == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.HandledById, (Guid?)targetUserId));
    }

    /// <summary>What the person set up or left unfinished stays theirs: runners, catalogue entries, captures, update mode.</summary>
    private static async Task MoveOwnedToolsAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        await db.GpuRunners.Where(r => r.OwnerUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.OwnerUserId, (Guid?)targetUserId));

        // An approval counts only while the admin who gave it still administers the wall.
        await db.GpuRunnerApprovals.Where(a => a.ApprovedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.ApprovedByUserId, targetUserId));
        await db.WallHoldProducts.Where(o => o.ChangedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ChangedByUserId, (Guid?)targetUserId));
        await db.HoldProductModels.Where(m => m.ChangedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ChangedByUserId, (Guid?)targetUserId));
        await db.HoldProducts.Where(p => p.CreatedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedByUserId, (Guid?)targetUserId));
        await db.HoldManufacturers.Where(m => m.CreatedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.CreatedByUserId, (Guid?)targetUserId));
        await db.WallCaptures.Where(c => c.CreatedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.CreatedByUserId, targetUserId));
        await db.Walls.IgnoreQueryFilters().Where(w => w.MaintenanceByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.MaintenanceByUserId, (Guid?)targetUserId));
    }

    /// <summary>
    /// A wall update under way goes on: each step of a run, and discarding it, acts as the person who started it, and a
    /// restarted run finds its session by comparing the two creators, so all three columns move together.
    /// </summary>
    private static async Task MoveWallUpdatesAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        await db.WallRefreshes.Where(r => r.CreatedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.CreatedByUserId, targetUserId));
        await db.WallUpdateSessions.Where(u => u.CreatedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.CreatedByUserId, (Guid?)targetUserId));
        await db.WallUpdateSessions.Where(u => u.LastActiveByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastActiveByUserId, (Guid?)targetUserId));
    }

    /// <summary>The source's devices keep getting push, and a write one of them repeats after the merge is still recognised.</summary>
    private static async Task MoveDevicesAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        await db.ApnsDevices.Where(d => d.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.UserId, targetUserId));
        await db.PushSubscriptions.Where(p => p.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.UserId, targetUserId));
        await db.DeviceWriteReceipts
            .Where(r => r.UserId == sourceUserId
                && !db.DeviceWriteReceipts.Any(t => t.UserId == targetUserId && t.ClientRequestId == r.ClientRequestId))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.UserId, targetUserId));
    }
}
