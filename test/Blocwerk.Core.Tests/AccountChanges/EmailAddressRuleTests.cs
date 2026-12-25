// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>Only a bare address is one, and its domain has one spelling.</summary>
public class EmailAddressRuleTests
{
    public static TheoryData<string> Refused => new()
    {
        "name <x@y.example>",
        "<x@y.example>",
        "x@y.example (note)",
        "x(note)@y.example",
        "\"x\"@y.example",
        "\"x y\"@y.example",
        "x @y.example",
        "x@y.example.",
        "x@[127.0.0.1]",
        "x@\uFF59.example",
        "x@y\u3002example",
        "x@xn--example-",
        "x@xn--y-.example",
        "x@xn--ab.example",
        "x@y\u00AD.example",
        "x@y\u200B.example",
        "x\u00AD@y.example",
        "x\u200B@y.example",
        "x@y.example,z@y.example",
        "x@y.example, z@y.example",
        "",
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void AnythingElse_IsRefused(string text) => Assert.False(EmailAddressRule.TryRead(text, out _));

    [Fact]
    public void AnAddressTooLongInItsAsciiForm_IsRefused()
    {
        var label = "\u00E4" + new string('a', 49);
        var domain = $"{label}.{label}.{label}";
        Assert.True(EmailAddressRule.TryRead($"x@{domain}", out _));

        var text = $"{new string('x', 100)}@{domain}";
        Assert.True(text.Length < 256);
        Assert.False(EmailAddressRule.TryRead(text, out _));
    }

    [Theory]
    [InlineData("x@y.example", "x@y.example")]
    [InlineData(" X@Y.example ", "x@y.example")]
    [InlineData("x+tag@y.example", "x+tag@y.example")]
    [InlineData("o'neil@y.example", "o'neil@y.example")]
    [InlineData("x@y", "x@y")]
    [InlineData("müller@exämple.example", "müller@xn--exmple-cua.example")]
    [InlineData("x@xn--exmple-cua.example", "x@xn--exmple-cua.example")]
    public void ABareAddress_IsTaken(string text, string expected)
    {
        Assert.True(EmailAddressRule.TryRead(text, out var address));
        Assert.Equal(expected, address);
    }
}
