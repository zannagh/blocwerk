// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using static Blocwerk.Core.Tests.HangboardSetKit;
using static Blocwerk.Core.Tests.TrainingDeletionScenario;

namespace Blocwerk.Core.Tests;

/// <summary>A session deleted on the website while a phone still counts sets for it: the next set does not bring it back.</summary>
public sealed class TrainingDeletedElsewhereTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task TheNextSet_BringsNothingBack(bool hangboard, bool wholeActivity)
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var saved = await SendAsync(h, hangboard, key, 1);

        await DeleteAsync(h, hangboard, wholeActivity, saved!.Value);

        await AssertStaysDeletedAsync(h, hangboard, key);
    }

    /// <summary>The app discards what was already deleted elsewhere.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscardedAfterThat_ItIsStillGone(bool wholeActivity)
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var saved = await SendAsync(h, true, key, 1);
        await DeleteAsync(h, true, wholeActivity, saved!.Value);

        await ThrowAwayAsync(h, true, key);

        await AssertStaysDeletedAsync(h, true, key);
    }

    /// <summary>Discard writes its mark first; a deletion in between finds it there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASessionThatIsMarkedAlready_IsStillDeleted(bool wholeActivity)
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var saved = await SendAsync(h, false, key, 1);
        await using (var db = h.CreateContext())
        {
            db.DeviceWriteReceipts.Add(new DeviceWriteReceipt
            {
                UserId = h.Owner.Id, ClientRequestId = key, Kind = "training-thrown-away", SubjectId = key,
            });
            await db.SaveChangesAsync();
        }

        await DeleteAsync(h, false, wholeActivity, saved!.Value);

        await AssertStaysDeletedAsync(h, false, key);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASessionWithoutAKey_IsDeletedAsBefore(bool wholeActivity)
    {
        using var h = await HarnessAsync();
        await Service(h).SaveHangboardSessionAsync(20, 0, TimeSpan.FromSeconds(10), 1);
        var row = Assert.Single(await RowsAsync(h));

        await DeleteAsync(h, true, wholeActivity, (row.Id, row.ActivityId!.Value));

        Assert.Empty(await RowsAsync(h));
        await using var db = h.CreateContext();
        Assert.Empty(db.DeviceWriteReceipts);
    }

    /// <summary>The website keeps sets by a key as well; it goes on under another one.</summary>
    [Fact]
    public async Task ASetOnTheWebsiteAfterIt_StartsANewSession()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var first = await Service(h).AddHangboardSetAsync(Set(key, 10, Noon));
        await DeleteAsync(h, true, false, (first.Id, first.ActivityId!.Value));

        await Service(h).AddHangboardSetAsync(Set(key, 7, Noon.AddMinutes(5), first));

        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal((1, TimeSpan.FromSeconds(7)), (row.Sets, row.Duration));
        Assert.NotEqual(key, row.ClientRequestId);
    }

    private static async Task<WallTestHarness> HarnessAsync()
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        return h;
    }
}
