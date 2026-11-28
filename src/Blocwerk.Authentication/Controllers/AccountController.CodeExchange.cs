// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Serilog;

namespace Blocwerk.Authentication.Controllers;

/// <summary>The code exchange of <see cref="AccountController"/>: an OAuth code in, a verified provider identity out.</summary>
public partial class AccountController
{
    /// <summary>
    /// Trades the OAuth code with the provider it came from, in-process (see <see cref="OAuth.OAuthCodeExchange"/>),
    /// for the provider identity (subject id, name, provider). Returns null on any failure, and when the code was not
    /// registered on this round trip (<paramref name="state"/>) for <paramref name="expectedProvider"/>, the provider
    /// the round trip went to. Shared by the sign-in, link and step-up paths.
    /// </summary>
    private async Task<(string ProviderUserId, string Name, string Provider)?> ExchangeCodeForIdentityAsync(
        string code,
        string state,
        string expectedProvider)
    {
        // The redirect URI is only repeated to the provider, which requires the one the authorize request named.
        // Nothing is ever sent TO a URL built from the request.
        var identity = await _codeExchange.RedeemAsync(code, state, expectedProvider, $"{BaseUrl}/oauth-callback");
        if (identity is null)
        {
            Log.Warning("[Web Authentication] Code exchange failed for a round trip to {Provider}.", expectedProvider);
            return null;
        }

        return (identity.ProviderUserId, identity.Name, identity.Provider);
    }
}
