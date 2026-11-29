// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Apple;
using Blocwerk.Authentication.Kiosk;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Serilog;

namespace Blocwerk.Authentication.Controllers;

/// <summary>
/// The owner's confirmation of an Apple ID linked in the app (<see cref="AppleWebConfirmation"/>): a sign-in with
/// another method that follows a parked web Sign in with Apple goes to the confirmation page, and the page's answer
/// lands here.
/// </summary>
public partial class AccountController
{
    /// <summary>
    /// The owner's answer on <see cref="AppleWebConfirmation.PagePath"/>: <c>confirm</c> lets the Apple ID sign in on
    /// the web from now on, <c>remove</c> unlinks it.
    /// </summary>
    [HttpPost("/account/apple-confirm")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AppleConfirm([FromForm] string? decision, [FromForm] string? returnUrl = null)
    {
        var target = !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/walls";
        if (decision is not ("confirm" or "remove")
            || KioskRestrictions.IsBlockedAccountLink(_kioskContext)
            || ApiKeySessionClaims.IsApiKeySession(User))
        {
            return LocalRedirect(target);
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

        var confirm = decision == "confirm";
        if (!await _apple.Confirmation.DecideAsync(Request, Response, currentUser.Id, confirm, HttpContext.RequestAborted))
        {
            return LocalRedirect(target);
        }

        Log.Information(
            "[Web Authentication] Apple ID of user {UserId} {Decision} by its owner on the web.",
            currentUser.Id,
            confirm ? "confirmed" : "removed");
        return confirm ? LocalRedirect(target) : Redirect("/profile?link=apple_removed");
    }

    /// <summary>
    /// After a password or TOTP sign-in to <paramref name="userId"/>: true when a web Sign in with Apple parked in this
    /// browser waits for this account's confirmation, which the browser then goes to. Costs nothing when none is parked.
    /// </summary>
    private bool AppleConfirmationDue(Guid? userId) =>
        AppleConfirmCookie.IsPresent(Request) && _apple.Confirmation.MarkSignedIn(Request, Response, userId);

    /// <summary>As <see cref="AppleConfirmationDue"/>, for the provider identity that just signed in.</summary>
    private async Task<bool> AppleConfirmationDueAsync(string provider, string providerUserId)
    {
        if (!AppleConfirmCookie.IsPresent(Request))
        {
            return false;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync();
        var owner = await LegacyIdentityResolver.FindByProviderIdentityAsync(db, provider, providerUserId);
        return AppleConfirmationDue(owner?.Id);
    }

    /// <summary>The confirmation page, coming back to <paramref name="returnUrl"/> afterwards.</summary>
    private static string AppleConfirmPage(string returnUrl) =>
        $"{AppleWebConfirmation.PagePath}?returnUrl={Uri.EscapeDataString(returnUrl)}";
}
