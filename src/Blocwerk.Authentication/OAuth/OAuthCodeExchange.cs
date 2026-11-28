// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Handlers;
using Blocwerk.Authentication.Providers;
using Blocwerk.Authentication.Resources;
using Blocwerk.Core.Configuration;

namespace Blocwerk.Authentication.OAuth;

/// <summary>
/// Trades an authorization code with the provider it came from, using this installation's client id and secret.
/// </summary>
/// <remarks>
/// The browser callback calls this in-process. It used to post the code, and the client secret with it, to
/// <c>/token</c> at a URL built from the request's host, which a forwarded host header could point anywhere.
/// The secret now only ever goes to the provider's own fixed token endpoint.
/// </remarks>
public sealed class OAuthCodeExchange(BlocwerkSettings settings, ISecurityTokenHandler tokens, CodeBasedAuthProvider codes)
{
    /// <summary>
    /// The identity behind <paramref name="code"/>, when <c>/oauth-callback</c> registered the code on the round trip
    /// of <paramref name="state"/>, for <paramref name="expectedProvider"/>, and that provider confirms it; otherwise
    /// null. Spends the code.
    /// </summary>
    /// <param name="code">The authorization code.</param>
    /// <param name="state">The state of the round trip completing now.</param>
    /// <param name="expectedProvider">The provider the round trip went to.</param>
    /// <param name="redirectUri">The redirect URI the authorize request named; the provider requires it again.</param>
    public async Task<OAuthIdentity?> RedeemAsync(string code, string state, string expectedProvider, string redirectUri)
    {
        if (!codes.TryTakeForState(code, state, out var provider)
            || !string.Equals(provider, expectedProvider, StringComparison.Ordinal))
        {
            return null;
        }

        var result = await VerifyAsync(provider, code, redirectUri, "authorization_code", string.Empty);
        if (!result.Success || string.IsNullOrEmpty(result.UserId) || string.IsNullOrEmpty(result.UserName))
        {
            return null;
        }

        return new OAuthIdentity(result.UserId, result.UserName, expectedProvider);
    }

    /// <summary>Verifies <paramref name="code"/> with <paramref name="provider"/>'s token endpoint.</summary>
    public Task<VerificationResult> VerifyAsync(
        string? provider,
        string code,
        string redirectUri,
        string grantType,
        string codeVerifier) => provider switch
    {
        "google" => tokens.VerifyGoogleAuthentication(
            settings, settings.GoogleOAuth.ClientId, settings.GoogleOAuth.ClientSecret, code, redirectUri, grantType, codeVerifier),
        "microsoft" => tokens.VerifyMicrosoftAuthentication(
            settings, settings.MicrosoftOAuth.ClientId, settings.MicrosoftOAuth.ClientSecret, code, redirectUri, grantType, codeVerifier),
        "github" => tokens.VerifyGitHubAuthentication(
            settings, settings.GitHubOAuth.ClientId, settings.GitHubOAuth.ClientSecret, code, grantType, codeVerifier),
        _ => Task.FromResult(new VerificationResult { Success = false, UserId = string.Empty, UserName = string.Empty }),
    };
}
