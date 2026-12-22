// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>A matcher that fails: the update's reason says what to do, never the library's own text or a path on the server.</summary>
public class MatcherReasonTests
{
    [Fact]
    public async Task ALibraryThatDidNotLoad_StopsTheUpdate_WithoutItsPath()
    {
        var session = await SessionAsync(new DllNotFoundException("Unable to load shared library '/app/runtimes/libOpenCvSharpExtern.so'"));

        Assert.Equal(AutoMatchStatus.Unavailable, session.AutoMatchStatus);
        var error = Assert.Throws<UserFacingException>(() => MatcherHealth.EnsureUsable(session));
        Assert.Contains("could not start on this server", error.Message);
        Assert.DoesNotContain("/app/", error.Message);
        Assert.DoesNotContain("Unable to load", error.Message);
    }

    [Fact]
    public async Task OnlyASentenceOfOurs_IsKept()
    {
        Assert.Null((await SessionAsync(new InvalidOperationException("Coarse homography failed"))).AutoMatchMessage);
        Assert.Equal("Take it again.", (await SessionAsync(new UserFacingException("Take it again."))).AutoMatchMessage);
    }

    private static async Task<BigUpdateSession> SessionAsync(Exception failure)
    {
        using var h = new WallTestHarness();
        var s = await AlignmentFailureScenario.SeedAsync(h);
        var matcher = Substitute.For<IHoldOverlapMatcher>();
        matcher.Match(default!, default!, default!, default!, default).ThrowsForAnyArgs(failure);
        return await s.BigUpdate(matcher).ResumeAsync(s.WallId);
    }
}
