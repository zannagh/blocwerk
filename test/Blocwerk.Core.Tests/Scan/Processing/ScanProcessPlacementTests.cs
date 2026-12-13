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
    /// <summary>Main wall "5a" (the reference), "5b" in its plane, and "6" at a right angle to it.</summary>
    private const string Facets =
        "\"world\":{\"referenceFacet\":\"5a\"},\"segments\":[{\"facets\":["
        + "{\"id\":\"5a\",\"origin\":[0,0,0],\"u\":[1,0,0],\"v\":[0,0,1]},"
        + "{\"id\":\"5b\",\"origin\":[3000,-10,0],\"u\":[1,0,0],\"v\":[0,0,1]},"
        + "{\"id\":\"6\",\"origin\":[0,0,0],\"u\":[0,1,0],\"v\":[0,0,1]}]}]";

    private const string Sheets = "{" + Facets + ",\"markers\":[{}]}";
    private const string NoSheets = "{" + Facets + ",\"markers\":[]}";
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData(true, Sheets, true)]
    [InlineData(false, Sheets, false)]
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
        var generation = await SetWallAsync(h, wallMarkers: true, Sheets, holds: 0);
        var measured = Positioned(h, generation, x => (x.WidthMm, x.HeightMm) = (61, 44));
        var unmeasured = Positioned(h, generation, x => x.NeedsReview = true);
        await using (var db = h.CreateContext())
        {
            db.Holds.AddRange(
                measured, unmeasured, Positioned(h, generation, x => x.FacetId = null),
                Positioned(h, generation, x => x.PlaneBMm = null), Positioned(h, generation, x => x.IsVirtual = true),
                Positioned(h, generation - 1));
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

    [Theory]
    [InlineData(false, Sheets, "Printed markers are switched off for this wall")]
    [InlineData(true, NoSheets, "The wall's 3D model has no marker sheets")]
    public async Task Start_IsRefused_WhenPlacedByHoldsAndTheWallHasTooFew(bool wallMarkers, string model, string why)
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        await SetWallAsync(h, wallMarkers, model, holds: ScanJobPlacement.MinHolds - 1);

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => p.Service.StartAsync(h.WallId, scanId, null, None));

        Assert.Equal(ScanUploadException.Conflict, refused.StatusCode);
        Assert.StartsWith(why, refused.Message);
        Assert.Contains("there are 11, 11 of them on the main wall", refused.Message);
        Assert.Empty(p.StoredZips());
        Assert.Equal(WallCaptureStatus.Received, (await p.CaptureAsync(scanId)).Status);
    }

    [Theory]
    [InlineData(8, "5b", 4, "6", true)]
    [InlineData(7, "6", 5, "6", false)]
    [InlineData(11, "5a", 1, "gone", false)]
    public async Task Start_CountsTheHoldsAsTheRunnerDoes(int onMain, string other, int rest, string restFacet, bool starts)
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        var generation = await SetWallAsync(h, wallMarkers: false, Sheets, holds: 0);
        await using (var db = h.CreateContext())
        {
            // "5b" lies in the main wall's plane, "6" does not, "gone" is no facet of the model.
            var first = other == "6" ? "5a" : other;
            db.Holds.AddRange(Enumerable.Range(0, onMain).Select(_ => Positioned(h, generation, x => x.FacetId = first)));
            db.Holds.AddRange(Enumerable.Range(0, rest).Select(_ => Positioned(h, generation, x => x.FacetId = restFacet)));
            await db.SaveChangesAsync();
        }

        var refused = await Record.ExceptionAsync(() => p.Service.StartAsync(h.WallId, scanId, null, None));

        Assert.Equal(starts, refused is null);
        Assert.True(refused is null or ScanUploadException);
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
