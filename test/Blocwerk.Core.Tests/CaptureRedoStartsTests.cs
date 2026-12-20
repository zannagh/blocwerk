// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.FollowUp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Re-render runs count as started until they end: a graceful shutdown takes the count back, and a mark
/// whose runs keep not ending is dropped with a note instead of being queued again forever.
/// </summary>
public class CaptureRedoStartsTests
{
    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public async Task AMarkWhoseRunsKeepNotEnding_IsDroppedWithANote(int starts, bool queued)
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        var captureId = await FinishedAsync(s);
        await using (var db = h.CreateContext())
        {
            var capture = await db.WallCaptures.SingleAsync(c => c.Id == captureId);
            var record = CaptureFollowUpRecord.Parse(capture.FollowUpJson);

            capture.TexturesJobId = CaptureTextureOutcome.RerenderMark + "job";
            capture.FollowUpJson = (record with { RerenderStarts = starts }).ToJson();

            await db.SaveChangesAsync();
        }

        var requeued = await new WallTextureRerenderWorker(s.TextureQueue, s.Processor, h.RootContextFactory, NullLogger<WallTextureRerenderWorker>.Instance)
                .RequeueStuckAsync(CancellationToken.None);

        Assert.Equal(queued ? 1 : 0, requeued);
        await using var read = h.CreateContext();
        Assert.Equal(queued, await CaptureRedoMarks.AnyOnWallAsync(read, h.WallId));
        if (!queued)
        {
            Assert.Contains("did not finish in several tries", (await s.Service.GetCaptureAsync(captureId))!.FollowUpNote);
        }
    }

    [Fact]
    public async Task ARerenderRun_CountsWhileItRuns_AndAGracefulShutdownTakesItBack()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        var captureId = await FinishedAsync(s);
        s.Client.NeverFinish.Add("textures");
        Assert.Empty(await s.Service.RerenderTexturesAsync(captureId));

        using var shutdown = new CancellationTokenSource();
        var run = Task.Run(() => s.Processor.RerenderTexturesAsync(captureId, shutdown.Token));
        for (var i = 0; i < 400 && (await RecordAsync(h, captureId)).RerenderStarts == 0; i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(1, (await RecordAsync(h, captureId)).RerenderStarts);
        await shutdown.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        Assert.Equal(0, (await RecordAsync(h, captureId)).RerenderStarts);
        await using var db = h.CreateContext();
        Assert.True(await CaptureRedoMarks.AnyOnWallAsync(db, h.WallId));
    }

    private static async Task<Guid> FinishedAsync(CaptureScenario s)
    {
        var captureId = await s.StartCaptureAsync();
        Assert.Equal(captureId, await s.Queue.DequeueAsync(CancellationToken.None));
        await s.Processor.ProcessAsync(captureId, CancellationToken.None);
        return captureId;
    }

    private static async Task<CaptureFollowUpRecord> RecordAsync(WallTestHarness h, Guid captureId)
    {
        await using var db = h.CreateContext();
        return CaptureFollowUpRecord.Parse(await db.WallCaptures.Where(c => c.Id == captureId).Select(c => c.FollowUpJson).SingleAsync());
    }
}
