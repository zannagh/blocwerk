// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Gating;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Redetect;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>A cancelled re-detect stops: it leaves the queue for the detector, and does no work after the detector.</summary>
public sealed class PanelRedetectCancelTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly string modelFile = Path.Combine(Path.GetTempPath(), $"holds-model-{Guid.NewGuid():N}.onnx");

    public PanelRedetectCancelTests() => File.WriteAllBytes(modelFile, [1, 2, 3, 4]);

    public void Dispose() => File.Delete(modelFile);

    [Fact]
    public async Task CancelledWhileItsRunnerJobIsQueued_TheJobIsCancelled_AndTheAppDoesNotDetect()
    {
        using var h = new WallTestHarness();
        using var f = await FakeRecognitionClaimant.FixtureAsync(h, RecognitionMode.Queue);
        await FakeRecognitionClaimant.CreateAsync(f);
        var panelId = await AddPanelAsync(h);
        var detector = FakeRecognitionClaimant.Detector(f, h.HoldDetection, modelFile);
        var service = new PanelRedetectService(
            h.DbContextFactory, h.CurrentUser, detector, new HoldSamenessOptions(), NullLogger<PanelRedetectService>.Instance);
        using var cancel = new CancellationTokenSource();

        var plan = service.PlanAsync(h.WallId, panelId, cancel.Token);
        var job = Assert.Single(await FakeRecognitionClaimant.QueuedAsync(f, call: plan));
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plan.WaitAsync(Patience));
        Assert.Equal(GpuJobStatus.Cancelled, (await f.RowAsync(job.Id)).Status);
        await h.HoldDetection.DidNotReceiveWithAnyArgs().DetectHoldsAsync(default!, default);
    }

    [Fact]
    public async Task CancelledWhileWaitingForADetectorSlot_ItNeverDetects()
    {
        using var h = new WallTestHarness();
        var panelId = await SeedPanelAsync(h);
        using var gate = new ImageRecognitionGate(1, TimeSpan.FromMinutes(1), NullLogger.Instance);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var busy = HoldTheOnlySlotAsync(gate, release.Task);
        using var cancel = new CancellationTokenSource();

        var plan = Service(h, gate).PlanAsync(h.WallId, panelId, cancel.Token);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plan.WaitAsync(Patience));
        await h.HoldDetection.DidNotReceive().DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>());
        release.SetResult(0);
        await busy;
    }

    [Fact]
    public async Task CancelledWhileDetecting_ItDoesNotGoOnToOutline()
    {
        using var h = new WallTestHarness();
        var panelId = await SeedPanelAsync(h);
        using var cancel = new CancellationTokenSource();
        h.HoldDetection.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).Returns(_ =>
        {
            cancel.Cancel();
            return Task.FromResult(new List<DetectedHold> { new(0.5, 0.5, 0.02, null, 0.9) });
        });
        var enrichment = Substitute.For<IHoldEnrichmentService>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => RedetectRun.Service(h, enrichment).PlanAsync(h.WallId, panelId, cancel.Token));

        await enrichment.DidNotReceiveWithAnyArgs().EnrichAsync(default!, default!, default);
    }

    [Fact]
    public async Task CancelledWhileOutlining_TheCancellationReachesTheCaller()
    {
        using var h = new WallTestHarness();
        var panelId = await SeedPanelAsync(h);
        RedetectRun.Detects(h, new DetectedHold(0.5, 0.5, 0.02, null, 0.9));
        using var cancel = new CancellationTokenSource();
        var enrichment = Substitute.For<IHoldEnrichmentService>();
        enrichment.EnrichAsync(Arg.Any<BlocwerkDbContext>(), Arg.Any<HoldEnrichmentRequest>(), Arg.Any<CancellationToken>())
            .Returns<Task<HoldEnrichmentSummary>>(call =>
            {
                cancel.Cancel();
                call.Arg<CancellationToken>().ThrowIfCancellationRequested();
                return Task.FromResult(HoldEnrichmentSummary.None);
            });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => RedetectRun.Service(h, enrichment).PlanAsync(h.WallId, panelId, cancel.Token));
    }

    private static PanelRedetectService Service(WallTestHarness h, IImageRecognitionGate gate) => new(
        h.DbContextFactory, h.CurrentUser, h.HoldDetection, new HoldSamenessOptions(), NullLogger<PanelRedetectService>.Instance,
        recognitionGate: gate);

    // In its own method: the gate remembers the holder in the async flow, which must not be the test's own.
    private static Task<int> HoldTheOnlySlotAsync(IImageRecognitionGate gate, Task<int> until) =>
        gate.RunAsync("test", () => until);

    private static async Task<Guid> SeedPanelAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0, generation: 0);
        return await AddPanelAsync(h);
    }

    private static async Task<Guid> AddPanelAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var panel = new WallPanel
        {
            WallId = h.WallId, Col = 0, Row = 0, Generation = 0, Photo = PanelCropFixture.Jpeg(40, 30), PhotoContentType = "image/jpeg",
        };
        db.WallPanels.Add(panel);
        await db.SaveChangesAsync();
        return panel.Id;
    }
}
