// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What the background detection stores: the proposal once, the first draft, and a failure the owner can retry.</summary>
public sealed class TrainingDetectionTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task Detection_StoresTheProposalOnce_AndMakesItTheFirstDraft()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var detector = Detector(new DetectedHold(0.3, 0.4, 0.05, null, 0.9, 0.1, 0.08), new DetectedHold(0.6, 0.5, 0.2, "white", 0.7));

        await s.Runner(detector).RunAsync(id, CancellationToken.None);

        await using var db = h.CreateContext();
        var project = await db.TrainingProjects.SingleAsync(p => p.Id == id);
        Assert.Equal(TrainingDetectionState.Done, project.DetectionState);
        var proposal = TrainingLabels.Parse(project.ProposalJson);
        Assert.Equal(2, proposal.Holds.Count);
        Assert.NotNull(proposal.Model);
        Assert.Equal("climbingcrux.onnx", proposal.Model!.Name);
        Assert.False(proposal.Holds[0].VolumeHint);
        Assert.True(proposal.Holds[1].VolumeHint);
        Assert.Equal(0.1, proposal.Holds[0].BoxWidth);
        var draft = TrainingLabels.Parse(project.DraftJson);
        Assert.Null(draft.Model);
        // What the detector called a volume is a volume area in the first draft; the proposal keeps it as it was.
        Assert.Equal([proposal.Holds[0].Id], draft.Holds.Select(x => x.Id));
        var volume = Assert.Single(draft.Areas);
        Assert.Equal((proposal.Holds[1].Id, TrainingAreaKind.Volume), (volume.Id, volume.Kind));
        Assert.True(TrainingAreaRules.Contains(volume, new TrainingPoint(0.6, 0.5)));
        Assert.Equal(1, project.EditStamp);
        Assert.Equal([proposal.Holds[0].Id], (await s.Drafts().GetAsync(id))!.Unchecked);
    }

    [Fact]
    public async Task Outlines_BecomeTheHoldShapes()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var detector = Detector(new DetectedHold(0.3, 0.4, 0.05, null, 0.9));
        var outliner = Substitute.For<IHoldOutlineBatch>();
        outliner.OutlineAsync(Arg.Any<byte[]>(), Arg.Any<IReadOnlyList<HoldSeed>>(), Arg.Any<HoldOutlineBatchOptions>(), Arg.Any<CancellationToken>())
            .Returns(new HoldOutlineBatchResult(1200, 900, [TrainingLabelSamples.Outline(0.3, 0.4)]));

        await s.Runner(detector, outliner).RunAsync(id, CancellationToken.None);

        var hold = (await s.Drafts().GetAsync(id))!.Labels.Holds.Single();
        Assert.Equal(HoldOutlineSource.AutoContour, hold.OutlineSource);
        Assert.Equal(4, hold.Shape!.Count);
    }

    [Fact]
    public async Task TheDetection_CanBeWatched_UntilTheDraftIsStored_AndAFailureLeavesNothing()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var previews = new RecognitionPreviews();
        var broken = Substitute.For<IHoldDetectionService>();
        broken.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).ThrowsAsync(new InvalidOperationException("no model"));
        await s.Runner(broken, previews: previews).RunAsync(id, CancellationToken.None);
        Assert.Equal((RecognitionPreviewStage.Failed, 0), (previews.Read(id)!.Stage, previews.Read(id)!.Holds.Count));

        RecognitionPreview? during = null;
        var outliner = Substitute.For<IHoldOutlineBatch>();
        outliner.OutlineAsync(Arg.Any<byte[]>(), Arg.Any<IReadOnlyList<HoldSeed>>(), Arg.Any<HoldOutlineBatchOptions>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                during = previews.Read(id);
                return new HoldOutlineBatchResult(1200, 900, [TrainingLabelSamples.Outline(0.3, 0.4)]);
            });
        await s.Runner(Detector(new DetectedHold(0.3, 0.4, 0.05, null, 0.9)), outliner, previews).RunAsync(id, CancellationToken.None);

        Assert.Equal((RecognitionPreviewStage.Outlining, 1, 0), (during!.Stage, during.HoldCount, during.TracedCount));
        var done = previews.Read(id)!;
        Assert.Equal((RecognitionPreviewStage.Done, 1), (done.Stage, done.TracedCount));
        Assert.Equal(4, Assert.Single(done.Holds).Shape!.Count);
    }

    [Fact]
    public async Task AFailedDetection_CanBeRetried_AndIsQueuedAgain()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).ThrowsAsync(new InvalidOperationException("no model"));

        await s.Runner(detector).RunAsync(id, CancellationToken.None);

        var failed = (await s.Drafts().GetAsync(id))!;
        Assert.Equal(TrainingDetectionState.Failed, failed.Detection);
        Assert.Equal(TrainingDetectionRunner.FailedMessage, failed.DetectionError);
        Assert.True(failed.Editable);

        var queue = Substitute.For<ITrainingDetectionQueue>();
        Assert.True(await s.Drafts(queue).RetryDetectionAsync(id));
        queue.Received(1).Enqueue(id, s.Trainer.Id);
        Assert.Equal(TrainingDetectionState.Pending, (await s.Drafts().GetAsync(id))!.Detection);
        Assert.Equal([(id, s.Trainer.Id, false)], await s.Runner(detector).WaitingAsync(CancellationToken.None));
    }

    [Fact]
    public async Task APhotoThatKeepsStoppingTheRun_IsGivenUp()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());

        // Each run is cut short by the app going down; the next start takes the photo up again, as after a crash.
        for (var run = 0; run < TrainingDetectionRunner.MaxAttempts; run++)
        {
            using var shutdown = new CancellationTokenSource();
            var running = s.Runner(new StoppingDetector(shutdown)).RunAsync(id, shutdown.Token);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
            Assert.Equal([(id, s.Trainer.Id, false)], await s.Runner(Detector()).WaitingAsync(CancellationToken.None));
        }

        var detector = Detector(new DetectedHold(0.3, 0.4, 0.05, null, 0.9));
        await s.Runner(detector).RunAsync(id, CancellationToken.None);

        await detector.DidNotReceive().DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>());
        var draft = (await s.Drafts().GetAsync(id))!;
        Assert.Equal(TrainingDetectionState.Failed, draft.Detection);
        Assert.Equal(TrainingDetectionRunner.GaveUpMessage, draft.DetectionError);
        Assert.False(draft.CanRetry);
        Assert.False(await s.Drafts().RetryDetectionAsync(id));
        Assert.Empty(await s.Runner(detector).WaitingAsync(CancellationToken.None));
    }

    [Fact]
    public async Task DetectAgain_CountsTowardsTheLimit()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var failing = Substitute.For<IHoldDetectionService>();
        failing.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).ThrowsAsync(new InvalidOperationException("no model"));

        for (var run = 1; run < TrainingDetectionRunner.MaxAttempts; run++)
        {
            await s.Runner(failing).RunAsync(id, CancellationToken.None);
            Assert.True((await s.Drafts().GetAsync(id))!.CanRetry);
            Assert.True(await s.Drafts().RetryDetectionAsync(id));
        }

        await s.Runner(failing).RunAsync(id, CancellationToken.None);

        Assert.False((await s.Drafts().GetAsync(id))!.CanRetry);
        Assert.False(await s.Drafts().RetryDetectionAsync(id));
    }

    [Fact]
    public async Task ARunCancelledByTheDetector_NotByShutdown_IsAFailure()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).ThrowsAsync(new TaskCanceledException("no recognition slot"));

        await s.Runner(detector).RunAsync(id, CancellationToken.None);

        Assert.Equal(TrainingDetectionState.Failed, (await s.Drafts().GetAsync(id))!.Detection);
    }

    [Fact]
    public async Task AnUpload_IsQueuedForDetection()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var queue = Substitute.For<ITrainingDetectionQueue>();

        var id = await s.Projects(detections: queue).CreateAsync(DrawnPhoto.Jpeg());

        queue.Received(1).Enqueue(id, s.Trainer.Id);
        Assert.False((await s.Drafts().GetAsync(id))!.Editable);
    }

    private static IHoldDetectionService Detector(params DetectedHold[] holds)
    {
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).Returns([.. holds]);
        return detector;
    }
}
