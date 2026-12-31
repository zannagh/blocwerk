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
public sealed partial class GymRequestService
{
    /// <summary>The refusal of a missing or too long reason for declining.</summary>
    public const string AnswerMessage = "Give a reason (at most 500 characters). The person who asked reads it.";

    /// <summary>The refusal of approving a request of an account that can't run a gym.</summary>
    public const string AccountMessage = "The account that asked is suspended or gone, so it can't run a gym. You can decline the request.";

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymRequestView>> WaitingAsync(CancellationToken ct = default)
    {
        var (db, _) = await OpenAdminAsync(ct);
        await using var held = db;

        // Past the hidden-accounts filter: an app admin reads who asked.
        var rows = await db.GymRequests.IgnoreQueryFilters().AsNoTracking().Include(r => r.User)
            .Where(r => r.Status == GymRequestStatus.Pending).OrderBy(r => r.CreatedAt).ToListAsync(ct);
        return rows.Select(r => View(r) with { AskedBy = r.User.Name, CanApprove = r.User is { SuspendedAt: null, DeletedAt: null } }).ToList();
    }

    /// <inheritdoc />
    public async Task<int> CountWaitingAsync(CancellationToken ct = default)
    {
        var (db, _) = await OpenAdminAsync(ct);
        await using var held = db;
        return await db.GymRequests.CountAsync(r => r.Status == GymRequestStatus.Pending, ct);
    }

    /// <inheritdoc />
    public async Task<Guid> ApproveAsync(Guid requestId, string? name, string? address, CancellationToken ct = default)
    {
        var (gymName, gymAddress) = GymService.Validate(new GymDraft(name, GymKind.Gym, address, null, null, null));
        var (db, admin) = await OpenAdminAsync(ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var askedBy = await db.GymRequests.Where(r => r.Id == requestId).Select(r => (Guid?)r.UserId).FirstOrDefaultAsync(ct)
                      ?? throw new UserFacingException(NotWaitingMessage);
        if (!await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == askedBy && u.DeletedAt == null && u.SuspendedAt == null, ct))
        {
            throw new UserFacingException(AccountMessage);
        }

        var gym = new Gym
        {
            Name = gymName, Address = gymAddress, OwnerId = askedBy, LookedAtAt = DateTimeOffset.UtcNow, LookedAtById = admin,
        };
        db.Gyms.Add(gym);
        db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = askedBy, Role = GymRole.Admin });
        await db.SaveChangesAsync(ct);

        var now = DateTimeOffset.UtcNow;

        // The decision last, on a row still waiting: of two admins at once, or an admin and a withdrawal, one wins, and
        // the other's gym is rolled back with this transaction.
        var decided = await db.GymRequests.Where(r => r.Id == requestId && r.Status == GymRequestStatus.Pending).ExecuteUpdateAsync(
            s => s.SetProperty(r => r.Status, GymRequestStatus.Approved)
                .SetProperty(r => r.Name, gymName)
                .SetProperty(r => r.Address, gymAddress)
                .SetProperty(r => r.GymId, gym.Id)
                .SetProperty(r => r.DecidedAt, now)
                .SetProperty(r => r.DecidedByUserId, admin),
            ct);
        if (decided == 0)
        {
            throw new UserFacingException(NotWaitingMessage);
        }

        await transaction.CommitAsync(ct);
        logger.LogInformation("Gym request {RequestId} approved by {AdminId}: gym {GymId} of {UserId}", requestId, admin, gym.Id, askedBy);
        await TellAskerAsync(askedBy, gym.Id);
        return gym.Id;
    }

    /// <inheritdoc />
    public async Task DeclineAsync(Guid requestId, string? reason, CancellationToken ct = default)
    {
        var answer = Text(reason, GymRequest.AnswerMaxLength, AnswerMessage);
        var (db, admin) = await OpenAdminAsync(ct);
        await using var held = db;
        var now = DateTimeOffset.UtcNow;
        var decided = await db.GymRequests.Where(r => r.Id == requestId && r.Status == GymRequestStatus.Pending).ExecuteUpdateAsync(
            s => s.SetProperty(r => r.Status, GymRequestStatus.Declined)
                .SetProperty(r => r.Answer, answer)
                .SetProperty(r => r.DecidedAt, now)
                .SetProperty(r => r.DecidedByUserId, admin),
            ct);
        if (decided == 0)
        {
            throw new UserFacingException(NotWaitingMessage);
        }

        logger.LogInformation("Gym request {RequestId} declined by {AdminId}", requestId, admin);
        await TellAskerAsync(await db.GymRequests.Where(r => r.Id == requestId).Select(r => r.UserId).FirstAsync(ct), null);
    }

    private Task TellAskerAsync(Guid userId, Guid? gymId) => push?.NotifyGymRequestAnsweredAsync(userId, gymId) ?? Task.CompletedTask;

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
