// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The answer "nothing" for gyms: stored apart from the one for public walls, and what comes back with a made-up name.</summary>
public sealed class ShownInGymsTests
{
    [Fact]
    public async Task Nothing_TakesTheCommentAway_AndTheMadeUpNameBringsItBack()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, reader) = (await GymSectionNamesTests.PersonAsync(h, "Anna Berg"), await GymSectionNamesTests.PersonAsync(h, "reader"));
        await new ClimberKit(h, anna).Comments.AddCommentAsync(w.BoulderId, "Nice one");

        await AnswerAsync(h, anna, ShownAs.Nothing);
        Assert.Empty((await new ClimberKit(h, reader).Comments.GetCommentsAsync(w.BoulderId)).Items);
        Assert.Single((await new ClimberKit(h, anna).Comments.GetCommentsAsync(w.BoulderId)).Items);

        await AnswerAsync(h, anna, ShownAs.MadeUp);
        Assert.NotEqual("Anna Berg", Assert.Single((await new ClimberKit(h, reader).Comments.GetCommentsAsync(w.BoulderId)).Items).User.Name);
    }

    [Fact]
    public async Task EachPlaceHasItsOwnAnswer()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = MeProfileControllerTests.RealCurrentUser(h, h.Owner);

        await service.SetShownInGymsAsync(ShownAs.Nothing);
        Assert.Equal((false, false, true, false), await StoredAsync(h, h.Owner.Id));

        await service.SetShownOnPublicWallsAsync(ShownAs.Nothing);
        await service.SetSharesInfoInGymsAsync(false);
        Assert.Equal((false, false, true, true), await StoredAsync(h, h.Owner.Id));

        await service.SetSharesInfoInGymsAsync(true);
        Assert.Equal((true, true, false, true), await StoredAsync(h, h.Owner.Id));
        await Assert.ThrowsAsync<MadeUpNameRefusedException>(() => service.SetShownInGymsAsync(ShownAs.MadeUp));
        await service.SetShownOnPublicWallsAsync(ShownAs.MadeUp);
        Assert.Equal((true, true, false, false), await StoredAsync(h, h.Owner.Id));
    }

    [Theory]
    [InlineData(ShownAs.Nothing, ShownAs.Name, true)]
    [InlineData(ShownAs.Name, ShownAs.Nothing, true)]
    [InlineData(ShownAs.MadeUp, ShownAs.Nothing, false)]
    public async Task TwoAccountsBecomeOne_AndNothingOnEitherCounts(ShownAs source, ShownAs target, bool sharedBefore)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var (from, to) = (await h.AddMemberAsync("from@test", WallRole.Member), await h.AddMemberAsync("to@test", WallRole.Member));
        await AnswerAsync(h, from, source);
        await AnswerAsync(h, to, target);

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(from.Id, to.Id);

        Assert.Equal((false, sharedBefore, true, false), await StoredAsync(h, to.Id));
    }

    [Fact]
    public async Task TwoAccountsBecomeOne_AndWhoStoppedSharingWithTheOldSwitch_CountsAsNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var (from, to) = (await h.AddMemberAsync("from@test", WallRole.Member), await h.AddMemberAsync("to@test", WallRole.Member));
        var old = MeProfileControllerTests.RealCurrentUser(h, from);
        await old.SetSharesInfoInGymsAsync(true);
        await old.SetSharesInfoInGymsAsync(false);
        Assert.Equal((false, true, false, false), await StoredAsync(h, from.Id));
        await AnswerAsync(h, to, ShownAs.Name);

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(from.Id, to.Id);

        Assert.Equal((false, true, true, false), await StoredAsync(h, to.Id));
    }

    private static Task AnswerAsync(WallTestHarness h, User who, ShownAs answer) =>
        MeProfileControllerTests.RealCurrentUser(h, who).SetShownInGymsAsync(answer);

    private static async Task<(bool Shares, bool Before, bool Hidden, bool HiddenOnWalls)> StoredAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        var u = await db.Users.SingleAsync(x => x.Id == userId);
        return (u.SharesInfoInGyms, u.SharedInfoInGymsBefore, u.HiddenInGyms, u.HiddenOnPublicWalls);
    }
}
