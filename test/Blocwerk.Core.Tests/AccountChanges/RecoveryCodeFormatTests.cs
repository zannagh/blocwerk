// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.SecondFactor;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>What a recovery code looks like, and what is read as one.</summary>
public sealed class RecoveryCodeFormatTests
{
    [Fact]
    public void ANewCode_HasFourGroups_AndNeverSixDigits()
    {
        for (var i = 0; i < 500; i++)
        {
            var code = RecoveryCodeFormat.New();

            Assert.Matches("^([A-HJKMNP-Z2-9]{4}-){3}[A-HJKMNP-Z2-9]{4}$", code);
            Assert.NotEqual(6, code.Count(char.IsAsciiDigit));
            Assert.Equal(code.Replace("-", string.Empty), RecoveryCodeFormat.Read(code));
        }
    }

    [Theory]
    [InlineData("k7qm-2xpa-bcde-fghj")]
    [InlineData(" K7QM 2XPA BCDE FGHJ ")]
    [InlineData("K7QM\u20132XPA\u2013BCDEFGHJ")]
    public void CaseSpacesAndDashes_DoNotMatter(string typed) => Assert.Equal("K7QM2XPABCDEFGHJ", RecoveryCodeFormat.Read(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123456")]
    [InlineData("K7QM-2XPA-BCDE-FGH")]
    [InlineData("K7QM-2XPA-BCDE-FGHJK")]
    [InlineData("K7QM-2XPA-BCDE-FGH0")]
    [InlineData("K7QM-2XPA-BCDE-FGHL")]
    public void AnythingElse_IsNone(string? typed) => Assert.Null(RecoveryCodeFormat.Read(typed));

    [Theory]
    [InlineData("123 456", "123456")]
    [InlineData("12345", null)]
    [InlineData("12345a", null)]
    [InlineData("\u0661\u0662\u0663\u0664\u0665\u0666", null)]
    public void AnAuthenticatorsCode_IsSixDigits(string typed, string? read) => Assert.Equal(read, RecoveryCodeFormat.ReadAuthenticator(typed));

    [Fact]
    public void TheHash_NamesTheAccount()
    {
        var code = RecoveryCodeFormat.Read(RecoveryCodeFormat.New())!;

        var hash = RecoveryCodeFormat.Hash(Guid.NewGuid(), code);

        Assert.Equal(64, hash.Length);
        Assert.NotEqual(hash, RecoveryCodeFormat.Hash(Guid.NewGuid(), code));
    }
}
