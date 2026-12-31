// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Feed;

/// <summary>
/// Who may read the feed over HTTP (design §5.8), and as which <see cref="FeedViewer"/>: the same audiences the circuits
/// subscribe with (<c>CircuitFeedViewer</c>), so a catch-up page never carries a row the hub would not have delivered.
/// <list type="bullet">
/// <item><description>An API key never reads the feed (it is a device secret, and the feed spans every kind of the wall),
/// except a linked device key (the companion app), which reads exactly as its owner's cookie would, and only while the
/// key is live (checked on every grant, so an open stream's next access check ends it once the key is
/// revoked).</description></item>
/// <item><description>A kiosk tablet reads its own wall only, as <see cref="FeedViewer.Kiosk"/> with nobody picked and as
/// <see cref="FeedViewer.KioskActing"/> acting as a member (the bylines differ, the rows do not), so a member's own rows
/// never reach the shared tablet, and only while its key is live; it never reads
/// <c>/api/me</c>.</description></item>
/// <item><description>A signed-in user reads as their role (<see cref="FeedViewers.ForUserAsync"/>, read from the database).</description></item>
/// <item><description>Anyone else, a signed-in non-member included, needs the wall's current share token and reads as
/// <see cref="FeedViewer.Anonymous"/>. Membership wins over a token, as on the asset routes. On a public wall the token
/// opens no more than the wall itself does: its holder reads as <see cref="FeedViewer.Public"/>.</description></item>
/// </list>
/// </summary>
public static class FeedAccessGate
{
    /// <summary>
    /// The viewer for one wall's feed, or why there is none. Only the feed's own routes pass <paramref name="sections"/>: a
    /// gym section's feed is signals, and gives no right to the documents or share reads this gate also answers for.
    /// </summary>
    public static async Task<FeedAccess> ForWallAsync(
        BlocwerkDbContext db,
        Guid wallId,
        string? shareToken,
        FeedSession session,
        CancellationToken cancellationToken,
        PublicOnlyDbContextFactory? publicReads = null,
        bool sections = false)
    {
        var access = await DecideAsync(db, wallId, shareToken, session, cancellationToken, publicReads, sections);
        return access.Viewer is null && await PublicReadAsync(publicReads, access, wallId, session, cancellationToken)
            ? FeedAccess.Grant(FeedViewer.Public(), null)
            : access;
    }

    // A public wall is read by whoever has no other grant on it: nobody signed in, or a signed-in stranger. Not a kiosk
    // tablet (which reads its own wall only), not a device or API key, and never an account that is gone. The check runs on
    // a public-only context, so a wall that is private or missing is refused the same way. The viewer carries no user id.
    private static async Task<bool> PublicReadAsync(
        PublicOnlyDbContextFactory? publicReads, FeedAccess access, Guid wallId, FeedSession session, CancellationToken ct)
    {
        if (publicReads is null
            || access.Refusal is not (FeedAccessRefusal.Unauthenticated or FeedAccessRefusal.NoAccess)
            || session.Caller.IsApiKey || session.Caller.IsDeviceKey
            || await IsKioskAsync(session.Kiosk))
        {
            return false;
        }

        await using var publicDb = publicReads.CreateDbContext();
        return (await PublicWalls.GrantAsync(publicDb, wallId, ct)).Kind == WallReadGrantKind.Public;
    }

