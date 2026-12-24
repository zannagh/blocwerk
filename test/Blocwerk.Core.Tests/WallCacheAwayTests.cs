// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Contracts.Feed.Payloads;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Web.State;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A circuit whose browser is away (a locked phone, kept for 12 minutes): a change drops what it cached, so nothing old
/// is ever shown, but its page reloads only once the browser is back.
/// </summary>
public sealed class WallCacheAwayTests : IAsyncLifetime
{
    private readonly CircuitCacheFixture f = new();
    private readonly CircuitPresenceHandler connection;
    private Boulder boulder = null!;

    public WallCacheAwayTests() => connection = new CircuitPresenceHandler(f.Presence);

    public async Task InitializeAsync()
    {
        await f.StartAsync();
        boulder = await f.AddBoulderAsync("First", f.Holds[0]);
        await f.WarmAsync(boulder);
    }

    public async Task DisposeAsync() => await f.DisposeAsync();

    [Fact]
    public async Task AChangeWhileAway_DropsTheCachedEntry_AndIsToldOnReturn()
    {
        await connection.OnConnectionDownAsync(null!, default);
        await ChangeBoulderAsync();
        await Task.Delay(300);
        Assert.Empty(f.Changes);
        Assert.Empty(f.Deliveries);

        await connection.OnConnectionUpAsync(null!, default);
        await CircuitCacheFixture.WaitUntilAsync(() => f.Deliveries.Count == 1);
        Assert.Contains(f.Changes, c => c.WallId == f.WallId);
        Assert.Contains(f.Deliveries[0].Events, e => e.EntityId == boulder.Id);
    }

    [Fact]
    public async Task AfterTheReturn_ChangesAreToldAtOnceAgain()
    {
        await connection.OnConnectionDownAsync(null!, default);
        await connection.OnConnectionUpAsync(null!, default);
        await CircuitCacheFixture.WaitUntilAsync(() => !f.Cache.KeepsNews);

        await f.DeliverAsync(f.Row(FeedKinds.BoulderChanged, boulder.Id, new BoulderPayload(0, false)));
        Assert.NotEmpty(f.Changes);
        Assert.False(f.Cache.KeepsNews);
    }

    [Fact]
    public async Task OnReturn_AHandlerThatThrows_CostsOnlyItself_AndNothingIsKeptAfterIt()
    {
        var after = 0;
        f.Cache.FeedDelivered += _ => throw new InvalidOperationException("a page that is gone");
        f.Cache.FeedDelivered += _ => Interlocked.Increment(ref after);
        await connection.OnConnectionDownAsync(null!, default);
        await ChangeBoulderAsync();
        await Task.Delay(300); // the delivery follows the eviction

        await connection.OnConnectionUpAsync(null!, default);
        await CircuitCacheFixture.WaitUntilAsync(() => !f.Cache.KeepsNews);
        Assert.Equal(1, Volatile.Read(ref after));
    }

    [Fact]
    public async Task WhileTheBrowserIsThere_AHandlerThatThrows_CostsOnlyItselfToo()
    {
        var after = 0;
        f.Cache.FeedDelivered += _ => throw new InvalidOperationException("a page that is gone");
        f.Cache.FeedDelivered += _ => Interlocked.Increment(ref after);

        await f.CommitAsync(true, f.Row(FeedKinds.BoulderChanged, boulder.Id, new BoulderPayload(0, false)));

        await CircuitCacheFixture.WaitUntilAsync(() => Volatile.Read(ref after) == 1);
    }

    [Fact]
    public async Task LosingTheWallWhileAway_IsToldAtOnce()
    {
        await connection.OnConnectionDownAsync(null!, default);
        await ChangeBoulderAsync();
        f.Fake.Viewer = null; // the membership is gone
        await f.CommitAsync(true, f.Row(FeedKinds.AccessRevoked, f.WallId, null, FeedAudience.User, f.Harness.Owner.Id));

        await CircuitCacheFixture.WaitUntilAsync(() => f.Lost.Count == 1);
        Assert.Contains(f.Changes, c => c.Scope == WallCacheChangeScope.WallList);

        // What was kept of it before is not told any more.
        var told = f.Changes.Count;
        await connection.OnConnectionUpAsync(null!, default);
        await CircuitCacheFixture.WaitUntilAsync(() => !f.Cache.KeepsNews);
        Assert.DoesNotContain(f.Changes.Skip(told), c => c.WallId == f.WallId);
        Assert.Empty(f.Deliveries);
    }

    private async Task ChangeBoulderAsync()
    {
        await f.CommitAsync(true, f.Row(FeedKinds.BoulderChanged, boulder.Id, new BoulderPayload(0, false)));
        await CircuitCacheFixture.WaitUntilAsync(() => !f.Store.Boulders.TryPeek(boulder.Id, out _));
    }
}
