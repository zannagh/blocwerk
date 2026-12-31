// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;
using Blocwerk.Core.Runners;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>In the app's own mode, an own runner that dies with a job must not leave anybody waiting for it.</summary>
public sealed class OwnRunnerStallTests : IDisposable
{
    private readonly string modelFile = Path.Combine(Path.GetTempPath(), $"bw-stall-{Guid.NewGuid():N}.onnx");

    public OwnRunnerStallTests() => File.WriteAllText(modelFile, "model");

    public void Dispose() => File.Delete(modelFile);

    [Fact]
    public async Task ABackgroundCall_FallsBackToTheApp_WhenTheOwnRunnerDiesWithTheJob()
    {
        using var h = new WallTestHarness();
        using var f = await FakeRecognitionClaimant.FixtureAsync(h, RecognitionMode.InProcess);
        var own = await f.RunnerAsync("own");
        var caller = new RecognitionCaller(f.Queue, NullLogger<RecognitionCaller>.Instance)
        {
            BackgroundSlice = TimeSpan.FromMilliseconds(50),
        };
        using var wall = RecognitionWallScope.Begin(h.WallId);

        var call = caller.RunAsync(
            RecognitionKinds.Markers, RecognitionLane.Background, null, [RecognitionParts.Request(new { })], null,
            _ => "from the runner", CancellationToken.None);
        var job = Assert.Single(await FakeRecognitionClaimant.QueuedAsync(f, call: call));
        await DieWithTheJobAsync(f, own);

        Assert.Null(await call.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(GpuJobStatus.Cancelled, (await f.RowAsync(job.Id)).Status);
    }

    [Fact]
    public async Task ACapturesHoldSearch_StopsWaiting_WhenTheOwnRunnerDiesWithTheJob()
    {
        using var h = new WallTestHarness();
        using var f = await FakeRecognitionClaimant.FixtureAsync(h, RecognitionMode.InProcess);
        var context = await RunnerHoldDetectionTests.SeedAsync(f.Runners);
        var own = await f.RunnerAsync("own");

        var search = Detection(f).DetectAsync(context, CancellationToken.None);
        var job = Assert.Single(await FakeRecognitionClaimant.QueuedAsync(f, call: search));
        await DieWithTheJobAsync(f, own);

        Assert.Null(await search.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(GpuJobStatus.Cancelled, (await f.RowAsync(job.Id)).Status);
    }

    private static async Task DieWithTheJobAsync(RecognitionFixture f, GpuRunner runner)
    {
        Assert.NotNull(await f.Queue.TryClaimAsync(runner, CancellationToken.None));
        f.Clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(1, await f.Queue.SweepAsync(CancellationToken.None));
    }

    private QueuedCaptureHoldDetection Detection(RecognitionFixture f)
    {
        var settings = new BlocwerkSettings();
        settings.HoldDetection.ModelPath = modelFile;
        var models = new RunnerHoldDetection(
            f.Runners.Queue, f.Runners.Files, f.Harness.RootContextFactory, settings, NullLogger<RunnerHoldDetection>.Instance, f.Clock);
        return new QueuedCaptureHoldDetection(
            f.Queue, models, f.Runners.Queue, f.Runners.Files, settings, NullLogger<QueuedCaptureHoldDetection>.Instance, f.Clock)
        {
            Slice = TimeSpan.FromMilliseconds(50),
        };
    }
}
