// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Scan.Progress;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Refresh;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>What becomes of a scan's update after the import: the real import, the real update worker, and the wall page's line.</summary>
internal sealed class ScanLineScenario
{
    private readonly WallTestHarness harness;
    private readonly ScanImportScenario scan;
    private readonly WallRefreshProcessor processor;

    public ScanLineScenario(WallTestHarness harness, ScanImportScenario scan)
    {
        this.harness = harness;
        this.scan = scan;
        processor = new WallRefreshProcessor(
            harness.RootContextFactory, scan.Actors, new PanelPhotoPicker(Substitute.For<IImageAlignmentService>()), scan.Files,
            NullLogger<WallRefreshProcessor>.Instance);
    }

    private Guid WallId => scan.Wall.WallId;

    /// <summary>Imports the runner's result, which opens the update run.</summary>
    public async Task<Guid> ImportAsync() =>
        (await scan.Service.UploadResultAsync(WallId, scan.ScanId, scan.ResultZip(), CancellationToken.None)).RefreshId!.Value;

    /// <summary>The worker takes the run up and prepares its review.</summary>
    public async Task PrepareAsync(Guid run)
    {
        await processor.ProcessAsync(run, CancellationToken.None);
        Assert.Equal((WallRefreshStatus.ReadyToApply, (string?)null), await StatusAsync(run));
    }

    /// <summary>
    /// The worker takes the run up and cannot save what it found, so it gives the run up as it does in the app: with a sentence
    /// written for people, or with <paramref name="failure"/>.
    /// </summary>
    public async Task FailAsync(Guid run, Exception? failure = null)
    {
        var actors = scan.Actors.Actors;
        scan.Actors.Actors = actors with { Sessions = new FailingDecisionSessions(actors.Sessions, failure ?? new UserFacingException("The decisions could not be saved.")) };
        await processor.ProcessAsync(run, CancellationToken.None);
        scan.Actors.Actors = actors;
        Assert.Equal(WallRefreshStatus.Failed, (await StatusAsync(run)).Status);
        Assert.Null(await actors.Sessions.GetOpenSessionAsync(WallId));
    }

    /// <summary>Nobody comes for more than a day; then the hourly sweep looks.</summary>
    public async Task LeaveForADayAsync() =>
        Assert.Equal(1, await processor.DiscardStaleAsync(DateTimeOffset.UtcNow.AddHours(25), CancellationToken.None));

    /// <summary>An admin applies the update in the step-by-step review, which tells the run nothing.</summary>
    public async Task ApplyStepByStepAsync(bool prepared)
    {
        if (!prepared)
        {
            await scan.Wall.RecordAsync(await scan.Wall.Service.ResumeAsync(WallId));
        }

        await scan.Wall.ApplyAsync();
        await using var db = harness.CreateContext();
        Assert.Equal(WallUpdateSessionStatus.Promoted, (await db.WallUpdateSessions.AsNoTracking().SingleAsync(s => s.WallId == WallId)).Status);
    }

    /// <summary>The worker takes up a run whose update is gone already, so it fails.</summary>
    public async Task FailLateAsync(Guid run)
    {
        await processor.ProcessAsync(run, CancellationToken.None);
        Assert.Equal(WallRefreshStatus.Failed, (await StatusAsync(run)).Status);
    }

    /// <summary>An admin throws the update away in the step-by-step review and then presses Apply on the update's page.</summary>
    public async Task DiscardStepByStepAsync(Guid run)
    {
        await scan.Wall.Service.DiscardAsync(WallId);
        await using (var db = harness.CreateContext())
        {
            await db.WallRefreshes.Where(r => r.Id == run).ExecuteUpdateAsync(x => x.SetProperty(r => r.Status, WallRefreshStatus.Applying));
        }

        await processor.ProcessAsync(run, CancellationToken.None);
        Assert.Equal(WallRefreshStatus.Done, (await StatusAsync(run)).Status);
    }

    /// <summary>Takes everything live off the wall: it is as empty as a new one.</summary>
    public async Task EmptyTheWallAsync()
    {
        await using var db = harness.CreateContext();
        await db.Boulders.IgnoreQueryFilters().Where(b => b.WallId == WallId).ExecuteDeleteAsync();
        await db.Holds.IgnoreQueryFilters().Where(x => x.WallId == WallId).ExecuteDeleteAsync();
        await db.WallPanels.IgnoreQueryFilters().Where(p => p.WallId == WallId).ExecuteDeleteAsync();
        var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == WallId);
        (wall.Photo, wall.CurrentGeneration) = (null, 0);
        await db.SaveChangesAsync();
    }

    public async Task ActAsMemberAsync()
    {
        var user = new User { Identifier = "member@test", DisplayName = "Member" };
        await using var db = harness.CreateContext();
        db.AddRange(user, new WallMember { WallId = WallId, UserId = user.Id, Role = WallRole.Member });
        await db.SaveChangesAsync();
        harness.ActingUser = user;
    }

    public Task<ScanProgress?> ReadAsync()
    {
        var jobs = Substitute.For<IJobProgressReader>();
        jobs.ReadAsync(Arg.Any<JobProgressScope>(), Arg.Any<CancellationToken>()).Returns(new JobProgressSnapshot(DateTimeOffset.UtcNow, 0, []));
        return new ScanProgressService(harness.DbContextFactory, harness.CurrentUser, jobs, scan.Files).GetAsync(WallId, CancellationToken.None);
    }

    private async Task<(WallRefreshStatus Status, string? Error)> StatusAsync(Guid run)
    {
        await using var db = harness.CreateContext();
        var row = await db.WallRefreshes.AsNoTracking().SingleAsync(r => r.Id == run);
        return (row.Status, row.Error);
    }
}
