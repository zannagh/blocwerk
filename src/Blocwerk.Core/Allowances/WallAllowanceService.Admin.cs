// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Allowances;

/// <summary>The app admins' side: the queue and the decisions.</summary>
public sealed partial class WallAllowanceService
{
    /// <summary>The refusal of a missing or too long reason for declining.</summary>
    public const string AnswerMessage = "Give a reason (at most 500 characters). The person who asked reads it.";

    /// <summary>The answer for a request that is not there or no longer waiting.</summary>
    public const string NotWaitingMessage = "This request is no longer waiting for an answer.";

    /// <inheritdoc />
    public async Task<IReadOnlyList<WallRequestView>> WaitingAsync(CancellationToken ct = default)
    {
        var (db, _) = await OpenAdminAsync(ct);
        await using var held = db;

        // Past the hidden-accounts filter: an app admin reads who asked.
        var rows = await db.WallRequests.IgnoreQueryFilters().AsNoTracking().Include(r => r.User)
            .Where(r => r.Status == WallRequestStatus.Pending).ToListAsync(ct);
        var waiting = new List<WallRequestView>();
        foreach (var row in rows.OrderBy(r => r.CreatedAt))
        {
            waiting.Add(View(row) with { AskedBy = row.User.Name, HomeWalls = await WallAllowanceRules.OwnedAsync(db, row.UserId, ct) });
        }

        return waiting;
    }

    /// <inheritdoc />
    public async Task<int> CountWaitingAsync(CancellationToken ct = default)
    {
        var (db, _) = await OpenAdminAsync(ct);
        await using var held = db;
        return await db.WallRequests.CountAsync(r => r.Status == WallRequestStatus.Pending, ct);
    }

    /// <inheritdoc />
    public async Task ApproveAsync(Guid requestId, CancellationToken ct = default)
    {
        var (db, admin) = await OpenAdminAsync(ct);
        await using var held = db;
        var askedBy = await AskerAsync(db, requestId, ct);
        await using (var transaction = await LimitLock.HoldPersonAsync(db, askedBy, ct))
        {
            // One more than they may have now, and than they own: whoever has more than the limit gets a real one.
            var allowed = 1 + Math.Max(
                await WallAllowanceRules.OwnedAsync(db, askedBy, ct),
                await WallAllowanceRules.AllowedAsync(db, askedBy, options.MaxOwnedPerUser, ct));
            await DecideAsync(db, requestId, new WallRequest
            {
                Reason = string.Empty, Status = WallRequestStatus.Approved, DecidedByUserId = admin, AllowedWalls = allowed,
            }, ct);
            await transaction.CommitAsync(ct);
        }

        logger.LogInformation("Wall request {RequestId} approved by {AdminId}", requestId, admin);
        await TellAskerAsync(askedBy, approved: true);
    }

    /// <inheritdoc />
    public async Task DeclineAsync(Guid requestId, string? reason, CancellationToken ct = default)
    {
        var answer = Text(reason, WallRequest.AnswerMaxLength, AnswerMessage);
        var (db, admin) = await OpenAdminAsync(ct);
        await using var held = db;
        var askedBy = await AskerAsync(db, requestId, ct);
        await DecideAsync(db, requestId, new WallRequest
        {
            Reason = string.Empty, Status = WallRequestStatus.Declined, DecidedByUserId = admin, Answer = answer,
        }, ct);
        logger.LogInformation("Wall request {RequestId} declined by {AdminId}", requestId, admin);
        await TellAskerAsync(askedBy, approved: false);
    }

    private static async Task<Guid> AskerAsync(BlocwerkDbContext db, Guid requestId, CancellationToken ct) =>
        await db.WallRequests.IgnoreQueryFilters().Where(r => r.Id == requestId).Select(r => (Guid?)r.UserId).FirstOrDefaultAsync(ct)
        ?? throw new UserFacingException(NotWaitingMessage);

    // Only a row still waiting is decided: of two admins at once one wins.
    private static async Task DecideAsync(BlocwerkDbContext db, Guid requestId, WallRequest decision, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var decided = await db.WallRequests.IgnoreQueryFilters().Where(r => r.Id == requestId && r.Status == WallRequestStatus.Pending)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.Status, decision.Status)
                    .SetProperty(r => r.AllowedWalls, decision.AllowedWalls)
                    .SetProperty(r => r.Answer, decision.Answer)
                    .SetProperty(r => r.DecidedAt, now)
                    .SetProperty(r => r.DecidedByUserId, decision.DecidedByUserId),
                ct);
        if (decided == 0)
        {
            throw new UserFacingException(NotWaitingMessage);
        }
    }

    private Task TellAskerAsync(Guid userId, bool approved) => push?.NotifyWallRequestAnsweredAsync(userId, approved) ?? Task.CompletedTask;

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
