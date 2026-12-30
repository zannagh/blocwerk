// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit.Abstractions;

namespace Blocwerk.Core.Tests;

public sealed class InitialHoldDetectionTests(ITestOutputHelper output)
{
    [Fact]
    public async Task OwnWallKioskCannotRetry()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(0);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);
        var service = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog,
            NullLogger<WallService>.Instance, kiosk);
        await Assert.ThrowsAsync<KioskRestrictedException>(() => service.RetryInitialDetectionAsync(h.WallId));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task OutlineOutlivesSubmit(bool fail, bool replace)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(0);
        using var jobs = new HoldSearchJobs();
        var outline = new TaskCompletionSource<HoldEnrichmentSummary>(TaskCreationOptions.RunContinuationsAsynchronously);
        var outlining = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enrichment = Substitute.For<IHoldEnrichmentService>();
        enrichment.EnrichAsync(Arg.Any<BlocwerkDbContext>(), Arg.Any<HoldEnrichmentRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                outlining.TrySetResult();
                return outline.Task;
            });
        h.HoldDetection.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>())
            .Returns(fail ? [new DetectedHold(0.5, 0.5, 0.05, null, 0.8)] : Enumerable.Range(0, 835)
                .Select(i => new DetectedHold((i % 40 + 0.5) / 40, (i / 40 + 0.5) / 21, 0.01, null, 0.8)).ToList());
        var logger = new CapturingLogger<WallService>();
        var previews = new RecognitionPreviews();
        var worker = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog,
            logger, holdEnrichment: enrichment, previews: previews);
        using var provider = new ServiceCollection().AddSingleton<IWallService>(worker).BuildServiceProvider();
        var service = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog,
            NullLogger<WallService>.Instance, searchJobs: jobs, scopeFactory: provider.GetRequiredService<IServiceScopeFactory>());
        var key = Guid.NewGuid();
        var photo = HoldColors.HoldColorTestPhoto.BuildJpeg((0.5, 0.5, 0.05, HoldColors.HoldColorTestPhoto.Red));
        using var circuit = new CancellationTokenSource();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var submissions = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            service.CreateFromFormAsync(key, "Photo", null, 0, photo, "image/jpeg", true, circuit.Token))).WaitAsync(TimeSpan.FromSeconds(8));
        circuit.Cancel();
        await using var db = h.CreateContext();
        Assert.Equal(photo, (await db.WallPanels.SingleAsync(p => p.WallId == key)).Photo);
        output.WriteLine($"Photo readable after {watch.ElapsedMilliseconds} ms");
        Assert.All(submissions, wall => Assert.Equal(key, wall.Id));
        Assert.True(jobs.Get(key)!.Active);
        if (replace)
        {
            await outlining.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await db.WallPanels.Where(p => p.WallId == key)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.PhotoRevision, p => p.PhotoRevision + 1));
        }

        // The holds can be watched before they are stored.
        await outlining.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var watched = previews.Read(key)!;
        Assert.Equal((RecognitionPreviewStage.Outlining, fail ? 1 : 835), (watched.Stage, watched.Holds.Count));

        outline.SetResult(new HoldEnrichmentSummary { Failed = fail });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        while (jobs.Get(key)!.Active)
        {
            await Task.Delay(20, timeout.Token);
        }

        Assert.Equal(fail ? "failed" : "succeeded", jobs.Get(key)!.State);
        var ended = previews.Read(key)!;
        Assert.Equal(fail || replace ? RecognitionPreviewStage.Failed : RecognitionPreviewStage.Done, ended.Stage);
        Assert.Equal(fail || replace ? 0 : 835, ended.Holds.Count);
        Assert.Equal(fail || replace ? 0 : 835, await db.Holds.CountAsync(h => h.WallId == key));
        if (replace)
        {
            Assert.False(await WallService.PendingPanels(db).AnyAsync(p => p.WallId == key));
            return;
        }

        if (!fail)
        {
            output.WriteLine(Assert.Single(logger.Lines.Where(l => l.Message.Contains("held the write lock"))).Message);
        }
        if (fail)
        {
            enrichment.EnrichAsync(Arg.Any<BlocwerkDbContext>(), Arg.Any<HoldEnrichmentRequest>(), Arg.Any<CancellationToken>())
                .Returns(HoldEnrichmentSummary.None);
            using var restartedJobs = new HoldSearchJobs();
            var restarted = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog,
                NullLogger<WallService>.Instance, searchJobs: restartedJobs, scopeFactory: provider.GetRequiredService<IServiceScopeFactory>());
            using var restartProvider = new ServiceCollection().AddSingleton<IWallService>(restarted).BuildServiceProvider();
            using var resumer = new InitialPhotoResumer(h.RootContextFactory, restartProvider.GetRequiredService<IServiceScopeFactory>(),
                restartedJobs, NullLogger<InitialPhotoResumer>.Instance);
            await resumer.StartAsync(timeout.Token);
            await resumer.ExecuteTask!.WaitAsync(timeout.Token);

            Assert.Equal("succeeded", restartedJobs.Get(key)!.State);
            Assert.Equal(1, await db.Holds.CountAsync(h => h.WallId == key && h.Color == "red"));
        }

        Assert.Null(await db.WallPanels.Where(p => p.WallId == key).Select(p => p.PendingDetectionRevision).SingleAsync());
    }
}
