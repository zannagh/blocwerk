// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Recognition.Remote;

namespace Blocwerk.Core.Tests.LiveRecognition;

/// <summary>
/// Outlining a photo somebody can watch: in parts, each shown when it is there, with the outlines of one uncut call, also with
/// a single recognition worker, without one, and when the worker goes away half way.
/// </summary>
public sealed class WatchedOutlinesTests
{
    private static readonly byte[] Photo = CaptureScenario.FlatJpeg(0, EnrichmentFakes.ImageSize, EnrichmentFakes.ImageSize);

    [Fact]
    public async Task OneWorker_GetsPartAfterPart_AndEachShowsWhenItIsThere()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 1);
        var seeds = Seeds(120);
        var previews = new RecognitionPreviews();
        using var run = Begin(previews, s.Harness.WallId, seeds);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);
        var parts = OutlineParts.Plan(seeds, EnrichmentFakes.ImageSize, EnrichmentFakes.ImageSize);
        Assert.True(parts.Count > 1);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, parts.Count, call);
        await s.ServeAsync(await s.Pods[0].ClaimAsync(), s.Pods[0]);
        await UntilAsync(() => previews.Read(s.Harness.WallId)!.TracedCount > 0);

        // The test clock stands still, so any part may have been claimed first.
        var shown = previews.Read(s.Harness.WallId)!.Holds.Where(h => h.Traced).Select(h => h.Id).ToArray();
        Assert.Contains(parts, p => p.SequenceEqual(shown));
        Assert.False(call.IsCompleted);

        for (var i = 1; i < parts.Count; i++)
        {
            await s.ServeAsync(await s.Pods[0].ClaimAsync(), s.Pods[0]);
        }

        Assert.Equivalent(await Uncut(seeds), await call, strict: true);
        Assert.Equal(120, previews.Read(s.Harness.WallId)!.TracedCount);
        Assert.Empty(s.InApp.Calls);
    }

    [Fact]
    public async Task TheWorkerGoesAway_TheAppDoesTheRest_StillInParts()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.QueueWithFallback, processes: 1);
        var seeds = Seeds(120);
        var previews = new RecognitionPreviews();
        using var run = Begin(previews, s.Harness.WallId, seeds);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);
        var parts = OutlineParts.Plan(seeds, EnrichmentFakes.ImageSize, EnrichmentFakes.ImageSize);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, parts.Count, call);
        await s.ServeAsync(await s.Pods[0].ClaimAsync(), s.Pods[0]);
        s.Fixture.Clock.Advance(TimeSpan.FromMinutes(30));

        Assert.Equivalent(await Uncut(seeds), await call, strict: true);
        Assert.Equal(parts.Count - 1, s.InApp.Calls.Count);
        Assert.All(s.InApp.Calls, c => Assert.True(c.Count < 120));
        Assert.Equal(1, s.InApp.MaxConcurrent);
        Assert.Equal(120, previews.Read(s.Harness.WallId)!.TracedCount);
    }

    [Fact]
    public async Task WithoutAQueue_TheAppOutlinesInParts()
    {
        var seeds = Seeds(120);
        var id = Guid.NewGuid();
        var previews = new RecognitionPreviews();
        using var run = Begin(previews, id, seeds);
        var inApp = new RecordingOutlineBatch(new SessionHoldOutlineBatch(EnrichmentFakes.Outlines(), null));

        var outlined = await LiveOutlines.OutlineAsync(inApp, Photo, seeds, HoldOutlineBatchOptions.Jointly, CancellationToken.None);

        Assert.True(inApp.Calls.Count > 1);
        Assert.Equivalent(await Uncut(seeds), outlined, strict: true);
        Assert.Equal(120, previews.Read(id)!.TracedCount);
    }

    [Fact]
    public async Task OtherSeedsThanTheHoldsShown_AreOutlinedInOneCall_AndShowNothing()
    {
        var id = Guid.NewGuid();
        var previews = new RecognitionPreviews();
        using var run = Begin(previews, id, Seeds(120));
        var inApp = new RecordingOutlineBatch(new SessionHoldOutlineBatch(EnrichmentFakes.Outlines(), null));

        await LiveOutlines.OutlineAsync(inApp, Photo, Seeds(119), HoldOutlineBatchOptions.Jointly, CancellationToken.None);

        Assert.Single(inApp.Calls);
        Assert.Equal(0, previews.Read(id)!.TracedCount);
    }

    private static RecognitionPreviewRun Begin(RecognitionPreviews previews, Guid subject, List<HoldSeed> seeds)
    {
        var run = previews.Begin(subject);
        run.Detected([.. seeds.Select(s => new DetectedHold(s.X, s.Y, s.Radius, null, 0.9, s.BoxWidth, s.BoxHeight))], Photo);
        RecognitionPreviewScope.Open(run);
        return run;
    }

    private static List<HoldSeed> Seeds(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new HoldSeed(0.04 + (0.07 * (i % 12)), 0.04 + (0.07 * (i / 12)), 0.01, 0.02, 0.02))];

    private static Task<HoldOutlineBatchResult> Uncut(IReadOnlyList<HoldSeed> seeds) =>
        new SessionHoldOutlineBatch(EnrichmentFakes.Outlines(), null).OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);

    private static async Task UntilAsync(Func<bool> there)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!there())
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
