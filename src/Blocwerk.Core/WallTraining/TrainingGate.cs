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
public sealed partial class TrainingGate(
    ICurrentUserService currentUser,
    IKioskContext? kioskContext = null,
    IApiKeySessionContext? apiKeySession = null,
    BlocwerkSettings? settings = null,
    ITrainingVisitor? visitor = null)
{
    public const string NotEnabledMessage = "Wall Training is not switched on for this account.";

    public const string NoticeUnreadMessage = "First read what your photos are used for: on the Blocwerk website, open Tools, then \"Improve the hold detector\".";

    /// <summary>Who this instance is open to: the administrator's choice, else what the configuration says.</summary>
    public async Task<TrainingAccessLevel> LevelAsync(BlocwerkDbContext db, CancellationToken ct) =>
        await db.TrainingInstanceSettings.Select(s => (TrainingAccessLevel?)s.Access).FirstOrDefaultAsync(ct)
            ?? settings?.Training.DefaultAccess ?? TrainingAccessLevel.Named;

    /// <summary>The signed-in person, for what only an account can do (a wall's photos, administration).</summary>
    public async Task<User> UserAsync(BlocwerkDbContext db)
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

    /// <summary>The signed-in person, switched on: for anything only an account can add or change.</summary>
    public async Task<User> EnabledUserAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var user = await UserAsync(db);
        await EnsureEnabledAsync(db, user, ct);
        return user;
    }

    /// <summary>
    /// The second half of <see cref="EnabledUserAsync"/>, for a transaction: who is signed in may be read on a connection of
    /// its own, so <see cref="UserAsync"/> comes before it begins; that the account is switched on and read the notice is part of it.
    /// </summary>
    public Task EnsureEnabledAsync(BlocwerkDbContext db, User user, CancellationToken ct) =>
        EnsureEnabledAsync(db, TrainingOwner.ForUser(user.Id), ct);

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
        var user = await UserAsync(db);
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
