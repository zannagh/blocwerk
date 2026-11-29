// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Apple;

/// <summary>
/// The owner's confirmation of an Apple ID linked in the app, before it counts on the web.
/// </summary>
/// <remarks>
/// Three steps, each in the same browser: a web Sign in with Apple with such a link opens no session and parks itself
/// (<see cref="Ask"/>); the next password, TOTP or provider sign-in to that same account marks it signed in
/// (<see cref="MarkSignedIn"/>) and goes to the confirmation page; there the owner, seeing the device and time of the
/// link, confirms it or removes it (<see cref="DecideAsync"/>). Nothing is confirmed without that explicit answer.
/// </remarks>
public sealed class AppleWebConfirmation(AppleWebTrust trust, AppleConfirmCookie cookie)
{
    /// <summary>The page that asks the owner.</summary>
    public const string PagePath = "/account/apple-confirm";

    /// <inheritdoc cref="AppleWebTrust.IsTrustedAsync"/>
    public Task<bool> IsTrustedAsync(Guid userId, string subject, CancellationToken ct = default) =>
        trust.IsTrustedAsync(userId, subject, ct);

    /// <summary>Parks a web Sign in with Apple whose link waits for confirmation.</summary>
    public void Ask(HttpResponse response, Guid userId, string subject) =>
        cookie.Write(response, new AppleConfirmPending(userId, subject, SignedIn: false));

    /// <summary>
    /// After a sign-in to <paramref name="signedInUserId"/> with another method: true, and the parked Apple sign-in
    /// marked signed in, when it is for that account; the browser then goes to <see cref="PagePath"/>. A parked sign-in
    /// for another account is dropped.
    /// </summary>
    public bool MarkSignedIn(HttpRequest request, HttpResponse response, Guid? signedInUserId)
    {
        var pending = cookie.Take(request, response);
        if (pending is null || pending.UserId != signedInUserId)
        {
            return false;
        }

        cookie.Write(response, pending with { SignedIn = true });
        return true;
    }

    /// <summary>
    /// The link the page asks about: the parked one, when a sign-in to <paramref name="userId"/> followed it and the link
    /// still waits for confirmation; otherwise null.
    /// </summary>
    public async Task<AppleLink?> PendingAsync(HttpRequest request, Guid userId, CancellationToken ct = default)
    {
        var pending = cookie.Peek(request);
        return pending is { SignedIn: true } && pending.UserId == userId
            ? await trust.FindUnconfirmedAsync(userId, pending.Subject, ct)
            : null;
    }

    /// <summary>
    /// The owner's answer for <paramref name="userId"/>: confirms the parked link, or removes it. Spends the parked
    /// sign-in either way. False when there was nothing to decide for this account.
    /// </summary>
    public async Task<bool> DecideAsync(
        HttpRequest request,
        HttpResponse response,
        Guid userId,
        bool confirm,
        CancellationToken ct = default)
    {
        var pending = cookie.Take(request, response);
        if (pending is not { SignedIn: true } || pending.UserId != userId
            || await trust.FindUnconfirmedAsync(userId, pending.Subject, ct) is null)
        {
            return false;
        }

        return confirm
            ? await trust.ConfirmAsync(userId, pending.Subject, ct)
            : await trust.RemoveUnconfirmedAsync(userId, pending.Subject, ct);
    }
}
