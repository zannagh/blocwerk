// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.HangboardSetKit;

namespace Blocwerk.Core.Tests;

/// <summary>The sets of an open hangboard page: one save at a time, and a failed one goes out again unchanged.</summary>
public sealed class HangboardSetsTests
{
    private static readonly TimeSpan Ten = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task StopStartStop_DuringASlowSave_KeepsBothSets()
    {
        using var h = await HarnessAsync();
        var open = new TaskCompletionSource();
        var calls = 0;
        var sets = Page(h, async (real, set) =>
        {
            calls++;
            await open.Task;
            return await real.AddHangboardSetAsync(set);
        });

        var first = sets.AddAsync(Ten, 20, 0, Noon);
        var second = sets.AddAsync(Ten, 20, 0, Noon.AddMinutes(1));
        Assert.Equal((1, 2, true), (calls, sets.Unsaved, sets.Saving));
        open.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal((0, 2, false), (sets.Unsaved, sets.Saved, sets.Saving));
        Assert.Equal((2, Ten * 2), Stored(Assert.Single(await RowsAsync(h))));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASetThatFailed_StaysAndGoesOutWithTheNext_AndCountsOnce(bool onlyTheAnswerWasLost)
    {
        using var h = await HarnessAsync();
        var fail = false;
        var sets = Page(h, async (real, set) =>
        {
            var saved = fail && !onlyTheAnswerWasLost ? null : await real.AddHangboardSetAsync(set);
            return fail ? throw new TimeoutException() : saved!;
        });

        await sets.AddAsync(Ten, 20, 0, Noon);
        fail = true;
        await sets.AddAsync(Ten, 20, 0, Noon.AddMinutes(1));
        Assert.Equal((1, 1, 2), (sets.Saved, sets.Unsaved, sets.Count));
        Assert.Equal(HangboardFinish.Failed, await sets.FinishAsync(20, 0));
        fail = false;
        await sets.AddAsync(Ten, 20, 0, Noon.AddMinutes(2));

        Assert.Equal((3, 0), (sets.Saved, sets.Unsaved));
        Assert.Equal((3, Ten * 3), Stored(Assert.Single(await RowsAsync(h))));
        Assert.Equal(HangboardFinish.Done, await sets.FinishAsync(15, 5));
        Assert.Equal(15, Assert.Single(await RowsAsync(h)).EdgeSizeMm);
    }

    [Fact]
    public async Task Discarding_TakesASetWhoseAnswerWasLostWithIt()
    {
        using var h = await HarnessAsync();
        var sets = Page(h, async (real, set) =>
        {
            await real.AddHangboardSetAsync(set);
            throw new TimeoutException();
        });
        await sets.AddAsync(Ten, 20, 0, Noon);
        Assert.Null(sets.Key);

        Assert.True(await sets.DiscardAsync());

        Assert.Equal(0, sets.Count);
        Assert.Empty(await RowsAsync(h));
    }

    [Fact]
    public async Task AfterAReload_TheEarlierSetsAreShownAsTheirSum()
    {
        using var h = await HarnessAsync();
        var before = Page(h);
        await before.AddAsync(Ten, 20, 0, Noon);
        await before.AddAsync(Ten, 20, 0, Noon.AddMinutes(1));

        var after = Page(h);
        after.GoOnWith((await Service(h).FindHangboardSessionToContinueAsync(before.Key!.Value, Noon.AddMinutes(2)))!);
        await after.AddAsync(TimeSpan.FromSeconds(7), 20, 0, Noon.AddMinutes(3));

        Assert.Equal((2, Ten * 2, 3), (after.EarlierSets, after.EarlierTime, after.Count));
        Assert.Equal([TimeSpan.FromSeconds(7)], after.Times);
        Assert.Equal(before.Key, after.Key);
    }

    [Fact]
    public async Task DeletedElsewhere_TheNextSetStartsAnew_AndFinishSaysItIsGone()
    {
        using var h = await HarnessAsync();
        var sets = Page(h);
        await sets.AddAsync(Ten, 20, 0, Noon);
        var old = sets.Key!.Value;
        await Service(h).DiscardHangboardSessionsAsync([old]);

        await sets.AddAsync(Ten, 20, 0, Noon.AddMinutes(1));
        Assert.Equal((true, 1, 0), (sets.StartedAnew, sets.Count, sets.EarlierSets));
        Assert.NotEqual(old, sets.Key);

        await Service(h).DiscardHangboardSessionsAsync([sets.Key!.Value]);
        Assert.Equal(HangboardFinish.Gone, await sets.FinishAsync(20, 0));
        Assert.Equal((0, null), (sets.Count, sets.Key));
    }

    [Fact]
    public async Task TwoSetsGoingOutTogether_StillSayThatTheyStartedANewSession()
    {
        using var h = await HarnessAsync();
        var fail = false;
        var sets = Page(h, (real, set) => fail ? throw new TimeoutException() : real.AddHangboardSetAsync(set));
        await sets.AddAsync(Ten, 20, 0, Noon);
        await Service(h).DiscardHangboardSessionsAsync([sets.Key!.Value]);
        fail = true;
        await sets.AddAsync(Ten, 20, 0, Noon.AddMinutes(1));
        fail = false;

        await sets.AddAsync(Ten, 20, 0, Noon.AddMinutes(2));
        Assert.Equal((true, 2), (sets.StartedAnew, sets.Saved));
        await sets.AddAsync(Ten, 20, 0, Noon.AddMinutes(3));
        Assert.Equal((false, 3), (sets.StartedAnew, sets.Saved));
    }

    private static (int Sets, TimeSpan Time) Stored(HangboardSession row) => (row.Sets, row.Duration);

    // The real service, with the test's own way for a set to get there.
    private static HangboardSets Page(WallTestHarness h, Func<ITrainingService, HangboardSet, Task<HangboardSession>>? add = null)
    {
        ITrainingService real = Service(h);
        if (add is null)
        {
            return new HangboardSets(real, NullLogger.Instance);
        }

        var service = Substitute.For<ITrainingService>();
        service.AddHangboardSetAsync(Arg.Any<HangboardSet>()).Returns(c => add(real, c.Arg<HangboardSet>()));
        service.SetHangboardLoadAsync(default, default, default)
            .ReturnsForAnyArgs(c => real.SetHangboardLoadAsync(c.ArgAt<Guid>(0), c.ArgAt<int>(1), c.ArgAt<double>(2)));
        service.DiscardHangboardSessionsAsync(default!)
            .ReturnsForAnyArgs(c => real.DiscardHangboardSessionsAsync(c.Arg<IReadOnlyCollection<Guid>>()));
        return new HangboardSets(service, NullLogger.Instance);
    }

    private static async Task<WallTestHarness> HarnessAsync()
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        return h;
    }
}
