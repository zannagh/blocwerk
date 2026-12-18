using Blocwerk.Core.Capture;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A crash between "model imported and activated" and "model id recorded on the capture" must not
/// import (and activate, and invalidate) a second model on resume; and a clean shutdown — a deploy —
/// must not eat into the capture's attempt budget.
/// </summary>
public class CaptureResumeIdempotencyTests
{
    [Fact]
    public async Task CrashAfterImport_ResumesFromTheImportedModel_InsteadOfImportingAgain()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);
        await s.Processor.ProcessAsync(captureId, CancellationToken.None);
        Guid modelId;
        await using (var db = h.CreateContext())
        {
            modelId = (await db.WallGeometryModels.SingleAsync()).Id;
            var capture = await db.WallCaptures.SingleAsync();
            capture.Status = WallCaptureStatus.Solving;
            capture.GeometryModelId = null;
            capture.TexturesJobId = null;
            capture.Attempts = 1;
            await db.SaveChangesAsync();
        }

        var solveSubmissions = s.Client.MultipartSubmissions.Count(j => j.Kind == "solve-sfm");
        s.Client.Forgotten.Add((await ReadAsync(h)).SolveJobId!);

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        await using var read = h.CreateContext();
        var model = await read.WallGeometryModels.SingleAsync();
        Assert.Equal(modelId, model.Id);
        Assert.True(model.IsActive);
        Assert.Equal($"capture {captureId:N}", model.Source);
        var resumed = await read.WallCaptures.SingleAsync();
        Assert.Equal(WallCaptureStatus.Succeeded, resumed.Status);
        Assert.Equal(modelId, resumed.GeometryModelId);
        Assert.Equal(solveSubmissions, s.Client.MultipartSubmissions.Count(j => j.Kind == "solve-sfm"));
    }

    [Fact]
    public async Task CleanShutdown_MidSolve_DoesNotCountAsAnAttempt()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);
        s.Client.NeverFinish.Add("solve-sfm");
        using var shutdown = new CancellationTokenSource();
        var run = s.Processor.ProcessAsync(captureId, shutdown.Token);

        // Mid-solve means the job is running and its id is saved; a fixed delay missed that on a busy machine.
        await WaitUntilAsync(h, c => c.SolveJobId is not null);
        await shutdown.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        var capture = await ReadAsync(h);
        Assert.Equal(0, capture.Attempts);
        Assert.Equal(WallCaptureStatus.Solving, capture.Status);
        Assert.NotNull(capture.SolveJobId);
    }

    [Fact]
    public async Task AShutdownBetweenSubmitAndSave_KeepsTheJobId_AndTheResumeSendsNoSecondSolve()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);
        using var shutdown = new CancellationTokenSource();
        s.Client.Submitted = kind =>
        {
            if (kind == "solve-sfm")
            {
                shutdown.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => s.Processor.ProcessAsync(captureId, shutdown.Token));
        Assert.NotNull((await ReadAsync(h)).SolveJobId);

        s.Client.Submitted = null;
        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        Assert.Equal(WallCaptureStatus.Succeeded, (await ReadAsync(h)).Status);
        Assert.Single(s.Client.MultipartSubmissions, j => j.Kind == "solve-sfm");
    }

    [Fact]
    public async Task ManyDeploysDuringOneSolve_NeverFailTheCapture()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);
        s.Client.NeverFinish.Add("solve-sfm");
        for (var deploy = 0; deploy < s.Options.MaxAttempts + 2; deploy++)
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => s.Processor.ProcessAsync(captureId, shutdown.Token));
        }

        s.Client.NeverFinish.Clear();
        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        Assert.Equal(WallCaptureStatus.Succeeded, (await ReadAsync(h)).Status);
    }

    private static async Task WaitUntilAsync(WallTestHarness h, Func<WallCapture, bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!done(await ReadAsync(h)))
        {
            Assert.True(DateTime.UtcNow < until, "the capture did not get there within 30 s");
            await Task.Delay(10);
        }
    }

    private static async Task<WallCapture> ReadAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.WallCaptures.AsNoTracking().SingleAsync();
    }
}
