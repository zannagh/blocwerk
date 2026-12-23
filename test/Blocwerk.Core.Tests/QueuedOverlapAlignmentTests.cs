// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;
using Blocwerk.Core.Runners;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Two photos that do not line up are no outage: the update goes on without links between the panels.</summary>
public class QueuedOverlapAlignmentTests
{
    [Theory]
    [InlineData("InvalidOperationException: Coarse homography failed (too few texture matches).", false)]
    [InlineData("OutOfMemoryException: no memory", true)]
    public async Task AFailedJob_IsUnavailable_OnlyWhenThePhotosWereNotTheReason(string reason, bool unavailable)
    {
        using var h = new WallTestHarness();
        using var f = await FakeRecognitionClaimant.FixtureAsync(h, RecognitionMode.Queue);
        var pod = await FakeRecognitionClaimant.CreateAsync(f);
        var matcher = new QueuedHoldOverlapMatcher(Substitute.For<IHoldOverlapMatcher>(), FakeRecognitionClaimant.Caller(f));
        using var wall = RecognitionWallScope.Begin(h.WallId);

        var pair = new MatcherPair(CaptureScenario.TinyJpeg(1), [], CaptureScenario.TinyJpeg(2), []);
        var call = matcher.MatchAsync("overlap-match", pair, HoldOverlapDirection.Right, null, null, CancellationToken.None);
        await pod.FailAsync(await pod.ClaimAsync(), reason);

        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => call);
        Assert.Equal(unavailable, thrown is ImageRecognitionUnavailableException);
        Assert.Equal(!unavailable, thrown.Message.Contains(RunnerFailureWords.PhotosDoNotLineUp, StringComparison.Ordinal));
    }

    [Fact]
    public async Task PhotosThatDoNotLineUp_EndTheJobAtOnce_AlsoWhenTheRunnerOffersAnotherTry()
    {
        using var h = new WallTestHarness();
        using var f = await FakeRecognitionClaimant.FixtureAsync(h, RecognitionMode.Queue);
        var pod = await FakeRecognitionClaimant.CreateAsync(f);
        var matcher = new QueuedHoldOverlapMatcher(Substitute.For<IHoldOverlapMatcher>(), FakeRecognitionClaimant.Caller(f));
        using var wall = RecognitionWallScope.Begin(h.WallId);

        var pair = new MatcherPair(CaptureScenario.TinyJpeg(1), [], CaptureScenario.TinyJpeg(2), []);
        var call = matcher.MatchAsync("overlap-match", pair, HoldOverlapDirection.Right, null, null, CancellationToken.None);
        var job = await pod.ClaimAsync();
        await pod.FailAsync(job, "InvalidOperationException: Coarse homography failed (too few texture matches).", retryable: true);

        var ended = await f.RowAsync(job.Id);
        Assert.Equal((GpuJobStatus.Failed, RunnerFailureWords.PhotosDoNotLineUp), (ended.Status, ended.Error));
        await Assert.ThrowsAsync<InvalidOperationException>(() => call);
    }

    [Fact]
    public void AJobStoredWithTheRunnersOwnText_IsStillUnderstood()
    {
        Assert.NotNull(QueuedHoldOverlapMatcher.NotAligned("InvalidOperationException: Coarse homography failed (too few texture matches)."));
        Assert.NotNull(QueuedHoldOverlapMatcher.NotAligned(RunnerFailureWords.PhotosDoNotLineUp));
        Assert.Null(QueuedHoldOverlapMatcher.NotAligned(RunnerFailureWords.Recognition));
    }
}
