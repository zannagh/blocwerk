// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Pages.Walls;

namespace Blocwerk.Core.Tests;

/// <summary>A page goes from wall to wall while the first one is still loading: each wall gets its own stored filters.</summary>
public sealed class ListFilterReadsTests
{
    private readonly ListFilterReads reads = new();
    private readonly TaskCompletionSource<string?> cookieA = new();
    private readonly TaskCompletionSource<string?> cookieB = new();
    private readonly ListFilterRead a;
    private readonly ListFilterRead b;

    public ListFilterReadsTests()
    {
        a = new ListFilterRead(Guid.NewGuid(), false, cookieA.Task);
        b = new ListFilterRead(Guid.NewGuid(), false, cookieB.Task);
    }

    [Fact]
    public async Task TheFirstWallsLoadsEndLate_AndTheNextWallStillGetsItsFilters()
    {
        reads.Begin(a);
        cookieA.SetResult("a");
        Assert.Same(a, await reads.TakeAsync(a.WallId));

        reads.Begin(b);
        reads.End(a);
        cookieB.SetResult("b");

        Assert.Same(b, await reads.TakeAsync(b.WallId));
    }

    [Fact]
    public async Task TheFirstWallsReadAnswersLate_AndIsNotPutOn()
    {
        reads.Begin(a);
        var first = reads.TakeAsync(a.WallId);

        reads.Begin(b);
        cookieA.SetResult("a");
        Assert.Null(await first);
        Assert.Null(await reads.TakeAsync(a.WallId));

        cookieB.SetResult("b");
        Assert.Same(b, await reads.TakeAsync(b.WallId));
    }

    [Fact]
    public Task TwoLoadsOfOneWall_BothWait_AndOnePutsTheFiltersOn() => new ExclusiveDispatcher().Run(async () =>
    {
        // On a page's one thread: elsewhere both loads could go on at the same time and both take the read.
        reads.Begin(a);
        var first = reads.TakeAsync(a.WallId);
        var second = reads.TakeAsync(a.WallId);
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);

        cookieA.SetResult("a");

        Assert.Single(await Task.WhenAll(first, second), read => read is not null);
        Assert.Null(await reads.TakeAsync(a.WallId));
    });
}
