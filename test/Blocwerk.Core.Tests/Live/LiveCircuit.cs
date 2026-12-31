// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Feed;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Feed;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Live;

/// <summary>One person's circuit of a <see cref="LiveWorld"/>.</summary>
internal sealed class LiveCircuit : IDisposable
{
    private readonly WallFeedLink link;

    public LiveCircuit(WallTestHarness h, WallFeedLink link)
    {
        this.link = link;
        Cache = new WallCacheState(
            h.WallService, h.BoulderService, new FeedCommits(NullLogger<FeedCommits>.Instance), link, new(), NullLogger<WallCacheState>.Instance);
    }

    public WallCacheState Cache { get; }

    public void Dispose()
    {
        Cache.Dispose();
        link.Dispose();
    }
}
