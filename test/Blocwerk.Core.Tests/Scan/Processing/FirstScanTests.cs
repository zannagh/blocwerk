// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>A scan as a wall's first content: no photo is needed before, and every hold it finds is new.</summary>
public sealed class FirstScanTests
{
    [Fact]
    public async Task AWallWithoutAPhoto_GetsItsPhotosAndHolds_FromTheKeptResultToApply()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();

        // The import stops once, so the result is kept and Retry brings it in, without a new run.
        s.Scan.Actors.During = () => throw new InvalidOperationException("stopped");
        var stopped = await s.ConfirmAsync();
        Assert.Equal(WallCaptureStatus.ProcessingFailed, stopped.Status);
        var job = (await s.Scan.JobAsync()).Id;
        s.Scan.Actors.During = null;
        Assert.Equal(job, await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None));
        var capture = await s.Scan.CaptureAsync();
        Assert.True(capture.Status == WallCaptureStatus.Imported, capture.Error);

        var run = await s.RunAsync();
        await s.Processor.ProcessAsync(run.Id, CancellationToken.None);
        run = await s.RunAsync();
        Assert.True(run.Status == WallRefreshStatus.ReadyToApply, run.Error);
        Assert.True(await s.Runs.IsFirstSetupAsync(s.WallId));
        var summary = (await s.Runs.PeekCurrentAsync(s.WallId))!.Summary!;
        Assert.Null(summary.FullRevision);
        Assert.Equal((11, 11, 0, 0, 0), (summary.NewHolds, summary.OverlapLinks, summary.Refound, summary.KeptInPlace, summary.ChecksOpen));

        await s.ApplyAsync(run.Id);

        var wall = await s.WallAsync();
        Assert.Equal((1, true), (wall.CurrentGeneration, wall.Photo is { Length: > 0 }));
        var live = await s.LiveHoldsAsync();
        Assert.Equal((11, 11), (live.Count(x => x.Col == 0), live.Count(x => x.Col == 1)));
        await using var db = h.CreateContext();
        Assert.Equal(11, await db.HoldLinks.CountAsync(l => l.WallId == s.WallId));
        Assert.Empty(await db.WallResets.Where(r => r.WallId == s.WallId).ToListAsync());
        Assert.False((await db.WallUpdateSessions.SingleAsync(x => x.WallId == s.WallId)).FullRevision);
    }

    [Fact]
    public async Task AnUnsurePairOnTheFirstPhotos_IsLinked_AndAskedAbout()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h, new OneUnsurePairMatcher());
        await s.ProposeAsync();
        await s.ConfirmAsync();
        var run = await s.RunAsync();
        await s.Processor.ProcessAsync(run.Id, CancellationToken.None);

        await s.ApplyAsync(run.Id);

        Assert.Equal(22, (await s.LiveHoldsAsync()).Count);
        await using var db = h.CreateContext();
        Assert.Equal(11, await db.HoldLinks.CountAsync(l => l.WallId == s.WallId));
        var finding = Assert.Single(await db.WallLookOverFindings.Where(f => f.WallId == s.WallId).ToListAsync());
        Assert.Equal(LookOverFindingKind.UnsureLink, finding.Kind);
    }

    [Fact]
    public async Task TheFirstUpdateOfAWall_HasNothingToGoBackTo_SoNoUndoIsOffered()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        await s.ConfirmAsync();
        var run = await s.RunAsync();
        await s.Processor.ProcessAsync(run.Id, CancellationToken.None);
        await s.ApplyAsync(run.Id);

        var undo = new WallUndoService(h.DbContextFactory, h.CurrentUser, NullLogger<WallUndoService>.Instance);
        Assert.Null(await undo.PreviewAsync(s.WallId));

        await using var db = h.CreateContext();
        var record = await db.WallUpdateRecords.SingleAsync(r => r.WallId == s.WallId);
        Assert.NotNull(record.AfterJson);
        await Assert.ThrowsAsync<UserFacingException>(() => undo.UndoAsync(s.WallId, record.Id, "any"));

        Assert.Equal(22, (await s.LiveHoldsAsync()).Count);
    }

    [Fact]
    public async Task AWallWithHoldsButNoPhoto_IsStillRefused()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            db.Holds.Add(new Hold { WallId = s.WallId, X = 0.5, Y = 0.5, Radius = 0.01, Generation = 0 });
            await db.SaveChangesAsync();
        }

        await s.ProposeAsync();
        var outcome = await s.ConfirmAsync();

        Assert.Equal(WallCaptureStatus.ProcessingFailed, outcome.Status);
        Assert.Equal(WallBigUpdateService.HoldsWithoutPhoto, (await s.Scan.CaptureAsync()).Error);
    }
}
