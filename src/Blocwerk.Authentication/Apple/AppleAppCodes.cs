// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.AppleSignIn;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.Apple;

/// <summary>
/// The authorization code the iPhone app may send beside its identity token: traded at Apple for the app's own refresh token,
/// which is kept to be withdrawn when the link ends (<see cref="AppleGrantWithdrawal"/>).
/// </summary>
/// <remarks>
/// Called only after the sign-in or the link went through, and never in its way: whatever goes wrong here ends in a log line
/// without the code or a token, and after <see cref="Patience"/> the answer goes out without a kept token.
/// </remarks>
public sealed class AppleAppCodes(
    AppleTokenClient tokens,
    IAppleIdentityTokenValidator validator,
    AppleGrantStore kept,
    ILogger<AppleAppCodes> logger)
{
    /// <summary>The longest code sent on to Apple.</summary>
    public const int MaxCodeLength = 2048;

    /// <summary>Gets how long the app's request waits for Apple at most.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Keeps the token for <paramref name="code"/> when Apple's answer names the same Apple ID as
    /// <paramref name="identityToken"/>, the token the request was let in with. Never throws.
    /// </summary>
    public async Task KeepAsync(string? identityToken, string? nonce, string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > MaxCodeLength)
        {
            return;
        }

        // Not the request's own cancellation: a phone that hangs up early has its key or link already, and Apple the code.
        using var patience = new CancellationTokenSource(Patience);
        try
        {
            await TradeAsync(identityToken, nonce, code, patience.Token);
        }
        catch (Exception ex)
        {
            logger.LogWarning("The app's Apple code was not traded: {Reason}", ex.GetType().Name);
        }
    }

    private async Task TradeAsync(string? identityToken, string? nonce, string code, CancellationToken ct)
    {
        if (await validator.ValidateAsync(identityToken, nonce, ct: ct) is not { } person
            || await tokens.ExchangeAsync(code, person.Audience, redirectUri: null, ct) is not { } given)
        {
            return;
        }

        var answered = await validator.ValidateAsync(given.IdToken, nonce, [person.Audience], ct);
        if (answered?.Subject != person.Subject)
        {
            logger.LogWarning("The app's Apple code was not of the Apple ID that signed in; its token is not kept");
            return;
        }

        await kept.KeepAsync(person.Subject, person.Audience, given.RefreshToken, ct);
    }
}
