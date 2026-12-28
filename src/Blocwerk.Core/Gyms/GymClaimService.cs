// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc cref="IGymClaimService"/>
/// <remarks>The side of the person who claims; the app admins' side is in <c>GymClaimService.Admin.cs</c>.</remarks>
public sealed partial class GymClaimService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IGymHandOverService handOvers,
    ILogger<GymClaimService> logger,
    IPushNotificationService? push = null,
    IKioskContext? kiosk = null) : IGymClaimService
{
    /// <summary>How many claims one account makes in 24 hours, those taken back included.</summary>
    public const int DailyLimit = 3;

    /// <summary>The refusal past <see cref="DailyLimit"/>.</summary>
    public const string LimitMessage = "You can claim at most 3 gyms a day.";

    /// <summary>The refusal of a missing or too long reason.</summary>
    public const string ReasonMessage = "Say why you should maintain the gym (at most 1000 characters).";

    /// <summary>The refusal of a gym that is not there or not shown.</summary>
    public const string GymMessage = "Gym not found.";

    /// <summary>The refusal of a claim by somebody who maintains the gym already.</summary>
    public const string AlreadyMessage = "You maintain this gym already.";

    /// <summary>The refusal of a second claim on the same gym while one waits.</summary>
    public const string WaitingMessage = "You have a claim on this gym that is waiting for an answer.";

    /// <summary>The answer for a claim that is not there, not the caller's, or no longer waiting.</summary>
    public const string NotWaitingMessage = "This claim is no longer waiting for an answer.";

    // One at a time per account, so that quick taps cannot pass the daily limit together.
    private static readonly KeyedAsyncLocks<Guid> Asking = new();

    /// <inheritdoc />
    public async Task<GymClaimView> ClaimAsync(GymClaimDraft draft, CancellationToken ct = default)
    {
        var reason = Text(draft.Reason, GymClaim.ReasonMaxLength, ReasonMessage);
        if (!Enum.IsDefined(draft.Relation))
        {
            throw new UserFacingException("Say what you have to do with the gym.");
        }

        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        TermsGuard.EnsureAccepted(user, kiosk);

        // A hidden gym answers as a missing one.
        var gym = await db.Gyms.AsNoTracking().Where(g => g.Id == draft.GymId && !g.IsHidden).Select(g => new { g.Name, g.Address }).FirstOrDefaultAsync(ct)
                  ?? throw new UserFacingException(GymMessage);
        if (await db.GymMembers.AnyAsync(m => m.GymId == draft.GymId && m.UserId == user.Id && m.Role == GymRole.Admin, ct))
        {
            throw new UserFacingException(AlreadyMessage);
        }

        var claim = new GymClaim { GymId = draft.GymId, UserId = user.Id, Relation = draft.Relation, Reason = reason };
        await Asking.RunAsync(
            user.Id,
            async () =>
            {
                var since = DateTimeOffset.UtcNow.AddDays(-1);
                if (await db.GymClaims.AnyAsync(c => c.UserId == user.Id && c.GymId == draft.GymId && c.Status == GymRequestStatus.Pending, ct))
                {
                    throw new UserFacingException(WaitingMessage);
                }

                if (await db.GymClaims.CountAsync(c => c.UserId == user.Id && c.CreatedAt > since, ct) >= DailyLimit)
                {
                    throw new UserFacingException(LimitMessage);
                }

                db.GymClaims.Add(claim);
                return await db.SaveChangesAsync(ct);
            },
            ct);
        logger.LogInformation("Gym claim {ClaimId} on {GymId} made by {UserId}", claim.Id, claim.GymId, user.Id);
        if (push is not null)
        {
            await push.NotifyGymClaimedAsync((await ContentReportService.AppAdminIdsAsync(db, ct)).Where(id => id != user.Id).ToList());
        }

        return View(claim, gym.Name, gym.Address);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymClaimView>> MineAsync(CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        var rows = await db.GymClaims.AsNoTracking().Include(c => c.Gym).Where(c => c.UserId == user.Id).OrderByDescending(c => c.CreatedAt).ToListAsync(ct);
        return rows.Select(c => View(c, c.Gym.Name, c.Gym.Address)).ToList();
    }

    /// <inheritdoc />
    public async Task WithdrawAsync(Guid claimId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        var taken = await db.GymClaims
            .Where(c => c.Id == claimId && c.UserId == user.Id && c.Status == GymRequestStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, GymRequestStatus.Withdrawn), ct);
        if (taken == 0)
        {
            throw new UserFacingException(NotWaitingMessage);
        }
    }

    private static GymClaimView View(GymClaim c, string gymName, string gymAddress) =>
        new(c.Id, c.GymId, gymName, gymAddress, c.Relation, c.Reason, c.Status, c.CreatedAt, c.Answer);

    private static string Text(string? text, int longest, string refusal)
    {
        var clean = text?.Trim();
        if (string.IsNullOrEmpty(clean) || clean.Length > longest)
        {
            throw new UserFacingException(refusal);
        }

        ProhibitedWordList.EnsureAllowed(clean);
        return clean;
    }

    // The caller and a context of theirs. Signed out, suspended, deleted or on a tablet: refused before anything is read.
    private async Task<(BlocwerkDbContext Db, User User)> OpenAsync(CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Claiming a gym");
        var user = await currentUser.GetCurrentUserAsync();
        if (user.IsSuspended || user.DeletedAt is not null)
        {
            throw new UnauthorizedAccessException("This account can't claim gyms.");
        }

        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return (db, user);
    }
}
