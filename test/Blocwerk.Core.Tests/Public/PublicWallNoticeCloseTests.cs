// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.Public;

public class PublicWallNoticeCloseTests
{
    private static readonly PublicWallNotice Notice = new(["Attic"], false, false, null, DateTimeOffset.UtcNow);

    [Fact]
    public void TheCardGoesAtTheFirstPress_AndASecondPressFindsNothingToClose()
    {
        var state = new PublicWallNoticeClose();
        state.Show(Notice);

        Assert.Same(Notice, state.Begin());
        Assert.Null(state.Shown);

        // The phone showed the card late and was pressed again, while the first close was under way and after it.
        Assert.Null(state.Begin());
        state.Succeeded();
        Assert.Null(state.Begin());
        Assert.Null(state.Shown);
    }

    [Fact]
    public void AFailedClose_BringsTheCardBackWithItsLine_AndMayBePressedAgain()
    {
        var state = new PublicWallNoticeClose();
        state.Show(Notice);
        state.Begin();

        state.Fail();

        Assert.Same(Notice, state.Shown);
        Assert.True(state.Failed);
        Assert.Same(Notice, state.Begin());
        Assert.False(state.Failed);
    }

    [Fact]
    public void AClose_ThatFailsAtOnce_GivesTheCardANewKey_SoTheHiddenElementIsNotKept()
    {
        var state = new PublicWallNoticeClose();
        state.Show(Notice);
        var first = state.Attempt;

        // A guard that throws before the first await: no render comes between the press and the failure.
        state.Begin();
        state.Fail();

        Assert.NotEqual(first, state.Attempt);
    }

    [Fact]
    public void WithoutANotice_NothingIsClosed()
    {
        Assert.Null(new PublicWallNoticeClose().Begin());
    }
}
