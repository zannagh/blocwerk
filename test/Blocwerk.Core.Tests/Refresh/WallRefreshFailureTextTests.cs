// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>What a stopped wall update keeps and shows as its reason: our own sentence, never a database's text.</summary>
public class WallRefreshFailureTextTests
{
    [Theory]
    [InlineData(true, "An earlier run could not line these photos up.")]
    [InlineData(false, UserFacingException.GenericMessage)]
    public async Task AStoppedUpdate_SaysWhy(bool written, string expected)
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        await s.SeedWallAsync();
        var failing = Substitute.For<IWallBigUpdateService>();
        failing.StageAsync(default, default!).ThrowsAsyncForAnyArgs(
            written ? new UserFacingException(expected) : new InvalidOperationException("relation \"Holds\""));
        s.Decorate = actors => actors with { BigUpdate = failing };

        var view = await s.PrepareAsync();

        Assert.Equal(WallRefreshStatus.Failed, view.Status);
        Assert.Equal(expected, view.Error);
        Assert.Contains(view.Steps, step => step.Detail == expected);
    }
}
