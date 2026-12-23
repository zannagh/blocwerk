// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Apple;

/// <summary>A verified Apple ID at the end of a web round trip.</summary>
/// <param name="Subject">Apple's user id, the verified <c>sub</c>.</param>
/// <param name="RefreshToken">The refresh token that came with it, null when Apple sent none.</param>
public sealed record AppleWebIdentity(string Subject, string? RefreshToken)
{
    /// <summary>Never the token: a record would print it into whatever logs it.</summary>
    public override string ToString() => nameof(AppleWebIdentity);
}
