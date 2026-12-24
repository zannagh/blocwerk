// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using static Blocwerk.Core.Tests.HangboardSetKit;

namespace Blocwerk.Core.Tests;

/// <summary>A session saved as it stands after every set: sends may come twice, late and after it was thrown away.</summary>
public sealed class TrainingTotalsTests
{
    [Fact]
    public async Task EverySet_WritesOverTheOneRow_AndMovesItsActivityOn()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        await Service(h).SaveHangboardTotalsAsync(Hang(key, 1, 1, 10));
        await Service(h).SaveHangboardTotalsAsync(Hang(key, 2, 2, 22.5, weight: 5, last: Noon.AddMinutes(20)));

        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal((2, TimeSpan.FromSeconds(22.5), 5d, Noon), (row.Sets, row.Duration, row.AdditionalWeightKg, row.Timestamp));
        var activity = Assert.Single(await ActivitiesAsync(h));
        Assert.Equal((row.ActivityId, Noon, Noon.AddMinutes(20)), (activity.Id, activity.StartedAt, activity.LastEventAt));
    }

    /// <summary>The older one has fewer sets, or as many and the weight from before it was corrected.</summary>
    [Theory]
    [InlineData(1, 10)]
    [InlineData(3, 30)]
    public async Task AnOlderSendThatArrivesLate_ChangesNothing(int sets, double amount)
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        await Service(h).SaveHangboardTotalsAsync(Hang(key, 4, 3, 30, weight: 12.5));
        await Service(h).SavePullupTotalsAsync(Pulls(key, 4, 3, 30, weight: 12.5));

        var hang = await Service(h).SaveHangboardTotalsAsync(Hang(key, 3, sets, amount, weight: 40));
        var pull = await Service(h).SavePullupTotalsAsync(Pulls(key, 3, sets, (int)amount, weight: 40));

        Assert.Equal((3, 12.5), (hang!.Sets, hang.AdditionalWeightKg));
        Assert.Equal((3, 30, 12.5), (pull!.Sets, pull.Repetitions, pull.AdditionalWeightKg));
        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal((3, TimeSpan.FromSeconds(30), 12.5), (row.Sets, row.Duration, row.AdditionalWeightKg));
        Assert.Equal(12.5, Assert.Single(await PullupsAsync(h)).AdditionalWeightKg);
    }

    [Fact]
    public async Task ASendAfterItWasThrownAway_BringsNothingBack()
    {
        using var h = await HarnessAsync();
        var (saved, neverSaved) = (Guid.NewGuid(), Guid.NewGuid());
        await Service(h).SaveHangboardTotalsAsync(Hang(saved, 1, 1, 10));
        await Service(h).ThrowAwayHangboardAsync(saved);
        await Service(h).ThrowAwayHangboardAsync(saved);
        await Service(h).ThrowAwayPullupsAsync(neverSaved);

        Assert.Null(await Service(h).SaveHangboardTotalsAsync(Hang(saved, 2, 2, 20)));
        Assert.Null(await Service(h).SavePullupTotalsAsync(Pulls(neverSaved, 1, 1, 5)));
        Assert.Empty(await RowsAsync(h));
        Assert.Empty(await PullupsAsync(h));
        Assert.Empty(await ActivitiesAsync(h));
    }

    [Fact]
    public async Task SomebodyElsesKey_NeitherChangesNorShowsTheirSession()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var theirs = await Service(h).SaveHangboardTotalsAsync(Hang(key, 5, 4, 40, weight: 10));
        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);

        var mine = await Service(h).SaveHangboardTotalsAsync(Hang(key, 1, 1, 7));
        Assert.NotEqual(theirs!.Id, mine!.Id);
        Assert.Equal((1, TimeSpan.FromSeconds(7), h.ActingUser.Id), (mine.Sets, mine.Duration, mine.UserId));
        await Service(h).ThrowAwayHangboardAsync(key);

        var left = Assert.Single(await RowsAsync(h));
        Assert.Equal((theirs.Id, 4, 10d), (left.Id, left.Sets, left.AdditionalWeightKg));
        h.ActingUser = h.Owner;
        Assert.Equal(5, (await Service(h).SaveHangboardTotalsAsync(Hang(key, 6, 5, 50)))!.Sets);
    }

    /// <summary>An app from before posted the whole session, and only the answer was lost.</summary>
    [Fact]
    public async Task ASessionPostedWhole_IsGoneOnWithUnderItsKey()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        await Service(h).SavePullupSessionAsync(12, 0, 2, clientRequestId: key);
        await Service(h).SavePullupTotalsAsync(Pulls(key, 1, 3, 17));

        var row = Assert.Single(await PullupsAsync(h));
        Assert.Equal((3, 17), (row.Sets, row.Repetitions));
    }

    /// <summary>The key alone says which session it is; the activity keeps its end, since it never spans a night.</summary>
    [Fact]
    public async Task ASetAfterALongBreak_StaysInItsSession()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        await Service(h).SaveHangboardTotalsAsync(Hang(key, 1, 1, 10));
        await Service(h).SaveHangboardTotalsAsync(Hang(key, 2, 2, 20, last: Noon.AddHours(6)));

        Assert.Equal(2, Assert.Single(await RowsAsync(h)).Sets);
        Assert.Equal(Noon, Assert.Single(await ActivitiesAsync(h)).LastEventAt);
    }

    [Fact]
    public async Task ATimeStillToCome_CountsAsNow()
    {
        using var h = await HarnessAsync();
        var ahead = DateTimeOffset.UtcNow.AddHours(3);
        var saved = await Service(h).SaveHangboardTotalsAsync(Hang(Guid.NewGuid(), 1, 1, 10, last: ahead) with { StartedAt = ahead });
        Assert.True(saved!.Timestamp <= DateTimeOffset.UtcNow);
    }

    private static HangboardTotals Hang(Guid key, int revision, int sets, double seconds, double weight = 0, DateTimeOffset? last = null) => new()
    {
        Key = key,
        Revision = revision,
        Sets = sets,
        EdgeSizeMm = 20,
        AdditionalWeightKg = weight,
        Duration = TimeSpan.FromSeconds(seconds),
        StartedAt = Noon,
        LastSetAt = last ?? Noon,
    };

    private static PullupTotals Pulls(Guid key, int revision, int sets, int repetitions, double weight = 0) => new()
    {
        Key = key,
        Revision = revision,
        Sets = sets,
        Repetitions = repetitions,
        AdditionalWeightKg = weight,
        StartedAt = Noon,
        LastSetAt = Noon,
    };

    private static async Task<WallTestHarness> HarnessAsync()
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        return h;
    }
}
