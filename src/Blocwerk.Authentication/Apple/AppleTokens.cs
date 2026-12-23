// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Apple;

/// <summary>What Apple's token endpoint gave for a code.</summary>
/// <param name="IdToken">The identity token, not verified yet.</param>
/// <param name="RefreshToken">The refresh token, null when Apple sent none.</param>
public sealed record AppleTokens(string IdToken, string? RefreshToken)
{
    /// <summary>Never the tokens: a record would print them into whatever logs it.</summary>
    public override string ToString() => nameof(AppleTokens);
}
