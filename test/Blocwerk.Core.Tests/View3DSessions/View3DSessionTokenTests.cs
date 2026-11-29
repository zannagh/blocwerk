// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.View3D;
using Microsoft.AspNetCore.DataProtection;

namespace Blocwerk.Core.Tests.View3DSessions;

/// <summary>The 3D view token: its claims round-trip; another key ring, an altered token or garbage read as nothing.</summary>
public sealed class View3DSessionTokenTests
{
    private static readonly View3DSessionClaims Claims = new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.FromUnixTimeSeconds(1_800_000_000));

    [Fact]
    public void TheClaims_RoundTrip_WithAndWithoutABoulder()
    {
        var tokens = new View3DSessionToken(new EphemeralDataProtectionProvider());

        Assert.Equal(Claims, tokens.Read(tokens.Issue(Claims)));
        Assert.Equal(Claims with { BoulderId = null }, tokens.Read(tokens.Issue(Claims with { BoulderId = null })));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public void Garbage_ReadsAsNothing(string? token)
    {
        Assert.Null(new View3DSessionToken(new EphemeralDataProtectionProvider()).Read(token));
    }

    [Fact]
    public void AnAlteredTokenOrAnotherKeyRing_ReadsAsNothing()
    {
        var tokens = new View3DSessionToken(new EphemeralDataProtectionProvider());
        var token = tokens.Issue(Claims);

        Assert.Null(tokens.Read(token[..^3] + "AAA"));
        Assert.Null(new View3DSessionToken(new EphemeralDataProtectionProvider()).Read(token));
    }
}
