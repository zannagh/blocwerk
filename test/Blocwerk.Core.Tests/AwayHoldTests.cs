// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Feed;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Feed;
using Blocwerk.Web.State.Live;

namespace Blocwerk.Core.Tests;

/// <summary>What a kept page is told on return: everything once, in order, and enough for a 3D view to see that the content changed.</summary>
public sealed class AwayHoldTests
{
    private static readonly Guid Wall = Guid.NewGuid();
    private static readonly Guid Epoch = Guid.NewGuid();
    private readonly AwayHold hold = new();
    private readonly List<AwayNews> told = [];

    [Fact]
    public void WhileTheBrowserIsThere_NothingIsKept()
    {
        Assert.False(hold.Keep(WallCacheChange.OfWall(Wall)));
        Assert.False(hold.Keep(Delivery(1)));
        Assert.False(hold.KeepViewer(Wall));
    }

    [Fact]
    public void ManyChangesOfAWall_AreOneReload()
    {
        hold.Leave();
        hold.Keep(WallCacheChange.OfBoulder(Wall, Guid.NewGuid()));
        hold.Keep(WallCacheChange.OfBoulder(Wall, Guid.NewGuid()));
        hold.Keep(WallCacheChange.WallList);
        hold.Keep(WallCacheChange.OfBoulder(Wall, Guid.NewGuid()));
        hold.Keep(WallCacheChange.WallList);

        Assert.Equal([WallCacheChange.OfWall(Wall), WallCacheChange.WallList], Back().Changes);
    }

    [Fact]
    public void TheSameBoulderTwice_StaysThatBoulder()
    {
        var change = WallCacheChange.OfBoulder(Wall, Guid.NewGuid());
        hold.Leave();
        hold.Keep(change);
        hold.Keep(change);

        Assert.Equal([change], Back().Changes);
    }

    [Fact]
    public void Deliveries_KeepTheirEventsInOrder_AndA3DViewStillSeesThatHoldsChanged()
    {
        hold.Leave();
        hold.Keep(Delivery(1, FeedKinds.CommentAdded));
        hold.Keep(Delivery(2, FeedKinds.HoldChanged));

        var delivery = Assert.Single(Back().Deliveries);
        Assert.Equal([FeedKinds.CommentAdded, FeedKinds.HoldChanged], delivery.Events.Select(e => e.Kind));
        Assert.Equal(2, delivery.Cursor.Position.Seq);
        Assert.True(Wall3DViewIdentity.Scope(Wall).Select(delivery, null)!.Structural);
    }

    [Fact]
    public void AResync_IsNotJoinedWithEvents_SoNeitherIsLost()
    {
        hold.Leave();
        hold.Keep(Delivery(1, FeedKinds.HoldChanged));
        hold.Keep(new FeedDelivery(Wall, [], Cursor(2), Resync: true));
        hold.Keep(new FeedDelivery(Wall, [], Cursor(3), Resync: true));

        Assert.Equal([false, true], Back().Deliveries.Select(d => d.Resync));
    }

    [Fact]
    public void EventsAfterAResync_AreToldToo_BeforeTheResyncThatCoversThem()
    {
        hold.Leave();
        hold.Keep(Delivery(1));
        hold.Keep(new FeedDelivery(Wall, [], Cursor(2), Resync: true));
        hold.Keep(Delivery(3));

        var deliveries = Back().Deliveries;
        Assert.Equal([false, true], deliveries.Select(d => d.Resync));
        Assert.Equal(2, deliveries[0].Events.Count);
    }

    [Fact]
    public void MoreThanTheLimit_IsOneFullReload_WithTheLastEventOfEachKind()
    {
        hold.Leave();
        hold.Keep(Delivery(1, FeedKinds.TickMine));
        hold.Keep(Delivery(2, FeedKinds.TickMine));
        for (var seq = 3; seq <= 3 * KeptFeed.Limit; seq++)
        {
            hold.Keep(Delivery(seq));
        }

        var delivery = Assert.Single(Back().Deliveries);
        Assert.Equal([FeedKinds.CommentAdded, FeedKinds.TickMine, FeedKinds.WallResync], delivery.Events.Select(e => e.Kind).Order());
        Assert.Contains(delivery.Events, e => e.Kind == FeedKinds.TickMine && e.Cursor == Cursor(2).ToString());
        Assert.True(Wall3DViewIdentity.Scope(Wall).Select(delivery, Cursor(5))!.Structural);
        Assert.Equal(AssetCacheSignal.Manifest, AssetCacheSignals.Of(delivery));
        Assert.True(AssetCacheSignals.ChangesMine(delivery));
    }

    [Fact]
    public void UpToTheLimit_EveryEventStays()
    {
        hold.Leave();
        for (var seq = 1; seq <= KeptFeed.Limit; seq++)
        {
            hold.Keep(Delivery(seq));
        }

        Assert.Equal(KeptFeed.Limit, Assert.Single(Back().Deliveries).Events.Count);
    }

    [Fact]
    public void AForgottenWall_IsNotTold_TheOthersAre()
    {
        var other = Guid.NewGuid();
        hold.Leave();
        hold.Keep(WallCacheChange.OfWall(Wall));
        hold.Keep(WallCacheChange.OfWall(other));
        hold.Keep(WallCacheChange.WallList);
        hold.KeepViewer(Wall);
        hold.Keep(Delivery(1));
        hold.Forget(Wall);

        var news = Back();
        Assert.Equal([WallCacheChange.OfWall(other), WallCacheChange.WallList], news.Changes);
        Assert.Empty(news.Viewers);
        Assert.Empty(news.Deliveries);
    }

    [Fact]
    public void NewsDuringTheHandOut_ComesAfterIt_AndThenNothingIsKeptAnyMore()
    {
        hold.Leave();
        hold.Keep(Delivery(1));
        Assert.True(hold.Return());
        Assert.True(hold.Keep(Delivery(2))); // the browser is back, the first is not told yet
        hold.HandOut(news =>
        {
            told.Add(news);
            if (told.Count == 1)
            {
                Assert.True(hold.Keep(Delivery(3)));
            }
        });

        Assert.Equal([2, 3], told.Select(n => Assert.Single(n.Deliveries).Cursor.Position.Seq));
        Assert.False(hold.Keep(Delivery(4)));
    }

    [Fact]
    public void GoneAgainBeforeTheHandOut_StaysKeptUntilTheNextReturn()
    {
        hold.Leave();
        hold.Keep(Delivery(1));
        Assert.True(hold.Return());
        hold.Leave();
        hold.HandOut(told.Add);

        Assert.Empty(told);
        Assert.Single(Back().Deliveries);
    }

    private static FeedCursor Cursor(int seq) => new(Epoch, new FeedPosition(1, seq));

    private static FeedDelivery Delivery(int seq, string kind = FeedKinds.CommentAdded) =>
        new(Wall, [new FeedEnvelope { Cursor = Cursor(seq).ToString(), Kind = kind, WallId = Wall }], Cursor(seq), Resync: false);

    private AwayNews Back()
    {
        told.Clear();
        Assert.True(hold.Return());
        hold.HandOut(told.Add);
        return Assert.Single(told);
    }
}
