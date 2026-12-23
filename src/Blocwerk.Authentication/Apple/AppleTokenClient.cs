// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.Apple;

/// <summary>Trades an Apple authorization code for its tokens at Apple's token endpoint, and withdraws a token again.</summary>
public sealed class AppleTokenClient(
    IHttpClientFactory httpClients,
    AppleWebSettings settings,
    AppleClientSecret clientSecret,
    ILogger<AppleTokenClient> logger)
{
    /// <summary>The named HTTP client the exchange uses.</summary>
    public const string HttpClientName = "apple-web";

    /// <summary>
    /// The tokens for <paramref name="code"/>, which Apple gave to <paramref name="clientId"/>, or null when Apple refuses the
    /// code or the provider has no key. <paramref name="redirectUri"/> must be the one the authorize request named; null for a
    /// code from the app, whose request names none.
    /// </summary>
    public async Task<AppleTokens?> ExchangeAsync(string code, string clientId, string? redirectUri, CancellationToken ct = default)
    {
        var secret = clientSecret.Get(clientId);
        if (secret is null)
        {
            return null;
        }

        var form = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["client_secret"] = secret,
            ["code"] = code,
            ["grant_type"] = "authorization_code",
        };
        if (redirectUri is not null)
        {
            form["redirect_uri"] = redirectUri;
        }

        using var content = new FormUrlEncodedContent(form);

        try
        {
            using var client = httpClients.CreateClient(HttpClientName);
            using var response = await client.PostAsync(settings.TokenUrl, content, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Apple token exchange refused with status {Status}", (int)response.StatusCode);
                return null;
            }

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return Text(json.RootElement, "id_token") is { } idToken
                ? new AppleTokens(idToken, Text(json.RootElement, "refresh_token"))
                : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            logger.LogWarning("Apple token exchange failed: {Reason}", ex.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// Withdraws <paramref name="refreshToken"/>, which Apple gave to <paramref name="clientId"/>. True once Apple has taken it
    /// back, also when it was invalid already; false when Apple refused, did not answer, or the provider has no key.
    /// </summary>
    public async Task<bool> RevokeAsync(string refreshToken, string clientId, CancellationToken ct = default)
    {
        var secret = clientSecret.Get(clientId);
        if (secret is null)
        {
            return false;
        }

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["client_secret"] = secret,
            ["token"] = refreshToken,
            ["token_type_hint"] = "refresh_token",
        });

        try
        {
            using var client = httpClients.CreateClient(HttpClientName);
            using var response = await client.PostAsync(settings.RevokeUrl, content, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Apple refused to withdraw a token with status {Status}", (int)response.StatusCode);
            }

            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning("Withdrawing an Apple token failed: {Reason}", ex.GetType().Name);
            return false;
        }
    }

    private static string? Text(JsonElement answer, string name) =>
        answer.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
