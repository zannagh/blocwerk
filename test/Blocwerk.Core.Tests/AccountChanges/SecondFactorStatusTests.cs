// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>What an owner is told about their two-factor, and for how long.</summary>
public sealed class SecondFactorStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(true, 0, true)]
    [InlineData(true, 3, true)]
    [InlineData(true, 4, false)]
    [InlineData(false, 0, false)]
    public void NewCodes_AreDueFromThreeOn_OnlyWithTwoFactor(bool on, int left, bool due) =>
        Assert.Equal(due, new SecondFactorStatus(on, left, null, null).NeedsCodes);

    [Theory]
    [InlineData(0, true)]
    [InlineData(29, true)]
    [InlineData(30, false)]
    public void AnEvent_IsShownForThirtyDays(int days, bool shown) =>
        Assert.Equal(shown, new SecondFactorStatus(true, 10, SecondFactorEvent.NewCodes, Now.AddDays(-days)).ShowsEvent(Now));

    [Fact]
    public void EveryEvent_HasItsSentence_AndNothingShowsWithoutOne()
    {
        Assert.All(Enum.GetValues<SecondFactorEvent>(), e => Assert.NotNull(new SecondFactorStatus(true, 10, e, Now).Happened));
        Assert.False(new SecondFactorStatus(true, 10, null, null).ShowsEvent(Now));
    }

    /// <summary>Whoever switched it on holds the authenticator, so "make new codes" would lead nowhere.</summary>
    [Fact]
    public void AStrangersAuthenticator_IsAnsweredWithTheContactAddress()
    {
        Assert.Contains("write to info@blocwerk.app, so we can switch it off", new SecondFactorStatus(true, 10, SecondFactorEvent.SwitchedOn, Now).Advice, StringComparison.Ordinal);
        Assert.Contains("codes don't work, write to info@blocwerk.app", new SecondFactorStatus(true, 10, SecondFactorEvent.NewCodes, Now).Advice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheStatus_IsReadFromTheAccount_AndGoneWithIt()
    {
        using var h = new WallTestHarness();
        var account = await TwoFactorAccount.AddAsync(h);
        await account.AddCodesAsync(keep: 7);
        await using var db = h.CreateContext();
        await SecondFactorRows.NoteAsync(db, account.User.Id, SecondFactorEvent.NewCodes, Now);

        Assert.Equal(new SecondFactorStatus(true, 7, SecondFactorEvent.NewCodes, Now), await SecondFactorStatus.ReadAsync(db, account.User.Id));

        await account.ChangeAsync(u => u.DeletedAt = Now);
        Assert.Null(await SecondFactorStatus.ReadAsync(db, account.User.Id));
    }
}
