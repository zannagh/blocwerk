// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.OAuth;
using Blocwerk.Authentication.Resources;
using Serilog;

namespace Blocwerk.Authentication.Controllers;

/// <summary>
/// Where every OAuth round trip of <see cref="AccountController"/> starts and where it is checked on the way back:
/// login, account link and step-up all go out through <see cref="BeginRoundTrip"/>, and <c>/account/callback</c>
/// completes one only through <see cref="TakeRoundTrip"/>.
/// </summary>
public partial class AccountController
{
    /// <summary>The raw nonce of the Apple round trip this request started, for its authorize URL.</summary>
    private const string AppleNonceItem = "Blocwerk.AppleRoundTripNonce";

    /// <summary>
    /// Starts a round trip to <paramref name="provider"/>: a fresh state, kept server-side for <c>/oauth-callback</c>
    /// (Apple's form POST for Apple) and sealed into this browser's <see cref="OAuthRoundTripCookie"/>, with a fresh
    /// raw nonce for Apple, whose identity token must answer it. Returns the state.
    /// </summary>
    private string BeginRoundTrip(string provider, bool persistent = false)
    {
        var state = Guid.NewGuid().ToString();
        _redirectUriProvider.AddRedirectUri(state, new RedirectSettings
        {
            Uri = $"{BaseUrl}/account/callback",
            Provider = provider,
        });
        var nonce = provider == Apple.AppleWebSettings.Provider ? Apple.AppleWebSignIn.NewRawNonce() : string.Empty;
        _roundTripCookie.Write(Response, state, provider, nonce, persistent);
        HttpContext.Items[AppleNonceItem] = nonce;
        return state;
    }

    /// <summary>
    /// The round trip <paramref name="state"/> belongs to, when THIS browser started it; otherwise null. Spends the
    /// cookie either way, so a round trip completes once.
    /// </summary>
    /// <remarks>
    /// The code arrives in the URL of a GET, and a URL can be carried into somebody else's browser. Without this check
    /// that browser completed the round trip: it signed in as the identity behind the code, or, with a link pending,
    /// attached that identity to its own account.
    /// </remarks>
    private OAuthRoundTrip? TakeRoundTrip(string? state)
    {
        var roundTrip = _roundTripCookie.Take(Request, Response, state);
        if (roundTrip is null)
        {
            Log.Warning("[Web Authentication] Callback refused: the round trip was not started in this browser.");
        }

        return roundTrip;
    }
}
