// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;
using Blocwerk.Web.State.Feed;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Live;

/// <summary>
/// The app's live path over the harness's database: every save carries the feed interceptor, one real hub runs, and each
/// <see cref="Open"/> is another person's circuit, with the viewer the app would give it.
/// </summary>
internal sealed class LiveWorld : IAsyncDisposable
{
    private readonly List<LiveCircuit> circuits = [];
    private readonly WallTestHarness harness;
    private readonly InProcessFeedSignal signal = new();

    private LiveWorld(WallTestHarness h)
    {
        harness = h;
        h.DbContextFactory.Interceptors = [.. h.DbContextFactory.Interceptors.Where(i => i is not FeedInterceptor), StructureFeedKit.Interceptor(signal)];
        ((TestRootDbContextFactory)h.RootContextFactory).Interceptors = [StructureFeedKit.Interceptor(signal)];
        var connectionString = h.DbContextFactory.ConnectionString;
        Feed = new WallFeed(() => TestDb.Create(connectionString), NullLogger<WallFeed>.Instance);
        Hub = new WallFeedHub(Feed, signal, () => TestDb.Create(connectionString), NullLogger<WallFeedHub>.Instance);
    }

    public WallFeed Feed { get; }

    public WallFeedHub Hub { get; }

    public static async Task<LiveWorld> StartAsync(WallTestHarness h)
    {
        var world = new LiveWorld(h);
        await world.Hub.StartAsync(CancellationToken.None);
        return world;
    }

    public LiveCircuit Open(User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        var viewer = new CircuitFeedViewer(Substitute.For<IKioskContext>(), current, harness.RootContextFactory);
        var circuit = new LiveCircuit(harness, new WallFeedLink(Hub, Feed, viewer, NullLogger<WallFeedLink>.Instance));
        circuits.Add(circuit);
        return circuit;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var circuit in circuits)
        {
            circuit.Dispose();
        }

        await Hub.StopAsync(CancellationToken.None);
        Hub.Dispose();
    }
}
