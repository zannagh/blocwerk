// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The web Join box reads a pasted invite like the companion app does: an invite link of this site, the app's own
/// link, or a bare ASCII token; never a link to another host or a token with a look-alike letter.
/// </summary>
public sealed class InviteLinkTextTests
{
    private const string Token = "0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData(Token)]
    [InlineData("  " + Token + "\n")]
    [InlineData("https://blocwerk.app/join/" + Token)]
    [InlineData("https://BLOCWERK.app/join/" + Token + "/")]
    [InlineData("https://blocwerk.app/join/" + Token + "?utm=chat#top")]
    [InlineData("blocwerk-companion://join/" + Token)]
    public void AnInviteOfThisSite_GivesItsToken(string text)
    {
        Assert.Equal(Token, InviteLinkText.TokenOf(text, "blocwerk.app"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://evil.example/join/" + Token)]
    [InlineData("https://blocwerk.app.evil.example/join/" + Token)]
    [InlineData("https://blocwerk.app/walls/" + Token)]
    [InlineData("https://blocwerk.app/join/")]
    [InlineData("ftp://blocwerk.app/join/" + Token)]
    [InlineData("short")]
    [InlineData("0123456789abcdef0123456789abcdеf")] // a Cyrillic "е"
    [InlineData("token with spaces in it")]
    public void AnythingElse_GivesNone(string text)
    {
        Assert.Null(InviteLinkText.TokenOf(text, "blocwerk.app"));
    }
}
