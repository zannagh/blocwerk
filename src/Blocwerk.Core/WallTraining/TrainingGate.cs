// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// Who may use Wall Training, decided on every call: a person in their own browser session, or with their own linked
/// iPhone's device key (the app's Wall Training routes; every other key is refused at the route). A
/// tablet, a visitor link or a browser signed in with an API key never. New work also needs the account switched on
/// (or the instance not limited to named people and nobody having switched it off) and the current <see cref="TrainingNotice"/> read;
/// seeing, withdrawing and deleting one's own projects does not, so a switched-off user can still take their photos back.
/// </summary>
public sealed class TrainingGate(
    ICurrentUserService currentUser,
    IKioskContext? kioskContext = null,
    IApiKeySessionContext? apiKeySession = null,
    BlocwerkSettings? settings = null)
{
    public const string NotEnabledMessage = "Wall Training is not switched on for this account.";

    public const string NoticeUnreadMessage = "First read what your photos are used for: on the Blocwerk website, open Tools, then \"Improve the hold detector\".";

    /// <summary>Who this instance is open to: the administrator's choice, else what the configuration says.</summary>
    public async Task<TrainingAccessLevel> LevelAsync(BlocwerkDbContext db, CancellationToken ct) =>
        await db.TrainingInstanceSettings.Select(s => (TrainingAccessLevel?)s.Access).FirstOrDefaultAsync(ct)
            ?? settings?.Training.DefaultAccess ?? TrainingAccessLevel.Named;

    /// <summary>The signed-in person, for looking at and removing their own projects.</summary>
    public async Task<User> OwnerAsync(BlocwerkDbContext db)
    {
        EnsurePersonalSession(db);
        var user = await currentUser.GetCurrentUserAsync();
        if (user.IsDeleted)
        {
            throw new UnauthorizedAccessException("This account no longer exists.");
        }

        db.CurrentUserId = user.Id;
        return user;
    }

    /// <summary>The signed-in person, switched on: for anything that adds or changes work.</summary>
    public async Task<User> EnabledOwnerAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var user = await OwnerAsync(db);
        await EnsureEnabledAsync(db, user, ct);
        return user;
    }

    /// <summary>
    /// The second half of <see cref="EnabledOwnerAsync"/>, for a transaction: who is signed in may be read on a connection of
    /// its own, so <see cref="OwnerAsync"/> comes before it begins; that the account is switched on and read the notice is part of it.
    /// </summary>
    public async Task EnsureEnabledAsync(BlocwerkDbContext db, User user, CancellationToken ct)
    {
        if (!await IsEnabledAsync(db, user.Id, ct))
        {
            throw new UnauthorizedAccessException(NotEnabledMessage);
        }

        if (!await HasReadNoticeAsync(db, user.Id, ct))
        {
            throw new UnauthorizedAccessException(NoticeUnreadMessage);
        }
    }

    /// <summary>Whether Wall Training is on for the account, the notice aside: the administrator's answer, else the instance's.</summary>
    public async Task<bool> IsEnabledAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        await AnswerAsync(db, userId, ct) ?? await LevelAsync(db, ct) != TrainingAccessLevel.Named;

    /// <summary>On or off as an administrator said it for this account; null when none has.</summary>
    public static Task<bool?> AnswerAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        db.TrainingAccesses.Where(a => a.UserId == userId).Select(a => (bool?)(a.SwitchedOffAt == null)).FirstOrDefaultAsync(ct);

    public static Task<bool> HasReadNoticeAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        db.TrainingNoticeReads.AnyAsync(n => n.UserId == userId && n.TextVersion == TrainingNotice.Version, ct);

    /// <summary>An instance administrator in their own browser session.</summary>
    public async Task<User> AdminAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var user = await OwnerAsync(db);
        await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, ct);
        return user;
    }

    private void EnsurePersonalSession(BlocwerkDbContext db)
    {
        KioskGuard.EnsureNotKiosk(kioskContext, db, "Wall Training");
        ApiKeySessionGuard.EnsureNotApiKeySession(apiKeySession);
        if (KioskViewing.IsVisitor(kioskContext))
        {
            throw new UnauthorizedAccessException("A visitor link gives no access to Wall Training.");
        }
    }
}