    private static async Task<FeedAccess> DecideAsync(
        BlocwerkDbContext db,
        Guid wallId,
        string? shareToken,
        FeedSession session,
        CancellationToken cancellationToken,
        PublicOnlyDbContextFactory? publicReads,
        bool sections)
    {
        if (session.Caller.IsRefusedKey || !await DeviceKeyMayReadAsync(session, cancellationToken))
        {
            return FeedAccess.Refuse(FeedAccessRefusal.NoAccess);
        }

        var kiosk = await IsKioskAsync(session.Kiosk);
        var (user, gone) = await ResolveAsync(session.CurrentUser, session.Caller);
        if (kiosk)
        {
            return await KioskMayReadAsync(session, wallId, cancellationToken)
                ? FeedAccess.Grant(user is null ? FeedViewer.Kiosk() : FeedViewer.KioskActing(), null)
                : FeedAccess.Refuse(FeedAccessRefusal.NoAccess);
        }

        if (gone)
        {
            return FeedAccess.Refuse(FeedAccessRefusal.AccountGone);
        }

        if (user is not null
            && (await FeedViewers.ForUserAsync(db, wallId, user.Id, cancellationToken)
                ?? (sections ? await FeedSectionReaders.ForUserAsync(db, wallId, user.Id, cancellationToken) : null)) is { } viewer)
        {
            return FeedAccess.Grant(viewer, user.Id);
        }

        var hasToken = !string.IsNullOrEmpty(shareToken);
        if (hasToken && (await WallReadGrants.ForShareTokenAsync(
                db.Walls.IgnoreQueryFilters().AsNoTracking(), wallId, shareToken, cancellationToken)).IsGranted)
        {
            // By the flag, so also while the wall is being updated: nobody else reads it then, and a link is no way round.
            return publicReads is { Closed: false } && await PublicWalls.IsFlaggedAsync(db, wallId)
                ? FeedAccess.Grant(FeedViewer.Public(), null)
                : FeedAccess.Grant(FeedViewer.Anonymous(), user?.Id);
        }

        if (user is null && hasToken)
        {
            return FeedAccess.RefuseAnonymous();
        }

        return FeedAccess.Refuse(user is null ? FeedAccessRefusal.Unauthenticated : FeedAccessRefusal.NoAccess);
    }

    /// <summary>
    /// The viewer for the caller's own rows across walls (<c>/api/me/changes</c>): a signed-in person only, never a kiosk
    /// tablet (per-user data is never stored on one, design §7.2).
    /// </summary>
    public static async Task<FeedAccess> ForSelfAsync(FeedSession session, CancellationToken cancellationToken = default)
    {
        if (session.Caller.IsRefusedKey
            || !await DeviceKeyMayReadAsync(session, cancellationToken)
            || await IsKioskAsync(session.Kiosk))
        {
            return FeedAccess.Refuse(FeedAccessRefusal.NoAccess);
        }

        var (user, gone) = await ResolveAsync(session.CurrentUser, session.Caller);
        if (gone)
        {
            return FeedAccess.Refuse(FeedAccessRefusal.AccountGone);
        }

        return user is null
            ? FeedAccess.Refuse(FeedAccessRefusal.Unauthenticated)
            : FeedAccess.Grant(FeedViewer.Member(user.Id), user.Id);
    }

    // The tablet's own wall, and its key still live: a revoked or re-bound kiosk key stops reading on its next request,
    // and an open stream on its next access check, instead of at cookie expiry. No validator means no grant.
    private static async Task<bool> KioskMayReadAsync(FeedSession session, Guid wallId, CancellationToken cancellationToken) =>
        KioskViewing.AllowsAnonymousViewOf(session.Kiosk, wallId)
        && session.Kiosk?.KioskApiKeyId is { } keyId && keyId != Guid.Empty
        && session.KioskKeys is { } keys
        && await keys.IsKeyValidAsync(keyId, wallId, cancellationToken);

    // Anyone but a device key passes; a device key only while it is live. No validator means no grant.
    private static async Task<bool> DeviceKeyMayReadAsync(FeedSession session, CancellationToken cancellationToken) =>
        !session.Caller.IsDeviceKey
        || (session.Caller.ApiKeyId is { } keyId
            && session.DeviceKeys is { } keys
            && await keys.IsLiveAsync(keyId, cancellationToken));

    private static async Task<bool> IsKioskAsync(IKioskContext? kiosk)
    {
        if (kiosk is null)
        {
            return false;
        }

        await kiosk.InitializeAsync(); // idempotent; IsKiosk is only meaningful once the session's kiosk state is primed
        return kiosk.IsKiosk;
    }

    // An authenticated principal whose claims resolve to nobody who may sign in (an erased tombstone, the Ghost row, an
    // account merged away) is "account gone", not "signed out": the device holds that account's data and must drop it.
    private static async Task<(User? User, bool Gone)> ResolveAsync(ICurrentUserService currentUser, FeedCaller caller)
    {
        try
        {
            return (await currentUser.GetCurrentUserAsync(), false);
        }
        catch (UnauthorizedAccessException)
        {
            return (null, caller.HasIdentity);
        }
    }
}
