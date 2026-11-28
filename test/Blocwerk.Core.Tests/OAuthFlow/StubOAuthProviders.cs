// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Security.Claims;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Authentication.Resources;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using NSubstitute;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>
/// GitHub, Google and Microsoft in one: <see cref="Issue"/> is a person finishing the consent screen, and the code it
/// returns verifies only with the provider that issued it, once. The JWT is minted by the real handler.
/// </summary>
internal sealed class StubOAuthProviders : ISecurityTokenHandler
{
    private readonly ConcurrentDictionary<string, (string Provider, string Subject, string Name)> codes = new();
    private readonly JwtTokenHandler jwt = new(RefreshTokens());

    /// <summary>Each provider the client secret was presented to, in order.</summary>
    public List<string> SecretsSentTo { get; } = [];

    /// <summary>The code <paramref name="provider"/> hands back for <paramref name="subject"/>.</summary>
    public string Issue(string provider, string subject, string? name = null)
    {
        var code = $"{provider}-code-{Guid.NewGuid():N}";
        codes[code] = (provider, subject, name ?? $"{provider} {subject}");
        return code;
    }

    public Task<VerificationResult> VerifyMicrosoftAuthentication(
        BlocwerkSettings settings, string clientId, string clientSecret, string code, string redirectUri, string grantType = "", string codeVerifier = "") =>
        Task.FromResult(Verify("microsoft", code, clientSecret));

    public Task<VerificationResult> VerifyGoogleAuthentication(
        BlocwerkSettings settings, string clientId, string clientSecret, string code, string redirectUri, string grantType = "", string codeVerifier = "") =>
        Task.FromResult(Verify("google", code, clientSecret));

    public Task<VerificationResult> VerifyGitHubAuthentication(
        BlocwerkSettings settings, string clientId, string clientSecret, string code, string grantType = "", string codeVerifier = "") =>
        Task.FromResult(Verify("github", code, clientSecret));

    public Task<AccessTokenResult> GenerateJwtTokenAsync(string jwtSecret, string jwtIssuer, TimeSpan lifetime, ClaimsIdentity? claimsIdentity) =>
        jwt.GenerateJwtTokenAsync(jwtSecret, jwtIssuer, lifetime, claimsIdentity);

    private static IRefreshTokenHandler RefreshTokens()
    {
        var refresh = Substitute.For<IRefreshTokenHandler>();
        refresh.GenerateRefreshTokenAsync(default!, default!, default, default)
            .ReturnsForAnyArgs(new RefreshToken { Token = "refresh", UserId = "u", UserName = "u" });
        return refresh;
    }

    private VerificationResult Verify(string provider, string code, string clientSecret)
    {
        SecretsSentTo.Add(clientSecret == OAuthFlowTestHost.ClientSecret ? provider : $"{provider} without the secret");

        if (!codes.TryGetValue(code, out var issued) || issued.Provider != provider || !codes.TryRemove(code, out _))
        {
            return new VerificationResult { Success = false, UserId = string.Empty, UserName = string.Empty };
        }

        return new VerificationResult { Success = true, UserId = issued.Subject, UserName = issued.Name };
    }
}
