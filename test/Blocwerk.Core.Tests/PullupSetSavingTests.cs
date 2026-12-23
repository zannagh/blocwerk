// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.HangboardSetKit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Pull-up sets are saved like hangs (<see cref="HangboardSetSavingTests"/>). What differs: two sets of the same
/// repetitions are common, so equal numbers alone do not say that a set is in already.
/// </summary>
public sealed class PullupSetSavingTests
{
    [Fact]
    public async Task SetsOfOneSession_AddUpInOneRow_AndTheLastWeightHolds()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var first = await Service(h).AddPullupSetAsync(Pull(key, 8, Noon));
        await Service(h).AddPullupSetAsync(Pull(key, 8, Noon.AddMinutes(5), first) with { AdditionalWeightKg = 5 });

        var row = Assert.Single(await PullupsAsync(h));
        Assert.Equal((2, 16, 5d), (row.Sets, row.Repetitions, row.AdditionalWeightKg));
        Assert.Equal(Noon.AddMinutes(5), Assert.Single(await ActivitiesAsync(h)).LastEventAt);
    }

    [Fact]
    public async Task AnotherTabsEqualSet_IsNotTakenForThisOne_AndOneSentAgainCountsOnce()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var before = await Service(h).AddPullupSetAsync(Pull(key, 5, Noon));
        await Service(h).AddPullupSetAsync(Pull(key, 5, Noon.AddMinutes(1), before));
        var both = await Service(h).AddPullupSetAsync(Pull(key, 5, Noon.AddMinutes(2), before));
        Assert.Equal((3, 15), (both.Sets, both.Repetitions));

        var next = Pull(key, 5, Noon.AddMinutes(3), both);
        await Service(h).AddPullupSetAsync(next);
        await Service(h).AddPullupSetAsync(next with { SentBefore = true });

        Assert.Equal(4, Assert.Single(await PullupsAsync(h)).Sets);
    }

    [Fact]
    public async Task AFirstSetSentAgain_CountsOnce_AlsoWhenItHadToStartAnew()
    {
        using var h = await HarnessAsync();
        var first = Pull(Guid.NewGuid(), 5, Noon);
        var saved = await Service(h).AddPullupSetAsync(first);
        await Service(h).AddPullupSetAsync(first with { SentBefore = true });
        var later = Pull(first.Key, 5, Noon.AddHours(5), saved);
        await Service(h).AddPullupSetAsync(later);
        await Service(h).AddPullupSetAsync(later with { SentBefore = true });

        Assert.Equal([(first.Key, 1), (later.FreshKey, 1)], (await PullupsAsync(h)).Select(r => (r.ClientRequestId!.Value, r.Sets)));
    }

    [Fact]
    public async Task ThePageSaysWhenItSendsASetAgain()
    {
        using var h = await HarnessAsync();
        var (real, lost, flags) = (Service(h), true, new List<bool>());
        var service = Substitute.For<ITrainingService>();
        service.AddPullupSetAsync(Arg.Any<PullupSet>()).Returns(async c =>
        {
            flags.Add(c.Arg<PullupSet>().SentBefore);
            var saved = await real.AddPullupSetAsync(c.Arg<PullupSet>());
            return lost ? throw new TimeoutException() : saved;
        });
        var page = new PullupSets(service, NullLogger.Instance);

        await page.AddAsync(5, 0, Noon);
        lost = false;
        await page.AddAsync(5, 0, Noon.AddMinutes(1));

        Assert.Equal([false, true, false], flags);
        Assert.Equal((2, 10L), (page.Saved, page.Total));
        Assert.Equal((2, 10), (Assert.Single(await PullupsAsync(h)).Sets, Assert.Single(await PullupsAsync(h)).Repetitions));
    }

    [Fact]
    public async Task OnlyTheOwner_ContinuesAndDiscards_AndNoEmptyActivityStays()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        await Service(h).AddPullupSetAsync(Pull(key, 5, Noon));
        var other = await h.AddMemberAsync("member@test", WallRole.Member);

        h.ActingUser = other;
        Assert.Null(await Service(h).FindPullupSessionToContinueAsync(key, Noon));
        Assert.False(await Service(h).SetPullupLoadAsync(key, 50));
        await Service(h).DiscardPullupSessionsAsync([key]);
        h.ActingUser = h.Owner;
        Assert.NotNull(await Service(h).FindPullupSessionToContinueAsync(key, Noon));
        await Service(h).DiscardPullupSessionsAsync([key]);

        Assert.Empty(await PullupsAsync(h));
        Assert.Empty(await ActivitiesAsync(h));
    }

    /// <summary>A hang and pull-ups may carry the same key: each kind has its own rows.</summary>
    [Fact]
    public async Task DiscardingPullups_LeavesAHangWithTheSameKey()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        await Service(h).AddHangboardSetAsync(Set(key, 10, Noon));
        await Service(h).AddPullupSetAsync(Pull(key, 5, Noon));

        await Service(h).DiscardPullupSessionsAsync([key]);

        Assert.Single(await RowsAsync(h));
        Assert.Single(await ActivitiesAsync(h));
    }

    private static async Task<WallTestHarness> HarnessAsync()
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        return h;
    }
}
