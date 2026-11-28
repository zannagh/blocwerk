// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics.CodeAnalysis;
using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.DeviceLinks;
using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Apple;

/// <summary>
/// Sign in with Apple for the browser, in the shape of the other OAuth providers: an authorize redirect, a callback,
/// and a verified Apple <c>sub</c> at the end.
/// </summary>
/// <remarks>
/// The round trip: <c>/account/external</c> starts it like any provider's, with a fresh raw nonce sealed into the
/// browser's round-trip cookie, and <see cref="AuthorizeParameters"/> sends Apple its hash. Apple posts the code back to
/// <see cref="AppleWebSettings.CallbackPath"/> cross-site, with no Lax cookie, so <see cref="AcceptCallback"/> only
/// parks the code under the server-issued state. <c>/account/callback</c> then takes it (<see cref="TryTakeTicket"/>)
/// only in the browser that holds the round-trip cookie for that state, trades it at Apple and verifies the identity
/// token against that cookie's nonce with the shared validator, for the web audiences only
/// (<c>AppleSignIn:WebAudiences</c>, the Services ID): a token issued to the iOS app, or for another round trip, is
/// refused here.
/// </remarks>
public sealed class AppleWebSignIn(
    AppleWebSettings settings,
    AppleClientSecret clientSecret,
    AppleCallbackStore callbacks,
    AppleTokenClient tokens,
    IAppleIdentityTokenValidator validator,
    AppleSignInSettings tokenSettings,
    AppleWebAccounts accounts,
    IAppleSignInService links,
    AppleWebTrust trust,
    AppleConfirmCookie confirmCookie)
{
    /// <summary>Gets a value indicating whether the four settings are present and the key loads.</summary>
    public bool IsEnabled => settings.IsConfigured && clientSecret.HasKey;

    /// <summary>Gets Apple's authorize endpoint.</summary>
    public string AuthorizeUrl => settings.AuthorizeUrl;

    /// <summary>Gets the Services ID, the web client id.</summary>
    public string ServicesId => settings.ServicesId;

    /// <summary>A fresh raw nonce for one round trip; the round-trip cookie keeps it, Apple only sees its hash.</summary>
    public static string NewRawNonce() => DeviceLinkPkce.CreateCode();

    /// <summary>
    /// The Apple-specific authorize parameters (besides client id, state and redirect URI) for a round trip whose
    /// cookie holds <paramref name="rawNonce"/>.
    /// </summary>
    public static IReadOnlyDictionary<string, string> AuthorizeParameters(string rawNonce) => new Dictionary<string, string>
    {
        ["response_type"] = "code",
        ["response_mode"] = "form_post",
        ["scope"] = "name",
        ["nonce"] = DeviceLinkPkce.Hash(rawNonce),
    };

    /// <summary>
    /// Accepts Apple's form POST for <paramref name="state"/>, which the caller checked is a state this server issued
    /// for Apple: true and the code parked. The POST is cross-site and carries no Lax cookie; the browser binding is
    /// checked when <c>/account/callback</c> takes the code.
    /// </summary>
    public bool AcceptCallback(string state, string? code, string? userField) =>
        !string.IsNullOrEmpty(code) && callbacks.Add(code, state, AppleUserName.Parse(userField));

    /// <summary>
    /// Takes the parked ticket of an Apple code, when Apple's callback parked it for <paramref name="state"/>; false for
    /// any other code.
    /// </summary>
    public bool TryTakeTicket(string? code, string? state, [NotNullWhen(true)] out AppleCallbackTicket? ticket)
    {
        if (!callbacks.TryTake(code, out var found) || !string.Equals(found.State, state, StringComparison.Ordinal))
        {
            ticket = null;
            return false;
        }

        ticket = found;
        return true;
    }

    /// <summary>
    /// The verified Apple <c>sub</c> for <paramref name="code"/>, when Apple's identity token answers
    /// <paramref name="rawNonce"/>, the nonce of this browser's round trip; otherwise null.
    /// </summary>
    public async Task<string?> VerifyAsync(string code, string rawNonce, string redirectUri, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(rawNonce))
        {
            return null;
        }

        var idToken = await tokens.ExchangeAsync(code, redirectUri, ct);
        if (idToken is null)
        {
            return null;
        }

        var identity = await validator.ValidateAsync(idToken, rawNonce, tokenSettings.WebAudiences, ct);
        return identity?.Subject;
    }

    /// <inheritdoc cref="AppleWebAccounts.FindOrCreateAsync"/>
    public Task<User?> FindOrCreateUserAsync(string subject, string? name, CancellationToken ct = default) =>
        accounts.FindOrCreateAsync(subject, name, ct);

    /// <inheritdoc cref="AppleWebAccounts.IsLinkedToAsync"/>
    public Task<bool> IsLinkedToAsync(Guid userId, string subject, CancellationToken ct = default) =>
        accounts.IsLinkedToAsync(userId, subject, ct);

    /// <summary>
    /// Links the verified <paramref name="subject"/> to <paramref name="userId"/> through the shared link model: it
    /// replaces an Apple ID linked before, and is refused when another account holds this one. Never merges.
    /// </summary>
    public Task<AppleLinkOutcome> LinkAsync(Guid userId, string subject, CancellationToken ct = default) =>
        links.LinkSubjectAsync(userId, subject, ct);

    /// <inheritdoc cref="AppleWebTrust.IsTrustedAsync"/>
    public Task<bool> IsTrustedOnWebAsync(Guid userId, string subject, CancellationToken ct = default) =>
        trust.IsTrustedAsync(userId, subject, ct);

    /// <summary>
    /// Parks a sign-in with an Apple ID linked in the app, which the next sign-in of the same account in this browser
    /// confirms (<see cref="ConfirmPendingAsync"/>).
    /// </summary>
    public void AskForConfirmation(HttpResponse response, Guid userId, string subject) =>
        confirmCookie.Write(response, userId, subject);

    /// <summary>
    /// Spends a pending confirmation and, when the sign-in that just succeeded is to its account, marks that account's
    /// Apple ID confirmed on the web. True when it did.
    /// </summary>
    public async Task<bool> ConfirmPendingAsync(
        HttpRequest request,
        HttpResponse response,
        Guid signedInUserId,
        CancellationToken ct = default)
    {
        var pending = confirmCookie.Take(request, response);
        return pending is { } p && p.UserId == signedInUserId && await trust.ConfirmAsync(p.UserId, p.Subject, ct);
    }
}
