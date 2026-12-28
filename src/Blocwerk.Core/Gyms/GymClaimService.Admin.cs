// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>The app admins' side: the queue and the decisions.</summary>
public sealed partial class GymClaimService
{
    /// <summary>The refusal of a missing or too long reason for declining.</summary>
    public const string AnswerMessage = "Give a reason (at most 500 characters). The person who asked reads it.";

    /// <summary>The refusal of approving the claim of an account that can't run a gym.</summary>
    public const string AccountMessage = "The account that asked is suspended or gone, so it can't run a gym. You can decline the claim.";

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymClaimView>> WaitingAsync(CancellationToken ct = default)
    {
        var (db, _) = await OpenAdminAsync(ct);
        await using var held = db;

        // Past the hidden-accounts filter: an app admin reads who asked and who runs the gym.
        var rows = await db.GymClaims.IgnoreQueryFilters().AsNoTracking().Include(c => c.User).Include(c => c.Gym)
            .Where(c => c.Status == GymRequestStatus.Pending).OrderBy(c => c.CreatedAt).ToListAsync(ct);
        var gymIds = rows.Select(c => c.GymId).Distinct().ToList();
        var admins = (await db.GymMembers.IgnoreQueryFilters().AsNoTracking().Include(m => m.User)
                .Where(m => gymIds.Contains(m.GymId) && m.Role == GymRole.Admin && m.User.DeletedAt == null).ToListAsync(ct))
            .GroupBy(m => m.GymId).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(m => m.User.Name).Order().ToList());
        return rows.Select(c => View(c, c.Gym.Name, c.Gym.Address) with
        {
            AskedBy = c.User.Name,
            Maintainers = admins.GetValueOrDefault(c.GymId, []),
            CanApprove = c.User is { SuspendedAt: null, DeletedAt: null },
        }).ToList();
    }

    /// <inheritdoc />
    public async Task<int> CountWaitingAsync(CancellationToken ct = default)
    {
        var (db, _) = await OpenAdminAsync(ct);
        await using var held = db;
        return await db.GymClaims.CountAsync(c => c.Status == GymRequestStatus.Pending, ct);
    }

    /// <inheritdoc />
    public async Task ApproveAsync(Guid claimId, GymClaimApproval how = GymClaimApproval.AddAdmin, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(how))
        {
            throw new UserFacingException("Say how the claim is approved.");
        }

        var (db, admin) = await OpenAdminAsync(ct);
        await using var held = db;
        var claim = await db.GymClaims.AsNoTracking().FirstOrDefaultAsync(c => c.Id == claimId && c.Status == GymRequestStatus.Pending, ct)
                    ?? throw new UserFacingException(NotWaitingMessage);
        if (!await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == claim.UserId && u.DeletedAt == null && u.SuspendedAt == null, ct))
        {
            throw new UserFacingException(AccountMessage);
        }

        // The decision first, on a row still waiting: of two admins at once, or an admin and a withdrawal, one wins.
        if (!await DecideAsync(db, claimId, GymRequestStatus.Approved, null, admin, ct))
        {
            throw new UserFacingException(NotWaitingMessage);
        }

        try
        {
            await GiveRoleAsync(db, claim, how, admin, ct);
        }
        catch
        {
            // Nothing was granted: the claim waits again for another try.
            await db.GymClaims.Where(c => c.Id == claimId).ExecuteUpdateAsync(
                s => s.SetProperty(c => c.Status, GymRequestStatus.Pending).SetProperty(c => c.DecidedAt, (DateTimeOffset?)null).SetProperty(c => c.DecidedByUserId, (Guid?)null),
                CancellationToken.None);
            throw;
        }

        logger.LogInformation("Gym claim {ClaimId} approved by {AdminId} as {How}: {UserId} on {GymId}", claimId, admin, how, claim.UserId, claim.GymId);
        await TellAskerAsync(claim.UserId, claim.GymId);
    }

    /// <inheritdoc />
    public async Task DeclineAsync(Guid claimId, string? reason, CancellationToken ct = default)
    {
        var answer = Text(reason, GymClaim.AnswerMaxLength, AnswerMessage);
        var (db, admin) = await OpenAdminAsync(ct);
        await using var held = db;
        if (!await DecideAsync(db, claimId, GymRequestStatus.Declined, answer, admin, ct))
        {
            throw new UserFacingException(NotWaitingMessage);
        }

        logger.LogInformation("Gym claim {ClaimId} declined by {AdminId}", claimId, admin);
        await TellAskerAsync(await db.GymClaims.Where(c => c.Id == claimId).Select(c => c.UserId).FirstAsync(ct), null);
    }

    private static async Task<bool> DecideAsync(BlocwerkDbContext db, Guid claimId, GymRequestStatus status, string? answer, Guid admin, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        return await db.GymClaims.Where(c => c.Id == claimId && c.Status == GymRequestStatus.Pending).ExecuteUpdateAsync(
            s => s.SetProperty(c => c.Status, status).SetProperty(c => c.Answer, answer).SetProperty(c => c.DecidedAt, now).SetProperty(c => c.DecidedByUserId, admin),
            ct) > 0;
    }

    private async Task GiveRoleAsync(BlocwerkDbContext db, GymClaim claim, GymClaimApproval how, Guid admin, CancellationToken ct)
    {
        if (how != GymClaimApproval.AddAdmin)
        {
            // The same act as the hand-over page; the other admins then follow, or go with it.
            await gyms.HandOverAsync(claim.GymId, claim.UserId, how == GymClaimApproval.HandOverAlone, ct);
            if (how == GymClaimApproval.HandOver)
            {
                await DemoteOthersAsync(db, claim, admin, ct);
            }

            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [claim.GymId], ct);
        db.ChangeTracker.Clear();
        if (await db.GymMembers.FirstOrDefaultAsync(m => m.GymId == claim.GymId && m.UserId == claim.UserId, ct) is { } member)
        {
            member.Role = GymRole.Admin;
        }
        else
        {
            db.GymMembers.Add(new GymMember { GymId = claim.GymId, UserId = claim.UserId, Role = GymRole.Admin });
        }

        await GymBarAccounts.LiftForRoleAsync(db, claim.GymId, claim.UserId, admin, ct);
        db.GymLog.Add(new GymLogEntry { GymId = claim.GymId, ActorId = admin, SubjectUserId = claim.UserId, Type = GymLogType.MemberSet, Details = "Admin by claim" });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static async Task DemoteOthersAsync(BlocwerkDbContext db, GymClaim claim, Guid admin, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var others = await db.GymMembers.IgnoreQueryFilters().Where(m => m.GymId == claim.GymId && m.UserId != claim.UserId && m.Role == GymRole.Admin).ToListAsync(ct);
        foreach (var member in others)
        {
            member.Role = GymRole.Moderator;
            db.GymLog.Add(new GymLogEntry { GymId = claim.GymId, ActorId = admin, SubjectUserId = member.UserId, Type = GymLogType.MemberSet, Details = "Moderator, the gym was handed over by claim" });
        }

        await db.SaveChangesAsync(ct);
    }

    private Task TellAskerAsync(Guid userId, Guid? gymId) => push?.NotifyGymClaimAnsweredAsync(userId, gymId) ?? Task.CompletedTask;

    private async Task<(BlocwerkDbContext Db, Guid AdminId)> OpenAdminAsync(CancellationToken ct)
    {
        var (db, user) = await OpenAsync(ct);
        try
        {
            await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, ct);
            return (db, user.Id);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
