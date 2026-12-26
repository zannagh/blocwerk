// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.Gyms.StyleKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Whose votes on styles count, how they are read, and what happens to them.</summary>
public sealed class SectionStyleCountTests
{
    [Fact]
    public async Task SuspendedDeletedHidden_AndWhoseLogIsGone_DoNotCount_TheSameForEveryReader()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var stays = await VoterAsync(h, w, "stays", BoulderStyle.Dynamic);
        var suspended = await VoterAsync(h, w, "suspended", BoulderStyle.Power);
        var deleted = await VoterAsync(h, w, "deleted", BoulderStyle.Power);
        var hidden = await VoterAsync(h, w, "hidden", BoulderStyle.Power);
        var unlogged = await VoterAsync(h, w, "unlogged", BoulderStyle.Power);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == suspended.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
            await db.Users.Where(u => u.Id == deleted.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTimeOffset.UtcNow));
            await db.Attempts.Where(a => a.UserId == unlogged.Id).ExecuteDeleteAsync();
        }

        h.DbContextFactory.HiddenAccountIds = [hidden.Id];

        Assert.Equal("Dynamic:1 | ", Voted((await ReadAsync(h, w, stays)).Boulder.Tags!));
        Assert.Equal("Dynamic:1 | ", Voted((await ReadAsync(h, w, w.Owner)).Boulder.Tags!));
    }

    [Fact]
    public async Task ListsAndTheMap_ReadTheVotesOfManyBouldersAtOnce_MostNamedFirst()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionKit.BoulderAsync(h, w);
        await VoterAsync(h, w, "one", BoulderStyle.Warmup | BoulderStyle.Power);
        await VoterAsync(h, w, "two", BoulderStyle.Power, BoulderHoldType.Jug);
        var reads = new StyleVoteReadCounter();
        h.DbContextFactory.Interceptors = [reads];
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Owner);

        var listed = (await service.ListAsync(w.SectionId))!.Boulders.Single(b => b.Id == w.BoulderId);
        Assert.Equal(1, reads.Count);
        var mapped = (await service.OnMapAsync(w.GymId)).Single(b => b.Id == w.BoulderId);

        Assert.Equal(2, reads.Count);
        Assert.Equal("Power:2 Warmup:1 | Jug:1", Voted(listed.Tags!));
        Assert.Equal("Power:2 Warmup:1 | Jug:1", Voted(mapped.Tags!));
    }

    [Fact]
    public void AFilter_PutsTheGymsFirst_ThenByVotes_ThenAsTheyCame()
    {
        static SectionBoulderTags Tags(BoulderStyle named, int votes) =>
            new(named, BoulderHoldType.None, votes == 0 ? [] : [new(BoulderStyle.Power, votes)], []);
        (string Name, SectionBoulderTags Tags)[] newestFirst =
        [
            ("none", Tags(BoulderStyle.Funky, 0)), ("one", Tags(BoulderStyle.None, 1)), ("two", Tags(BoulderStyle.None, 2)),
            ("gym", Tags(BoulderStyle.Power, 0)), ("older one", Tags(BoulderStyle.None, 1)),
        ];

        var sorted = SectionTagOrder.ByStyle(newestFirst, b => b.Tags, BoulderStyle.Power);

        Assert.Equal(["gym", "two", "one", "older one"], sorted.Select(b => b.Name));
        Assert.Empty(SectionTagOrder.ByHoldType(newestFirst, b => b.Tags, BoulderHoldType.Jug));
    }

    [Fact]
    public async Task AMerge_MakesOneRow_TheTargetsChoicesFirst()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var source = await VoterAsync(h, w, "source", BoulderStyle.Warmup | BoulderStyle.Power, BoulderHoldType.Jug);
        var target = await VoterAsync(h, w, "target", BoulderStyle.Funky | BoulderStyle.Power);

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal(
            (target.Id, BoulderStyle.Funky | BoulderStyle.Power | BoulderStyle.Warmup, BoulderHoldType.None),
            (row.UserId, row.Styles, row.HoldTypes));
    }

    [Fact]
    public async Task TakingDownWhatABarredPersonDid_TakesTheirVotes()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await VoterAsync(h, w, "climber", BoulderStyle.Power);
        var theirs = await SectionKit.BoulderAsync(h, w);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == theirs).ExecuteUpdateAsync(s => s.SetProperty(b => b.CreatedByUserId, climber.Id));
        }

        var bars = GymBarTests.BarsAs(h, w.Owner);
        await bars.BarAsync(w.GymId, ReportTargetKind.Boulder, theirs);

        await bars.TakeDownAsync(w.GymId, Assert.Single(await bars.ListAsync(w.GymId)).Id);

        Assert.Empty(await RowsAsync(h));
    }
}
