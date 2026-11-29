// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests.Hidden;

/// <summary>The setting, and the live feed's half: personal rows reach their author only.</summary>
public sealed class HiddenAccountSettingAndFeedTests
{
    [Fact]
    public void TheSetting_IsACommaSeparatedListOfUserIds_AndEmptyByDefault()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:HiddenUserIds"] = $" {first}, {second} ,,{first}" })
            .Build();

        Assert.Equal(new[] { first, second }, new BlocwerkSettings(configuration).HiddenAccounts.Ids);
        Assert.Empty(new BlocwerkSettings().HiddenAccounts.Ids);
    }

    [Theory]
    [InlineData("Blocwerk-Tester")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void AnEntryThatIsNoUserId_StopsTheStart(string entry) =>
        Assert.Throws<InvalidOperationException>(() => new HiddenAccountList(entry));

    [Fact]
    public async Task ALoginName_NeitherHidesNorUnhidesAnyone()
    {
        using var h = new WallTestHarness();
        var s = await HiddenScenario.SeedAsync(h);
        await using (var seed = h.CreateContext())
        {
            (await seed.Users.SingleAsync(u => u.Id == s.Tester.Id)).LoginUsername = "renamed";
            (await seed.Users.SingleAsync(u => u.Id == s.Member.Id)).LoginUsername = "blocwerk-tester";
            await seed.SaveChangesAsync();
        }

        h.ActingUser = s.Admin;
        var shown = await h.WallService.GetMembersAsync(h.WallId);

        Assert.DoesNotContain(shown, m => m.UserId == s.Tester.Id);
        Assert.Contains(shown, m => m.UserId == s.Member.Id);
    }

    [Fact]
    public async Task TheFeed_DeliversAHiddenAccountsPersonalRows_ToItAlone()
    {
        using var h = new WallTestHarness();
        var s = await HiddenScenario.SeedAsync(h);
        Guid commentId;
        await using (var seeded = h.CreateContext())
        {
            commentId = (await seeded.BoulderComments.IgnoreQueryFilters().SingleAsync()).Id;
        }

        var comment = new WallChange { WallId = h.WallId, Kind = FeedKinds.CommentAdded, EntityId = commentId, ActorUserId = s.Tester.Id };
        var member = new WallChange { WallId = h.WallId, Kind = FeedKinds.MemberChanged, EntityId = s.Tester.Id };
        var boulder = new WallChange { WallId = h.WallId, Kind = FeedKinds.BoulderChanged, ActorUserId = s.Tester.Id };
        await using var db = h.RootContextFactory.CreateDbContext();

        var hydrated = await FeedHydration.LoadAsync(db, [comment, member, boulder], CancellationToken.None);

        Assert.True(hydrated.Content.ContainsKey(commentId));
        var other = FeedViewer.Member(s.Member.Id);
        Assert.False(FeedHiddenAccounts.Allows(other, comment, hydrated));
        Assert.False(FeedHiddenAccounts.Allows(other, member, hydrated));
        Assert.True(FeedHiddenAccounts.Allows(other, boulder, hydrated));
        Assert.True(FeedHiddenAccounts.Allows(FeedViewer.Member(s.Tester.Id), comment, hydrated));
        Assert.DoesNotContain(s.Tester.Id, hydrated.Authors.Keys);
    }
}
