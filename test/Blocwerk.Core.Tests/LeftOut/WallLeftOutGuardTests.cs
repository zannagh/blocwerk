// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Scan.Processing;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.LeftOut;

/// <summary>What adding a left-out piece must not overwrite, undo or make useless, and when it does not guess.</summary>
public class WallLeftOutGuardTests
{
    [Fact]
    public async Task AfterTheLastSurfaceWasDropped_TheAddedPieceLeavesItsSegmentAlone()
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        await s.Service(h).DropSurfaceAsync(h.WallId, "1");
        var state = (await s.Service(h).GetAsync(h.WallId))!;

        var name = await s.Service(h).AddAsync(h.WallId, "u0", state.ModelId);

        Assert.Equal(("Surface 2", "Surface 2"), (name, Assert.Single(state.Pieces).NewName));
        await using var db = h.CreateContext();
        var segments = await db.WallSegments.Where(x => x.WallId == h.WallId).OrderBy(x => x.SortOrder).ToListAsync();
        Assert.Equal(["Main surface", "Kickboard", "Surface 2"], segments.Select(x => x.Name));
        Assert.Equal([0, 1, 2], segments.Select(x => x.MarkerSegmentIndex!.Value));
    }

    [Fact]
    public async Task ACorrection_ThatReadTheModelBeforeAPieceWasAdded_IsRefused()
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        var slow = s.Service(h);
        slow.BeforeStore = () => s.AddAsync(h);

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => slow.DropSurfaceAsync(h.WallId, "1"));

        Assert.Equal(WallGeometryCorrectionService.ModelMovedOn, refusal.Message);
        Assert.Equal("correction add", (await LeftOutScenario.ActiveAsync(h)).Source);
    }

    [Fact]
    public async Task AScanStart_ThatReadTheModelBeforeAPieceWasAdded_IsRefused()
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        await LeftOutScenario.AddPlaceableHoldsAsync(h);
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync(withModel: false, seed: false);
        p.Service.BeforeSave = () => s.AddAsync(h);

        await Assert.ThrowsAsync<ScanUploadException>(() => p.Service.StartAsync(h.WallId, scanId, null, CancellationToken.None));

        await using var db = h.CreateContext();
        Assert.False(await db.GpuJobs.IgnoreQueryFilters().AnyAsync());
        Assert.Equal(WallCaptureStatus.Received, (await p.CaptureAsync(scanId)).Status);
        Assert.Empty(p.StoredZips());
    }

    [Theory]
    [InlineData(GpuJobStatus.Succeeded, LeftOutBlock.KeptResult)]
    [InlineData(GpuJobStatus.Failed, LeftOutBlock.None)]
    public async Task WhileAKeptResultWaits_ItIsRefused(GpuJobStatus job, LeftOutBlock block)
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            var scan = new WallCapture { WallId = h.WallId, CreatedByUserId = h.Owner.Id, Status = WallCaptureStatus.ProcessingFailed };
            db.WallCaptures.Add(scan);
            db.GpuJobs.Add(new GpuJob
            {
                WallId = h.WallId, CaptureId = scan.Id, GeometryModelId = s.ModelId, Kind = GpuJobKind.ProcessScan, Status = job,
                ResultPath = job == GpuJobStatus.Succeeded ? "result.zip" : null,
                BundlePath = "bundle.zip", BundleSha256 = new string('0', 64), PreparedPath = "bundle.zip",
            });
            await db.SaveChangesAsync();
        }

        Assert.Equal(block, (await s.Service(h).GetAsync(h.WallId))!.Block);
    }

    [Fact]
    public async Task ACorrectedModelUploadedByHand_IsNotGuessedAbout()
    {
        using var h = new WallTestHarness();
        var corrected = JsonNode.Parse(LeftOutScenario.Model)!;
        corrected["quality"]!["correction"] = new JsonObject { ["kind"] = "scale" };
        var s = await LeftOutScenario.SeedAsync(h, corrected.ToJsonString());

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => s.AddAsync(h));

        Assert.Equal(LeftOutWords.Sentence(LeftOutBlock.UnknownChanges), refusal.Message);
    }
}
