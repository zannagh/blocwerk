// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.Refresh;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>A new wall's first scan with a clear model goes on without a person's confirmation; anything unclear, or a wall that is not new, asks.</summary>
public sealed class ScanGoesOnByItselfTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("scan-by-itself-").FullName;

    public void Dispose() => Directory.Delete(dir, recursive: true);

    [Fact]
    public async Task AClearModel_BecomesTheWallsOwn_AndTheScanIsImported_WithoutAskingAnybody()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);

        await DeliverAsync(s);

        var model = await ActiveModelAsync(h, s);
        Assert.Equal(WallCaptureStatus.Imported, (await s.Scan.CaptureAsync()).Status);
        Assert.Contains(ScanResultImporter.ByItselfNote, model!.Notes, StringComparison.Ordinal);
        Assert.Equal((30, 2, 1), ((await s.WallAsync()).Angle, await SegmentsAsync(h, s), await ModelsAsync(h, s)));
        await s.Scan.Push.DidNotReceiveWithAnyArgs().NotifyWallModelProposedAsync(default);
        Assert.Null(new ScanJobFiles(s.Scan.Files).AskedBecause(s.Scan.ScanId, (await s.Scan.JobAsync()).Id));
    }

    [Fact]
    public async Task AnUnclearModel_WaitsForAPerson_AndSaysWhy()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);

        await s.ProposeAsync();

        await AssertAskedAsync(h, s, ScanAskReason.UnsurePieces, ScanAskReason.ScanEnds);
        await s.Scan.Push.Received(1).NotifyWallModelProposedAsync(s.WallId, ScanAskKind.Choose);
    }

    [Fact]
    public async Task AModelWithNothingToChooseFrom_IsAskedAboutInOtherWords()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);

        await DeliverAsync(s, root => root["quality"]!["checks"]!["warnings"] = new JsonArray("something new"));

        await AssertAskedAsync(h, s, ScanAskReason.Warnings);
        await s.Scan.Push.Received(1).NotifyWallModelProposedAsync(s.WallId, ScanAskKind.Check);
    }

    [Theory]
    [InlineData("segment", ScanAskReason.ContentOnWall)]
    [InlineData("boulder", ScanAskReason.ContentOnWall)]
    [InlineData("hold", ScanAskReason.ContentOnWall)]
    [InlineData("panel photo", ScanAskReason.ContentOnWall)]
    [InlineData("open update", ScanAskReason.OpenUpdate)]
    [InlineData("asked", ScanAskReason.AskedBefore)]
    [InlineData("told", ScanAskReason.AskedBefore)]
    [InlineData("installation admin", ScanAskReason.NotWallAdmin)]
    public async Task AClearModel_StillAsks_WhenTheWallOrTheScanIsNotNew(string what, ScanAskReason reason)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        if (what == "installation admin")
        {
            await ScanConfirmRightsTests.BecomeAsync(h, s.WallId, what);
        }

        await DeliverAsync(s, before: () => ArrangeAsync(h, s, what));

        await AssertAskedAsync(h, s, reason);
        await s.Scan.Push.Received(what == "told" ? 0 : 1).NotifyWallModelProposedAsync(s.WallId, ScanAskKind.Confirm);
    }

    [Fact]
    public async Task WhileAnotherScansModelWaits_AClearOneIsRefused_AndItsResultKept()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);

        await DeliverAsync(s, before: async () =>
        {
            await using var db = h.CreateContext();
            db.WallCaptures.Add(new WallCapture
            {
                WallId = s.WallId, CreatedByUserId = h.Owner.Id, GeometryMode = WallCaptureGeometryMode.Device, Status = WallCaptureStatus.ModelProposed,
            });
            await db.SaveChangesAsync();
        });

        var scan = await s.Scan.CaptureAsync();
        Assert.Equal(WallCaptureStatus.ProcessingFailed, scan.Status);
        Assert.Contains(WallScanProcessService.ProposalWaitsRefusal, scan.Stage, StringComparison.Ordinal);
        Assert.NotNull((await s.Scan.JobAsync()).ResultPath);
        Assert.Equal(0, await ModelsAsync(h, s));
    }

    /// <summary>All the way to live, with nobody asked anywhere: the wall's page is the one place that says what was decided.</summary>
    [Fact]
    public async Task OnTheLiveWall_ItsAdminsReadWhatNobodyChecked_UntilAllIsChecked()
    {
        using var h = new WallTestHarness();
        using var s = await LiveAsync(h);

        var state = await StateAsync(h, s);
        Assert.Equal(22, state.UncheckedHolds);
        var model = state.UncheckedModel!;
        Assert.Equal((30, 1, 3.2, true), (model.AngleDeg, model.PlainSurfaces, model.PlainAreaM2, model.CanStartAgain));
        Assert.Equal([new ClampedSurface("Kickboard", -8, 0)], model.ClampedSurfaces);

        foreach (var (who, told) in new[] { ("admin", true), ("installation admin", true), ("member", false) })
        {
            await ScanConfirmRightsTests.BecomeAsync(h, s.WallId, who);
            state = await StateAsync(h, s);
            Assert.True(told == state.UncheckedModel is not null && state.UncheckedHolds == 22, who);
        }

        await ScanConfirmRightsTests.BecomeAsync(h, s.WallId, "moderator");
        state = await StateAsync(h, s);
        Assert.Equal((true, null), (state.CanLookOver, state.UncheckedModel));

        h.ActingUser = h.Owner;
        await FirstScanGoesLiveTests.LookOver(h).FinishAsync(s.WallId, leaveOpen: false);
        Assert.Null((await StateAsync(h, s)).UncheckedModel);
    }

    /// <summary>Something came onto the wall meanwhile: a person applies, and reads on the review what the live wall would have said.</summary>
    [Fact]
    public async Task WhenItsHoldsWaitInTheReview_TheReviewSaysThatNobodyCheckedTheModel_UntilItIsApplied()
    {
        using var h = new WallTestHarness();
        using var s = await ImportedAsync(h);
        await ArrangeAsync(h, s, "boulder");

        var run = await s.WorkAsync((await s.RunAsync()).Id);
        Assert.Equal(WallRefreshStatus.ReadyToApply, run.Status);
        var model = (await s.Runs.GetCurrentAsync(s.WallId))!.UncheckedModel!;
        Assert.Equal((30, 1, 3.2), (model.AngleDeg, model.PlainSurfaces, model.PlainAreaM2));
        Assert.Equal([new ClampedSurface("Kickboard", -8, 0)], model.ClampedSurfaces);

        await s.ApplyAsync(run.Id);
        Assert.Null((await s.Runs.GetCurrentAsync(s.WallId))?.UncheckedModel);
        Assert.Null((await StateAsync(h, s)).UncheckedModel);
    }

    [Fact]
    public async Task AModelAPersonConfirmed_IsNotNamedOnTheReview()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var id = await s.ImportAsync();
        await ArrangeAsync(h, s, "boulder");

        Assert.Equal(WallRefreshStatus.ReadyToApply, (await s.WorkAsync(id)).Status);
        Assert.Null((await s.Runs.GetCurrentAsync(s.WallId))!.UncheckedModel);
    }

    [Fact]
    public async Task OnTheLiveWall_WhatAnAdminSetSince_IsNotNamed_AndABoulderEndsStartingAgain()
    {
        using var h = new WallTestHarness();
        using var s = await LiveAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.WallSegments.Where(x => x.WallId == s.WallId && x.MarkerSegmentIndex == 1).ExecuteUpdateAsync(x => x.SetProperty(w => w.Angle, 5));
        }

        await ArrangeAsync(h, s, "boulder");

        var model = (await StateAsync(h, s)).UncheckedModel!;
        Assert.Empty(model.ClampedSurfaces);
        Assert.False(model.CanStartAgain);
    }

    [Fact]
    public async Task ADiscardedModel_AsksAgainOnRetry_AlsoWhenTheMarkWasNeverWritten()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await DeliverAsync(s, before: () => ArrangeAsync(h, s, "segment"));
        var jobs = JobsFolder(s);
        Array.ForEach([.. Directory.GetFiles(jobs, "*.asked"), .. Directory.GetFiles(jobs, "*.notified")], File.Delete);
        await using (var db = h.CreateContext())
        {
            await db.WallSegments.Where(x => x.WallId == s.WallId).ExecuteDeleteAsync();
        }

        await s.Scan.Service.DiscardProposalAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);
        await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);

        await AssertAskedAsync(h, s, ScanAskReason.AskedBefore);
    }

    [Fact]
    public async Task WhenStartingAgainCouldNotTakeItBack_APersonIsAsked_AndTheWallIsUntouched()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var angle = (await s.WallAsync()).Angle;

        await DeliverAsync(s, before: async () => Directory.CreateDirectory(Path.Combine(JobsFolder(s), $"{(await s.Scan.JobAsync()).Id:N}.angles")));

        await AssertAskedAsync(h, s, ScanAskReason.NotRecorded);
        Assert.Equal((angle, 0), ((await s.WallAsync()).Angle, await SegmentsAsync(h, s)));
    }

    [Fact]
    public async Task StoppedAfterTheModelIsActive_RetryEndsInOneModelAndOneUpdate()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var actors = s.Scan.Actors.Actors;
        await DeliverAsync(s, before: () =>
        {
            s.Scan.Actors.Actors = null!;
            return Task.CompletedTask;
        });
        Assert.Equal((WallCaptureStatus.ProcessingFailed, 1), ((await s.Scan.CaptureAsync()).Status, await ModelsAsync(h, s)));

        s.Scan.Actors.Actors = actors;
        await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);

        await using var db = h.CreateContext();
        Assert.Equal(
            (WallCaptureStatus.Imported, 1, 1),
            ((await s.Scan.CaptureAsync()).Status, await ModelsAsync(h, s), await db.WallRefreshes.CountAsync(r => r.WallId == s.WallId)));
    }

    [Fact]
    public async Task StartedAgainAfterItWentOnByItself_TheWallIsAsBefore_AndTheSameScanAsks()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Walls.Where(w => w.Id == s.WallId).ExecuteUpdateAsync(x => x.SetProperty(w => w.Angle, 17));
        }

        // As if an earlier try had stopped between the record and the swap.
        await DeliverAsync(s, before: async () => new ScanJobFiles(s.Scan.Files).RecordForStartingAgain(s.Scan.ScanId, (await s.Scan.JobAsync()).Id, 17, 30, [Guid.NewGuid()]));
        var run = await s.WorkAsync((await s.RunAsync()).Id);
        Assert.True(run.Status == WallRefreshStatus.Done, run.Error);

        await s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);
        Assert.Equal((17, 0, 0), ((await s.WallAsync()).Angle, (await s.WallAsync()).CurrentGeneration, await SegmentsAsync(h, s)));

        await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);
        await AssertAskedAsync(h, s, ScanAskReason.StartedAgain);
    }

    private static async Task<WallLookOverState> StateAsync(WallTestHarness h, FirstScanScenario s) =>
        (await FirstScanGoesLiveTests.LookOver(h).GetStateAsync(s.WallId))!;

    private static async Task ArrangeAsync(WallTestHarness h, FirstScanScenario s, string what)
    {
        var (files, job) = (new ScanJobFiles(s.Scan.Files), (await s.Scan.JobAsync()).Id);
        await using var db = h.CreateContext();
        switch (what)
        {
            case "segment": db.WallSegments.Add(new WallSegment { WallId = s.WallId, Name = "Mine" }); break;
            case "boulder": db.Boulders.Add(new Boulder { WallId = s.WallId, Name = "Draft", CreatedByUserId = h.Owner.Id, IsDraft = true }); break;
            case "hold": db.Holds.Add(new Hold { WallId = s.WallId, X = 0.5, Y = 0.5, Radius = 0.01 }); break;
            case "panel photo": db.WallPanels.Add(new WallPanel { WallId = s.WallId, Photo = [7], PhotoContentType = "image/jpeg" }); break;
            case "open update": db.WallRefreshes.Add(new WallRefresh { WallId = s.WallId, CreatedByUserId = h.Owner.Id, Status = WallRefreshStatus.Running }); break;
            case "asked": files.RecordAsked(s.Scan.ScanId, job, []); break;
            case "told": files.RecordProposalNotified(s.Scan.ScanId, job); break;
        }

        await db.SaveChangesAsync();
    }

    private static async Task AssertAskedAsync(WallTestHarness h, FirstScanScenario s, params ScanAskReason[] reasons)
    {
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
        Assert.Null(await ActiveModelAsync(h, s));
        Assert.Equal(reasons.Select(r => r.ToString()), (await s.Scan.Service.GetProposalAsync(s.WallId, s.Scan.ScanId, CancellationToken.None)).AskedBecause);
    }

    private static string JobsFolder(FirstScanScenario s) =>
        Path.GetFullPath(Path.Combine(new ScanJobFiles(s.Scan.Files).UnpackFolder(s.Scan.ScanId, Guid.Empty), "..", "..", "jobs"));

    private static async Task<WallGeometryModel?> ActiveModelAsync(WallTestHarness h, FirstScanScenario s)
    {
        await using var db = h.CreateContext();
        return await db.WallGeometryModels.AsNoTracking().SingleOrDefaultAsync(m => m.WallId == s.WallId && m.IsActive);
    }

    private static async Task<int> ModelsAsync(WallTestHarness h, FirstScanScenario s)
    {
        await using var db = h.CreateContext();
        return await db.WallGeometryModels.CountAsync(m => m.WallId == s.WallId);
    }

    private static async Task<int> SegmentsAsync(WallTestHarness h, FirstScanScenario s)
    {
        await using var db = h.CreateContext();
        return await db.WallSegments.CountAsync(x => x.WallId == s.WallId);
    }

    /// <summary>A wall that went live by itself: a plain surface was left out, and its kickboard was measured leaning back.</summary>
    private async Task<FirstScanScenario> LiveAsync(WallTestHarness h)
    {
        var s = await ImportedAsync(h);
        var run = await s.WorkAsync((await s.RunAsync()).Id);
        Assert.True(run.Status == WallRefreshStatus.Done, run.Error);
        return s;
    }

    /// <summary>The same before the worker takes the update up.</summary>
    private async Task<FirstScanScenario> ImportedAsync(WallTestHarness h)
    {
        var s = await FirstScanScenario.CreateAsync(h);
        await DeliverAsync(s, root =>
        {
            root["quality"]!["scan"]!["leftOut"]!.AsArray().Add(new JsonObject { ["reason"] = ScanModelClarity.Plain, ["areaM2"] = 3.2 });
            root["segments"]![1]!["measuredAngleDeg"] = -8.0;
        });
        return s;
    }

    /// <summary>Processes the scan and delivers a result whose model is clear, changed by <paramref name="change"/>.</summary>
    private async Task DeliverAsync(FirstScanScenario s, Action<JsonObject>? change = null, Func<Task>? before = null)
    {
        await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);
        var zip = ScanResultZip.Pipeline(new ScanJobFiles(s.Scan.Files).Read(await s.Scan.JobAsync()));
        zip.Files[ScanResultChecks.CreatedModelFile] = Encoding.UTF8.GetBytes(ScanCreatedModelSample.Clear(change));
        if (before is not null)
        {
            await before();
        }

        await s.Scan.Service.UploadResultAsync(s.WallId, s.Scan.ScanId, File.OpenRead(zip.Write(Path.Combine(dir, $"{Guid.NewGuid():N}.zip"))), CancellationToken.None);
    }
}
