// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>How a scan job asks to be placed: the wall's marker setting, the holds it sends and the start's refusal.</summary>
public class ScanProcessPlacementTests
{
    private const string NoSheets = "{\"segments\":[],\"markers\":[]}";
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData(true, ScanProcessScenario.ModelJson, true)]
    [InlineData(false, ScanProcessScenario.ModelJson, false)]
    [InlineData(true, NoSheets, false)]
    public async Task Start_SendsTheModeAndTheMarkerSetting(bool wallMarkers, string model, bool byMarkers)
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        await SetWallAsync(h, wallMarkers, model, holds: ScanJobPlacement.MinHolds);

        var jobId = await p.Service.StartAsync(h.WallId, scanId, null, None);

        var (document, json) = await BundleAsync(p, jobId);
        var options = json["options"]!;
        Assert.Equal(("auto", wallMarkers, byMarkers), ((string)options["placement"]!, (bool)options["wallMarkers"]!, (bool)options["placeByMarkers"]!));
        Assert.Equal((wallMarkers, byMarkers), (document.WallMarkers, document.PlaceByMarkers));
        Assert.Equal(ScanJobPlacement.MinHolds, document.Holds!.Items.Count);
    }

    [Fact]
    public async Task Start_SendsTheCurrentHoldsWithAPosition_InTheContractsShape()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        var generation = await SetWallAsync(h, wallMarkers: true, ScanProcessScenario.ModelJson, holds: 0);
        var measured = Positioned(h, generation, x => (x.WidthMm, x.HeightMm) = (61, 44));
        var unmeasured = Positioned(h, generation, x => (x.IsVirtual, x.NeedsReview) = (true, true));
        await using (var db = h.CreateContext())
        {
            db.Holds.AddRange(
                measured, unmeasured, Positioned(h, generation, x => x.FacetId = null),
                Positioned(h, generation, x => x.PlaneBMm = null), Positioned(h, generation - 1));
            await db.SaveChangesAsync();
        }

        var jobId = await p.Service.StartAsync(h.WallId, scanId, null, None);

        var (document, json) = await BundleAsync(p, jobId);
        var holds = json["holds"]!;
        Assert.Equal(measured.Generation, (int)holds["generation"]!);
        var items = holds["items"]!.AsArray().ToDictionary(i => (string)i!["id"]!, i => i!.AsObject());
        Assert.Equal(new[] { measured.Id.ToString(), unmeasured.Id.ToString() }.Order(), items.Keys.Order());
        var first = items[measured.Id.ToString()];
        Assert.Equal(["id", "facet", "aMm", "bMm", "widthMm", "heightMm"], first.Select(f => f.Key));
        Assert.Equal(("5a", 1234.5, 812, 61, 44), ((string)first["facet"]!, (double)first["aMm"]!, (double)first["bMm"]!, (double)first["widthMm"]!, (double)first["heightMm"]!));
        var second = items[unmeasured.Id.ToString()];
        Assert.Equal((null, null), (second["widthMm"], second["heightMm"]));
        Assert.Equal(document.Holds!.Items, ScanJobDocument.Parse(document.ToJson()).Holds!.Items);
    }

    [Fact]
    public async Task Start_IsRefused_WhenPlacedByHoldsAndTheWallHasTooFew()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        await SetWallAsync(h, wallMarkers: false, ScanProcessScenario.ModelJson, holds: ScanJobPlacement.MinHolds - 1);

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => p.Service.StartAsync(h.WallId, scanId, null, None));

        Assert.Equal((ScanUploadException.Conflict, ScanJobPlacement.TooFewHolds(ScanJobPlacement.MinHolds - 1)), (refused.StatusCode, refused.Message));
        Assert.Empty(p.StoredZips());
        Assert.Equal(WallCaptureStatus.Received, (await p.CaptureAsync(scanId)).Status);
    }

    [Fact]
    public void AJobWrittenBeforeHoldsWereSent_StillReads()
    {
        var old = new ScanJobDocument(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new string('a', 64), [], Guid.NewGuid(), DateTimeOffset.UtcNow);
        var json = JsonNode.Parse(old.ToJson())!.AsObject();
        json["options"] = new JsonObject { ["placeByMarkers"] = true };
        json.Remove("holds");

        var read = ScanJobDocument.Parse(json.ToJsonString());

        Assert.Equal((true, true, null), (read.PlaceByMarkers, read.WallMarkers, read.Holds));
    }

    private static Hold Positioned(WallTestHarness h, int generation, Action<Hold>? change = null)
    {
        var hold = new Hold
        {
            WallId = h.WallId, X = 0.5, Y = 0.5, Radius = 0.01, Generation = generation, FacetId = "5a", PlaneAMm = 1234.5, PlaneBMm = 812,
        };
        change?.Invoke(hold);
        return hold;
    }

    private static async Task<int> SetWallAsync(WallTestHarness h, bool wallMarkers, string model, int holds)
    {
        await using var db = h.CreateContext();
        var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId);
        wall.GlyphsEnabled = wallMarkers;
        (await db.WallGeometryModels.SingleAsync()).Json = model;
        db.Holds.AddRange(Enumerable.Range(0, holds).Select(_ => Positioned(h, wall.CurrentGeneration)));
        await db.SaveChangesAsync();
        return wall.CurrentGeneration;
    }

    private static async Task<(ScanJobDocument Document, JsonObject Json)> BundleAsync(ScanProcessScenario p, Guid jobId)
    {
        var job = await p.JobAsync(jobId);
        using var zip = ZipFile.OpenRead(p.Scans.Files.ResolvePhysicalPath(job.BundlePath)!);
        using var reader = new StreamReader(zip.GetEntry(ScanJobDocument.FileName)!.Open());
        var json = JsonNode.Parse(await reader.ReadToEndAsync())!.AsObject();
        return (ScanJobBundle.Read(p.Scans.Files, job.BundlePath), json);
    }
}
