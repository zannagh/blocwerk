// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// Pull, squeeze, product and the mark "Changed", changed while a save is under way (<see cref="EditorSaveMeanwhileTests"/>).
/// A mark that is saved forgets the first three on the wall, all but what was set in the same save.
/// </summary>
public sealed class EditorMarkMeanwhileTests : EditorCopyTests
{
    private static readonly Guid Hold = EditorWall.Pinch;      // it has a pull and a squeeze already
    private static readonly Guid First = EditorWall.Id(0xD1);
    private static readonly Guid Second = EditorWall.Id(0xD2);

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task WhatIsSetAgain_StaysAndIsSentNext(bool marked, bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        await SetAsync(page, 0.03, First);
        if (marked)
        {
            await page.MarkAsync(Hold);
        }

        await page.BeginAsync();
        await SetAsync(page, -0.03, Second);
        var there = Values(page.Shown(Hold));
        await page.EndAsync(readAgain);

        Assert.NotEqual(there, Values(page.Sent[0].Updated.Single()));
        Assert.Equal(there, Values(page.Shown(Hold)));
        Assert.Equal([Hold], page.Editor.EditLists.Updated);
        Assert.Empty(page.Editor.EditLists.Marked);
        var next = await page.SaveAsync();
        Assert.Equal(there, Values(Assert.Single(next.Updated)));
        Assert.Empty(next.MarkedChanged);
        Assert.False(page.Editor.HasUnsavedChanges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatWasSentWithTheMark_StaysWhenOnlyThePlaceChanges_AlsoAfterDiscard(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        await SetAsync(page, 0.03, First);
        await page.MarkAsync(Hold);
        var sent = Values(page.Shown(Hold));
        var place = page.Shown(Hold).X;
        await page.BeginAsync();
        await page.MoveAsync(Hold);
        await page.EndAsync(readAgain);
        Assert.Equal(sent, Values(page.Shown(Hold)));
        Assert.Equal(place + 0.02, page.Shown(Hold).X, 6);

        await page.InvokeAsync("DiscardChanges");

        Assert.Equal(sent, Values(page.Shown(Hold)));
        Assert.Equal(place, page.Shown(Hold).X, 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatTheMarkForgot_DoesNotComeBack(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        await page.MarkAsync(Hold);
        await page.BeginAsync();
        await page.MoveAsync(Hold);
        await page.EndAsync(readAgain);
        Assert.Equal((null, null, null), Values(page.Shown(Hold)));
        Assert.Equal((null, null, null), Values(Assert.Single((await page.SaveAsync()).Updated)));

        await page.MoveAsync(Hold);
        await page.InvokeAsync("DiscardChanges");

        Assert.Equal((null, null, null), Values(page.Shown(Hold)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyMarked_NothingIsLeftToBeSaved(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        await page.MarkAsync(Hold);
        await page.BeginAsync();
        await page.EndAsync(readAgain);

        Assert.False(page.Editor.HasUnsavedChanges);
        Assert.Equal((null, null, null), Values(page.Shown(Hold)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyMarked_AndAnotherHoldChanged_DiscardBringsNothingBack(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        await page.MarkAsync(Hold);
        await page.BeginAsync();
        await page.MoveAsync(EditorWall.Foot);
        await page.EndAsync(readAgain);
        Assert.Equal([EditorWall.Foot], page.Editor.EditLists.Updated);

        await page.InvokeAsync("DiscardChanges");

        Assert.Equal((null, null, null), Values(page.Shown(Hold)));
        Assert.Equal(0.3, page.Shown(EditorWall.Foot).X, 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMarkOfThatTime_IsSentNext_WithWhatWasSetThen(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        await page.MoveAsync(Hold);
        await page.BeginAsync();
        await page.InvokeAsync("SetSelectedProduct", page.Shown(Hold), First);
        await page.MarkAsync(Hold);
        await page.EndAsync(readAgain);

        Assert.Equal([Hold], page.Editor.EditLists.Marked);
        var next = await page.SaveAsync();
        Assert.Equal([Hold], next.MarkedChanged);
        Assert.Equal(First, next.AfterMark[Hold].Product.Or(null));
        Assert.False(next.AfterMark[Hold].Pull.HasValue);      // it belonged to the hold that was there before
        Assert.Equal((null, null, First), Values(page.Shown(Hold)));
        Assert.False(page.Editor.HasUnsavedChanges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyMarked_APullOrSqueezeTurnedInOneDirectionOnly_StaysWhole(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        var (pull, squeeze) = (page.Shown(Hold).GetPull()!, page.Shown(Hold).GetSqueeze()!);
        await page.MarkAsync(Hold);
        await page.BeginAsync();
        await page.InvokeAsync("WritePull", page.Shown(Hold), pull.Dx, pull.Dy + 0.01);
        await page.SqueezeAsync(Hold, squeeze.Dx + 0.01, squeeze.Dy);
        var there = Pairs(page.Shown(Hold));
        await page.EndAsync(readAgain);

        Assert.Equal(there, Pairs(page.Shown(Hold)));
        Assert.Equal(there, Pairs(Assert.Single((await page.SaveAsync()).Updated)));

        static (double?, double?, double?, double?) Pairs(Hold hold) => (hold.PullDx, hold.PullDy, hold.SqueezeDx, hold.SqueezeDy);
    }

    private static async Task SetAsync(SlowSave page, double pull, Guid product)
    {
        var hold = page.Shown(Hold);
        await page.InvokeAsync("WritePull", hold, pull, 0.0);
        await page.SqueezeAsync(Hold, pull);
        await page.InvokeAsync("SetSelectedProduct", hold, product);
    }

    private static (double? Pull, double? Squeeze, Guid? Product) Values(Hold hold) => (hold.PullDx, hold.SqueezeDx, hold.HoldProductId);
}
