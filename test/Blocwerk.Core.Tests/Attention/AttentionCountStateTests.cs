// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Attention;
using Blocwerk.Core.Entities;
using Blocwerk.Web.State;
using NSubstitute;

namespace Blocwerk.Core.Tests.Attention;

/// <summary>The badge asks the database once per person in two minutes, and again after an answer.</summary>
public sealed class AttentionCountStateTests
{
    [Fact]
    public async Task APageLoadAfterAnother_UsesTheKeptCount_UntilAnAnswer()
    {
        var cache = new AttentionCountCache();
        var person = new User { Id = Guid.NewGuid(), Identifier = "p", DisplayName = "P" };
        var waiting = Substitute.For<IAttentionService>();
        waiting.CountAsync().Returns(3);

        await AttentionKit.Count(waiting, person, cache).RefreshAsync();
        var next = AttentionKit.Count(waiting, person, cache);
        await next.RefreshAsync();

        Assert.Equal(3, next.Count);
        await waiting.Received(1).CountAsync();

        next.Forget();
        await AttentionKit.Count(waiting, person, cache).RefreshAsync();
        await waiting.Received(2).CountAsync();
    }

    [Fact]
    public async Task AKioskTablet_NeverGetsTheKeptCount()
    {
        var cache = new AttentionCountCache();
        var person = new User { Id = Guid.NewGuid(), Identifier = "p", DisplayName = "P" };
        cache.Keep(person.Id, 3);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var badge = AttentionKit.Count(Substitute.For<IAttentionService>(), person, cache, kiosk);

        await badge.RefreshAsync();

        Assert.Equal(0, badge.Count);
    }
}
