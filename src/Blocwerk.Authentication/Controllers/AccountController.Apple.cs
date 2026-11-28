// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Apple;
using Blocwerk.Authentication.OAuth;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.AppleSignIn;
using Microsoft.AspNetCore.Mvc;
using Serilog;

namespace Blocwerk.Authentication.Controllers;

/// <summary>
/// The Sign in with Apple half of <c>/account/callback</c>. Same three branches as the other providers (step-up, link,
/// sign-in), with the identity resolved through the Apple link model: only the verified <c>sub</c> counts, never an
/// e-mail, and a link never merges two accounts.
/// </summary>
public partial class AccountController
{
    /// <summary>The Return URL Apple posts to on this host; it must be registered on the Services ID.</summary>
    private string AppleRedirectUri => $"{BaseUrl}{AppleWebSettings.CallbackPath}";

    /// <summary>The sign-in page, telling the owner how to confirm an Apple ID linked in the app.</summary>
    private const string AppleConfirmPath = "/oauth-select?apple=confirm";

    /// <summary>
    /// An Apple round trip this browser started (<paramref name="roundTrip"/>, already taken from its cookie): the code
    /// must be one Apple's form POST parked for this very state, and Apple's identity token must answer the nonce the
    /// cookie sealed.
    /// </summary>
    private async Task<IActionResult> HandleAppleCallbackAsync(string code, string state, OAuthRoundTrip roundTrip)
    {
        if (!_apple.TryTakeTicket(code, state, out var ticket))
        {
            Log.Warning("[Web Authentication] Apple callback refused: no code was parked for this round trip.");
            return Redirect("/account/login?error=auth_failed");
        }

        try
        {
            var subject = await _apple.VerifyAsync(code, roundTrip.Nonce, AppleRedirectUri, HttpContext.RequestAborted);
            if (TryReadReauthIntent(state, out var reauthUserId))
            {
                return await HandleAppleReauthAsync(subject, reauthUserId);
            }

            // Only a link started for Apple, in this very round trip: an abandoned "Link GitHub", or an abandoned
            // "Link Apple" from earlier, must not turn this sign-in into a link of whichever Apple ID comes back now.
            if (TryReadLinkIntent(state, out var linkUserId, out var linkProvider) && linkProvider == AppleWebSettings.Provider)
            {
                return await HandleAppleLinkAsync(subject, linkUserId, state);
            }

            return await SignInWithAppleAsync(subject, ticket.Name);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Error("[Web Authentication] Apple callback error: {Message}", ex.Message);
            return Redirect("/account/login?error=callback_failed");
        }
    }

    private async Task<IActionResult> SignInWithAppleAsync(string? subject, string? name)
    {
        if (subject is null)
        {
            return Redirect("/account/login?error=auth_failed");
        }

        var user = await _apple.FindOrCreateUserAsync(subject, name, HttpContext.RequestAborted);
        if (user is null)
        {
            return Redirect("/account/login?error=auth_failed");
        }

        // An Apple ID linked in the app opens a web session only once the owner confirmed it here with another
        // sign-in of the account; the next one in this browser does (ConfirmPendingAppleLinkAsync).
        if (!await _apple.IsTrustedOnWebAsync(user.Id, subject, HttpContext.RequestAborted))
        {
            Log.Information("[Web Authentication] Apple sign-in for user {UserId} waits for confirmation.", user.Id);
            _apple.AskForConfirmation(Response, user.Id, subject);
            return Redirect(AppleConfirmPath);
        }

        // The exact user id as the "uid" claim, as a password sign-in: the session resolves by id, never through the
        // UserIdentities lookup an Apple ID is not part of.
        await UserCookieSignIn.SignInAsync(HttpContext, user, isPersistent: false);
        TrackProviderUsageAndMaybeRemember(AppleWebSettings.Provider);

        var returnUrl = TempData["ReturnUrl"] as string ?? "/walls";
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/walls");
    }

    private async Task<IActionResult> HandleAppleLinkAsync(string? subject, Guid linkUserId, string state)
    {
        var (currentUser, refusal) = await CheckLinkSessionAsync(linkUserId, state);
        if (currentUser is null)
        {
            return refusal!;
        }

        if (subject is null)
        {
            return Redirect("/profile?link=error");
        }

        return await _apple.LinkAsync(currentUser.Id, subject, HttpContext.RequestAborted) switch
        {
            AppleLinkOutcome.Linked => Redirect("/profile?link=linked"),
            AppleLinkOutcome.LinkedElsewhere => Redirect("/profile?link=apple_elsewhere"),
            AppleLinkOutcome.AlreadyLinked => Redirect("/profile?link=apple_already"),
            _ => Redirect("/profile?link=error"),
        };
    }

    private async Task<IActionResult> HandleAppleReauthAsync(string? subject, Guid reauthUserId)
    {
        var (currentUser, refusal) = await CheckReauthSessionAsync(reauthUserId);
        if (currentUser is null)
        {
            return refusal!;
        }

        if (subject is null)
        {
            return Redirect($"{AccountReauthRoutes.DeleteAccountPath}?reauth_error=failed");
        }

        if (!await _apple.IsLinkedToAsync(currentUser.Id, subject, HttpContext.RequestAborted))
        {
            Log.Warning(
                "[Web Authentication] Step-up refused for user {UserId}: the Apple ID is not theirs.",
                currentUser.Id);
            return Redirect($"{AccountReauthRoutes.DeleteAccountPath}?reauth_error=not_yours");
        }

        // The same bar as the sign-in: an Apple ID linked in the app and not yet confirmed here proves nothing more
        // than the device key that linked it.
        if (!await _apple.IsTrustedOnWebAsync(currentUser.Id, subject, HttpContext.RequestAborted))
        {
            Log.Warning(
                "[Web Authentication] Step-up refused for user {UserId}: the Apple ID is not confirmed on the web.",
                currentUser.Id);
            return Redirect($"{AccountReauthRoutes.DeleteAccountPath}?reauth_error=apple_unconfirmed");
        }

        return ReauthTicketRedirect(currentUser.Id);
    }

    /// <summary>
    /// After a password, TOTP or provider sign-in to <paramref name="userId"/>: confirms the Apple ID a sign-in in this
    /// browser parked for that same account. Costs nothing when none is parked.
    /// </summary>
    private async Task ConfirmPendingAppleLinkAsync(Guid? userId)
    {
        if (!AppleConfirmCookie.IsPresent(Request))
        {
            return;
        }

        if (await _apple.ConfirmPendingAsync(Request, Response, userId ?? Guid.Empty, HttpContext.RequestAborted))
        {
            Log.Information("[Web Authentication] Apple ID of user {UserId} confirmed by a sign-in.", userId);
        }
    }

    /// <summary>As <see cref="ConfirmPendingAppleLinkAsync(Guid?)"/>, for the provider identity that just signed in.</summary>
    private async Task ConfirmPendingAppleLinkAsync(string provider, string providerUserId)
    {
        if (!AppleConfirmCookie.IsPresent(Request))
        {
            return;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync();
        var owner = await LegacyIdentityResolver.FindByProviderIdentityAsync(db, provider, providerUserId);
        await ConfirmPendingAppleLinkAsync(owner?.Id);
    }
}
