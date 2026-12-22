using Blocwerk.Authentication.Kiosk;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace Blocwerk.Authentication.Controllers;

/// <summary>
/// Account linking / merge half of <see cref="AccountController"/>. A signed-in user attaches an
/// additional OAuth provider identity to their account; if that provider identity already belongs to a
/// second account, that account is merged into the one they are signed in as.
/// </summary>
public partial class AccountController
{
    /// <summary>
    /// Starts an account-link round-trip for the signed-in user. Stashes a signed, short-lived,
    /// single-use "link intent" (who + which provider + which round trip) in a cookie that rides
    /// alongside the normal OAuth flow, then redirects to the provider exactly as a login would —
    /// /account/callback reads the cookie and links instead of signing in.
    /// </summary>
    /// <remarks>
    /// A POST with an antiforgery token, like the step-up start: planting a link intent on a
    /// signed-in browser is not something a third-party page gets to do with a top-level navigation.
    /// </remarks>
    [HttpPost("/account/link")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Link([FromForm] string provider)
    {
        // A session signed in with an API key may not attach another login: that would turn a leaked
        // key into a permanent way into the account. Refused again on the callback below.
        if (Services.ApiKeySessionClaims.IsApiKeySession(User))
        {
            return Redirect("/profile?link=apikey");
        }

        if (GetProviderAuthConfig(provider) is null)
        {
            return Redirect("/profile?link=unavailable");
        }

        User currentUser;
        try
        {
            currentUser = await _currentUserService.GetCurrentUserAsync();
        }
        catch (UnauthorizedAccessException)
        {
            return Redirect("/account/login");
        }

        // The intent is bound to THIS round trip's state, as the step-up intent is: it can only ever
        // claim the callback it started, never one that arrives in the same browser from elsewhere.
        var state = BeginRoundTrip(provider);
        var expiresAt = DateTimeOffset.UtcNow.Add(LinkIntentTtl).ToUnixTimeSeconds();
        var payload = $"{currentUser.Id:N}|{provider}|{expiresAt}|{state}";
        Response.Cookies.Append(LinkIntentCookieName(state), _linkProtector.Protect(payload), LinkIntentCookieOptions());

        return RedirectToProviderOr(provider, state, "/profile?link=unavailable");
    }

    /// <summary>
    /// The old link URL. A GET changes nothing: it only goes to the profile page, where linking is a form.
    /// </summary>
    [HttpGet("/account/link")]
    [AllowAnonymous]
    public IActionResult LinkByGet() => Redirect("/profile");

    /// <summary>
    /// The account-link branch of /account/callback: resolves the returned provider identity and links
    /// it, reports it already linked, or merges the other account into the current one. Never signs in
    /// as the provider identity.
    /// </summary>
    private async Task<IActionResult> HandleLinkCallbackAsync(
        string code,
        string state,
        Guid linkUserId,
        string linkProvider,
        string roundTripProvider)
    {
        // A link started for one provider completes with that provider only.
        if (!string.Equals(linkProvider, roundTripProvider, StringComparison.Ordinal))
        {
            Response.Cookies.Delete(LinkIntentCookieName(state), LinkIntentCookieDeleteOptions());
            Log.Warning(
                "[Web Authentication] Account-link refused for user {UserId}: started for {LinkProvider}, returned from {Provider}.",
                linkUserId,
                linkProvider,
                roundTripProvider);
            return Redirect("/profile?link=error");
        }

        var (currentUser, refusal) = await CheckLinkSessionAsync(linkUserId, state);
        if (currentUser is null)
        {
            return refusal!;
        }

        var info = await ExchangeCodeForIdentityAsync(code, state, linkProvider);
        if (info is null)
        {
            return Redirect("/profile?link=error");
        }

        return await LinkProviderIdentityAsync(currentUser, info.Value.Provider, linkProvider, info.Value.ProviderUserId);
    }

    /// <summary>
    /// The checks every link callback makes before it looks at the returned identity: it spends the intent cookie,
    /// refuses a kiosk or API-key session, and requires the session to still be the account that started the link.
    /// Returns that account, or null and where to send the browser instead.
    /// </summary>
    private async Task<(User? User, IActionResult? Refusal)> CheckLinkSessionAsync(Guid linkUserId, string state)
    {
        // Single-use: drop the intent cookie up front so a replay can't re-trigger a link/merge.
        Response.Cookies.Delete(LinkIntentCookieName(state), LinkIntentCookieDeleteOptions());

        // A kiosk session may not attach a provider identity — a permanent takeover that would
        // outlive the 30 minutes by years. This refusal lives HERE rather than on the route, because
        // /account/callback also completes ordinary OAuth sign-in and a wall admin must still be able
        // to sign in at the tablet. Nothing has been linked at this point, and the intent cookie is
        // already gone, so the flow simply stops.
        if (KioskRestrictions.IsBlockedAccountLink(_kioskContext))
        {
            Log.Warning(
                "[Web Authentication] Account-link refused for user {UserId}: kiosk session.",
                linkUserId);
            return (null, KioskLinkRefused());
        }

        // Linking and merging from a session signed in with an API key: same refusal as Link.
        if (Services.ApiKeySessionClaims.IsApiKeySession(User))
        {
            Log.Warning("[Web Authentication] Account-link refused for user {UserId}: API key session.", linkUserId);
            return (null, Redirect("/profile?link=apikey"));
        }

        User currentUser;
        try
        {
            currentUser = await _currentUserService.GetCurrentUserAsync();
        }
        catch (UnauthorizedAccessException)
        {
            return (null, Redirect("/account/login?error=link_session_lost"));
        }

        // The user must still be signed in as the SAME account that started the link. A mismatch means
        // the session changed mid-round-trip — refuse rather than link to the wrong account.
        if (currentUser.Id != linkUserId)
        {
            Log.Warning(
                "[Web Authentication] Account-link aborted: stashed user {StashedUser} != current user {CurrentUser}.",
                linkUserId,
                currentUser.Id);
            return (null, Redirect("/profile?link=error"));
        }

        return (currentUser, null);
    }

    /// <summary>Links, reports, or merges one verified UserIdentities provider identity into the current account.</summary>
    private async Task<IActionResult> LinkProviderIdentityAsync(
        User currentUser,
        string returnedProvider,
        string linkProvider,
        string providerUserId)
    {
        // Trust the provider the code was redeemed with; fall back to the stashed provider if absent.
        var provider = string.IsNullOrEmpty(returnedProvider) ? linkProvider : returnedProvider;

        await using var db = await _dbContextFactory.CreateDbContextAsync();
        var existing = await db.UserIdentities
            .FirstOrDefaultAsync(i => i.Provider == provider && i.ProviderUserId == providerUserId);

        if (existing is not null)
        {
            if (existing.UserId == currentUser.Id)
            {
                return Redirect("/profile?link=already");
            }

            // The provider identity belongs to a SECOND account: absorb it into the current one.
            if (await TryMergeAsync(existing.UserId, currentUser.Id) is { } refusal)
            {
                return refusal;
            }

            _currentUserService.InvalidateCache();
            Log.Information(
                "[Web Authentication] Merged account {Source} into {Target} via {Provider} link.",
                existing.UserId,
                currentUser.Id,
                provider);
            return await AfterMergeAsync();
        }

        // No UserIdentity row yet. A pre-UserIdentities (legacy) account may still OWN this provider
        // subject, recorded only as the "__{sub}" suffix of its Identifier and therefore invisible to the
        // query above. Detect that duplicate via the SAME resolver login uses so a link can never
        // silently fork the user's history into a second account.
        var legacyOwner = await LegacyIdentityResolver.FindByLegacyIdentifierAsync(db, providerUserId);
        if (legacyOwner is not null && legacyOwner.Id != currentUser.Id)
        {
            // Absorb the legacy duplicate INTO the current (surviving) account, then record the identity
            // on the survivor. Merge direction always keeps the account the user is actively signed in as.
            if (await TryMergeAsync(legacyOwner.Id, currentUser.Id) is { } refusal)
            {
                return refusal;
            }

            _currentUserService.InvalidateCache();
            Log.Information(
                "[Web Authentication] Merged legacy account {Source} into {Target} while linking {Provider} (matched by subject).",
                legacyOwner.Id,
                currentUser.Id,
                provider);

            // The merge already moved the legacy account onto the survivor, so recording the identity is
            // the tail of a "merged" outcome regardless of whether a concurrent request beat us to the row.
            await UserIdentityLinker.EnsureLinkedAsync(db, currentUser.Id, provider, providerUserId);
            return await AfterMergeAsync();
        }

        // Either the provider subject is truly new, or the legacy owner IS the current user (back-fill
        // the missing identity row). Both simply record the identity on the current account. The pre-check
        // above already handled a row that existed at check time; EnsureLinkedAsync additionally closes the
        // window where a concurrent link inserts between that check and this write (unique-violation 23505),
        // resolving it to a clean outcome instead of a 500.
        var result = await UserIdentityLinker.EnsureLinkedAsync(db, currentUser.Id, provider, providerUserId);
        return result switch
        {
            IdentityLinkResult.LinkedToDifferentUser => Redirect("/profile?link=error"),
            IdentityLinkResult.AlreadyLinkedToUser => Redirect("/profile?link=already"),
            _ => Redirect("/profile?link=linked"),
        };
    }

    /// <summary>Joins the two accounts: null when it is done, otherwise where to send the browser.</summary>
    private async Task<IActionResult?> TryMergeAsync(Guid sourceUserId, Guid targetUserId)
    {
        try
        {
            await _mergeService.MergeUsersAsync(sourceUserId, targetUserId);
            return null;
        }
        catch (AccountMergeRefusedException ex)
        {
            Log.Warning("[Web Authentication] Merging account {Source} into {Target} was refused.", sourceUserId, targetUserId);
            return Redirect(ex.IsProtected ? "/profile?link=protected" : "/profile?link=error");
        }
    }

    /// <summary>
    /// Back to the profile, or to the signed-out page when the account that was joined had been signed out everywhere
    /// after this session began: the surviving account takes that over, and this session is over with it.
    /// </summary>
    private async Task<IActionResult> AfterMergeAsync()
    {
        var check = HttpContext.RequestServices.GetService<BrowserSessionCheck>();
        return check is null || await check.JudgeAsync(User) == BrowserSessionVerdict.Live
            ? Redirect("/profile?link=merged")
            : Redirect(_logoutTicket.LogoutPathFor(User));
    }

    /// <summary>
    /// Where a kiosk session lands after a refused link. /profile is off limits from a tablet, so it
    /// goes back to the wall with the same marker the kiosk middleware uses for a blocked page.
    /// </summary>
    private IActionResult KioskLinkRefused()
    {
        if (_kioskContext.KioskWallId is { } wallId && wallId != Guid.Empty)
        {
            return Redirect($"/walls/{wallId}?kiosk_blocked=1");
        }

        return Redirect("/walls?kiosk_blocked=1");
    }
}
