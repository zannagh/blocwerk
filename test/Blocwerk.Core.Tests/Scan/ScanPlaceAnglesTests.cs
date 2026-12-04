// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Tests.RealData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// The angles a scan measured against the phone's gravity (<c>place/model.json</c>) reach the imported wall's segments
/// and its model, and the model says where they come from. The wall's typed angle stays. The source is the Attic's model.
/// </summary>
public sealed class ScanPlaceAnglesTests : IDisposable
{
    /// <summary>The place3 scan's angles per segment index, as the pipeline measured them.</summary>
    private static readonly double[] Measured = [45.431, 0.574, 45.336, -0.766, -43.867, 0.321, -2.758, 0.664];

    private readonly string dir = Path.Combine(Path.GetTempPath(), "scan-place-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task TheMeasuredAngles_ReachTheSegmentsAndTheModel_AndTheTypedAngleStays()
    {
        WritePlaceModel(PlaceJson(Measured));

        var (wall, segments, document) = await ImportAsync();

        Assert.Equal(40, wall.Angle);
        Assert.Equal(Measured, segments.Select(s => s.MeasuredAngle!.Value));
        Assert.Equal(GeometrySourceText.PhoneSensor, GeometrySourceText.Gravity(document.World, null));
        Assert.Equal(45.431, WallGeometrySummary.FacetRows(document).Single(r => r.FacetId == "0").MeasuredAngleDeg);
    }

    [Fact]
    public async Task WithoutAPlacedModel_TheSourceWallsAnglesAreCopied()
    {
        var (_, segments, document) = await ImportAsync();

        Assert.Equal(46.369, segments[0].MeasuredAngle);
        Assert.Equal("from the markers' surfaces", GeometrySourceText.Gravity(document.World, null));
    }

    [SkippableFact]
    public async Task ThePlace3Scan_SaysTheMainWallIsAbout45Degrees()
    {
        var real = Environment.GetEnvironmentVariable("BLOCWERK_TEST_SCAN_PLACE");
        Skip.If(string.IsNullOrEmpty(real) || !File.Exists(real), "Set BLOCWERK_TEST_SCAN_PLACE to a scan's place/model.json.");
        WritePlaceModel(await File.ReadAllTextAsync(real));

        var (_, segments, _) = await ImportAsync();

        Assert.Equal(45.4, segments[0].MeasuredAngle!.Value, 1);
    }

    [Fact]
    public void AMarkerModel_PlacedWithThePhone_SaysTheMotionSensor() =>
        Assert.Equal(GeometrySourceText.PhoneSensor, GeometrySourceText.Gravity(new WallGeometryWorld { GravityKnown = true, GravitySource = "device" }, null));

    /// <summary>The Attic's model as the pipeline writes it after placing the scan: an exported row with the new angles.</summary>
    private static string PlaceJson(double[] angles)
    {
        var model = JsonNode.Parse(AtticRealData.ModelJson)!.AsObject();
        model["world"]!["gravitySource"] = "device";
        foreach (var segment in model["segments"]!.AsArray().Select(s => s!.AsObject()))
        {
            var angle = angles[segment["index"]!.GetValue<int>()];
            segment["measuredAngleDeg"] = angle;
            foreach (var facet in segment["facets"]!.AsArray())
            {
                facet!["measuredAngleDeg"] = angle;
            }
        }

        return new JsonObject { ["Json"] = model.ToJsonString() }.ToJsonString();
    }

    private void WritePlaceModel(string json)
    {
        Directory.CreateDirectory(Path.Combine(dir, "place"));
        File.WriteAllText(Path.Combine(dir, "place", "model.json"), json);
    }

    private async Task<(Wall Wall, List<WallSegment> Segments, WallGeometryDocument Document)> ImportAsync()
    {
        using var h = new WallTestHarness();
        var sourceId = await SeedAtticAsync(h);
        WriteOrtho("4", 1097, 454);
        var settings = new BlocwerkSettings();
        settings.WallImage.StoragePath = Path.Combine(dir, "store");
        var importer = new ScanPipelineImporter(
            h.DbContextFactory, new FileSystemCaptureFileStore(settings), h.HoldDetection, NullLogger<ScanPipelineImporter>.Instance);

        var result = await importer.ImportAsync(new ScanImportRequest(sourceId, dir, "scan", Detect: false, UseRenders: false), CancellationToken.None);

        await using var db = h.CreateContext();
        var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == result.WallId);
        var segments = await db.WallSegments.Where(s => s.WallId == result.WallId).OrderBy(s => s.MarkerSegmentIndex).ToListAsync();
        var model = await db.WallGeometryModels.SingleAsync(m => m.Id == result.ModelId);
        return (wall, segments, WallGeometryDocument.Parse(model.Json));
    }

    private static async Task<Guid> SeedAtticAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        db.Users.Add(h.Owner);
        var wall = new Wall { Name = "Attic", OwnerId = h.Owner.Id, Angle = 40, Photo = [1], PhotoContentType = "image/jpeg" };
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = h.Owner.Id, Role = WallRole.Admin });
        foreach (var segment in AtticRealData.Model.Segments)
        {
            db.WallSegments.Add(new WallSegment
            {
                WallId = wall.Id, Name = segment.Name ?? "segment", SortOrder = segment.Index, MarkerSegmentIndex = segment.Index,
                MeasuredAngle = WallGeometrySummary.MeasuredFor(segment).AngleDeg,
            });
        }

        db.WallGeometryModels.Add(new WallGeometryModel { WallId = wall.Id, Json = AtticRealData.ModelJson, SchemaVersion = 1, Source = "test", IsActive = true });
        await db.SaveChangesAsync();
        return wall.Id;
    }

    private void WriteOrtho(string facetId, int width, int height)
    {
        Directory.CreateDirectory(Path.Combine(dir, "ortho"));
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.BurlyWood);
        using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Jpeg, 80);
        File.WriteAllBytes(Path.Combine(dir, "ortho", $"facet-{facetId}.jpg"), data.ToArray());
    }
}
