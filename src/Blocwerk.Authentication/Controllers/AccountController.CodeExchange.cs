// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using Serilog;

namespace Blocwerk.Authentication.Controllers;

/// <summary>The code exchange of <see cref="AccountController"/>: an OAuth code in, a verified provider identity out.</summary>
public partial class AccountController
{
    /// <summary>
    /// Exchanges the OAuth code for the provider identity (subject id, name, provider) via the local
    /// /token endpoint, which re-derives the real provider from the code. Returns null on any failure,
    /// and when that provider is not <paramref name="expectedProvider"/>, the one the round trip went to.
    /// Shared by the normal login path and the account-link path.
    /// </summary>
    private async Task<(string ProviderUserId, string Name, string Provider)?> ExchangeCodeForIdentityAsync(
        string code,
        string expectedProvider)
    {
        // The OAuth state is already consumed upstream by /oauth-callback, so it is gone here. The
        // client_id/client_secret below are only placeholders: /token re-derives the real provider
        // from the code (via CodeBasedAuthProvider) and overrides these, so their value is moot.
        using FormUrlEncodedContent tokenRequest = new(
        [
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("client_id", _configuration.GitHubOAuth.ClientId),
            new KeyValuePair<string, string>("client_secret", _configuration.GitHubOAuth.ClientSecret),
            new KeyValuePair<string, string>("redirect_uri", $"{BaseUrl}/oauth-callback"),
        ]);

        using var httpClient = _httpClientFactory.CreateClient();
        HttpResponseMessage tokenResponse = await httpClient.PostAsync($"{BaseUrl}/token", tokenRequest);

        if (!tokenResponse.IsSuccessStatusCode)
        {
            Log.Error("[Web Authentication] Token exchange failed with status {StatusCode}", tokenResponse.StatusCode);
            return null;
        }

        var tokenJson = await tokenResponse.Content.ReadAsStringAsync();
        var tokenData = JsonSerializer.Deserialize<JsonElement>(tokenJson);

        if (!tokenData.TryGetProperty("access_token", out var accessTokenElement))
        {
            return null;
        }

        var accessToken = accessTokenElement.GetString();
        if (string.IsNullOrEmpty(accessToken))
        {
            return null;
        }

        var jsonToken = ValidateIssuedToken(accessToken);
        if (jsonToken is null)
        {
            Log.Warning("[Web Authentication] Code exchange refused: the token is not one this server signed.");
            return null;
        }

        var providerUserId = jsonToken.Claims.FirstOrDefault(x => x.Type == "nameid")?.Value ?? string.Empty;
        var name = jsonToken.Claims.FirstOrDefault(x => x.Type == "unique_name")?.Value ?? string.Empty;
        var provider = jsonToken.Claims.FirstOrDefault(x => x.Type == "provider")?.Value ?? string.Empty;

        if (string.IsNullOrEmpty(providerUserId))
        {
            return null;
        }

        if (!string.Equals(provider, expectedProvider, StringComparison.Ordinal))
        {
            Log.Warning(
                "[Web Authentication] Code exchange refused: the code is from {Provider}, the round trip went to {Expected}.",
                provider,
                expectedProvider);
            return null;
        }

        return (providerUserId, name, provider);
    }

    /// <summary>
    /// The token <c>/token</c> answered with, when this server signed it and it is still valid; otherwise null.
    /// </summary>
    /// <remarks>
    /// The exchange reaches <c>/token</c> over HTTP at the host the request named, so the answer is only trusted once
    /// its signature checks out against this installation's own key.
    /// </remarks>
    private JwtSecurityToken? ValidateIssuedToken(string accessToken)
    {
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var parameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration.JwtKey)),
            ValidateIssuer = true,
            ValidIssuer = _configuration.Server.JwtIssuer,
            ValidateAudience = false,
            ValidateLifetime = true,
        };

        try
        {
            handler.ValidateToken(accessToken, parameters, out var validated);
            return validated as JwtSecurityToken;
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            return null;
        }
    }
}
