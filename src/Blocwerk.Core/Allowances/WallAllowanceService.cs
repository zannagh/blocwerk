// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Allowances;

/// <inheritdoc cref="IWallAllowanceService"/>
/// <remarks>The side of the person who asks; the app admins' side is in <c>WallAllowanceService.Admin.cs</c>.</remarks>
public sealed partial class WallAllowanceService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    WallCreationOptions options,
    ILogger<WallAllowanceService> logger,
    IPushNotificationService? push = null,
    IKioskContext? kiosk = null) : IWallAllowanceService
{
    /// <summary>How many requests one account makes in 24 hours.</summary>
    public const int DailyLimit = 3;

    /// <summary>The refusal past <see cref="DailyLimit"/>.</summary>
    public const string DailyMessage = "You can ask at most 3 times a day.";

    /// <summary>The refusal of a missing or too long reason.</summary>
    public const string ReasonMessage = "Say in a sentence why you need another wall (at most 300 characters).";

    /// <summary>The refusal of asking while another home wall can be added anyway.</summary>
    public const string RoomMessage = "You can add a wall now, so there is no need to ask.";

    /// <summary>The refusal of a second request while one waits.</summary>
    public const string OpenMessage = "Your last request is still waiting for an answer.";

    /// <inheritdoc />
    public async Task<WallAllowance> MineAsync(CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        return await AllowanceAsync(db, user.Id, ct);
    }

    /// <inheritdoc />
    public async Task<WallRequestView> AskAsync(string? reason, CancellationToken ct = default)
    {
        var why = Text(reason, WallRequest.ReasonMaxLength, ReasonMessage);
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        TermsGuard.EnsureAccepted(user, kiosk);
        var request = new WallRequest { UserId = user.Id, Reason = why };
        await using (var transaction = await LimitLock.HoldPersonAsync(db, user.Id, ct))
        {
            await EnsureMayAskAsync(db, user.Id, ct);
            db.WallRequests.Add(request);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        logger.LogInformation("Wall request {RequestId} made by {UserId}", request.Id, user.Id);
        if (push is not null)
        {
            await push.NotifyWallRequestedAsync((await ContentReportService.AppAdminIdsAsync(db, CancellationToken.None)).Where(id => id != user.Id).ToList());
        }

        return View(request);
    }

    private static WallRequestView View(WallRequest r) => new(r.Id, r.Reason, r.Status, r.CreatedAt, r.Answer);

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

    // At the limit, nothing waiting, and not too often. Under the person's lock.
    private async Task EnsureMayAskAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        if ((await AllowanceAsync(db, userId, ct)).MayAdd)
        {
            throw new UserFacingException(RoomMessage);
        }

        if (await db.WallRequests.AnyAsync(r => r.UserId == userId && r.Status == WallRequestStatus.Pending, ct))
        {
            throw new UserFacingException(OpenMessage);
        }

        var since = DateTimeOffset.UtcNow.AddDays(-1);
        var recent = await db.WallRequests.Where(r => r.UserId == userId).Select(r => r.CreatedAt).ToListAsync(ct);
        if (recent.Count(at => at > since) >= DailyLimit)
        {
            throw new UserFacingException(DailyMessage);
        }
    }

    private async Task<WallAllowance> AllowanceAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        var unlimited = options.MaxOwnedPerUser <= 0 || await AppAdminGuard.IsAppAdminAsync(db, userId, ct);
        var asked = await db.WallRequests.AsNoTracking().Where(r => r.UserId == userId).ToListAsync(ct);
        var newest = asked.OrderByDescending(r => r.CreatedAt).FirstOrDefault();
        return new WallAllowance(
            await WallAllowanceRules.OwnedAsync(db, userId, ct),
            unlimited ? null : await WallAllowanceRules.AllowedAsync(db, userId, options.MaxOwnedPerUser, ct),
            newest is null ? null : View(newest));
    }

    // The caller and a context of theirs. Signed out, suspended, deleted, a visitor or on a tablet: refused before anything is read.
    private async Task<(BlocwerkDbContext Db, User User)> OpenAsync(CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Asking for a wall");
        if (KioskViewing.IsVisitor(kiosk))
        {
            throw new UnauthorizedAccessException("A visit can't ask for walls.");
        }

        var user = await currentUser.GetCurrentUserAsync();
        if (user.IsSuspended || user.DeletedAt is not null)
        {
            throw new UnauthorizedAccessException("This account can't ask for walls.");
        }

        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return (db, user);
    }
}
